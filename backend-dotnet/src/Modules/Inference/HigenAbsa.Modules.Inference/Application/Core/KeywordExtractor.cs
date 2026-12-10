using System.Text.RegularExpressions;
using HigenAbsa.Modules.Inference.Domain;

namespace HigenAbsa.Modules.Inference.Application.Core;

public sealed record ExtractedKeyword(string Keyword, float Weight);

/// <summary>
/// P2-INF-01: Bộ trích xuất cụm từ khóa tiếng Việt từ EvidenceText của các ReviewAspects,
/// lọc stop-word tiếng Việt, gán trọng số ưu tiên NEG và giới hạn tối đa 5–8 từ khóa/đánh giá.
/// </summary>
public static partial class KeywordExtractor
{
    public const int DefaultMaxKeywords = 8;

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "thì", "là", "mà", "của", "rất", "quá", "và", "có", "được", "cho", "với",
        "này", "đó", "kia", "nhưng", "cũng", "đã", "đang", "sẽ", "cái", "chiếc",
        "bạn", "mình", "shop", "ạ", "nhé", "nha", "luôn", "lắm", "hơi", "nên",
        "vì", "do", "tại", "ở", "từ", "đến", "về", "khi", "nếu", "vẫn", "lại",
        "thật", "sự", "như", "bị", "bởi", "còn", "hay", "hoặc", "nữa",
        "nào", "gì", "đây", "ấy", "vậy", "thế", "ơi", "dạ", "vâng", "tôi",
        "em", "anh", "chị", "khách", "hàng", "sản", "phẩm", "mua", "đặt", "về",
        "nói", "chung", "xong", "rồi", "một", "hai", "ba", "nhiều", "ít"
    };

    [GeneratedRegex(@"[.,;!?()\[\]{}""'/\\\r\n\-–—:|]+", RegexOptions.Compiled)]
    private static partial Regex ClauseSplitRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    public static List<ExtractedKeyword> ExtractFromPrediction(
        IEnumerable<AspectSentimentEntry> aspects,
        int maxKeywords = DefaultMaxKeywords)
    {
        return ExtractCore(
            aspects.Select(a => (a.Evidence, a.Sentiment, a.AspectScore)),
            maxKeywords);
    }

    public static List<ExtractedKeyword> ExtractFromEntities(
        IEnumerable<ReviewAspect> aspects,
        int maxKeywords = DefaultMaxKeywords)
    {
        return ExtractCore(
            aspects.Select(a => (a.EvidenceText, a.Sentiment, a.AspectScore)),
            maxKeywords);
    }

    private static List<ExtractedKeyword> ExtractCore(
        IEnumerable<(string? Evidence, string Sentiment, float AspectScore)> items,
        int maxKeywords)
    {
        var bestByKeyword = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        foreach (var (evidence, sentiment, aspectScore) in items)
        {
            if (string.IsNullOrWhiteSpace(evidence))
                continue;

            float sentimentMultiplier = (sentiment ?? "").Trim().ToUpperInvariant() switch
            {
                "NEG" => 1.5f,
                "MIXED" => 1.2f,
                "POS" => 1.0f,
                _ => 0.8f
            };
            float weight = MathF.Round(Math.Clamp(aspectScore, 0.1f, 1.0f) * sentimentMultiplier, 3);

            var clauses = ClauseSplitRegex().Split(evidence);
            foreach (var rawClause in clauses)
            {
                var cleaned = WhitespaceRegex().Replace(rawClause.Trim().ToLowerInvariant(), " ");
                if (cleaned.Length < 2)
                    continue;

                var words = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                // Cắt bỏ stop-word ở đầu và cuối cụm
                while (words.Count > 0 && IsStopOrNoise(words[0]))
                    words.RemoveAt(0);
                while (words.Count > 0 && IsStopOrNoise(words[^1]))
                    words.RemoveAt(words.Count - 1);

                if (words.Count == 0)
                    continue;

                if (words.Count <= 4)
                {
                    AddCandidate(string.Join(' ', words), weight, bestByKeyword);
                }
                else
                {
                    // Với mệnh đề dài (> 4 từ), trích các cụm 2-3 từ có nghĩa không chứa stop-word ở biên
                    for (int i = 0; i <= words.Count - 2; i++)
                    {
                        if (IsStopOrNoise(words[i])) continue;

                        if (!IsStopOrNoise(words[i + 1]))
                        {
                            AddCandidate($"{words[i]} {words[i + 1]}", weight, bestByKeyword);
                        }
                        if (i + 2 < words.Count && !IsStopOrNoise(words[i + 2]))
                        {
                            AddCandidate($"{words[i]} {words[i + 1]} {words[i + 2]}", weight * 1.05f, bestByKeyword);
                        }
                    }
                }
            }
        }

        return bestByKeyword
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(maxKeywords, 1, 8))
            .Select(kvp => new ExtractedKeyword(kvp.Key, MathF.Round(kvp.Value, 3)))
            .ToList();
    }

    private static bool IsStopOrNoise(string word)
    {
        if (word.Length < 2) return true;
        if (word.All(char.IsDigit)) return true;
        return StopWords.Contains(word);
    }

    private static void AddCandidate(string phrase, float weight, Dictionary<string, float> map)
    {
        if (phrase.Length < 2 || phrase.Length > 100) return;
        var parts = phrase.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.All(IsStopOrNoise)) return;

        if (!map.TryGetValue(phrase, out var existing) || weight > existing)
        {
            map[phrase] = weight;
        }
    }
}
