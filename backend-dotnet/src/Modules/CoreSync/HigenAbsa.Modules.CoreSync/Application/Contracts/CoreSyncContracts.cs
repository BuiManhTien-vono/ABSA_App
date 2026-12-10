using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;

namespace HigenAbsa.Modules.CoreSync.Application.Contracts;

public class CoreSyncStoreLookupService(CoreSyncDbContext db) : IStoreLookupContract
{
    public async Task<StoreContractDto?> GetByIdAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        var store = await db.StoreConnections
            .Include(s => s.Platform)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        return store is null ? null : new StoreContractDto(
            store.Id,
            store.StoreName,
            store.PlatformId,
            store.Platform?.Code ?? "",
            store.Status);
    }

    public async Task<List<StoreContractDto>> GetAllActiveStoresAsync(CancellationToken cancellationToken = default)
    {
        return await db.StoreConnections
            .Include(s => s.Platform)
            .AsNoTracking()
            .Where(s => s.Status == "CONNECTED")
            .Select(s => new StoreContractDto(
                s.Id,
                s.StoreName,
                s.PlatformId,
                s.Platform != null ? s.Platform.Code : "",
                s.Status))
            .ToListAsync(cancellationToken);
    }

    public async Task<Dictionary<Guid, StoreContractDto>> GetByIdsAsync(
        IEnumerable<Guid> storeIds, CancellationToken cancellationToken = default)
    {
        var ids = storeIds.Distinct().ToList();
        if (ids.Count == 0) return [];

        return await db.StoreConnections
            .AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new StoreContractDto(
                s.Id,
                s.StoreName,
                s.PlatformId,
                s.Platform != null ? s.Platform.Code : "",
                s.Status))
            .ToDictionaryAsync(s => s.StoreId, cancellationToken);
    }
}

public class CoreSyncReviewLookupService(CoreSyncDbContext db) : IReviewLookupContract
{
    public async Task<ReviewContractDto?> GetByIdAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        return await db.Reviews
            .AsNoTracking()
            .Where(r => r.Id == reviewId)
            .Select(r => new ReviewContractDto(
                r.Id,
                r.StoreId ?? Guid.Empty,
                r.Rating,
                r.CommentText ?? "",
                r.ReviewCreatedAt,
                r.Status,
                r.Customer != null ? r.Customer.DisplayName : null,
                r.Product != null ? r.Product.Name : null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// P2-OPT-01: Một câu lệnh SQL duy nhất WHERE Id IN (...) thay cho N lần gọi GetByIdAsync.
    /// </summary>
    public async Task<Dictionary<Guid, ReviewContractDto>> GetByIdsAsync(
        IEnumerable<Guid> reviewIds, CancellationToken cancellationToken = default)
    {
        var ids = reviewIds.Distinct().ToList();
        if (ids.Count == 0) return [];

        return await db.Reviews
            .AsNoTracking()
            .Where(r => ids.Contains(r.Id))
            .Select(r => new ReviewContractDto(
                r.Id,
                r.StoreId ?? Guid.Empty,
                r.Rating,
                r.CommentText ?? "",
                r.ReviewCreatedAt,
                r.Status,
                r.Customer != null ? r.Customer.DisplayName : null,
                r.Product != null ? r.Product.Name : null))
            .ToDictionaryAsync(r => r.ReviewId, cancellationToken);
    }

    public async Task<int> GetCountByDateRangeAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken = default)
    {
        var query = db.Reviews.AsQueryable();
        if (from.HasValue)
        {
            var fromOffset = new DateTimeOffset(from.Value);
            query = query.Where(r => r.ReviewCreatedAt >= fromOffset);
        }
        if (to.HasValue)
        {
            var toOffset = new DateTimeOffset(to.Value);
            query = query.Where(r => r.ReviewCreatedAt <= toOffset);
        }

        return await query.CountAsync(cancellationToken);
    }
}
