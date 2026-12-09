using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Engagement.Application.Handlers;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.UnitTests.Modules.CoreSync.Fixtures;

namespace HigenAbsa.UnitTests.Modules.Engagement.Fixtures;

/// <summary>
/// Môi trường kiểm thử cô lập trên RAM (Test Fixture) cho Module 4: Engagement (Ticket CSKH & Tự động Phản hồi).
/// </summary>
public sealed class EngagementTestContext : IDisposable
{
    public EngagementDbContext DbContext { get; }
    public FakeUserLookup UserLookup { get; }
    public FakeStoreLookup StoreLookup { get; }
    public FakeReviewLookup ReviewLookup { get; }
    public FakeInferenceLookup InferenceLookup { get; }
    public FakeAiReply AiReply { get; }

    public TicketService TicketService { get; }
    public ResponseService ResponseService { get; }
    public NegativeReviewDetectedEventHandler NegativeReviewHandler { get; }
    public ReviewCreatedEventHandler ReviewCreatedHandler { get; }

    public EngagementTestContext()
    {
        var options = new DbContextOptionsBuilder<EngagementDbContext>()
            .UseInMemoryDatabase($"HigenEngagementTestDb_{Guid.NewGuid()}")
            .Options;

        DbContext = new EngagementDbContext(options);
        UserLookup = new FakeUserLookup();
        StoreLookup = new FakeStoreLookup();
        ReviewLookup = new FakeReviewLookup();
        InferenceLookup = new FakeInferenceLookup();
        AiReply = new FakeAiReply();

        TicketService = new TicketService(
            DbContext,
            UserLookup,
            StoreLookup,
            ReviewLookup,
            InferenceLookup);

        ResponseService = new ResponseService(
            DbContext,
            StoreLookup,
            UserLookup);

        NegativeReviewHandler = new NegativeReviewDetectedEventHandler(DbContext);
        ReviewCreatedHandler = new ReviewCreatedEventHandler(
            DbContext,
            ReviewLookup,
            StoreLookup,
            InferenceLookup,
            AiReply);
    }

    public void Dispose()
    {
        DbContext.Dispose();
    }
}

public sealed class FakeUserLookup : IUserLookupContract
{
    public Dictionary<Guid, UserContractDto> Users { get; } = [];
    public int GetByIdCalls { get; private set; }
    public int GetByIdsCalls { get; private set; }

    public Task<UserContractDto?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        GetByIdCalls++;
        Users.TryGetValue(userId, out var user);
        return Task.FromResult(user);
    }

    public Task<UserContractDto?> GetByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var user = Users.Values.FirstOrDefault(u => u.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(user);
    }

    public Task<Dictionary<Guid, UserContractDto>> GetByIdsAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        GetByIdsCalls++;
        var result = new Dictionary<Guid, UserContractDto>();
        foreach (var id in userIds.Distinct())
        {
            if (Users.TryGetValue(id, out var user))
                result[id] = user;
        }
        return Task.FromResult(result);
    }

    public Task<List<UserContractDto>> GetActiveUsersByRolesAsync(
        IEnumerable<string> roles, CancellationToken cancellationToken = default)
    {
        var set = roles.Select(r => r.ToUpperInvariant()).ToHashSet();
        return Task.FromResult(Users.Values.Where(u => u.IsActive && set.Contains(u.Role.ToUpperInvariant())).ToList());
    }
}

public sealed class FakeStoreLookup : IStoreLookupContract
{
    public Dictionary<Guid, StoreContractDto> Stores { get; } = [];
    public int GetByIdCalls { get; private set; }
    public int GetByIdsCalls { get; private set; }

    public Task<StoreContractDto?> GetByIdAsync(Guid storeId, CancellationToken cancellationToken = default)
    {
        GetByIdCalls++;
        Stores.TryGetValue(storeId, out var store);
        return Task.FromResult(store);
    }

    public Task<List<StoreContractDto>> GetAllActiveStoresAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Stores.Values.Where(s => s.Status == "CONNECTED").ToList());
    }

    public Task<Dictionary<Guid, StoreContractDto>> GetByIdsAsync(
        IEnumerable<Guid> storeIds, CancellationToken cancellationToken = default)
    {
        GetByIdsCalls++;
        var result = new Dictionary<Guid, StoreContractDto>();
        foreach (var id in storeIds.Distinct())
        {
            if (Stores.TryGetValue(id, out var store))
                result[id] = store;
        }
        return Task.FromResult(result);
    }
}

public sealed class FakeReviewLookup : IReviewLookupContract
{
    public Dictionary<Guid, ReviewContractDto> Reviews { get; } = [];
    public int GetByIdCalls { get; private set; }
    public int GetByIdsCalls { get; private set; }

    public Task<ReviewContractDto?> GetByIdAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        GetByIdCalls++;
        Reviews.TryGetValue(reviewId, out var review);
        return Task.FromResult(review);
    }

    public Task<Dictionary<Guid, ReviewContractDto>> GetByIdsAsync(
        IEnumerable<Guid> reviewIds, CancellationToken cancellationToken = default)
    {
        GetByIdsCalls++;
        var result = new Dictionary<Guid, ReviewContractDto>();
        foreach (var id in reviewIds.Distinct())
        {
            if (Reviews.TryGetValue(id, out var review))
                result[id] = review;
        }
        return Task.FromResult(result);
    }

    public Task<int> GetCountByDateRangeAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Reviews.Count);
    }
}

public sealed class FakeAiReply : IAiReplyContract
{
    public Func<string, int, AiReplyContractDto?>? Handler { get; set; }
    public int Calls { get; private set; }

    public Task<AiReplyContractDto?> GenerateReplyAsync(
        string reviewText,
        int rating,
        string? customerName = null,
        string? productName = null,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        if (Handler != null)
            return Task.FromResult(Handler(reviewText, rating));

        return Task.FromResult<AiReplyContractDto?>(
            new AiReplyContractDto("Dạ HIGEN xin cảm ơn phản hồi của bạn ạ!", false, "contextual_template"));
    }
}
