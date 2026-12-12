using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Handlers;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Jobs;

namespace HigenAbsa.Modules.Engagement;

public static class EngagementModuleExtensions
{
    public static IServiceCollection AddEngagementModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetConnectionString("SqlDefault")
            ?? "Server=localhost;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.AddDbContext<EngagementDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", EngagementDbContext.SchemaName);
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            });
            options.AddInterceptors(sp.GetServices<IInterceptor>());
        });

        var alertingOptions = configuration.GetSection(AlertingOptions.SectionName).Get<AlertingOptions>()
            ?? new AlertingOptions();
        services.AddSingleton(alertingOptions);

        services.AddHttpClient<IExternalAlertClient, ExternalAlertWebhookClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        }).AddStandardResilienceHandler();

        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INegativeSpikeDetector, NegativeSpikeDetector>();
        services.AddScoped<IResponseService, ResponseService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddTransient<IBackgroundJob, DelayedReplyDispatchJob>();
        services.AddTransient<IDelayedReplyDispatcher, DelayedReplyDispatchJob>();
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            services.AddHostedService<DelayedReplyDispatchWorker>();
        }
        services.AddHostedService<TicketSlaEscalationWorker>();

        services.AddScoped<NegativeReviewDetectedEventHandler>();
        services.AddScoped<AutomationRuleProcessor>();
        services.AddScoped<ReviewCreatedEventHandler>();
        services.AddScoped<EngagementReviewAnalyzedEventHandler>();
        services.AddScoped<ReviewAnalyzedAutomationHandler>();

        // Register Integration Event Handlers with the event bus
        services.AddTransient<IIntegrationEventHandler<NegativeReviewDetectedIntegrationEvent>, NegativeReviewDetectedEventHandler>();
        services.AddTransient<IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>, EngagementReviewAnalyzedEventHandler>();

        var disableLocalInference = configuration.GetValue<bool>("Messaging:DisableLocalInferenceConsumer");
        if (disableLocalInference)
        {
            services.AddTransient<IIntegrationEventHandler<ReviewAnalyzedIntegrationEvent>, ReviewAnalyzedAutomationHandler>();
        }
        else
        {
            services.AddTransient<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>, ReviewCreatedEventHandler>();
        }

        services.AddControllers()
            .AddApplicationPart(typeof(EngagementModuleExtensions).Assembly);

        return services;
    }
}

