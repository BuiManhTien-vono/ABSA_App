using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Modules.CoreSync.Application.Contracts;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Jobs;

namespace HigenAbsa.Modules.CoreSync;

public static class CoreSyncModuleExtensions
{
    public static IServiceCollection AddCoreSyncModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;";

        services.AddDbContext<CoreSyncDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", CoreSyncDbContext.SchemaName);
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            });
            options.AddInterceptors(sp.GetServices<IInterceptor>());
        });

        var lazadaOptions = configuration.GetSection(LazadaOptions.SectionName).Get<LazadaOptions>()
            ?? new LazadaOptions();
        services.AddSingleton(lazadaOptions);

        services.AddSingleton<ILazadaSignatureService, LazadaSignatureService>();

        // Typed HttpClients với chuẩn Microsoft.Extensions.Http.Resilience (Polly Retry, Circuit Breaker, Timeout)
        services.AddHttpClient<ILazadaAuthService, LazadaAuthService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        }).AddStandardResilienceHandler();

        services.AddHttpClient<ILazadaApiService, LazadaApiService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        }).AddStandardResilienceHandler();

        services.AddScoped<IStoreService, StoreService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<ISampleDataService, SampleDataService>();

        services.AddScoped<IStoreLookupContract, CoreSyncStoreLookupService>();
        services.AddScoped<IReviewLookupContract, CoreSyncReviewLookupService>();
        services.AddScoped<IReviewIngestionContract, CoreSyncReviewIngestionService>();

        // REQ-SYS-04: Multi-platform connectors & push-reply contract
        services.AddScoped<IMarketplaceConnector, LazadaMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnector, ShopeeMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnector, TikTokShopMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnector, TikiMarketplaceConnector>();
        services.AddScoped<IMarketplaceConnectorResolver, MarketplaceConnectorResolver>();
        services.AddScoped<IMarketplaceReplyContract, CoreSyncMarketplaceReplyService>();

        // P1-BE-02: Recurring jobs
        services.AddTransient<IBackgroundJob, ScheduledStoreSyncJob>();
        services.AddTransient<IBackgroundJob, OAuthTokenRefreshJob>();

        return services;
    }
}

