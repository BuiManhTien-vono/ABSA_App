using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Infrastructure.Events;
using HigenAbsa.Infrastructure.Security;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Security;

namespace HigenAbsa.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSharedInfrastructure(this IServiceCollection services)
    {
        services.AddDataProtection();
        services.AddDistributedMemoryCache();
        services.AddMemoryCache();
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<IInMemoryEventBus, InMemoryEventBus>();
        return services;
    }
}
