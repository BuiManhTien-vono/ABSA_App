using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HigenAbsa.SharedKernel.Auditing;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Handlers;
using HigenAbsa.Modules.Reporting.Application.Services;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Reporting;

public static class ReportingModuleExtensions
{
    public static IServiceCollection AddReportingModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetConnectionString("SqlDefault")
            ?? "Server=localhost;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.AddDbContext<ReportingDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", ReportingDbContext.SchemaName);
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            });
            options.AddInterceptors(sp.GetServices<IInterceptor>());
        });

        var smtpOptions = configuration.GetSection(SmtpOptions.SectionName).Get<SmtpOptions>() ?? new SmtpOptions();
        var digestOptions = configuration.GetSection(WeeklyDigestOptions.SectionName).Get<WeeklyDigestOptions>() ?? new WeeklyDigestOptions();
        services.AddSingleton(smtpOptions);
        services.AddSingleton(digestOptions);

        services.AddScoped<IAuditLogService, AuditLogService>();
        services.Replace(ServiceDescriptor.Singleton<IAuditTrailSink, ReportingAuditTrailSink>());
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IBiReportExportService, BiReportExportService>();
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        services.AddHostedService<WeeklyDigestSchedulerWorker>();

        services.AddScoped<UserAuditEventHandler>();
        services.AddScoped<ReportingReviewCreatedEventHandler>();
        services.AddScoped<ReportingReviewAnalyzedEventHandler>();

        services.AddTransient<IIntegrationEventHandler<UserAuditIntegrationEvent>, UserAuditEventHandler>();
        services.AddTransient<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>, ReportingReviewCreatedEventHandler>();
        services.AddTransient<IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>, ReportingReviewAnalyzedEventHandler>();

        services.AddControllers()
            .AddApplicationPart(typeof(ReportingModuleExtensions).Assembly);

        return services;
    }
}

