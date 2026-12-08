using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;

namespace HigenAbsa.Modules.Inference.Application.Services;

public interface ILabelFeedbackService
{
    Task<LabelFeedbackResponseDto> SubmitFeedbackAsync(SubmitLabelFeedbackRequest request, Guid? userId, CancellationToken ct = default);
    Task<LabelFeedbackStatsDto> GetFeedbackStatsAsync(CancellationToken ct = default);
    Task<string> ExportTrainingJsonlAsync(bool onlyUnexported = false, bool markExported = false, CancellationToken ct = default);
}

public sealed class LabelFeedbackService(InferenceDbContext db) : ILabelFeedbackService
{
    private static readonly HashSet<string> ValidOveralls = new(StringComparer.OrdinalIgnoreCase)
        { "POS", "NEG", "NEU", "MIXED" };

    private static readonly HashSet<string> ValidSentiments = new(StringComparer.OrdinalIgnoreCase)
        { "POS", "NEG", "NEU" };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    public async Task<LabelFeedbackResponseDto> SubmitFeedbackAsync(
        SubmitLabelFeedbackRequest request,
        Guid? userId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ReviewText))
            throw new ArgumentException("Review text cannot be empty.");

        var overall = (request.CorrectedOverall ?? "").Trim().ToUpperInvariant();
        if (!ValidOveralls.Contains(overall))
            throw new ArgumentException("CorrectedOverall must be POS, NEG, NEU, or MIXED.");

        var normalizedAspects = new List<CorrectedAspectItem>();
        foreach (var item in request.Aspects ?? [])
        {
            var micro = (item.Micro ?? "").Trim();
            var sentiment = (item.Sentiment ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(micro) || !ValidSentiments.Contains(sentiment))
                throw new ArgumentException($"Invalid aspect correction: micro='{item.Micro}', sentiment='{item.Sentiment}'.");

            var macro = !string.IsNullOrWhiteSpace(item.Macro)
                ? item.Macro.Trim().ToUpperInvariant()
                : Taxonomy.MicroToMacro.GetValueOrDefault(micro, "OTHERS");

            normalizedAspects.Add(new CorrectedAspectItem
            {
                Macro = macro,
                Micro = micro,
                Sentiment = sentiment
            });
        }

        var entity = new LabelFeedback
        {
            Id = Guid.NewGuid(),
            ReviewId = request.ReviewId,
            ReviewText = request.ReviewText.Trim(),
            PredictedOverall = string.IsNullOrWhiteSpace(request.PredictedOverall)
                ? null
                : request.PredictedOverall.Trim().ToUpperInvariant(),
            CorrectedOverall = overall,
            CorrectedAspectsJson = JsonSerializer.Serialize(normalizedAspects, JsonOptions),
            Notes = request.Notes?.Trim(),
            SubmittedByUserId = userId,
            ExportedForTraining = false,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.LabelFeedbacks.Add(entity);
        await db.SaveChangesAsync(ct);

        return new LabelFeedbackResponseDto
        {
            Id = entity.Id,
            ReviewId = entity.ReviewId,
            ReviewText = entity.ReviewText,
            PredictedOverall = entity.PredictedOverall,
            CorrectedOverall = entity.CorrectedOverall,
            Aspects = normalizedAspects,
            Notes = entity.Notes,
            ExportedForTraining = entity.ExportedForTraining,
            CreatedAt = entity.CreatedAt
        };
    }

    public async Task<LabelFeedbackStatsDto> GetFeedbackStatsAsync(CancellationToken ct = default)
    {
        var items = await db.LabelFeedbacks.AsNoTracking().ToListAsync(ct);
        var byOverall = items
            .GroupBy(x => x.CorrectedOverall)
            .ToDictionary(g => g.Key, g => g.Count());

        var byMicroSentiment = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var aspects = DeserializeAspects(item.CorrectedAspectsJson);
            foreach (var a in aspects)
            {
                var key = $"{a.Micro}__{a.Sentiment}";
                byMicroSentiment[key] = byMicroSentiment.GetValueOrDefault(key, 0) + 1;
            }
        }

        return new LabelFeedbackStatsDto
        {
            TotalSamples = items.Count,
            PendingExportCount = items.Count(x => !x.ExportedForTraining),
            ByOverall = byOverall,
            ByMicroSentiment = byMicroSentiment
        };
    }

    public async Task<string> ExportTrainingJsonlAsync(
        bool onlyUnexported = false,
        bool markExported = false,
        CancellationToken ct = default)
    {
        var query = db.LabelFeedbacks.AsQueryable();
        if (onlyUnexported)
            query = query.Where(x => !x.ExportedForTraining);

        var items = await query.OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var sb = new StringBuilder();

        foreach (var item in items)
        {
            var aspects = DeserializeAspects(item.CorrectedAspectsJson);
            var macros = aspects.Select(a => a.Macro).Where(m => !string.IsNullOrEmpty(m)).Distinct().ToList();
            var micros = aspects.Select(a => a.Micro).Distinct().ToList();
            var microSentiments = aspects.Select(a => $"{a.Micro}__{a.Sentiment}").Distinct().ToList();

            var record = new
            {
                id = item.Id.ToString(),
                text = item.ReviewText,
                macros,
                micros,
                micro_sentiments = microSentiments,
                overall = item.CorrectedOverall,
                source = "human_feedback"
            };

            sb.AppendLine(JsonSerializer.Serialize(record));

            if (markExported && !item.ExportedForTraining)
            {
                item.ExportedForTraining = true;
                item.MarkUpdated();
            }
        }

        if (markExported && items.Count > 0)
            await db.SaveChangesAsync(ct);

        return sb.ToString();
    }

    private static List<CorrectedAspectItem> DeserializeAspects(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<CorrectedAspectItem>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }
}
