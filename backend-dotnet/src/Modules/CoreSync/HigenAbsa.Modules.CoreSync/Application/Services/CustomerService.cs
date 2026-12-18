using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Common;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

public interface ICustomerService
{
    Task<PagedResult<CustomerDto>> GetCustomersAsync(int page, int pageSize, string? riskLevel, string? search, Guid? storeId = null, string? platformCode = null);
    Task<CustomerDetailDto?> GetCustomerByIdAsync(Guid id);
    Task<CustomerDto?> UpdateRiskLevelAsync(Guid id, string riskLevel);
    Task<string?> EvaluateRiskLevelAsync(Guid customerId);
}

/// <summary>Quy tắc phân loại rủi ro khách hàng thuần (dễ kiểm thử).</summary>
public static class CustomerRiskEvaluator
{
    public const int MinReviews = 3;
    public const double VipPositiveRatio = 0.8;
    public const double BommerNegativeRatio = 0.6;

    public static string Evaluate(int total, int positive, int negative)
    {
        if (total < MinReviews) return "NORMAL";
        if ((double)negative / total >= BommerNegativeRatio) return "POTENTIAL_BOMMER";
        if ((double)positive / total >= VipPositiveRatio) return "VIP";
        return "NORMAL";
    }

    /// <summary>
    /// Cập nhật TotalReviewsCount + RiskLevel tự động cho 1 lô khách hàng bằng 2 câu truy vấn (không N+1).
    /// Chỉ ghi đè mức tự động (NORMAL/VIP/POTENTIAL_BOMMER); giữ nguyên mức nhân viên đặt thủ công (LOW/MEDIUM/HIGH).
    /// </summary>
    public static async Task RefreshAsync(CoreSyncDbContext db, IReadOnlyCollection<Guid> customerIds)
    {
        if (customerIds.Count == 0) return;
        var ids = customerIds.Distinct().ToList();

        var stats = await db.Reviews
            .Where(r => r.CustomerId != null && ids.Contains(r.CustomerId.Value))
            .GroupBy(r => r.CustomerId!.Value)
            .Select(g => new
            {
                CustomerId = g.Key,
                Total = g.Count(),
                Pos = g.Count(r => r.Rating >= 4),
                Neg = g.Count(r => r.Rating <= 2)
            })
            .ToListAsync();
        var statsById = stats.ToDictionary(s => s.CustomerId);

        var customers = await db.Customers.Where(c => ids.Contains(c.Id)).ToListAsync();
        var changed = false;
        foreach (var customer in customers)
        {
            statsById.TryGetValue(customer.Id, out var s);
            var total = s?.Total ?? 0;
            var evaluated = Evaluate(total, s?.Pos ?? 0, s?.Neg ?? 0);
            var current = (customer.RiskLevel ?? "NORMAL").ToUpperInvariant();
            var autoManaged = current is "NORMAL" or "VIP" or "POTENTIAL_BOMMER";

            if (total > 0 && customer.TotalReviewsCount != total)
            {
                customer.TotalReviewsCount = total;
                changed = true;
            }
            if (autoManaged && current != evaluated)
            {
                customer.RiskLevel = evaluated;
                customer.MarkUpdated();
                changed = true;
            }
        }

        if (changed) await db.SaveChangesAsync();
    }
}

public class CustomerService(CoreSyncDbContext db) : ICustomerService
{
    public async Task<PagedResult<CustomerDto>> GetCustomersAsync(
        int page, int pageSize, string? riskLevel, string? search, Guid? storeId = null, string? platformCode = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Customers
            .Include(c => c.Store)
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(c => c.StoreId == storeId.Value);
        else if (!string.IsNullOrWhiteSpace(platformCode))
        {
            var normalizedPlatform = platformCode.Trim().ToUpperInvariant();
            query = query.Where(c => c.Store != null && c.Store.Platform != null && c.Store.Platform.Code == normalizedPlatform);
        }

        if (!string.IsNullOrWhiteSpace(riskLevel))
            query = query.Where(c => c.RiskLevel == riskLevel.ToUpper());

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.ToLower();
            query = query.Where(c =>
                (c.DisplayName != null && c.DisplayName.ToLower().Contains(term)) ||
                c.PlatformUserId.ToLower().Contains(term));
        }

