using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using HigenAbsa.Infrastructure;
using HigenAbsa.Infrastructure.Jobs;
using HigenAbsa.Modules.CoreSync;
using HigenAbsa.Modules.Engagement;
using HigenAbsa.Modules.Engagement.Endpoints;
using HigenAbsa.Modules.Inference;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Reporting;
using HigenAbsa.Modules.Security;
using HigenAbsa.WebApi.Caching;
using HigenAbsa.WebApi.Filters;
using HigenAbsa.WebApi.Health;
using HigenAbsa.WebApi.Middleware;

var builder = WebApplication.CreateBuilder(args);

// 1. Structured Logging với Serilog (đọc cấu hình từ appsettings + Correlation ID)
builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] {Message:lj}{NewLine}{Exception}"));

// 2. OpenTelemetry (Tracing + Metrics cho HTTP, ASP.NET Core và ONNX Inference)
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("HigenAbsa.WebApi"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSource(InferenceService.ActivitySourceName))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation());

// 3. Controllers + FluentValidation Action Filter + JSON snake_case
builder.Services.AddControllers(options =>
    {
        options.Filters.Add<FluentValidationActionFilter>();
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddValidatorsFromAssemblies([
    typeof(SecurityModuleExtensions).Assembly,
    typeof(CoreSyncModuleExtensions).Assembly,
    typeof(InferenceModuleExtensions).Assembly,
    typeof(EngagementModuleExtensions).Assembly,
    typeof(ReportingModuleExtensions).Assembly
]);

// 4. Hạ tầng dùng chung (Data Protection, MemoryCache, DistributedCache, EventBus)
builder.Services.AddHttpClient();
builder.Services.AddSharedInfrastructure();
builder.Services.AddDistributedMessaging(builder.Configuration, registerWebApiConsumers: true, isInferenceWorkerHost: false);
builder.Services.AddPersistentJobScheduler(builder.Configuration);

// Tự động nâng cấp IDistributedCache sang Redis nếu cấu hình ConnectionStrings:Redis
var redisConnection = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
        options.InstanceName = "HigenAbsa:";
    });
}

// Output Caching cho các endpoint Dashboard (TTL 30 giây, cho phép Authorization + cô lập theo TenantId)
builder.Services.AddOutputCache(options =>
{
    options.AddPolicy("DashboardCache", new TenantAwareOutputCachePolicy());
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// 5. Đăng ký 5 Module Nghiệp vụ độc lập (5 DbContext & 5 Schema tách biệt)
builder.Services
    .AddSecurityModule(builder.Configuration)
    .AddCoreSyncModule(builder.Configuration)
    .AddInferenceModule(builder.Configuration, builder.Environment)
    .AddEngagementModule(builder.Configuration)
    .AddReportingModule(builder.Configuration);

// 6. Real Health Checks (SQL Server + ONNX ModelBundle)
var defaultConn = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;";

builder.Services.AddHealthChecks()
    .AddSqlServer(defaultConn, name: "sqlserver", tags: ["db", "ready"])
    .AddCheck<OnnxModelHealthCheck>("onnx_model", tags: ["ai", "ready"]);

// 7. Rate Limiting bảo vệ chống DDoS / Brute-force cho Auth, Inference & Excel
var globalPermit = builder.Configuration.GetValue("RateLimiting:PermitLimit", 120);
var windowSeconds = builder.Configuration.GetValue("RateLimiting:WindowSeconds", 60);
var authPermit = builder.Configuration.GetValue("RateLimiting:AuthPermitLimit", 15);
var inferencePermit = builder.Configuration.GetValue("RateLimiting:InferencePermitLimit", 30);
var excelPermit = builder.Configuration.GetValue("RateLimiting:ExcelPermitLimit", 5);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json";
        var payload = JsonSerializer.Serialize(new
        {
            status = StatusCodes.Status429TooManyRequests,
            error = "TOO_MANY_REQUESTS",
            detail = "Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau ít phút."
        });
        await context.HttpContext.Response.WriteAsync(payload, token);
    };

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = globalPermit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0
            }));

    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0
            }));

    options.AddPolicy("inference", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = inferencePermit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 2
            }));

    options.AddPolicy("excel", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = excelPermit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0
            }));
});

