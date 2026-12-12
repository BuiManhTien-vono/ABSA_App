namespace HigenAbsa.SharedKernel.Contracts;

/// <summary>Kết quả đẩy phản hồi công khai lên sàn TMĐT.</summary>
public sealed record MarketplaceReplyResult(bool Success, string? PlatformResponseId, string? ErrorMessage)
{
    public static MarketplaceReplyResult Ok(string platformResponseId) => new(true, platformResponseId, null);
    public static MarketplaceReplyResult Fail(string error) => new(false, null, error);

    /// <summary>Không có kết nối sàn (đánh giá nhập từ Excel/seed): coi như gửi nội bộ thành công, không có ID sàn.</summary>
    public static MarketplaceReplyResult Internal() => new(true, null, null);
}

/// <summary>
/// REQ-SYS-04: CoreSync hiện thực hợp đồng này (Strategy theo PlatformCode) để Engagement
/// đẩy phản hồi lên sàn mà không tham chiếu trực tiếp Module CoreSync.
/// </summary>
public interface IMarketplaceReplyContract
{
    Task<MarketplaceReplyResult> PushReplyAsync(Guid reviewId, string replyText, CancellationToken cancellationToken = default);
}

