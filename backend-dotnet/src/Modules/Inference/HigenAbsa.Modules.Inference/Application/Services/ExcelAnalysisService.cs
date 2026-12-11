using System.Data;
using System.Text;
using System.Text.Json;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.Modules.Inference.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Events;

namespace HigenAbsa.Modules.Inference.Application.Services;

public class ExcelAnalysisService(
    IInferenceService inferenceService,
    InferenceDbContext db,
    IInMemoryEventBus eventBus,
    ILogger<ExcelAnalysisService> logger,
    IReviewIngestionContract? reviewIngestion = null,
    IOutboxTransactionRunner? outboxTx = null) : IExcelAnalysisService
{
    private static readonly Guid FallbackExcelStoreId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private sealed record ExtractedExcelRow(string CommentText, string? ProductName, string? CustomerName, byte Rating);

    private static (List<ExtractedExcelRow> Rows, int TotalTableRows) ExtractRows(Stream stream, string fileName)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        string ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (ext != ".xlsx" && ext != ".xls" && ext != ".csv")
            throw new InvalidOperationException($"Unsupported file extension '{ext}'. Only .xlsx, .xls, and .csv are supported.");

        using var reader = ext == ".csv"
            ? ExcelReaderFactory.CreateCsvReader(stream)
            : ExcelReaderFactory.CreateReader(stream);

        var dataSet = reader.AsDataSet(new ExcelDataSetConfiguration
        {
            ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = true }
        });

        if (dataSet.Tables.Count == 0 || dataSet.Tables[0].Rows.Count == 0)
            throw new InvalidOperationException("Uploaded Excel file contains no worksheets or data rows.");

        if (dataSet.Tables[0].Rows.Count > 2000)
            throw new InvalidOperationException($"File contains too many rows ({dataSet.Tables[0].Rows.Count}). Maximum allowed for Excel analysis is 2000 rows.");

        var table = dataSet.Tables[0];
        int commentCol = -1, productCol = -1, customerCol = -1, ratingCol = -1;

        for (int i = 0; i < table.Columns.Count; i++)
        {
            string colName = table.Columns[i].ColumnName.Trim().ToLowerInvariant();

            if (commentCol == -1 && (colName == "content" || colName.Contains("comment") || colName.Contains("review") ||
                                     colName.Contains("bình luận") || colName.Contains("đánh giá") ||
                                     colName.Contains("phản hồi") || colName.Contains("nội dung") ||
                                     colName.Contains("text")))
            {
                commentCol = i;
            }
            else if (customerCol == -1 && (colName.Contains("customer") || colName.Contains("khách hàng") ||
                                          colName.Contains("buyer") || colName.Contains("người mua") ||
                                          colName.Contains("user_name") || colName.Contains("username")))
            {
                customerCol = i;
            }
            else if (productCol == -1 && (colName == "title" || colName.Contains("sản phẩm") ||
                                         colName.Contains("tên sp") ||
                                         (colName.Contains("product") && !colName.Contains("_id")) ||
                                         (colName.Contains("name") && !colName.Contains("user") && !colName.Contains("customer"))))
            {
                productCol = i;
            }
            else if (ratingCol == -1 && (colName.Contains("rating") || colName.Contains("điểm") ||
                                        colName.Contains("sao") || colName.Contains("score") || colName.Contains("star")))
            {
                ratingCol = i;
            }
        }

        if (commentCol == -1)
        {
            for (int i = 0; i < table.Columns.Count; i++)
            {
                if (table.Columns[i].DataType == typeof(string)) { commentCol = i; break; }
            }
        }

        if (commentCol == -1)
            throw new InvalidOperationException("Could not detect review comment column in file.");

        var extractedRows = new List<ExtractedExcelRow>();
        foreach (DataRow row in table.Rows)
        {
            string comment = row[commentCol]?.ToString()?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(comment) || comment.Length < 3) continue;

            string? prod = productCol >= 0 ? row[productCol]?.ToString()?.Trim() : null;
            string? cust = customerCol >= 0 ? row[customerCol]?.ToString()?.Trim() : null;

            byte rating = 5;
            if (ratingCol >= 0 && byte.TryParse(row[ratingCol]?.ToString()?.Trim(), out var parsedRate) && parsedRate >= 1 && parsedRate <= 5)
                rating = parsedRate;

            extractedRows.Add(new ExtractedExcelRow(comment, prod, cust, rating));
        }

        if (extractedRows.Count == 0)
            throw new InvalidOperationException("No valid reviews found in the uploaded file.");

        return (extractedRows, table.Rows.Count);
    }

    public async Task<ExcelAnalysisResultDto> ProcessExcelStreamAsync(
        Stream stream,
        string fileName,
        bool saveToDb = true,
        Guid? storeId = null)
    {
        logger.LogInformation("Processing Excel/CSV review analysis stream: {FileName} (saveToDb={SaveToDb})", fileName, saveToDb);
        var (extractedRows, totalTableRows) = ExtractRows(stream, fileName);

        // Run batch AI prediction
        var texts = extractedRows.Select(r => r.CommentText).ToList();
        var predictions = await inferenceService.PredictManyAsync(texts);

        List<IngestedReviewResult>? ingestedBatch = null;
        if (saveToDb && reviewIngestion != null)
        {
            var requests = extractedRows.Select(r => new IngestReviewRequest(
                storeId, null, r.Rating, r.CommentText, r.CustomerName, r.ProductName)).ToList();
            ingestedBatch = await reviewIngestion.IngestManyAsync(requests);
        }

        var analyzedRows = new List<AnalyzedReviewRowDto>();
        var aspectMap = new Dictionary<string, (int Total, int Pos, int Neu, int Neg)>();
        int posCount = 0, neuCount = 0, negCount = 0;
        Guid resolvedStoreId = storeId ?? FallbackExcelStoreId;
        string? resolvedStoreName = null;

        var pendingReviewEvents = new List<ReviewCreatedIntegrationEvent>();
        var pendingAnalyzedEvents = new List<ReviewAnalyzedIntegrationEvent>();
        var pendingNegativeEvents = new List<NegativeReviewDetectedIntegrationEvent>();

        for (int i = 0; i < extractedRows.Count; i++)
        {
            var item = extractedRows[i];
            var pred = predictions[i];
            var reviewId = Guid.NewGuid();
            Guid targetStoreId = storeId ?? FallbackExcelStoreId;
            string? targetStoreName = null;

            switch (pred.OverallSentiment.Label.ToUpper())
            {
                case "POS": posCount++; break;
                case "NEU": neuCount++; break;
                case "NEG": negCount++; break;
                default: posCount++; break;
            }

            foreach (var aspect in pred.AspectSentiments)
            {
                string key = $"{aspect.Macro ?? "OTHER"}___{aspect.Micro}";
                if (!aspectMap.ContainsKey(key))
                    aspectMap[key] = (0, 0, 0, 0);

                var cur = aspectMap[key];
                int p = cur.Pos + (aspect.Sentiment.Equals("POS", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                int nu = cur.Neu + (aspect.Sentiment.Equals("NEU", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                int ng = cur.Neg + (aspect.Sentiment.Equals("NEG", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                aspectMap[key] = (cur.Total + 1, p, nu, ng);
            }

            analyzedRows.Add(new AnalyzedReviewRowDto
            {
                RowIndex = i + 1,
                ProductName = item.ProductName,
                CustomerName = item.CustomerName,
                Rating = item.Rating,
                CommentText = item.CommentText,
                OverallSentiment = pred.OverallSentiment.Label,
                SentimentScore = pred.OverallSentiment.Score,
                AspectSentiments = pred.AspectSentiments
            });

            if (saveToDb)
            {
                if (ingestedBatch != null)
                {
                    var ingested = ingestedBatch[i];
                    reviewId = ingested.ReviewId;
                    targetStoreId = ingested.StoreId;
                    targetStoreName = ingested.StoreName;
                    resolvedStoreId = ingested.StoreId;
                    resolvedStoreName = ingested.StoreName;
                }

                db.ReviewAIAnalyses.Add(new ReviewAIAnalysis
                {
                    ReviewId = reviewId,
                    OverallSentiment = pred.OverallSentiment.Label,
                    SentimentScore = pred.OverallSentiment.Score,
                    IsSpam = pred.Spam,
                    IsIntentQa = pred.IntentQa,
                    CustomerInsight = pred.Insight?.CustomerInsight,
                    RootCause = pred.Insight?.RootCause,
                    BusinessRecommendation = pred.Insight?.BusinessRecommendation,
                    SuggestedSellerResponse = pred.Insight?.SuggestedSellerResponse,
                    ModelVersion = "ViSoBERT-ABSA-v8",
                    ProcessedAt = DateTimeOffset.UtcNow
                });

                foreach (var aspect in pred.AspectSentiments)
                {
                    db.ReviewAspects.Add(new ReviewAspect
                    {
                        ReviewId = reviewId,
                        MacroCategory = aspect.Macro ?? Taxonomy.MicroToMacro.GetValueOrDefault(aspect.Micro, "OTHERS"),
                        MicroAspect = aspect.Micro,
                        Sentiment = aspect.Sentiment,
                        AspectScore = aspect.AspectScore,
                        SentimentScore = aspect.SentimentScore,
                        EvidenceText = aspect.Evidence
                    });
                }

                foreach (var kw in KeywordExtractor.ExtractFromPrediction(pred.AspectSentiments))
                {
                    db.ReviewKeywords.Add(new ReviewKeyword
                    {
                        ReviewId = reviewId,
                        Keyword = kw.Keyword,
                        Weight = kw.Weight
                    });
                }

                // Queue events to publish AFTER SaveChangesAsync so handlers see persisted analysis & review
                pendingReviewEvents.Add(new ReviewCreatedIntegrationEvent(
                    reviewId, targetStoreId, item.Rating, item.CommentText, DateTimeOffset.UtcNow)
                {
                    CustomerName = item.CustomerName,
                    ProductName = item.ProductName,
                    StoreName = targetStoreName
                });

                pendingAnalyzedEvents.Add(new ReviewAnalyzedIntegrationEvent(
                    reviewId,
                    pred.OverallSentiment.Label,
                    pred.OverallSentiment.Score,
                    pred.Insight?.RootCause,
                    pred.Insight?.SuggestedSellerResponse,
                    targetStoreId,
                    item.Rating));

                if (pred.OverallSentiment.Label == "NEG" || item.Rating <= 2)
                {
                    pendingNegativeEvents.Add(new NegativeReviewDetectedIntegrationEvent(
                        reviewId, targetStoreId, item.CustomerName ?? "Khách hàng", "",
                        $"Khiếu nại Excel: {item.ProductName ?? "Sản phẩm"}",
                        item.CommentText,
                        TicketPriorityPolicy.FromRating(item.Rating)));
                }
            }
        }

        if (saveToDb)
        {
            async Task CommitAsync(CancellationToken ct)
            {
                await db.SaveChangesAsync(ct);
                await eventBus.PublishManyAsync(pendingReviewEvents, ct);
                await eventBus.PublishManyAsync(pendingAnalyzedEvents, ct);
                await eventBus.PublishManyAsync(pendingNegativeEvents, ct);
            }

            if (outboxTx != null)
                await outboxTx.ExecuteAsync(db, CommitAsync);
            else
                await CommitAsync(CancellationToken.None);
        }

        int total = extractedRows.Count;
        var topAspects = aspectMap
            .Select(kvp =>
            {
                var parts = kvp.Key.Split("___");
                return new AspectSummaryDto
                {
                    MacroCategory = parts[0],
                    MicroAspect = parts[1],
                    TotalMentions = kvp.Value.Total,
                    PositiveMentions = kvp.Value.Pos,
                    NeutralMentions = kvp.Value.Neu,
                    NegativeMentions = kvp.Value.Neg
                };
            })
            .OrderByDescending(a => a.TotalMentions)
            .Take(10)
            .ToList();

        return new ExcelAnalysisResultDto
        {
            FileName = fileName,
            TotalRows = totalTableRows,
            ProcessedRows = total,
            PositiveCount = posCount,
            NeutralCount = neuCount,
            NegativeCount = negCount,
            PositivePercentage = total > 0 ? (float)Math.Round(100.0 * posCount / total, 1) : 0,
            NeutralPercentage = total > 0 ? (float)Math.Round(100.0 * neuCount / total, 1) : 0,
            NegativePercentage = total > 0 ? (float)Math.Round(100.0 * negCount / total, 1) : 0,
            StoreId = resolvedStoreId,
            StoreName = resolvedStoreName ?? $"Excel Import - {Path.GetFileNameWithoutExtension(fileName)}",
            TopAspects = topAspects,
            Reviews = analyzedRows
        };
    }

    public async Task<ExcelBatchJobStatusDto> EnqueueExcelStreamAsync(
        Stream stream,
        string fileName,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        var (extractedRows, _) = ExtractRows(stream, fileName);
        if (reviewIngestion == null)
            throw new InvalidOperationException("Review ingestion contract is required for async Excel queueing.");

        var ingested = await reviewIngestion.IngestManyAsync(
            extractedRows.Select(r => new IngestReviewRequest(
                storeId, null, r.Rating, r.CommentText, r.CustomerName, r.ProductName)).ToList(),
            cancellationToken);

        var resolvedStoreId = ingested[0].StoreId;
        var resolvedStoreName = ingested[0].StoreName;
        var reviewIds = ingested.Select(x => x.ReviewId).ToList();

        var job = new ExcelBatchJob
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            StoreId = resolvedStoreId,
            StoreName = resolvedStoreName,
            TotalRows = ingested.Count,
            Status = "PROCESSING",
            ReviewIdsJson = JsonSerializer.Serialize(reviewIds),
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.ExcelBatchJobs.Add(job);

        var now = DateTimeOffset.UtcNow;
        var events = ingested.Select((ing, idx) =>
        {
            var row = extractedRows[idx];
            return new ReviewCreatedIntegrationEvent(ing.ReviewId, ing.StoreId, row.Rating, row.CommentText, now)
            {
                CustomerName = ing.CustomerName,
                ProductName = ing.ProductName,
                StoreName = ing.StoreName
            };
        }).ToList();

        async Task CommitAsync(CancellationToken ct)
        {
            await db.SaveChangesAsync(ct);
            await eventBus.PublishManyAsync(events, ct);
        }

        if (outboxTx != null)
            await outboxTx.ExecuteAsync(db, CommitAsync, cancellationToken);
        else
            await CommitAsync(cancellationToken);

        return (await GetBatchJobStatusAsync(job.Id, cancellationToken))!;
    }

    public async Task<ExcelBatchJobStatusDto?> GetBatchJobStatusAsync(
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        var job = await db.ExcelBatchJobs.FirstOrDefaultAsync(j => j.Id == batchId, cancellationToken);
        if (job == null) return null;

        var reviewIds = JsonSerializer.Deserialize<List<Guid>>(job.ReviewIdsJson) ?? [];
        var analyses = reviewIds.Count == 0
            ? []
            : await db.ReviewAIAnalyses.AsNoTracking()
                .Where(a => reviewIds.Contains(a.ReviewId))
                .ToListAsync(cancellationToken);

        int processed = analyses.Select(a => a.ReviewId).Distinct().Count();
        int pos = analyses.Count(a => a.OverallSentiment == "POS");
        int neu = analyses.Count(a => a.OverallSentiment == "NEU");
        int neg = analyses.Count(a => a.OverallSentiment is "NEG" or "MIXED");

        var aspects = reviewIds.Count == 0
            ? []
            : await db.ReviewAspects.AsNoTracking()
                .Where(a => reviewIds.Contains(a.ReviewId))
                .ToListAsync(cancellationToken);

        var topAspects = aspects
            .GroupBy(a => new { a.MacroCategory, a.MicroAspect })
            .Select(g => new AspectSummaryDto
            {
                MacroCategory = g.Key.MacroCategory,
                MicroAspect = g.Key.MicroAspect,
                TotalMentions = g.Count(),
                PositiveMentions = g.Count(x => x.Sentiment == "POS"),
                NeutralMentions = g.Count(x => x.Sentiment == "NEU"),
                NegativeMentions = g.Count(x => x.Sentiment == "NEG")
            })
            .OrderByDescending(x => x.TotalMentions)
            .Take(10)
            .ToList();

        var isCompleted = job.TotalRows > 0 && processed >= job.TotalRows;
        if (isCompleted && job.Status != "COMPLETED")
        {
            job.Status = "COMPLETED";
            job.CompletedAt ??= DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new ExcelBatchJobStatusDto
        {
            BatchId = job.Id,
            Status = job.Status,
            FileName = job.FileName,
            TotalRows = job.TotalRows,
            ProcessedRows = processed,
            PositiveCount = pos,
            NeutralCount = neu,
            NegativeCount = neg,
            PositivePercentage = processed > 0 ? (float)Math.Round(100.0 * pos / processed, 1) : 0,
            NeutralPercentage = processed > 0 ? (float)Math.Round(100.0 * neu / processed, 1) : 0,
            NegativePercentage = processed > 0 ? (float)Math.Round(100.0 * neg / processed, 1) : 0,
            StoreId = job.StoreId,
            StoreName = job.StoreName,
            TopAspects = topAspects,
            CreatedAt = job.CreatedAt,
            CompletedAt = job.CompletedAt
        };
    }

    public byte[] GenerateSampleTemplateBytes()
    {
        var csvContent = new StringBuilder();
        csvContent.AppendLine("product_id,title,content,rating");
        csvContent.AppendLine("89135102,Cực kì hài lòng,Túi như mẫu chất vải rất đẹp nhiều ngăn rất ưng ý mình cảm ơn shop,5");
        csvContent.AppendLine("89135102,Cực kì hài lòng,Kiểu dáng đẹp hợp ý mình đựng được nhiều đồ mình rất hài lòng.,5");
        csvContent.AppendLine("89135102,Cực kì hài lòng,Chất lượng tốt nên mua nhé,5");
        csvContent.AppendLine("89135102,Cực kì hài lòng,Túi đẹp. Shop rất chịu chơi.....,5");
        csvContent.AppendLine("89135102,Cực kì hài lòng,\"rất ưng, đường may chắc chắn, khóa kéo nhìn cứng cáp, đã đặt thêm 2 cái.\",5");
        csvContent.AppendLine("89135102,Cực kì hài lòng,Mua dc gần 1 năm mà bền quá để nhiều đồ mà dây quai da nó ko hề đứt,5");
        csvContent.AppendLine("252296384,Không hài lòng,Nần hàng giao nhầm tiền k trả lại,2");
        csvContent.AppendLine("252296384,Không hài lòng,Quá nhỏ với dự tính và không có ngăn kéo bên trong,2");
        csvContent.AppendLine("177238136,Hài lòng,sp ổn,4");
        csvContent.AppendLine("103660156,Cực kì hài lòng,Nhìn đẹp... sang trọng!!!,5");

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csvContent.ToString())).ToArray();
    }
}