        int totalCount = await query.CountAsync();
        var customers = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new CustomerDto
            {
                Id = c.Id,
                StoreId = c.StoreId,
                StoreName = c.Store != null ? c.Store.StoreName : "",
                PlatformUserId = c.PlatformUserId,
                DisplayName = c.DisplayName,
                AvatarUrl = c.AvatarUrl,
                TotalReviewsCount = db.Reviews.Count(r => r.CustomerId == c.Id),
                RiskLevel = c.RiskLevel,
                CreatedAt = c.CreatedAt
            })
            .ToListAsync();

        return new PagedResult<CustomerDto>(customers, totalCount, page, pageSize);
    }

    public async Task<CustomerDetailDto?> GetCustomerByIdAsync(Guid id)
    {
        var customer = await db.Customers
            .Include(c => c.Store)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (customer == null) return null;

        var stats = await db.Reviews
            .Where(r => r.CustomerId == id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Average = g.Average(r => (double)r.Rating),
                Pos = g.Count(r => r.Rating >= 4),
                Neu = g.Count(r => r.Rating == 3),
                Neg = g.Count(r => r.Rating <= 2)
            })
            .FirstOrDefaultAsync();

        return new CustomerDetailDto
        {
            Id = customer.Id,
            StoreId = customer.StoreId,
            StoreName = customer.Store != null ? customer.Store.StoreName : "",
            PlatformUserId = customer.PlatformUserId,
            DisplayName = customer.DisplayName,
            AvatarUrl = customer.AvatarUrl,
            TotalReviewsCount = stats?.Total ?? 0,
            RiskLevel = customer.RiskLevel,
            CreatedAt = customer.CreatedAt,
            AverageRating = Math.Round(stats?.Average ?? 0, 1),
            PosCount = stats?.Pos ?? 0,
            NeuCount = stats?.Neu ?? 0,
            NegCount = stats?.Neg ?? 0
        };
    }

    /// <summary>
    /// REQ-SYS-05 (NV3): Tự động phân loại RiskLevel dựa trên lịch sử đánh giá (aggregate SQL).
    /// Chỉ ghi đè các mức tự động (NORMAL / VIP / POTENTIAL_BOMMER) — không ghi đè mức do nhân viên đặt thủ công (LOW/MEDIUM/HIGH).
    /// </summary>
    public async Task<string?> EvaluateRiskLevelAsync(Guid customerId)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId);
        if (customer == null) return null;

        var stats = await db.Reviews
            .Where(r => r.CustomerId == customerId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Pos = g.Count(r => r.Rating >= 4),
                Neg = g.Count(r => r.Rating <= 2)
            })
            .FirstOrDefaultAsync();

        var evaluated = CustomerRiskEvaluator.Evaluate(stats?.Total ?? 0, stats?.Pos ?? 0, stats?.Neg ?? 0);
        var current = (customer.RiskLevel ?? "NORMAL").ToUpperInvariant();
        var autoManaged = current is "NORMAL" or "VIP" or "POTENTIAL_BOMMER";

        if (autoManaged && current != evaluated)
        {
            customer.RiskLevel = evaluated;
            customer.TotalReviewsCount = stats?.Total ?? customer.TotalReviewsCount;
            customer.MarkUpdated();
            await db.SaveChangesAsync();
        }

        return customer.RiskLevel;
    }

    public async Task<CustomerDto?> UpdateRiskLevelAsync(Guid id, string riskLevel)
    {
        var allowedRiskLevels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LOW", "MEDIUM", "HIGH", "POTENTIAL_BOMMER", "NORMAL", "VIP" };
        if (string.IsNullOrWhiteSpace(riskLevel) || !allowedRiskLevels.Contains(riskLevel.Trim()))
            throw new ArgumentException($"Invalid risk level: '{riskLevel}'. Allowed values are: LOW, MEDIUM, HIGH, POTENTIAL_BOMMER, NORMAL, VIP.");

        var customer = await db.Customers.Include(c => c.Store).FirstOrDefaultAsync(c => c.Id == id);
        if (customer == null) return null;

        customer.RiskLevel = riskLevel.ToUpper();
        customer.MarkUpdated();
        await db.SaveChangesAsync();

        return new CustomerDto
        {
            Id = customer.Id,
            StoreId = customer.StoreId,
            StoreName = customer.Store?.StoreName ?? "",
            PlatformUserId = customer.PlatformUserId,
            DisplayName = customer.DisplayName,
            AvatarUrl = customer.AvatarUrl,
            TotalReviewsCount = await db.Reviews.CountAsync(r => r.CustomerId == customer.Id),
            RiskLevel = customer.RiskLevel,
            CreatedAt = customer.CreatedAt
        };
    }
}

