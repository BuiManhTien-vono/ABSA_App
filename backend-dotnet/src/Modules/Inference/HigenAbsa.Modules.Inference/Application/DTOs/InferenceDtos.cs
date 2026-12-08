using HigenAbsa.Modules.Inference.Application.Core;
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
    /// <summary>Ưu tiên nạp mô hình lượng tử hóa best_model.int8.onnx nếu tồn tại (HC-04).</summary>
    public bool PreferQuantizedInt8 { get; set; } = true;
    /// <summary>Tùy chọn chỉ định đích danh tên tệp ONNX (ghi đè PreferQuantizedInt8).</summary>
    public string? ModelFileName { get; set; }
}

public class LlmReplyOptions
{
    public const string SectionName = "LlmReply";
    public bool Enabled { get; set; } = false;
    /// <summary>Nhà cung cấp LLM: "Gemini" hoặc "OpenAI" (tương thích OpenAI/Ollama/vLLM).</summary>
    public string Provider { get; set; } = "Gemini";
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gemini-2.0-flash";
    /// <summary>Chỉ gọi LLM cho đánh giá NEG hoặc MIXED để tiết kiệm chi phí token.</summary>
    public bool OnlyForNegativeOrMixed { get; set; } = true;
    public string BrandName { get; set; } = "HIGEN";
    public string Tone { get; set; } = "lịch sự, đồng cảm, chuyên nghiệp";
    /// <summary>Giới hạn ký tự phản hồi (Shopee/Lazada tối đa 500 ký tự).</summary>
    public int MaxReplyLength { get; set; } = 480;
    public int TimeoutSeconds { get; set; } = 8;
}

public class PredictRequest
{
    [Required, MinLength(1)]
    public string Text { get; set; } = "";

    public bool? NoDomainOverrides { get; set; }

    /// <summary>Kích hoạt Hybrid LLM nâng cấp insight & gợi ý phản hồi (tự fallback về template nếu tắt/lỗi).</summary>
    public bool? UseLlm { get; set; }
}

public class GenerateReplyRequest
{
    [Required, MinLength(1)]
    public string Text { get; set; } = "";

    public string? ProductName { get; set; }
    public string? CustomerName { get; set; }
    public int? Rating { get; set; }
    public string? Tone { get; set; }
    /// <summary>Ép gọi LLM kể cả với đánh giá POS/NEU (khi LlmReply được bật).</summary>
    public bool ForceLlm { get; set; } = false;
}

public class GenerateReplyResponseDto
{
    public InsightResult Insight { get; set; } = new();
    public OverallSentiment OverallSentiment { get; set; } = new();
    public List<AspectSentimentEntry> Aspects { get; set; } = [];
    public string Source { get; set; } = "template";
    public bool UsedLlm { get; set; }
    public double ElapsedMs { get; set; }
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
