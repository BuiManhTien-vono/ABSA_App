using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using HigenAbsa.Infrastructure;
using HigenAbsa.Modules.Inference;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Security;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((services, configuration) => configuration
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [InferenceWorker] {Message:lj}{NewLine}{Exception}"));

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("HigenAbsa.InferenceWorker"))
    .WithTracing(tracing => tracing
        .AddSource(InferenceService.ActivitySourceName));

builder.Services.AddHttpClient();
builder.Services.AddSharedInfrastructure();
builder.Services.AddDistributedMessaging(
    builder.Configuration,
    registerWebApiConsumers: false,
    isInferenceWorkerHost: true);

builder.Services
    .AddSecurityModule(builder.Configuration)
    .AddInferenceModule(builder.Configuration, builder.Environment);

var host = builder.Build();
await host.RunAsync();
