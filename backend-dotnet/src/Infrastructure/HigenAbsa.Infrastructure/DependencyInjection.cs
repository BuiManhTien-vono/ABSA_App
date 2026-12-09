using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using HigenAbsa.Infrastructure.Events;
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
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.AddSingleton<IInMemoryEventBus, InMemoryEventBus>();
        return services;
    }
}
