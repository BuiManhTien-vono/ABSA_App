using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Jobs;
using HigenAbsa.SharedKernel.Security;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

/// <summary>
/// P1-BE-02 Job 2: Định kỳ đồng bộ đánh giá cho mọi gian hàng CONNECTED có AccessToken (đa Tenant).
/// </summary>
public sealed class ScheduledStoreSyncJob(
    IServiceScopeFactory scopeFactory,
    ILogger<ScheduledStoreSyncJob> logger) : IBackgroundJob
{
    public string Name => BackgroundJobNames.StoreSync;

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        List<(Guid StoreId, Guid TenantId, string PlatformCode)> targets;
        using (var probeScope = scopeFactory.CreateScope())
        {
            var probeDb = probeScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
            targets = await probeDb.StoreConnections
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(s => s.Status == "CONNECTED" && s.AccessToken != null && s.AccessToken != "")
                .Select(s => new ValueTuple<Guid, Guid, string>(
                    s.Id, s.TenantId, s.Platform != null ? s.Platform.Code : ""))
                .ToListAsync(cancellationToken);
        }

        int syncedStores = 0;
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var _ = AmbientTenantContext.Use(target.TenantId);
                using var scope = scopeFactory.CreateScope();
                var resolver = scope.ServiceProvider.GetRequiredService<IMarketplaceConnectorResolver>();
                var connector = resolver.Resolve(target.PlatformCode);
                if (connector != null)
                {
                    await connector.SyncStoreAsync(target.StoreId, maxPages: 2, cancellationToken);
                }
                else
                {
                    var db = scope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
                    var store = await db.StoreConnections.FirstOrDefaultAsync(s => s.Id == target.StoreId, cancellationToken);
                    if (store != null)
                    {
                        store.LastSyncedAt = DateTimeOffset.UtcNow;
                        store.MarkUpdated();
                        await db.SaveChangesAsync(cancellationToken);
                    }
                }
                syncedStores++;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Scheduled store sync failed for Store {StoreId} (Tenant {TenantId}); continuing other stores.",
                    target.StoreId, target.TenantId);
            }
        }

        return syncedStores;
    }
}

/// <summary>
/// P1-BE-02 Job 3: Quét hàng giờ để tự động gia hạn các gian hàng CONNECTED có TokenExpiresAt &lt;= 24h tới
/// (giải mã RefreshToken -&gt; gọi connector -&gt; mã hóa lại enc:v1:... -&gt; lưu TokenExpiresAt mới).
/// </summary>
public sealed class OAuthTokenRefreshJob(
    IServiceScopeFactory scopeFactory,
    ILogger<OAuthTokenRefreshJob> logger) : IBackgroundJob
{
    public string Name => BackgroundJobNames.OAuthTokenRefresh;

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var threshold = DateTimeOffset.UtcNow.AddHours(24);
        List<(Guid StoreId, Guid TenantId, string PlatformCode)> expiring;
        using (var probeScope = scopeFactory.CreateScope())
        {
            var probeDb = probeScope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
            expiring = await probeDb.StoreConnections
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(s => s.Status == "CONNECTED"
                            && s.RefreshToken != null && s.RefreshToken != ""
                            && s.TokenExpiresAt != null && s.TokenExpiresAt <= threshold)
                .Select(s => new ValueTuple<Guid, Guid, string>(
                    s.Id, s.TenantId, s.Platform != null ? s.Platform.Code : "LAZADA"))
                .ToListAsync(cancellationToken);
        }

        int refreshed = 0;
        foreach (var item in expiring)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                using var _ = AmbientTenantContext.Use(item.TenantId);
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CoreSyncDbContext>();
                var resolver = scope.ServiceProvider.GetRequiredService<IMarketplaceConnectorResolver>();
                var protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();

                var store = await db.StoreConnections
                    .Include(s => s.Platform)
                    .FirstOrDefaultAsync(s => s.Id == item.StoreId, cancellationToken);
                if (store == null || string.IsNullOrWhiteSpace(store.RefreshToken)) continue;

                var plainRefresh = protector.Unprotect(store.RefreshToken);
                if (string.IsNullOrWhiteSpace(plainRefresh)) continue;

                var connector = resolver.Resolve(store.Platform?.Code ?? item.PlatformCode)
                                ?? resolver.Resolve("LAZADA");
                if (connector == null) continue;

                var result = await connector.RefreshTokenAsync(plainRefresh, cancellationToken);
                if (!result.Success || string.IsNullOrWhiteSpace(result.AccessToken))
                {
                    logger.LogWarning("OAuth token refresh failed for Store {StoreId}: {Error}",
                        store.Id, result.ErrorMessage);
                    continue;
                }

                store.AccessToken = protector.Protect(result.AccessToken);
                if (!string.IsNullOrWhiteSpace(result.RefreshToken))
                    store.RefreshToken = protector.Protect(result.RefreshToken);
                store.TokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(
                    result.ExpiresInSeconds > 0 ? result.ExpiresInSeconds : 604800);
                store.MarkUpdated();
                await db.SaveChangesAsync(cancellationToken);
                refreshed++;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Unexpected error refreshing OAuth token for Store {StoreId} (Tenant {TenantId}).",
                    item.StoreId, item.TenantId);
            }
        }

        return refreshed;
    }
}
