using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Domain;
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
                r.Product != null ? r.Product.Name : null,
                r.Store != null ? r.Store.StoreName : null,
                r.Store != null && r.Store.Platform != null ? r.Store.Platform.Code : null))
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
                r.Product != null ? r.Product.Name : null,
                r.Store != null ? r.Store.StoreName : null,
                r.Store != null && r.Store.Platform != null ? r.Store.Platform.Code : null))
            .ToDictionaryAsync(r => r.ReviewId, cancellationToken);
    }

    public async Task MarkReviewRepliedAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.Id == reviewId, cancellationToken);
        if (review == null || review.Status == "REPLIED")
            return;

        review.Status = "REPLIED";
        review.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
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

public sealed class CoreSyncReviewIngestionService(CoreSyncDbContext db) : IReviewIngestionContract
{
    public async Task<IngestedReviewResult> IngestAsync(
        IngestReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        StoreConnection store;
        if (request.StoreId.HasValue && request.StoreId.Value != Guid.Empty)
        {
            store = await db.StoreConnections
                .FirstOrDefaultAsync(s => s.Id == request.StoreId.Value, cancellationToken)
                ?? throw new KeyNotFoundException($"Store '{request.StoreId.Value}' not found.");
        }
        else
        {
            store = await db.StoreConnections
                .FirstOrDefaultAsync(s => s.StoreCodeOnPlatform == "EXCEL_IMPORT", cancellationToken)
                ?? await CreateExcelStoreAsync(request.StoreName, cancellationToken);
        }

        Product? product = null;
        if (!string.IsNullOrWhiteSpace(request.ProductName))
        {
            var prodName = request.ProductName.Trim();
            product = await db.Products
                .FirstOrDefaultAsync(p => p.StoreId == store.Id && p.Name == prodName, cancellationToken);
            if (product == null)
            {
                product = new Product
                {
                    Id = Guid.NewGuid(),
                    StoreId = store.Id,
                    PlatformProductId = $"XLS_{Guid.NewGuid():N}"[..16],
                    Sku = $"XLS-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                    Name = prodName,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                db.Products.Add(product);
            }
        }

        Customer? customer = null;
        if (!string.IsNullOrWhiteSpace(request.CustomerName))
        {
            var custName = request.CustomerName.Trim();
            customer = await db.Customers
                .FirstOrDefaultAsync(c => c.StoreId == store.Id && c.DisplayName == custName, cancellationToken);
            if (customer == null)
            {
                customer = new Customer
                {
                    Id = Guid.NewGuid(),
                    StoreId = store.Id,
                    PlatformUserId = $"XLS_U_{Guid.NewGuid():N}"[..18],
                    DisplayName = custName,
                    TotalReviewsCount = 1,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                db.Customers.Add(customer);
            }
            else
            {
                customer.TotalReviewsCount += 1;
            }
        }

        var now = DateTimeOffset.UtcNow;
        var review = new Review
        {
            Id = Guid.NewGuid(),
            StoreId = store.Id,
            ProductId = product?.Id,
            CustomerId = customer?.Id,
            PlatformReviewId = string.IsNullOrWhiteSpace(request.PlatformReviewId)
                ? $"EXCEL_{Guid.NewGuid():N}"
                : request.PlatformReviewId.Trim(),
            Rating = (byte)Math.Clamp(request.Rating, 1, 5),
            CommentText = request.CommentText ?? "",
            ReviewCreatedAt = request.ReviewCreatedAt ?? now,
            SyncedAt = now,
            Status = "PENDING",
            CreatedAt = now
        };

        db.Reviews.Add(review);
        await db.SaveChangesAsync(cancellationToken);

        return new IngestedReviewResult(
            review.Id,
            store.Id,
            store.StoreName,
            customer?.DisplayName,
            product?.Name);
    }

    public async Task<List<IngestedReviewResult>> IngestManyAsync(
        IReadOnlyList<IngestReviewRequest> requests,
        CancellationToken cancellationToken = default)
    {
        if (requests.Count == 0) return [];

        var firstStoreId = requests.Select(r => r.StoreId).FirstOrDefault(id => id.HasValue && id.Value != Guid.Empty);
        StoreConnection store;
        if (firstStoreId.HasValue)
        {
            store = await db.StoreConnections
                .FirstOrDefaultAsync(s => s.Id == firstStoreId.Value, cancellationToken)
                ?? throw new KeyNotFoundException($"Store '{firstStoreId.Value}' not found.");
        }
        else
        {
            store = await db.StoreConnections
                .FirstOrDefaultAsync(s => s.StoreCodeOnPlatform == "EXCEL_IMPORT", cancellationToken)
                ?? await CreateExcelStoreAsync(requests[0].StoreName, cancellationToken);
        }

        var prodNames = requests.Where(r => !string.IsNullOrWhiteSpace(r.ProductName))
            .Select(r => r.ProductName!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var existingProducts = prodNames.Count > 0
            ? (await db.Products.Where(p => p.StoreId == store.Id && prodNames.Contains(p.Name)).ToListAsync(cancellationToken))
                .ToDictionary(p => p.Name, StringComparer.Ordinal)
            : new Dictionary<string, Product>(StringComparer.Ordinal);

        var custNames = requests.Where(r => !string.IsNullOrWhiteSpace(r.CustomerName))
            .Select(r => r.CustomerName!.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var existingCustomers = custNames.Count > 0
            ? (await db.Customers.Where(c => c.StoreId == store.Id && c.DisplayName != null && custNames.Contains(c.DisplayName)).ToListAsync(cancellationToken))
                .GroupBy(c => c.DisplayName!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal)
            : new Dictionary<string, Customer>(StringComparer.Ordinal);

        var now = DateTimeOffset.UtcNow;
        var results = new List<IngestedReviewResult>(requests.Count);
        var touchedCustomerIds = new HashSet<Guid>();

        foreach (var req in requests)
        {
            Product? product = null;
            if (!string.IsNullOrWhiteSpace(req.ProductName))
            {
                var pName = req.ProductName.Trim();
                if (!existingProducts.TryGetValue(pName, out product))
                {
                    product = new Product
                    {
                        Id = Guid.NewGuid(),
                        StoreId = store.Id,
                        PlatformProductId = $"XLS_{Guid.NewGuid():N}"[..16],
                        Sku = $"XLS-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
                        Name = pName,
                        CreatedAt = now
                    };
                    db.Products.Add(product);
                    existingProducts[pName] = product;
                }
            }

            Customer? customer = null;
            if (!string.IsNullOrWhiteSpace(req.CustomerName))
            {
                var cName = req.CustomerName.Trim();
                if (!existingCustomers.TryGetValue(cName, out customer))
                {
                    customer = new Customer
                    {
                        Id = Guid.NewGuid(),
                        StoreId = store.Id,
                        PlatformUserId = $"XLS_U_{Guid.NewGuid():N}"[..18],
                        DisplayName = cName,
                        TotalReviewsCount = 1,
                        CreatedAt = now
                    };
                    db.Customers.Add(customer);
                    existingCustomers[cName] = customer;
                }
                else
                {
                    customer.TotalReviewsCount += 1;
                }
                touchedCustomerIds.Add(customer.Id);
            }

            var review = new Review
            {
                Id = Guid.NewGuid(),
                StoreId = store.Id,
                ProductId = product?.Id,
                CustomerId = customer?.Id,
                PlatformReviewId = string.IsNullOrWhiteSpace(req.PlatformReviewId)
                    ? $"EXCEL_{Guid.NewGuid():N}"
                    : req.PlatformReviewId.Trim(),
                Rating = (byte)Math.Clamp(req.Rating, 1, 5),
                CommentText = req.CommentText ?? "",
                ReviewCreatedAt = req.ReviewCreatedAt ?? now,
                SyncedAt = now,
                Status = "PENDING",
                CreatedAt = now
            };
            db.Reviews.Add(review);

            results.Add(new IngestedReviewResult(
                review.Id, store.Id, store.StoreName, customer?.DisplayName, product?.Name));
        }

        await db.SaveChangesAsync(cancellationToken);
        await CustomerRiskEvaluator.RefreshAsync(db, touchedCustomerIds);
        return results;
    }

    private async Task<StoreConnection> CreateExcelStoreAsync(string? storeName, CancellationToken ct)
    {
        var platform = await db.Platforms.OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        if (platform == null)
        {
            platform = new Platform { Id = 1, Code = "SHOPEE", Name = "Shopee Việt Nam", IsActive = true };
            db.Platforms.Add(platform);
        }

        var store = new StoreConnection
        {
            Id = Guid.NewGuid(),
            PlatformId = platform.Id,
            StoreName = string.IsNullOrWhiteSpace(storeName) ? "Excel Import" : storeName.Trim(),
            StoreCodeOnPlatform = "EXCEL_IMPORT",
            Status = "CONNECTED",
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.StoreConnections.Add(store);
        return store;
    }
}