// 8. Cấu hình JWT Bearer Authentication & Authorization (bắt buộc khóa >= 32 bytes)
var jwtSecretKey = builder.Configuration["Jwt:SecretKey"] ?? "";
if (Encoding.UTF8.GetByteCount(jwtSecretKey) < 32)
{
    throw new InvalidOperationException(
        "Jwt:SecretKey is missing or shorter than 32 bytes. Set Jwt:SecretKey via appsettings.Development.json, User Secrets, or environment variables.");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "HigenAbsaApi";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "HigenAbsaApp";
var requireHttpsMetadata = builder.Configuration.GetValue("Jwt:RequireHttpsMetadata", false);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = requireHttpsMetadata;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwtIssuer,
        ValidateAudience = true,
        ValidAudience = jwtAudience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecretKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    });

builder.Services.AddAuthorization();
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

// 9. Cấu hình CORS chặt chẽ theo whitelist Cors:AllowedOrigins
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173", "http://localhost:3000"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// 10. Swagger API Documentation
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "HIGEN-ABSA Enterprise API (Modular Monolith)",
        Version = "v1",
        Description = "Hệ thống phân tích cảm xúc phân cấp e-commerce với kiến trúc Modular Monolith 5 Module độc lập."
    });

    var securityScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Enter 'Bearer' [space] followed by your valid JWT token.",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    };

    c.AddSecurityDefinition("Bearer", securityScheme);
    c.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer")] = []
    });
});

var app = builder.Build();

// Middleware Pipeline (ForwardedHeaders đầu tiên để RateLimiter & Cookie Secure nhận đúng IP/Proto sau Nginx)
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseSerilogRequestLogging();

// P2-OPS-01: Security Response Headers (CSP, X-Frame-Options, X-Content-Type-Options, HSTS)
app.Use(async (context, next) =>
{
    context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    context.Response.Headers.TryAdd("X-Frame-Options", "DENY");
    context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
    if (!context.Request.Path.StartsWithSegments("/swagger"))
    {
        context.Response.Headers.TryAdd("Content-Security-Policy", "default-src 'self'; frame-ancestors 'self'");
    }
    if (!app.Environment.IsDevelopment())
    {
        context.Response.Headers.TryAdd("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
    }
    await next();
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    if (builder.Configuration.GetValue("Https:EnforceRedirect", false))
    {
        app.UseHttpsRedirection();
    }
}
else
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "HIGEN-ABSA Modular Monolith API v1"));
}

app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseOutputCache();

app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");

// Chuyển hướng trang chủ về Swagger UI (Development) hoặc thông tin hệ thống
app.MapGet("/", () => app.Environment.IsDevelopment()
    ? Results.Redirect("/swagger")
    : Results.Ok(new { system = "HIGEN-ABSA Enterprise API", status = "Running" }));

// Liveness Probe nhẹ (dùng cho Docker HEALTHCHECK / Kubernetes)
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

// Readiness & System Health Probe thực tế (SQL Server + ONNX ModelBundle)
static Task WriteHealthResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";
    var payload = new
    {
        system = "HIGEN-ABSA Enterprise Platform (Modular Monolith)",
        status = report.Status.ToString(),
        total_duration_ms = Math.Round(report.TotalDuration.TotalMilliseconds, 1),
        checks = report.Entries.Select(e => new
        {
            name = e.Key,
            status = e.Value.Status.ToString(),
            description = e.Value.Description,
            duration_ms = Math.Round(e.Value.Duration.TotalMilliseconds, 1),
            data = e.Value.Data
        }),
        modules = new[]
        {
            new { module = "Security",   schema = "security",   dbContext = "SecurityDbContext" },
            new { module = "CoreSync",   schema = "coresync",   dbContext = "CoreSyncDbContext" },
            new { module = "Inference",  schema = "inference",  dbContext = "InferenceDbContext" },
            new { module = "Engagement", schema = "engagement", dbContext = "EngagementDbContext" },
            new { module = "Reporting",  schema = "reporting",  dbContext = "ReportingDbContext" }
        },
        timestamp = DateTimeOffset.UtcNow
    };
    return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
}

app.MapHealthChecks("/api/health", new HealthCheckOptions { ResponseWriter = WriteHealthResponse });
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponse
});
// /health: điểm kiểm tra tổng quát được Nginx proxy từ cổng Frontend (P1-FE-04 / TC-FE04-04)
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponse
});

app.Run();
