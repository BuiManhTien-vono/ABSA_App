using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Inference.Domain;

[Table("ReviewAIAnalysis", Schema = "inference")]
public class ReviewAIAnalysis : BaseEntity
{
    public Guid ReviewId { get; set; } // Logical reference to coresync.Reviews(Id)

    [Required, MaxLength(30)]
    public string OverallSentiment { get; set; } = "POS"; // POS, NEU, NEG, MIXED

    public float SentimentScore { get; set; }
    public bool IsSpam { get; set; } = false;
    public bool IsIntentQa { get; set; } = false;

    public string? CustomerInsight { get; set; }
    public string? RootCause { get; set; }
    public string? BusinessRecommendation { get; set; }
    public string? SuggestedSellerResponse { get; set; }

    [MaxLength(10)]
    public string Language { get; set; } = "vi";

    [Required, MaxLength(50)]
    public string ModelVersion { get; set; } = "ViSoBERT-ABSA-v8";

    public DateTimeOffset ProcessedAt { get; set; } = DateTimeOffset.UtcNow;
}

[Table("ReviewAspects", Schema = "inference")]
public class ReviewAspect : ITenantEntity
{
    [Key]
    public long Id { get; set; }

    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;

    public Guid ReviewId { get; set; } // Logical reference to coresync.Reviews(Id)

    [Required, MaxLength(50)]
    public string MacroCategory { get; set; } = ""; // PRODUCT, SHIPPING, SERVICE, PRICE, OTHERS

    [Required, MaxLength(100)]
    public string MicroAspect { get; set; } = "";

    [Required, MaxLength(30)]
    public string Sentiment { get; set; } = "POS"; // POS, NEU, NEG

    public float AspectScore { get; set; } = 1.0f;
    public float? AspectThreshold { get; set; }
    public float SentimentScore { get; set; } = 1.0f;
    public float? SentimentThreshold { get; set; }

    [MaxLength(500)]
    public string? EvidenceText { get; set; }
    public int? EvidenceStart { get; set; }
    public int? EvidenceEnd { get; set; }

    [MaxLength(50)]
    public string? EvidenceSource { get; set; }

    [MaxLength(255)]
    public string? OverrideReason { get; set; }
}

[Table("ReviewKeywords", Schema = "inference")]
public class ReviewKeyword : ITenantEntity
{
    [Key]
    public long Id { get; set; }

    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;

    public Guid ReviewId { get; set; } // Logical reference to coresync.Reviews(Id)

    [Required, MaxLength(100)]
    public string Keyword { get; set; } = "";

    public float Weight { get; set; } = 1.0f;
}

/// <summary>
/// Lưu trữ nhãn hiệu đính từ nhân viên CSKH (Human-in-the-Loop Active Learning)
/// nhằm tích lũy dữ liệu cân bằng lớp NEU/NEG cho các vòng tái huấn luyện ViSoBERT v9+.
/// </summary>
[Table("LabelFeedbacks", Schema = "inference")]
public class LabelFeedback : BaseEntity
{
    public Guid? ReviewId { get; set; }

    [Required]
    public string ReviewText { get; set; } = "";

    [MaxLength(30)]
    public string? PredictedOverall { get; set; }

    [Required, MaxLength(30)]
    public string CorrectedOverall { get; set; } = "NEU"; // POS, NEU, NEG, MIXED

    [Required]
    public string CorrectedAspectsJson { get; set; } = "[]";

    [MaxLength(500)]
    public string? Notes { get; set; }

    public Guid? SubmittedByUserId { get; set; }

    public bool ExportedForTraining { get; set; } = false;
}

/// <summary>
/// REQ-REM-01: Theo dõi tiến trình hàng đợi xử lý file Excel dung lượng lớn bởi cụm InferenceWorker.
/// </summary>
[Table("ExcelBatchJobs", Schema = "inference")]
public class ExcelBatchJob : BaseEntity
{
    [Required, MaxLength(255)]
    public string FileName { get; set; } = "";

    public Guid StoreId { get; set; }

    [MaxLength(200)]
    public string? StoreName { get; set; }

    public int TotalRows { get; set; }

    [Required, MaxLength(30)]
    public string Status { get; set; } = "PROCESSING"; // PROCESSING, COMPLETED, FAILED

    [Required]
    public string ReviewIdsJson { get; set; } = "[]";

    public string? ErrorMessage { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}

