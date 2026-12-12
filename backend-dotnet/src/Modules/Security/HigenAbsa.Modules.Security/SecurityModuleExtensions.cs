using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Modules.Security.Application.Contracts;
using HigenAbsa.Modules.Security.Application.Services;
using HigenAbsa.Modules.Security.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Jobs;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Security;

public static class SecurityModuleExtensions
{
    public static IServiceCollection AddSecurityModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;";

        services.AddDbContext<SecurityDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", SecurityDbContext.SchemaName);
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            });
            options.AddInterceptors(sp.GetServices<IInterceptor>());
        });

        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ITenantSettingsService, TenantSettingsService>();
        services.AddScoped<ITenantSettingsContract, TenantSettingsService>();
        services.AddScoped<IUserLookupContract, SecurityUserLookupService>();
        services.AddScoped<ITenantQuotaContract, TenantQuotaService>();
        services.AddScoped<ITenantDirectoryContract, SecurityTenantDirectoryService>();
        services.AddTransient<IBackgroundJob, ExpiredRefreshTokenCleanupJob>();

        return services;
    }
}

