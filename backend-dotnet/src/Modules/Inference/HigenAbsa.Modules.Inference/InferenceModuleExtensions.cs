using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using HigenAbsa.Modules.Inference.Application.Contracts;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Application.Handlers;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Inference;

public static class InferenceModuleExtensions
{
    public static IServiceCollection AddInferenceModule(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\mssqllocaldb;Database=HigenAbsaDb;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true;";

        services.AddDbContext<InferenceDbContext>((sp, options) =>
        {
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsHistoryTable("__EFMigrationsHistory", InferenceDbContext.SchemaName);
                sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
            });
            options.AddInterceptors(sp.GetServices<IInterceptor>());
        });

        var absaOptions = configuration.GetSection(AbsaOptions.SectionName).Get<AbsaOptions>()
            ?? new AbsaOptions();

        if (!Path.IsPathRooted(absaOptions.ModelDir))
        {
            var resolvedPath = Path.GetFullPath(Path.Combine(environment.ContentRootPath, absaOptions.ModelDir));
            if (!Directory.Exists(resolvedPath))
            {
                var fallbackPath = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", absaOptions.ModelDir));
                if (Directory.Exists(fallbackPath))
                {
                    resolvedPath = fallbackPath;
                }
            }
            absaOptions.ModelDir = resolvedPath;
        }

        services.AddSingleton(absaOptions);
        services.AddSingleton<ModelBundle>();
        services.AddSingleton<IInferenceService, InferenceService>();

        var llmOptions = configuration.GetSection(LlmReplyOptions.SectionName).Get<LlmReplyOptions>()
            ?? new LlmReplyOptions();
        services.AddSingleton(llmOptions);
        services.AddHttpClient<IGenerativeReplyService, HybridLlmReplyService>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(llmOptions.TimeoutSeconds, 3, 30));
        }).AddStandardResilienceHandler();

        services.AddSingleton<PredictionPersistenceQueue>();
        services.AddSingleton<IPredictionPersistenceQueue>(sp => sp.GetRequiredService<PredictionPersistenceQueue>());
        services.AddHostedService<PredictionPersistenceWorker>();
        services.AddScoped<IExcelAnalysisService, ExcelAnalysisService>();
        services.AddScoped<ILabelFeedbackService, LabelFeedbackService>();
        services.AddScoped<IKeywordBackfillService, KeywordBackfillService>();

        services.AddScoped<IInferenceLookupContract, InferenceLookupService>();
        services.AddScoped<IAiReplyContract, AiReplyContractService>();

        var disableLocalInferenceConsumer = configuration.GetValue<bool>("Messaging:DisableLocalInferenceConsumer");
        if (!disableLocalInferenceConsumer)
        {
            services.AddScoped<IIntegrationEventHandler<ReviewCreatedIntegrationEvent>, ReviewCreatedEventHandler>();
        }

        return services;
    }
}

