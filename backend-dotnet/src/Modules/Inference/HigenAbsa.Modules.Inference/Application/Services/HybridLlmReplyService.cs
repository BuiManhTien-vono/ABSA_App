using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;

namespace HigenAbsa.Modules.Inference.Application.Services;

/// <summary>
/// Dịch vụ sinh insight và phản hồi CSKH theo kiến trúc Hybrid ABSA + LLM (HC-04):
/// ViSoBERT trích xuất khía cạnh/cảm xúc + dẫn chứng, LLM sinh câu trả lời tự nhiên theo ngữ cảnh,
/// tự động fallback về contextual template với zero-downtime khi LLM tắt, hết quota hoặc lỗi mạng.
/// </summary>
public interface IGenerativeReplyService
{
    Task<(InsightResult Insight, bool UsedLlm)> EnhanceInsightAsync(
        PredictionResult prediction,
        string? customerName = null,
        string? productName = null,
        int? rating = null,
        string? toneOverride = null,
        bool forceLlm = false,
        CancellationToken ct = default);
}

public sealed class HybridLlmReplyService(
    HttpClient httpClient,
    LlmReplyOptions options,
    ILogger<HybridLlmReplyService> logger) : IGenerativeReplyService
{
    private const string DefaultGeminiBaseUrl = "https://generativelanguage.googleapis.com";
    private const string DefaultOpenAiBaseUrl = "https://api.openai.com";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<(InsightResult Insight, bool UsedLlm)> EnhanceInsightAsync(
        PredictionResult prediction,
        string? customerName = null,
        string? productName = null,
        int? rating = null,
        string? toneOverride = null,
        bool forceLlm = false,
        CancellationToken ct = default)
    {
        int maxReplyLen = Math.Clamp(options.MaxReplyLength, 100, 500);

        var fallback = BuildFallback(prediction, customerName, productName, maxReplyLen);

        if (!options.Enabled || string.IsNullOrWhiteSpace(options.ApiKey))
            return (fallback, false);

        var overall = (prediction.OverallSentiment?.Label ?? "NEU").ToUpperInvariant();
        if (!forceLlm && options.OnlyForNegativeOrMixed && overall is not ("NEG" or "MIXED"))
            return (fallback, false);

        var provider = string.IsNullOrWhiteSpace(options.Provider) ? "Gemini" : options.Provider.Trim();
        var prompt = BuildPrompt(prediction, customerName, productName, rating, toneOverride, maxReplyLen);

        try
        {
            string? rawJson = provider.Equals("OpenAI", StringComparison.OrdinalIgnoreCase)
                ? await CallOpenAiCompatibleAsync(prompt, ct)
                : await CallGeminiAsync(prompt, ct);

            if (string.IsNullOrWhiteSpace(rawJson))
            {
                logger.LogWarning("Hybrid LLM ({Provider}) returned empty content; falling back to template.", provider);
                return (fallback, false);
            }

            var parsed = ParseLlmInsight(rawJson, fallback, provider, maxReplyLen);
            if (parsed == null)
            {
                logger.LogWarning("Hybrid LLM ({Provider}) returned unparseable JSON; falling back to template.", provider);
                return (fallback, false);
            }

            return (parsed, true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Hybrid LLM ({Provider}) request failed; falling back to contextual template.", provider);
            return (fallback, false);
        }
    }

    private static InsightResult BuildFallback(
        PredictionResult prediction,
        string? customerName,
        string? productName,
        int maxReplyLen)
    {
        if (!string.IsNullOrWhiteSpace(customerName) || !string.IsNullOrWhiteSpace(productName))
            return Postprocess.BuildContextualFallbackInsight(prediction, customerName, productName, maxReplyLen);

        var existing = prediction.Insight ?? Postprocess.BuildContextualFallbackInsight(prediction, null, null, maxReplyLen);
        if (existing.SuggestedSellerResponse.Length <= maxReplyLen)
            return existing;

        return new InsightResult
        {
            CustomerInsight = existing.CustomerInsight,
            RootCause = existing.RootCause,
            BusinessRecommendation = existing.BusinessRecommendation,
            SuggestedSellerResponse = Postprocess.TruncateToWordBoundary(existing.SuggestedSellerResponse, maxReplyLen),
            Source = existing.Source,
        };
    }

    private string BuildPrompt(
        PredictionResult prediction,
        string? customerName,
        string? productName,
        int? rating,
        string? toneOverride,
        int maxReplyLen)
    {
        var aspectLines = prediction.AspectSentiments.Count > 0
            ? string.Join("\n", prediction.AspectSentiments.Select(a =>
            {
                var ev = string.IsNullOrWhiteSpace(a.Evidence) ? "" : $" | dẫn chứng: \"{a.Evidence}\"";
                return $"- {a.Micro} ({a.Sentiment}){ev}";
            }))
            : "- (Không trích xuất được khía cạnh cụ thể)";

        var sb = new StringBuilder();
        sb.AppendLine("Bạn là chuyên viên chăm sóc khách hàng TMĐT tiếng Việt (Shopee/Lazada).");
        sb.AppendLine($"Thương hiệu/Shop: {options.BrandName}. Giọng điệu: {(string.IsNullOrWhiteSpace(toneOverride) ? options.Tone : toneOverride)}.");
        sb.AppendLine("Dựa trên đánh giá thực tế và kết quả phân tích ABSA từ mô hình ViSoBERT bên dưới, hãy trả về DUY NHẤT một đối tượng JSON hợp lệ (không thêm markdown) gồm 4 trường:");
        sb.AppendLine("- customer_insight: tóm tắt ngắn gọn trải nghiệm khách hàng (1-2 câu).");
        sb.AppendLine("- root_cause: nguyên nhân gốc rễ nếu có điểm tiêu cực, ngược lại ghi nhận điểm mạnh.");
        sb.AppendLine("- business_recommendation: khuyến nghị vận hành cụ thể cho shop (1 câu).");
        sb.AppendLine($"- suggested_seller_response: câu trả lời trực tiếp gửi khách bằng tiếng Việt tự nhiên, sát lỗi/khen thực tế, KHÔNG hứa hẹn sai sự thật, độ dài TỐI ĐA {maxReplyLen} ký tự.");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(customerName)) sb.AppendLine($"Khách hàng: {customerName.Trim()}");
        if (!string.IsNullOrWhiteSpace(productName)) sb.AppendLine($"Sản phẩm: {productName.Trim()}");
        if (rating.HasValue) sb.AppendLine($"Số sao: {rating.Value}/5");
        sb.AppendLine($"Cảm xúc tổng quan (ViSoBERT): {prediction.OverallSentiment?.Label ?? "NEU"}");
        sb.AppendLine("Các khía cạnh phát hiện:");
        sb.AppendLine(aspectLines);
        sb.AppendLine($"Nội dung đánh giá gốc: \"{prediction.Text}\"");

        return sb.ToString();
    }

    private async Task<string?> CallGeminiAsync(string prompt, CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? DefaultGeminiBaseUrl
            : options.BaseUrl.TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(options.Model) ? "gemini-2.0-flash" : options.Model.Trim();
        var endpoint = $"{baseUrl}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(options.ApiKey)}";

        var payload = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            },
            generationConfig = new
            {
                temperature = 0.35,
                responseMimeType = "application/json"
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var resp = await httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogWarning("Gemini API returned HTTP {StatusCode}.", (int)resp.StatusCode);
            return null;
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            return null;

        var first = candidates[0];
        if (!first.TryGetProperty("content", out var content) ||
            !content.TryGetProperty("parts", out var parts) ||
            parts.GetArrayLength() == 0)
            return null;

        return parts[0].TryGetProperty("text", out var textEl) ? textEl.GetString() : null;
    }

    private async Task<string?> CallOpenAiCompatibleAsync(string prompt, CancellationToken ct)
    {
        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? DefaultOpenAiBaseUrl
            : options.BaseUrl.TrimEnd('/');
        var model = string.IsNullOrWhiteSpace(options.Model) ? "gpt-4o-mini" : options.Model.Trim();
        var endpoint = $"{baseUrl}/v1/chat/completions";

        var payload = new
        {
            model,
            temperature = 0.35,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = "Bạn là trợ lý CSKH TMĐT tiếng Việt. Luôn trả về đúng một JSON object hợp lệ." },
                new { role = "user", content = prompt }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        using var resp = await httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogWarning("OpenAI-compatible API returned HTTP {StatusCode}.", (int)resp.StatusCode);
            return null;
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            return null;

        var first = choices[0];
        if (!first.TryGetProperty("message", out var msg))
            return null;

        return msg.TryGetProperty("content", out var contentEl) ? contentEl.GetString() : null;
    }

    internal static InsightResult? ParseLlmInsight(
        string rawText,
        InsightResult fallback,
        string provider,
        int maxReplyLength)
    {
        var cleaned = StripCodeFences(rawText);
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        LlmInsightPayload? dto;
        try
        {
            dto = JsonSerializer.Deserialize<LlmInsightPayload>(cleaned, JsonOpts);
        }
        catch (JsonException)
        {
            return null;
        }

        if (dto == null || string.IsNullOrWhiteSpace(dto.SuggestedSellerResponse))
            return null;

        return new InsightResult
        {
            CustomerInsight = string.IsNullOrWhiteSpace(dto.CustomerInsight)
                ? fallback.CustomerInsight
                : dto.CustomerInsight.Trim(),
            RootCause = string.IsNullOrWhiteSpace(dto.RootCause)
                ? fallback.RootCause
                : dto.RootCause.Trim(),
            BusinessRecommendation = string.IsNullOrWhiteSpace(dto.BusinessRecommendation)
                ? fallback.BusinessRecommendation
                : dto.BusinessRecommendation.Trim(),
            SuggestedSellerResponse = Postprocess.TruncateToWordBoundary(dto.SuggestedSellerResponse.Trim(), maxReplyLength),
            Source = $"hybrid_llm:{provider.ToLowerInvariant()}"
        };
    }

    private static string StripCodeFences(string raw)
    {
        var s = raw.Trim();
        if (s.StartsWith("```", StringComparison.Ordinal))
        {
            int firstNewline = s.IndexOf('\n');
            if (firstNewline >= 0) s = s[(firstNewline + 1)..];
            int lastFence = s.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0) s = s[..lastFence];
        }
        return s.Trim();
    }

    private sealed class LlmInsightPayload
    {
        [JsonPropertyName("customer_insight")]
        public string? CustomerInsight { get; set; }

        [JsonPropertyName("root_cause")]
        public string? RootCause { get; set; }

        [JsonPropertyName("business_recommendation")]
        public string? BusinessRecommendation { get; set; }

        [JsonPropertyName("suggested_seller_response")]
        public string? SuggestedSellerResponse { get; set; }
    }
}
