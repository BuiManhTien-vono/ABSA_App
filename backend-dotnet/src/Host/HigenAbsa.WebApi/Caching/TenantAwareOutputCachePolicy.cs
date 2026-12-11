using Microsoft.AspNetCore.OutputCaching;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.WebApi.Caching;

/// <summary>
/// P2-RPT-01 & P3-SAAS-01: OutputCache cho phép cache với request có JWT Authorization
/// (ASP.NET Core DefaultPolicy mặc định tắt cache khi có Authorization) và cô lập hoàn toàn theo TenantId.
/// </summary>
public sealed class TenantAwareOutputCachePolicy : IOutputCachePolicy
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(30);

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var method = context.HttpContext.Request.Method;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method))
        {
            context.EnableOutputCaching = false;
            context.AllowCacheLookup = false;
            context.AllowCacheStorage = false;
            return ValueTask.CompletedTask;
        }

        var tenantId = context.HttpContext.RequestServices
            .GetService<ITenantProvider>()?.CurrentTenantId
            ?? TenantConstants.DefaultTenantId;

        context.EnableOutputCaching = true;
        context.AllowCacheLookup = true;
        context.AllowCacheStorage = true;
        context.AllowLocking = true;
        context.ResponseExpirationTimeSpan = DefaultTtl;
        context.CacheVaryByRules.QueryKeys = "*";
        context.CacheVaryByRules.VaryByValues["tenant"] = tenantId.ToString("N");

        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation)
        => ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        if (context.HttpContext.Response.StatusCode != StatusCodes.Status200OK)
        {
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}

