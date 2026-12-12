using System.Diagnostics;
using System.Net;
using System.Text.Json;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.AspNetCore.Mvc;

namespace HigenAbsa.WebApi.Middleware;

/// <summary>
/// Middleware xử lý ngoại lệ tập trung theo chuẩn RFC 7807 (ProblemDetails).
/// Tự động ẩn thông tin ngoại lệ nhạy cảm trên môi trường Production.
/// </summary>
public sealed class GlobalExceptionMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionMiddleware> logger,
    IHostEnvironment environment)
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (TenantAccessDeniedException ex)
        {
            if (context.Response.HasStarted)
                throw;

            context.Response.ContentType = "application/problem+json";
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = ex.Message,
                Instance = context.Request.Path
            };
            problem.Extensions["error"] = "CROSS_TENANT_ACCESS_DENIED";
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, SerializerOptions));
        }
        catch (ArgumentException ex)
        {
            if (context.Response.HasStarted)
                throw;

            context.Response.ContentType = "application/problem+json";
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                Title = "Bad Request",
                Status = StatusCodes.Status400BadRequest,
                Detail = ex.Message,
                Instance = context.Request.Path
            };
            problem.Extensions["error"] = "BAD_REQUEST";
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, SerializerOptions));
        }
        catch (KeyNotFoundException ex)
        {
            if (context.Response.HasStarted)
                throw;

            context.Response.ContentType = "application/problem+json";
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.5",
                Title = "Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = ex.Message,
                Instance = context.Request.Path
            };
            problem.Extensions["error"] = "NOT_FOUND";
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem, SerializerOptions));
        }
        catch (Exception ex)
        {
            var traceId = Activity.Current?.Id ?? context.TraceIdentifier;
            logger.LogError(ex, "Unhandled exception at {Method} {Path} (TraceId: {TraceId})",
                context.Request.Method, context.Request.Path, traceId);

            if (context.Response.HasStarted)
                throw;

            context.Response.ContentType = "application/problem+json";
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                Title = "Internal Server Error",
                Status = context.Response.StatusCode,
                Detail = environment.IsDevelopment()
                    ? ex.Message
                    : "Đã xảy ra lỗi hệ thống trong quá trình xử lý yêu cầu.",
                Instance = context.Request.Path
            };

            problem.Extensions["error"] = "INTERNAL_SERVER_ERROR";
            problem.Extensions["trace_id"] = traceId;
            problem.Extensions["timestamp"] = DateTimeOffset.UtcNow;

            var json = JsonSerializer.Serialize(problem, SerializerOptions);
            await context.Response.WriteAsync(json);
        }
    }
}
