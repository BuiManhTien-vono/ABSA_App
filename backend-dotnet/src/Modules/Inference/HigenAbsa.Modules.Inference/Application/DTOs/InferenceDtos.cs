using System.ComponentModel.DataAnnotations;

namespace HigenAbsa.Modules.Inference.Application.DTOs;

public class AbsaOptions
{
    public const string SectionName = "Absa";
    public string ModelDir { get; set; } = "../../../ai-service/models/visobert_absa_v8";
    public string Device { get; set; } = "cpu";
    public int BatchSize { get; set; } = 8;
    public int IntraOpNumThreads { get; set; } = 0;
    public int InterOpNumThreads { get; set; } = 1;
    public int MaxConcurrency { get; set; } = 1;
    public bool NoDomainOverrides { get; set; } = false;
}

public class PredictRequest
{
    [Required, MinLength(1)]
    public string Text { get; set; } = "";

    public bool? NoDomainOverrides { get; set; }
}

public class BatchPredictRequest
{
    [Required, MinLength(1)]
    public List<string> Texts { get; set; } = [];

    public bool? NoDomainOverrides { get; set; }
}

public class CorrectedAspectItem
{
    public string? Macro { get; set; }
    [Required]
    public string Micro { get; set; } = "";
    [Required]
    public string Sentiment { get; set; } = "NEU"; // POS, NEG, NEU
}

public class SubmitLabelFeedbackRequest
{
    public Guid? ReviewId { get; set; }
    [Required, MinLength(1)]
    public string ReviewText { get; set; } = "";
    public string? PredictedOverall { get; set; }
    [Required]
    public string CorrectedOverall { get; set; } = "NEU"; // POS, NEG, NEU, MIXED
    public List<CorrectedAspectItem> Aspects { get; set; } = [];
    public string? Notes { get; set; }
}

public class LabelFeedbackResponseDto
{
    public Guid Id { get; set; }
    public Guid? ReviewId { get; set; }
    public string ReviewText { get; set; } = "";
    public string? PredictedOverall { get; set; }
    public string CorrectedOverall { get; set; } = "";
    public List<CorrectedAspectItem> Aspects { get; set; } = [];
    public string? Notes { get; set; }
    public bool ExportedForTraining { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class LabelFeedbackStatsDto
{
    public int TotalSamples { get; set; }
    public int PendingExportCount { get; set; }
    public Dictionary<string, int> ByOverall { get; set; } = [];
    public Dictionary<string, int> ByMicroSentiment { get; set; } = [];
}
