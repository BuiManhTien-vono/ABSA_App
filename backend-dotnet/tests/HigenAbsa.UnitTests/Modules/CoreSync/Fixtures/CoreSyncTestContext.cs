using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.UnitTests.Modules.Inference.Fixtures;

namespace HigenAbsa.UnitTests.Modules.CoreSync.Fixtures;

/// <summary>
/// Môi trường kiểm thử cô lập trên RAM (Test Fixture) cho Module 3: CoreSync.
/// Tự động khởi tạo 4 sàn TMĐT (SHOPEE, LAZADA, TIKI, TIKTOK_SHOP) trên InMemoryDbContext.
/// </summary>
public sealed class CoreSyncTestContext : IDisposable
{
    public CoreSyncDbContext DbContext { get; }
    public SpyEventBus EventBus { get; }
    public FakeInferenceLookup FakeInferenceLookup { get; }
    public StoreService StoreService { get; }
    public ProductService ProductService { get; }
    public CustomerService CustomerService { get; }
    public ReviewService ReviewService { get; }

    public CoreSyncTestContext()
    {
        var options = new DbContextOptionsBuilder<CoreSyncDbContext>()
            .UseInMemoryDatabase($"HigenCoreSyncTestDb_{Guid.NewGuid()}")
            .Options;

        DbContext = new CoreSyncDbContext(options);
        DbContext.Database.EnsureCreated();

        EventBus = new SpyEventBus();
        FakeInferenceLookup = new FakeInferenceLookup();

        StoreService = new StoreService(DbContext, EventBus, FakeInferenceLookup);
        ProductService = new ProductService(DbContext, FakeInferenceLookup);
        CustomerService = new CustomerService(DbContext);
        ReviewService = new ReviewService(DbContext, FakeInferenceLookup);
    }

    public void Dispose()
    {
        DbContext.Dispose();
    }
}

/// <summary>
/// Bộ giả lập hợp đồng tra cứu kết quả AI giữa CoreSync và Inference trên RAM.
/// </summary>
public sealed class FakeInferenceLookup : IInferenceLookupContract
{
    public Dictionary<Guid, InferenceSummaryContractDto> Analyses { get; } = [];
    public Dictionary<string, List<Guid>> KeywordReviewIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int GetAnalysisByReviewIdCalls { get; private set; }
    public int GetAnalysesByReviewIdsCalls { get; private set; }
    public int GetReviewIdsByKeywordCalls { get; private set; }

    public Task<InferenceSummaryContractDto?> GetAnalysisByReviewIdAsync(
        Guid reviewId,
        CancellationToken cancellationToken = default)
    {
        GetAnalysisByReviewIdCalls++;
        Analyses.TryGetValue(reviewId, out var dto);
        return Task.FromResult(dto);
    }

    public Task<Dictionary<Guid, InferenceSummaryContractDto>> GetAnalysesByReviewIdsAsync(
        IEnumerable<Guid> reviewIds,
        CancellationToken cancellationToken = default)
    {
        GetAnalysesByReviewIdsCalls++;
        var result = new Dictionary<Guid, InferenceSummaryContractDto>();
        foreach (var id in reviewIds.Distinct())
        {
            if (Analyses.TryGetValue(id, out var dto))
                result[id] = dto;
        }
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<Guid>> GetReviewIdsByKeywordAsync(
        string keyword,
        CancellationToken cancellationToken = default)
    {
        GetReviewIdsByKeywordCalls++;
        if (KeywordReviewIds.TryGetValue(keyword.Trim(), out var ids))
            return Task.FromResult<IReadOnlyList<Guid>>(ids.ToList());
        return Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    public int GetReviewIdsBySentimentCalls { get; private set; }

    public Task<IReadOnlyList<Guid>> GetReviewIdsBySentimentAsync(
        string sentiment,
        bool includeMixed = false,
        IEnumerable<Guid>? candidateReviewIds = null,
        CancellationToken cancellationToken = default)
    {
        GetReviewIdsBySentimentCalls++;
        var normalized = sentiment.Trim().ToUpperInvariant();
        var mixedToo = includeMixed && normalized == "NEG";
        var candidates = candidateReviewIds?.ToHashSet();
        IReadOnlyList<Guid> ids = Analyses
            .Where(kv => (candidates == null || candidates.Contains(kv.Key))
                         && (string.Equals(kv.Value.OverallSentiment, normalized, StringComparison.OrdinalIgnoreCase)
                             || (mixedToo && string.Equals(kv.Value.OverallSentiment, "MIXED", StringComparison.OrdinalIgnoreCase))))
            .Select(kv => kv.Key)
            .ToList();
        return Task.FromResult(ids);
    }
}
