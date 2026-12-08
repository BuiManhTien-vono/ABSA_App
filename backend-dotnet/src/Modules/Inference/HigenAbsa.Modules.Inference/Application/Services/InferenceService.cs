

using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Inference.Application.Services;

public sealed class InferenceService : IInferenceService, IDisposable
{
    public const string ActivitySourceName = "HigenAbsa.Inference";
    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    private readonly ModelBundle _model;
    private readonly SemaphoreSlim _lock;
    private bool _disposed;

    public string ModelDir { get; }
    public string ModelNameStr => _model.ModelName;
    public int MaxLength => _model.MaxLength;
    public string Device { get; }
    public int BatchSize { get; }
    public bool NoDomainOverrides { get; }

    public InferenceService(ModelBundle model, AbsaOptions options)
    {
        _model = model;
        ModelDir = options.ModelDir;
        Device = options.Device;
        BatchSize = Math.Max(1, options.BatchSize);
        NoDomainOverrides = options.NoDomainOverrides;
        var maxConcurrency = Math.Clamp(options.MaxConcurrency, 1, 8);
        _lock = new SemaphoreSlim(maxConcurrency, maxConcurrency);
    }

    public async Task<List<PredictionResult>> PredictManyAsync(
        IReadOnlyList<string> texts,
        bool? noDomainOverrides = null)
    {
        using var activity = ActivitySource.StartActivity("onnx.predict_many", ActivityKind.Internal);
        activity?.SetTag("inference.text_count", texts.Count);
        activity?.SetTag("inference.batch_size", BatchSize);
        activity?.SetTag("inference.model", ModelNameStr);
        activity?.SetTag("inference.precision", _model.ModelPrecision);

        var cleaned = texts.Select(TextUtils.CleanText).ToList();
        bool disableOverrides = noDomainOverrides ?? NoDomainOverrides;

        await _lock.WaitAsync();
        try
        {
            var results = new List<PredictionResult>(cleaned.Count);
            int count = cleaned.Count;
            for (int start = 0; start < count; start += BatchSize)
            {
                int end = Math.Min(start + BatchSize, count);
                var batchClean = cleaned.GetRange(start, end - start);
                var batchRaw   = texts.Skip(start).Take(end - start).ToList();

                var logits = _model.Predict(batchClean);

                for (int offset = 0; offset < batchClean.Count; offset++)
                {
                    string rawText     = batchRaw[offset];
                    string cleanedText = batchClean[offset];
                    var overrides = disableOverrides
                        ? new List<OverrideEntry>()
                        : DomainOverrides.DetectDomainOverrides(rawText);

                    results.Add(BuildResult(rawText, cleanedText, logits, _model, offset, overrides));
                }
            }
            return results;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<PredictionResult> PredictOneAsync(string text, bool? noDomainOverrides = null)
    {
        var results = await PredictManyAsync([text], noDomainOverrides);
        return results[0];
    }

    private static PredictionResult BuildResult(
        string rawText,
        string text,
        Dictionary<string, float[][]> logits,
        ModelBundle model,
        int rowIndex,
        List<OverrideEntry> domainOverrides)
    {
        var config = model.LabelConfig;

        var macroScores          = MathHelpers.Sigmoid(logits["macro"][rowIndex]);
        var microScores          = MathHelpers.Sigmoid(logits["micro"][rowIndex]);
        var overallProbs         = MathHelpers.Softmax(logits["overall"][rowIndex]);
        var microSentimentScores = MathHelpers.Sigmoid(logits["micro_sentiment"][rowIndex]);

        var macroIndices = Enumerable.Range(0, macroScores.Length)
            .Where(i => macroScores[i] >= model.MacroThresholds[i]).ToList();
        var microIndices = Enumerable.Range(0, microScores.Length)
            .Where(i => microScores[i] >= model.MicroThresholds[i]).ToList();

        var macros = macroIndices.Select(i => new LabelEntry
        {
            Label     = config.Macros[i],
            Score     = MathHelpers.RoundFloat(macroScores[i]),
            Threshold = MathHelpers.RoundFloat(model.MacroThresholds[i]),
        }).ToList();

        var micros = microIndices.Select(i => new LabelEntry
        {
            Label     = config.Micros[i],
            Score     = MathHelpers.RoundFloat(microScores[i]),
            Threshold = MathHelpers.RoundFloat(model.MicroThresholds[i]),
        }).ToList();

        var aspectSentiments = microIndices.Select(i =>
        {
            var micro  = config.Micros[i];
            var picked = PickBalancedSentiment(micro, microSentimentScores, model.MicroSentimentThresholds, config);
            return new AspectSentimentEntry
            {
                Macro                    = Taxonomy.MicroToMacro.GetValueOrDefault(micro),
                Micro                    = micro,
                Sentiment                = picked.Sentiment,
                AspectScore              = MathHelpers.RoundFloat(microScores[i]),
                AspectThreshold          = MathHelpers.RoundFloat(model.MicroThresholds[i]),
                SentimentScore           = MathHelpers.RoundFloat(picked.Score),
                SentimentThreshold       = MathHelpers.RoundFloat(picked.Threshold),
                SentimentPassedThreshold = picked.Passed,
            };
        }).ToList();

        var (overallLabel, overallScore) = PickBalancedOverall(overallProbs, config.Overalls);

        var result = new PredictionResult
        {
            Text           = rawText,
            NormalizedText = text,
            OverallSentiment = new OverallSentiment
            {
                Label = overallLabel,
                Score = MathHelpers.RoundFloat(overallScore),
            },
            Macros           = macros,
            Micros           = micros,
            AspectSentiments = aspectSentiments,
        };

        Postprocess.ApplyDomainOverrides(result, domainOverrides);
        Postprocess.ApplyPostprocess(result, rawText);
        return result;
    }

    /// <summary>
    /// Chọn cảm xúc tổng quan cân bằng lớp (giảm thiên lệch POS khi POS/NEG cạnh tranh hoặc tín hiệu trung tính).
    /// </summary>
    public static (string Label, float Score) PickBalancedOverall(
        float[] overallProbs,
        IReadOnlyList<string> labels)
    {
        if (overallProbs.Length == 0 || labels.Count == 0)
            return ("NEU", 0.5f);

        int posIdx = IndexOfLabel(labels, "POS");
        int negIdx = IndexOfLabel(labels, "NEG");
        int neuIdx = IndexOfLabel(labels, "NEU");
        int mixIdx = IndexOfLabel(labels, "MIXED");

        float pos = posIdx >= 0 && posIdx < overallProbs.Length ? overallProbs[posIdx] : 0f;
        float neg = negIdx >= 0 && negIdx < overallProbs.Length ? overallProbs[negIdx] : 0f;
        float neu = neuIdx >= 0 && neuIdx < overallProbs.Length ? overallProbs[neuIdx] : 0f;
        float mix = mixIdx >= 0 && mixIdx < overallProbs.Length ? overallProbs[mixIdx] : 0f;

        // Nếu cả POS và NEG đều mạnh gần nhau (và NEU thấp) -> ưu tiên MIXED
        if (mixIdx >= 0 && pos >= 0.35f && neg >= 0.35f && neu < 0.20f && MathF.Abs(pos - neg) <= 0.15f)
            return ("MIXED", MathF.Max(mix, (pos + neg) / 2f));

        // Nếu cả POS và NEG đều yếu và NEU có tín hiệu đáng kể -> tránh ép về POS
        if (neuIdx >= 0 && pos < 0.48f && neg < 0.48f && neu >= 0.25f)
            return ("NEU", neu);

        int bestIdx = MathHelpers.ArgMax(overallProbs);
        return (labels[bestIdx], overallProbs[bestIdx]);
    }

    /// <summary>
    /// Chọn cảm xúc khía cạnh chống mất cân bằng lớp (HC-03):
    /// 1) Xếp hạng theo biên độ vượt ngưỡng chuẩn hóa thay vì xác suất thô (tránh POS ngưỡng thấp lấn át NEG/NEU).
    /// 2) Khi Spam_Noise kích hoạt, ưu tiên NEU thay vì gán nhầm POS.
    /// 3) Khi cả POS và NEG đều yếu/mơ hồ (không vượt ngưỡng & gần nhau), fallback an toàn về NEU.
    /// </summary>
    public static (string Sentiment, float Score, float Threshold, bool Passed) PickBalancedSentiment(
        string micro,
        float[] sentimentScores,
        float[] thresholds,
        LabelConfig config)
    {
        string bestSentiment = config.Sentiments.Count > 0 ? config.Sentiments[0] : "NEU";
        float bestScore = float.NegativeInfinity;
        float bestThreshold = 0.5f;
        bool bestPassed = false;

        string? passedSentiment = null;
        float passedScore = float.NegativeInfinity;
        float passedThreshold = 0.5f;
        float bestNormalizedMargin = float.NegativeInfinity;

        float posScore = 0f, negScore = 0f, neuScore = 0f, neuThresh = 0.48f;
        bool hasNeu = false;

        foreach (var sentiment in config.Sentiments)
        {
            var key = $"{micro}__{sentiment}";
            var idx = config.MicroSentiments.IndexOf(key);
            if (idx < 0 || idx >= sentimentScores.Length || idx >= thresholds.Length) continue;

            float score  = sentimentScores[idx];
            float thresh = Math.Clamp(thresholds[idx], 0.25f, 0.85f);
            bool passed  = score >= thresh;

            if (sentiment == "POS") posScore = score;
            else if (sentiment == "NEG") negScore = score;
            else if (sentiment == "NEU") { neuScore = score; neuThresh = thresh; hasNeu = true; }

            if (passed)
            {
                // Chuẩn hóa biên độ vượt ngưỡng trong [0..1] để công bằng giữa POS, NEG và NEU
                float normMargin = (score - thresh) / MathF.Max(1f - thresh, 0.05f);
                if (normMargin > bestNormalizedMargin)
                {
                    bestNormalizedMargin = normMargin;
                    passedSentiment = sentiment;
                    passedScore = score;
                    passedThreshold = thresh;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestSentiment = sentiment;
                bestThreshold = thresh;
                bestPassed = passed;
            }
        }

        // Spam nhận xu không bao giờ nên bị ép thành POS
        if (micro == "Spam_Noise" && hasNeu && passedSentiment != "NEG")
        {
            return ("NEU", MathF.Max(neuScore, 0.5f), neuThresh, neuScore >= neuThresh);
        }

        if (passedSentiment != null)
            return (passedSentiment, passedScore, passedThreshold, true);

        // Fallback trung lập khi POS và NEG đều thấp và chênh lệch không đáng kể
        if (hasNeu && posScore < 0.55f && negScore < 0.55f && MathF.Abs(posScore - negScore) <= 0.12f)
        {
            return ("NEU", MathF.Max(neuScore, 1f - MathF.Max(posScore, negScore)), neuThresh, false);
        }

        return (bestSentiment, bestScore, bestThreshold, bestPassed);
    }

    private static int IndexOfLabel(IReadOnlyList<string> labels, string target)
    {
        for (int i = 0; i < labels.Count; i++)
        {
            if (string.Equals(labels[i], target, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _lock.Dispose();
        _model.Dispose();
        _disposed = true;
    }
}



