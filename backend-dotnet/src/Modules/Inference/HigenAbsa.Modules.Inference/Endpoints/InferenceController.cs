using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Inference.Endpoints;

[ApiController]
[Authorize]
public class InferenceController(
    IInferenceService service,
    IServiceScopeFactory scopeFactory,
    ILogger<InferenceController> logger,
    IPredictionPersistenceQueue? persistenceQueue = null,
    ITenantProvider? tenantProvider = null) : ControllerBase
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;

    [AllowAnonymous]
    [HttpGet("/health")]
    [HttpGet("/api/v1/inference/health")]
    public IActionResult Health([FromServices] ModelBundle? model = null) => Ok(new
    {
        status = "ok",
        model_dir = service.ModelDir,
        model_name = service.ModelNameStr,
        model_precision = model?.ModelPrecision ?? "unknown",
        model_size_mb = model?.ModelFileSizeMb ?? 0,
        max_length = service.MaxLength,
        device = service.Device,
        batch_size = service.BatchSize,
        domain_overrides = !service.NoDomainOverrides,
        queue_pending = persistenceQueue?.PendingCount ?? 0,
        database = "SQL Server",
    });

    [AllowAnonymous]
    [HttpGet("/labels")]
    [HttpGet("/api/v1/inference/labels")]
    public IActionResult Labels([FromServices] ModelBundle model) =>
        Ok(model.LabelConfig);

    [HttpPost("/predict")]
    [HttpPost("/api/v1/inference/predict")]
    [EnableRateLimiting("inference")]
    public async Task<IActionResult> Predict(
        [FromBody] PredictRequest request,
        [FromServices] IGenerativeReplyService? llmService = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Trim().Length == 0)
            return BadRequest(new { detail = "Text cannot be empty or whitespace only" });

        var texts = CleanTexts([request.Text]);
        if (texts == null) return BadRequest(new { detail = "No non-empty text provided" });

        var sw = Stopwatch.StartNew();
        try
        {
            var results = await service.PredictManyAsync(texts, request.NoDomainOverrides);
            var prediction = results[0];
            bool usedLlm = false;

            if (request.UseLlm == true && llmService != null)
            {
                var (enhanced, llmCalled) = await llmService.EnhanceInsightAsync(prediction, ct: ct);
                prediction.Insight = enhanced;
                usedLlm = llmCalled;
            }

            EnqueueForPersistence(prediction);

            return Ok(new
            {
                result = prediction,
                elapsed_ms = (int)sw.ElapsedMilliseconds,
                domain_overrides = !(request.NoDomainOverrides == true || service.NoDomainOverrides),
                used_llm = usedLlm,
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Predict failed");
            return StatusCode(500, new { detail = "An error occurred during AI prediction." });
        }
    }

    /// <summary>
    /// Phân tích ABSA và sinh phản hồi CSKH theo kiến trúc Hybrid LLM (Gemini / OpenAI) hoặc contextual fallback (&lt;= 500 ký tự).
    /// </summary>
    [HttpPost("/api/v1/inference/generate-reply")]
    [EnableRateLimiting("inference")]
    [ProducesResponseType(typeof(GenerateReplyResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GenerateReply(
        [FromBody] GenerateReplyRequest request,
        [FromServices] IGenerativeReplyService llmService,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { detail = "Text cannot be empty or whitespace only" });

        var texts = CleanTexts([request.Text]);
        if (texts == null) return BadRequest(new { detail = "No non-empty text provided" });

        var sw = Stopwatch.StartNew();
        try
        {
            var results = await service.PredictManyAsync(texts);
            var prediction = results[0];
            var (insight, usedLlm) = await llmService.EnhanceInsightAsync(
                prediction,
                customerName: request.CustomerName,
                productName: request.ProductName,
                rating: request.Rating,
                toneOverride: request.Tone,
                forceLlm: request.ForceLlm,
                ct: ct);
            prediction.Insight = insight;

            return Ok(new GenerateReplyResponseDto
            {
                Insight = insight,
                OverallSentiment = prediction.OverallSentiment,
                Aspects = prediction.AspectSentiments,
                Source = insight.Source,
                UsedLlm = usedLlm,
                ElapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1),
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GenerateReply failed");
            return StatusCode(500, new { detail = "An error occurred while generating customer reply." });
        }
    }

    [HttpPost("/predict/batch")]
    [HttpPost("/api/v1/inference/predict-batch")]
    [EnableRateLimiting("inference")]
    public async Task<IActionResult> PredictBatch([FromBody] BatchPredictRequest request)
    {
        if (request.Texts == null || request.Texts.Count == 0)
            return BadRequest(new { detail = "No non-empty text provided" });

        if (request.Texts.Count > 100)
            return BadRequest(new { detail = $"Batch size exceeds maximum limit of 100 items (requested {request.Texts.Count})." });

        var texts = CleanTexts(request.Texts);
        if (texts == null) return BadRequest(new { detail = "No non-empty text provided" });

        var sw = Stopwatch.StartNew();
        try
        {
            var results = await service.PredictManyAsync(texts, request.NoDomainOverrides);

            foreach (var res in results)
                EnqueueForPersistence(res);

            return Ok(new
            {
                results,
                count = results.Count,
                elapsed_ms = (int)sw.ElapsedMilliseconds,
                domain_overrides = !(request.NoDomainOverrides == true || service.NoDomainOverrides),
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "PredictBatch failed");
            return StatusCode(500, new { detail = "An error occurred during batch AI prediction." });
        }
    }

    [HttpPost("/api/infer")]
    [EnableRateLimiting("inference")]
    public async Task<IActionResult> ApiInfer([FromBody] Dictionary<string, object?> payload)
    {
        var sw = Stopwatch.StartNew();
        bool? noDomainOverrides = payload.TryGetValue("no_domain_overrides", out var ndoVal) && ndoVal is bool b ? b : null;

        if (payload.ContainsKey("texts") && payload["texts"] is System.Text.Json.JsonElement textsEl)
        {
            var rawTexts = textsEl.EnumerateArray().Select(e => e.GetString() ?? "").ToList();
            if (rawTexts.Count > 100)
                return BadRequest(new { detail = $"Batch size exceeds maximum limit of 100 items (requested {rawTexts.Count})." });

            var texts = CleanTexts(rawTexts);
            if (texts == null) return BadRequest(new { detail = "No non-empty text provided" });
            var results = await service.PredictManyAsync(texts, noDomainOverrides);

            foreach (var res in results)
                EnqueueForPersistence(res);

            return Ok(new { results, elapsed_ms = (int)sw.ElapsedMilliseconds });
        }

        var text = payload.TryGetValue("text", out var textVal) && textVal is System.Text.Json.JsonElement te
            ? te.GetString() ?? "" : "";
        var singleTexts = CleanTexts([text]);
        if (singleTexts == null) return BadRequest(new { detail = "No non-empty text provided" });
        var result = await service.PredictManyAsync(singleTexts, noDomainOverrides);

        EnqueueForPersistence(result[0]);

        return Ok(new { result = result[0], elapsed_ms = (int)sw.ElapsedMilliseconds });
    }

    [HttpPost("/api/v1/inference/upload-excel")]
    [EnableRateLimiting("excel")]
    [ProducesResponseType(typeof(ExcelAnalysisResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ExcelBatchJobStatusDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UploadExcelReviewFile(
        IFormFile file,
        [FromQuery] bool saveToDb = true,
        [FromQuery] Guid? storeId = null,
        [FromQuery] bool async = false,
        [FromServices] IExcelAnalysisService excelService = null!,
        CancellationToken ct = default)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { detail = "Vui lòng chọn một file Excel (.xlsx, .xls, .csv) để tải lên." });
        }

        string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext != ".xlsx" && ext != ".xls" && ext != ".csv")
        {
            return BadRequest(new { detail = "Định dạng file không được hỗ trợ. Vui lòng tải lên file .xlsx, .xls hoặc .csv." });
        }

        try
        {
            using var stream = file.OpenReadStream();
            if (async)
            {
                var queued = await excelService.EnqueueExcelStreamAsync(stream, file.FileName, storeId, ct);
                return Accepted(queued);
            }

            var result = await excelService.ProcessExcelStreamAsync(stream, file.FileName, saveToDb, storeId);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { detail = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to process Excel upload: {FileName}", file.FileName);
            return StatusCode(500, new { detail = "Đã xảy ra lỗi khi xử lý file Excel." });
        }
    }

    [HttpGet("/api/v1/inference/jobs/{batchId:guid}")]
    [ProducesResponseType(typeof(ExcelBatchJobStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExcelBatchJobStatus(
        Guid batchId,
        [FromServices] IExcelAnalysisService excelService,
        CancellationToken ct = default)
    {
        var status = await excelService.GetBatchJobStatusAsync(batchId, ct);
        if (status == null)
            return NotFound(new { detail = $"Batch job '{batchId}' not found." });
        return Ok(status);
    }

    [HttpGet("/api/v1/inference/excel-template")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadExcelTemplate([FromServices] IExcelAnalysisService excelService)
    {
        var bytes = excelService.GenerateSampleTemplateBytes();
        return File(bytes, "text/csv; charset=utf-8", "higen_absa_reviews_template.csv");
    }

    /// <summary>
    /// Ghi nhận nhãn hiệu đính từ CSKH (Human-in-the-Loop Active Learning) để cân bằng lớp NEU/NEG cho ViSoBERT v9.
    /// </summary>
    [HttpPost("/api/v1/inference/feedback")]
    [ProducesResponseType(typeof(LabelFeedbackResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SubmitLabelFeedback(
        [FromBody] SubmitLabelFeedbackRequest request,
        [FromServices] ILabelFeedbackService feedbackService,
        CancellationToken ct)
    {
        try
        {
            Guid? userId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed)
                ? parsed : null;
            var created = await feedbackService.SubmitFeedbackAsync(request, userId, ct);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }

    /// <summary>
    /// Thống kê số lượng mẫu nhãn đã hiệu đính theo lớp tổng quan và cặp Micro__Sentiment.
    /// </summary>
    [HttpGet("/api/v1/inference/feedback/stats")]
    [ProducesResponseType(typeof(LabelFeedbackStatsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLabelFeedbackStats(
        [FromServices] ILabelFeedbackService feedbackService,
        CancellationToken ct)
    {
        var stats = await feedbackService.GetFeedbackStatsAsync(ct);
        return Ok(stats);
    }

    /// <summary>
    /// Xuất dữ liệu nhãn đã hiệu đính ra định dạng JSONL dùng trực tiếp cho script huấn luyện ViSoBERT v9.
    /// </summary>
    [HttpGet("/api/v1/inference/feedback/export-jsonl")]
    [Authorize(Roles = "ADMIN,SUPER_ADMIN")]
    public async Task<IActionResult> ExportLabelFeedbackJsonl(
        [FromServices] ILabelFeedbackService feedbackService,
        [FromQuery] bool onlyUnexported = false,
        [FromQuery] bool markExported = false,
        CancellationToken ct = default)
    {
        var jsonl = await feedbackService.ExportTrainingJsonlAsync(onlyUnexported, markExported, ct);
        var bytes = Encoding.UTF8.GetBytes(jsonl);
        return File(bytes, "application/x-ndjson", $"higen_absa_feedback_{DateTime.UtcNow:yyyyMMdd}.jsonl");
    }

    /// <summary>
    /// P2-INF-01: Chạy trích xuất bổ sung từ khóa từ các ReviewAspects đã tồn tại trước đó trong CSDL.
    /// </summary>
    [HttpPost("/api/v1/inference/keywords/backfill")]
    [Authorize(Roles = "ADMIN,SUPER_ADMIN")]
    [ProducesResponseType(typeof(KeywordBackfillResultDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> BackfillKeywords(
        [FromServices] IKeywordBackfillService backfillService,
        CancellationToken ct = default)
    {
        var result = await backfillService.BackfillMissingKeywordsAsync(ct);
        return Ok(result);
    }

    private void EnqueueForPersistence(PredictionResult prediction)
    {
        if (persistenceQueue != null)
        {
            var tenantId = tenantProvider?.CurrentTenantId
                ?? HttpContext?.RequestServices.GetService<ITenantProvider>()?.CurrentTenantId
                ?? AmbientTenantContext.CurrentTenantId;

            if (!persistenceQueue.TryEnqueue(prediction, tenantId))
            {
                logger.LogWarning("Prediction persistence queue rejected item (full/closed).");
            }
            return;
        }

        if (_scopeFactory == null) return;
        logger.LogDebug("IPredictionPersistenceQueue not registered; skipping background persistence.");
    }

    private static List<string>? CleanTexts(IEnumerable<string> raw)
    {
        var cleaned = raw
            .Select(t => t?.Trim() ?? "")
            .Where(t => t.Length > 0)
            .ToList();
        return cleaned.Count > 0 ? cleaned : null;
    }
}
