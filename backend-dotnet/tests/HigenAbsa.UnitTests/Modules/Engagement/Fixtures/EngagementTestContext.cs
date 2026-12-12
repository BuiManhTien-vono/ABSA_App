using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Application.Handlers;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Endpoints;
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
    public SpyNotificationHubContext HubContext { get; }
    public SpyHttpMessageHandler AlertHttpHandler { get; }
    public AlertingOptions AlertingOptions { get; }

    public ExternalAlertWebhookClient ExternalAlertClient { get; }
    public NotificationService NotificationService { get; }
    public NegativeSpikeDetector SpikeDetector { get; }
    public TicketService TicketService { get; }
    public ResponseService ResponseService { get; }
    public NegativeReviewDetectedEventHandler NegativeReviewHandler { get; }
    public EngagementReviewAnalyzedEventHandler ReviewAnalyzedHandler { get; }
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
        HubContext = new SpyNotificationHubContext();
        AlertHttpHandler = new SpyHttpMessageHandler();
        AlertingOptions = new AlertingOptions();

        ExternalAlertClient = new ExternalAlertWebhookClient(
            new HttpClient(AlertHttpHandler),
            AlertingOptions,
            NullLogger<ExternalAlertWebhookClient>.Instance);

        NotificationService = new NotificationService(DbContext, HubContext, ExternalAlertClient);
        SpikeDetector = new NegativeSpikeDetector(DbContext, NotificationService, AlertingOptions);

        TicketService = new TicketService(
            DbContext,
            UserLookup,
            StoreLookup,
            ReviewLookup,
            InferenceLookup,
            NotificationService);

        ResponseService = new ResponseService(
            DbContext,
            StoreLookup,
            UserLookup,
            ReviewLookup);

        NegativeReviewHandler = new NegativeReviewDetectedEventHandler(DbContext, NotificationService, SpikeDetector);
        ReviewAnalyzedHandler = new EngagementReviewAnalyzedEventHandler(SpikeDetector);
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
    public List<Guid> RepliedReviewIds { get; } = [];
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

    public Task MarkReviewRepliedAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        RepliedReviewIds.Add(reviewId);
        return Task.CompletedTask;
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

public sealed class SpyNotificationHubContext : IHubContext<NotificationHub>
{
    public List<(string Group, string Method, object?[] Args)> SentMessages { get; } = [];

    public SpyNotificationHubContext()
    {
        Clients = new SpyHubClients(SentMessages);
    }

    public IHubClients Clients { get; }
    public IGroupManager Groups { get; } = new NoopGroupManager();

    private sealed class SpyHubClients(List<(string Group, string Method, object?[] Args)> log) : IHubClients
    {
        private readonly IClientProxy _noop = new SpyClientProxy("noop", log);
        public IClientProxy All => _noop;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _noop;
        public IClientProxy Client(string connectionId) => _noop;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _noop;
        public IClientProxy Group(string groupName) => new SpyClientProxy(groupName, log);
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => new SpyClientProxy(groupName, log);
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _noop;
        public IClientProxy User(string userId) => new SpyClientProxy($"user:{userId}", log);
        public IClientProxy Users(IReadOnlyList<string> userIds) => _noop;
    }

    private sealed class SpyClientProxy(string target, List<(string Group, string Method, object?[] Args)> log) : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            log.Add((target, method, args));
            return Task.CompletedTask;
        }
    }

    private sealed class NoopGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}

public sealed class SpyHttpMessageHandler : HttpMessageHandler
{
    public List<(Uri? Uri, string Body)> Requests { get; } = [];
    public Func<HttpRequestMessage, HttpResponseMessage>? CustomResponder { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : "";
        Requests.Add((request.RequestUri, body));

        if (CustomResponder != null)
            return CustomResponder(request);

        return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
    }
}
