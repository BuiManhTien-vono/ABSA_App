namespace HigenAbsa.SharedKernel.Contracts;

public sealed record UserContractDto(
    Guid UserId,
    string FullName,
    string Email,
    string Role,
    bool IsActive);

/// <summary>
/// PHƯƠNG THỨC GIAO TIẾP 2 (Contract Interface):
/// Cho phép các Module khác (Reporting, Engagement...) tra cứu thông tin người dùng từ Security Module.
/// </summary>
public interface IUserLookupContract
{
    Task<UserContractDto?> GetByIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<UserContractDto?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra cứu theo lô (WHERE Id IN (...)) để xóa lỗi N+1. Cài đặt mặc định gọi lặp
    /// GetByIdAsync để tương thích ngược; Module sở hữu dữ liệu ghi đè bằng 1 câu truy vấn duy nhất.
    /// </summary>
    async Task<Dictionary<Guid, UserContractDto>> GetByIdsAsync(
        IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, UserContractDto>();
        foreach (var id in userIds.Distinct())
        {
            var user = await GetByIdAsync(id, cancellationToken);
            if (user != null) result[id] = user;
        }
        return result;
    }

    /// <summary>Danh sách tài khoản đang hoạt động có đăng ký nhận báo cáo tuần (P2-RPT-02).</summary>
    Task<List<UserContractDto>> GetActiveUsersByRolesAsync(
        IEnumerable<string> roles, CancellationToken cancellationToken = default)
        => Task.FromResult(new List<UserContractDto>());
}

public sealed record StoreContractDto(
    Guid StoreId,
    string StoreName,
    int PlatformId,
    string PlatformCode,
    string Status);

public interface IStoreLookupContract
{
    Task<StoreContractDto?> GetByIdAsync(Guid storeId, CancellationToken cancellationToken = default);
    Task<List<StoreContractDto>> GetAllActiveStoresAsync(CancellationToken cancellationToken = default);

    async Task<Dictionary<Guid, StoreContractDto>> GetByIdsAsync(
        IEnumerable<Guid> storeIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, StoreContractDto>();
        foreach (var id in storeIds.Distinct())
        {
            var store = await GetByIdAsync(id, cancellationToken);
            if (store != null) result[id] = store;
        }
        return result;
    }
}

public sealed record ReviewContractDto(
    Guid ReviewId,
    Guid StoreId,
    int Rating,
    string ReviewText,
    DateTimeOffset ReviewCreatedAt,
    string Status,
    string? CustomerName = null,
    string? ProductName = null,
    string? StoreName = null,
    string? PlatformCode = null);

public interface IReviewLookupContract
{
    Task<ReviewContractDto?> GetByIdAsync(Guid reviewId, CancellationToken cancellationToken = default);
    Task<int> GetCountByDateRangeAsync(DateTime? from, DateTime? to, CancellationToken cancellationToken = default);
    Task MarkReviewRepliedAsync(Guid reviewId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// P2-OPT-01: Tra cứu danh sách Review bằng 1 câu WHERE Id IN (...) duy nhất.
    /// </summary>
    async Task<Dictionary<Guid, ReviewContractDto>> GetByIdsAsync(
        IEnumerable<Guid> reviewIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, ReviewContractDto>();
        foreach (var id in reviewIds.Distinct())
        {
            var review = await GetByIdAsync(id, cancellationToken);
            if (review != null) result[id] = review;
        }
        return result;
    }
}

public sealed record IngestReviewRequest(
    Guid? StoreId,
    string? StoreName,
    int Rating,
    string CommentText,
    string? CustomerName = null,
    string? ProductName = null,
    string? PlatformReviewId = null,
    DateTimeOffset? ReviewCreatedAt = null);

public sealed record IngestedReviewResult(
    Guid ReviewId,
    Guid StoreId,
    string StoreName,
    string? CustomerName = null,
    string? ProductName = null);

/// <summary>
/// Hợp đồng cho phép luồng ingest ngoài CoreSync (Excel upload) lưu bản ghi Review thật vào coresync.Reviews
/// để đồng bộ Dashboard, Word Cloud, Review Feed và phân quyền Store theo Tenant.
/// </summary>
public interface IReviewIngestionContract
{
    Task<IngestedReviewResult> IngestAsync(IngestReviewRequest request, CancellationToken cancellationToken = default);

