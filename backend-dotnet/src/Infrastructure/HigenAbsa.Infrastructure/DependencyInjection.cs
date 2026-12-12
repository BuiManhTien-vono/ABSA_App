using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using HigenAbsa.Infrastructure.Auditing;
using HigenAbsa.Infrastructure.Events;
using HigenAbsa.SharedKernel.Auditing;
using HigenAbsa.Infrastructure.Messaging;
using HigenAbsa.Infrastructure.Security;
using HigenAbsa.Infrastructure.Tenancy;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Security;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddDataProtection();
        services.AddDistributedMemoryCache();
        services.AddMemoryCache();
        services.AddSingleton<ITenantProvider, HttpTenantProvider>();
        services.AddSingleton<TenantSaveChangesInterceptor>();
        services.AddSingleton<IInterceptor>(sp => sp.GetRequiredService<TenantSaveChangesInterceptor>());
        services.AddSingleton<ICurrentUserAccessor, HttpCurrentUserAccessor>();
        services.TryAddSingleton<IAuditTrailSink, NullAuditTrailSink>();
        services.AddSingleton<AuditableSaveChangesInterceptor>();
        services.AddSingleton<IInterceptor>(sp => sp.GetRequiredService<AuditableSaveChangesInterceptor>());
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<IInMemoryEventBus, InMemoryEventBus>();
        services.TryAddSingleton<IOutboxTransactionRunner>(_ => new EfOutboxTransactionRunner(null));
        return services;
    }

    public static IServiceCollection AddDistributedMessaging(
        this IServiceCollection services,
        IConfiguration configuration,
        bool registerWebApiConsumers = true,
        bool isInferenceWorkerHost = false)
    {
        var messagingOptions = configuration.GetSection(MessagingOptions.SectionName).Get<MessagingOptions>()
            ?? new MessagingOptions();

        services.AddSingleton(messagingOptions);
        services.AddSingleton<LocalEventDispatcher>();

        if (messagingOptions.UseOutbox || messagingOptions.UseRabbitMq)
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? "Server=(localdb)\\mssqllocaldb;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;";

            services.AddDbContext<OutboxDbContext>(options =>
            {
                options.UseSqlServer(connectionString, sql =>
                {
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", OutboxDbContext.SchemaName);
                    sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
                });
            });

            services.Replace(ServiceDescriptor.Singleton<IInMemoryEventBus, TransactionalOutboxEventBus>());
            services.Replace(ServiceDescriptor.Singleton<IOutboxTransactionRunner>(new EfOutboxTransactionRunner(messagingOptions)));

            if (messagingOptions.UseOutbox && messagingOptions.EnableOutboxRelay)
            {
                services.AddHostedService<OutboxRelayWorker>();
            }
        }

        if (messagingOptions.UseRabbitMq)
        {
            services.AddMassTransit(x =>
            {
                if (isInferenceWorkerHost)
                {
                    x.AddConsumer<IntegrationEventMassTransitConsumer<ReviewCreatedIntegrationEvent>>();
                }
                else if (registerWebApiConsumers)
                {
                    x.AddConsumer<IntegrationEventMassTransitConsumer<ReviewCreatedIntegrationEvent>>();
                    x.AddConsumer<IntegrationEventMassTransitConsumer<ReviewAnalyzedIntegrationEvent>>();
                    x.AddConsumer<IntegrationEventMassTransitConsumer<NegativeReviewDetectedIntegrationEvent>>();
                    x.AddConsumer<IntegrationEventMassTransitConsumer<UserAuditIntegrationEvent>>();
                }

                x.UsingRabbitMq((ctx, cfg) =>
                {
                    cfg.Host(messagingOptions.RabbitMqHost, messagingOptions.RabbitMqPort, messagingOptions.RabbitMqVirtualHost, h =>
                    {
                        h.Username(messagingOptions.RabbitMqUsername);
                        h.Password(messagingOptions.RabbitMqPassword);
                    });

                    var maxRetries = Math.Max(1, messagingOptions.MaxRetries);

                    if (isInferenceWorkerHost)
                    {
                        cfg.ReceiveEndpoint("higen-inference-review-created", e =>
                        {
                            e.ConcurrentMessageLimit = Math.Clamp(messagingOptions.WorkerConcurrency, 1, 32);
                            e.UseMessageRetry(r => r.Exponential(
                                maxRetries,
                                TimeSpan.FromSeconds(1),
                                TimeSpan.FromSeconds(30),
                                TimeSpan.FromSeconds(2)));
                            e.ConfigureConsumer<IntegrationEventMassTransitConsumer<ReviewCreatedIntegrationEvent>>(ctx);
                        });
                    }
                    else if (registerWebApiConsumers)
                    {
                        cfg.ReceiveEndpoint("higen-webapi-events", e =>
                        {
                            e.UseMessageRetry(r => r.Exponential(
                                maxRetries,
                                TimeSpan.FromSeconds(1),
                                TimeSpan.FromSeconds(30),
                                TimeSpan.FromSeconds(2)));
                            e.ConfigureConsumer<IntegrationEventMassTransitConsumer<ReviewCreatedIntegrationEvent>>(ctx);
                            e.ConfigureConsumer<IntegrationEventMassTransitConsumer<ReviewAnalyzedIntegrationEvent>>(ctx);
                            e.ConfigureConsumer<IntegrationEventMassTransitConsumer<NegativeReviewDetectedIntegrationEvent>>(ctx);
                            e.ConfigureConsumer<IntegrationEventMassTransitConsumer<UserAuditIntegrationEvent>>(ctx);
                        });
                    }
                });
            });
        }

        return services;
    }
}
