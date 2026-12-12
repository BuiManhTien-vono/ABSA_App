using System.Text.RegularExpressions;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// P2-ENG-00: Bộ render biến mẫu phản hồi và cắt gọn câu trả lời theo ranh giới từ (&lt;= 500 ký tự).
/// </summary>
public static partial class TemplateRenderer
{
    public const int MaxPlatformReplyLength = 500;

    [GeneratedRegex(@"\{\{?\s*([a-zA-Z0-9_.-]+)\s*\}?\}", RegexOptions.Compiled)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    public static string Render(
        string template,
        string? customerName = null,
        string? storeName = null,
        string? productName = null,
        int? rating = null,
        string? reviewText = null)
    {
        if (string.IsNullOrWhiteSpace(template))
            return string.Empty;

        var safeCustomer = string.IsNullOrWhiteSpace(customerName) ? "quý khách" : customerName.Trim();
        var safeStore = string.IsNullOrWhiteSpace(storeName) ? "shop" : storeName.Trim();
        var safeProduct = string.IsNullOrWhiteSpace(productName) ? "sản phẩm" : productName.Trim();
        var safeRating = rating.HasValue ? rating.Value.ToString() : "5";
        var safeReview = string.IsNullOrWhiteSpace(reviewText) ? "" : reviewText.Trim();

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["customer_name"] = safeCustomer,
            ["customername"] = safeCustomer,
            ["customer"] = safeCustomer,
            ["store_name"] = safeStore,
            ["storename"] = safeStore,
            ["shop_name"] = safeStore,
            ["shopname"] = safeStore,
            ["product_name"] = safeProduct,
            ["productname"] = safeProduct,
            ["product"] = safeProduct,
            ["rating"] = safeRating,
            ["stars"] = safeRating,
            ["review_text"] = safeReview,
            ["reviewtext"] = safeReview,
            ["comment"] = safeReview
        };

        var rendered = PlaceholderRegex().Replace(template, match =>
        {
            var key = match.Groups[1].Value;
            return values.TryGetValue(key, out var val) ? val : string.Empty;
        });

        rendered = MultiSpaceRegex().Replace(rendered, " ").Trim();
        return TruncateToWordBoundary(rendered, MaxPlatformReplyLength);
    }

    public static string StripUnresolvedPlaceholders(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var stripped = PlaceholderRegex().Replace(text, string.Empty);
        return MultiSpaceRegex().Replace(stripped, " ").Trim();
    }

    public static string TruncateToWordBoundary(string text, int maxLength = MaxPlatformReplyLength)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var trimmed = text.Trim();
        if (trimmed.Length <= maxLength)
            return trimmed;

        int safeLen = Math.Max(1, maxLength - 3);
        int lastSpace = trimmed.LastIndexOf(' ', Math.Min(safeLen, trimmed.Length - 1));
        if (lastSpace > safeLen / 2)
            return trimmed[..lastSpace].TrimEnd(',', ';', '.', ' ') + "...";

        return trimmed[..safeLen].TrimEnd() + "...";
    }
}