    async Task<List<IngestedReviewResult>> IngestManyAsync(
        IReadOnlyList<IngestReviewRequest> requests, CancellationToken cancellationToken = default)
    {
        var results = new List<IngestedReviewResult>(requests.Count);
        foreach (var req in requests)
            results.Add(await IngestAsync(req, cancellationToken));
        return results;
    }
}

public sealed record InferenceSummaryContractDto(
    Guid ReviewId,
    string OverallSentiment,
    float Confidence,
    string? RootCause,
    string? SuggestedResponse);

public interface IInferenceLookupContract
{
    Task<InferenceSummaryContractDto?> GetAnalysisByReviewIdAsync(Guid reviewId, CancellationToken cancellationToken = default);

    async Task<Dictionary<Guid, InferenceSummaryContractDto>> GetAnalysesByReviewIdsAsync(
        IEnumerable<Guid> reviewIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, InferenceSummaryContractDto>();
        foreach (var id in reviewIds.Distinct())
        {
            var analysis = await GetAnalysisByReviewIdAsync(id, cancellationToken);
            if (analysis != null) result[id] = analysis;
        }
        return result;
    }

    Task<IReadOnlyList<Guid>> GetReviewIdsByKeywordAsync(string keyword, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <summary>
    /// P1-BE-03: Trả về danh sách ReviewId theo nhãn cảm xúc ngay trong SQL của Module Inference
    /// (để CoreSync lọc + phân trang TRƯỚC khi tải dữ liệu thay vì tải toàn bộ bảng lên RAM).
    /// includeMixed=true với "NEG" sẽ gộp cả MIXED. candidateReviewIds (nếu có) giới hạn phạm vi tìm.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetReviewIdsBySentimentAsync(
        string sentiment, bool includeMixed = false,
        IEnumerable<Guid>? candidateReviewIds = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Guid>>([]);

    /// <summary>REQ-REM-03: Chi tiết phân tích AI thật (Id, ProcessedAt, Aspects, Keywords) cho trang chi tiết Review.</summary>
    Task<InferenceDetailContractDto?> GetDetailByReviewIdAsync(Guid reviewId, CancellationToken cancellationToken = default)
        => Task.FromResult<InferenceDetailContractDto?>(null);
}

public sealed record InferenceAspectContractDto(
    long Id, string MacroCategory, string MicroAspect, string Sentiment,
    float AspectScore, float SentimentScore, string? EvidenceText, string? OverrideReason);

public sealed record InferenceKeywordContractDto(long Id, string Keyword, float Weight);

public sealed record InferenceDetailContractDto(
    Guid AnalysisId,
    Guid ReviewId,
    string OverallSentiment,
    float Confidence,
    bool IsSpam,
    bool IsIntentQa,
    string? CustomerInsight,
    string? RootCause,
    string? BusinessRecommendation,
    string? SuggestedResponse,
    string ModelVersion,
    DateTimeOffset ProcessedAt,
    IReadOnlyList<InferenceAspectContractDto> Aspects,
    IReadOnlyList<InferenceKeywordContractDto> Keywords);

/// <summary>
/// Kết quả sinh câu trả lời ngữ cảnh từ kiến trúc Hybrid ABSA + LLM (HC-04).
/// </summary>
public sealed record AiReplyContractDto(string Reply, bool UsedLlm, string Source);

/// <summary>
/// P2-ENG-00: Hợp đồng cho phép Engagement lấy câu trả lời ngữ cảnh từ HybridLlmReplyService
/// (thuộc Inference Module) mà không tham chiếu trực tiếp Module Inference.
/// </summary>
public interface IAiReplyContract
{
    Task<AiReplyContractDto?> GenerateReplyAsync(
        string reviewText,
        int rating,
        string? customerName = null,
        string? productName = null,
        CancellationToken cancellationToken = default);
}
