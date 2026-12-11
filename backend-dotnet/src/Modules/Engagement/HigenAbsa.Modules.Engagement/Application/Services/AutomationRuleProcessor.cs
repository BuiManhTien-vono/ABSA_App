using System.Text.Json;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Services;

/// <summary>
/// Bộ xử lý quy tắc tự động phản hồi dùng chung cho cả Single-Process (ReviewCreated)
/// và Distributed RabbitMQ (ReviewAnalyzed).
/// </summary>
public sealed class AutomationRuleProcessor(
    EngagementDbContext db,
    IReviewLookupContract? reviewLookup = null,
    IStoreLookupContract? storeLookup = null,
    IInferenceLookupContract? inferenceLookup = null,
    IAiReplyContract? aiReply = null,
    ILogger<AutomationRuleProcessor>? logger = null,
    INotificationService? notificationService = null,
    IUserLookupContract? userLookup = null,
    IDelayedReplyScheduler? delayedScheduler = null,
    IMarketplaceReplyContract? marketplaceReply = null)
{
    public async Task ProcessAsync(
        Guid reviewId,
        Guid storeId,
        int rating,
        string reviewText,
        string? knownSentiment = null,
        string? customerName = null,
        string? productName = null,
        string? storeName = null,
        CancellationToken cancellationToken = default)
    {
        var candidateRules = await db.AutomationRules
            .Where(r => r.IsEnabled && (r.StoreId == null || r.StoreId == storeId))
            .Where(r => rating >= r.MinRating && rating <= r.MaxRating)
            .ToListAsync(cancellationToken);

        if (candidateRules.Count == 0)
            return;

        string? resolvedSentiment = null;
        bool needsSentimentLookup = candidateRules.Any(r => ParseSentiments(r.ApplySentimentsJson).Count > 0);
        if (needsSentimentLookup)
        {
            if (!string.IsNullOrWhiteSpace(knownSentiment))
            {
                resolvedSentiment = knownSentiment.Trim().ToUpperInvariant();
            }
            else
            {
                var analysis = inferenceLookup != null
                    ? await inferenceLookup.GetAnalysisByReviewIdAsync(reviewId, cancellationToken)
                    : null;
                resolvedSentiment = analysis?.OverallSentiment?.ToUpperInvariant()
                    ?? DeriveSentimentFromRating(rating);
            }
        }

        // Thứ tự ưu tiên Rule: (1) StoreId cụ thể > Toàn cục -> (2) Có lọc ApplySentimentsJson -> (3) Khoảng sao hẹp nhất
        var selectedRule = candidateRules
            .Select(r => new { Rule = r, Sentiments = ParseSentiments(r.ApplySentimentsJson) })
            .Where(x => x.Sentiments.Count == 0 || x.Sentiments.Contains(resolvedSentiment!))
            .OrderByDescending(x => x.Rule.StoreId.HasValue)
            .ThenByDescending(x => x.Sentiments.Count > 0)
            .ThenBy(x => x.Rule.MaxRating - x.Rule.MinRating)
            .ThenByDescending(x => x.Rule.CreatedAt)
            .Select(x => x.Rule)
            .FirstOrDefault();

        if (selectedRule == null)
            return;

        var actionType = (selectedRule.ActionType ?? "AUTO_REPLY_IMMEDIATELY").Trim().ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;

        ReviewContractDto? reviewDto = (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(productName))
            && reviewLookup != null
            ? await reviewLookup.GetByIdAsync(reviewId, cancellationToken)
            : null;
        StoreContractDto? storeDto = string.IsNullOrWhiteSpace(storeName) && storeLookup != null
            ? await storeLookup.GetByIdAsync(storeId, cancellationToken)
            : null;

        var resolvedCustomerName = !string.IsNullOrWhiteSpace(customerName)
            ? customerName.Trim()
            : reviewDto?.CustomerName;
        var resolvedProductName = !string.IsNullOrWhiteSpace(productName)
            ? productName.Trim()
            : reviewDto?.ProductName;
        var resolvedStoreName = !string.IsNullOrWhiteSpace(storeName)
            ? storeName.Trim()
            : (reviewDto?.StoreName ?? storeDto?.StoreName);

        ReviewResponse? createdResponse = null;
        if (actionType != "CREATE_TICKET_ONLY")
        {
            var existingResponse = await db.ReviewResponses
                .AnyAsync(r => r.ReviewId == reviewId && r.ResponseType == "AUTOMATIC", cancellationToken);

            if (!existingResponse)
            {
                ResponseTemplate? template = null;
                if (selectedRule.SelectedTemplateId.HasValue)
                {
                    var found = await db.ResponseTemplates
                        .FindAsync([selectedRule.SelectedTemplateId.Value], cancellationToken);
                    if (found != null && found.IsActive)
                        template = found;
                }

                string? replyText = null;
                string? aiSuggestion = null;

                if (selectedRule.UseAiGenerative && aiReply != null)
                {
                    try
                    {
                        var generated = await aiReply.GenerateReplyAsync(
                            reviewText,
                            rating,
                            resolvedCustomerName,
                            resolvedProductName,
                            cancellationToken);

                        if (generated != null && !string.IsNullOrWhiteSpace(generated.Reply))
                        {
                            var cleanReply = TemplateRenderer.StripUnresolvedPlaceholders(generated.Reply);
                            aiSuggestion = TemplateRenderer.TruncateToWordBoundary(cleanReply);
                            if (generated.UsedLlm || template == null)
                            {
                                replyText = aiSuggestion;
                            }
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger?.LogWarning(ex,
                            "Hybrid LLM reply generation failed for review {ReviewId}; falling back to template.",
                            reviewId);
                    }
                }

                if (string.IsNullOrWhiteSpace(replyText) && template != null)
                {
                    replyText = TemplateRenderer.Render(
                        template.ContentTemplate,
                        customerName: resolvedCustomerName,
                        storeName: resolvedStoreName,
                        productName: resolvedProductName,
                        rating: rating,
                        reviewText: reviewText);
                }

                if (!string.IsNullOrWhiteSpace(replyText))
                {
                    var safeReply = TemplateRenderer.TruncateToWordBoundary(replyText);
                    var (status, sentAt) = actionType switch
                    {
                        "AUTO_REPLY_DELAYED" => ("QUEUED", now.AddMinutes(Math.Max(1, selectedRule.DelayMinutes))),
                        "DRAFT_FOR_REVIEW" => ("DRAFT", now),
                        _ => ("SENT", now)
                    };

                    string? platformResponseId = null;
                    string? errorMessage = null;
                    if (status == "SENT" && marketplaceReply != null)
                    {
                        var push = await marketplaceReply.PushReplyAsync(reviewId, safeReply, cancellationToken);
                        platformResponseId = push.PlatformResponseId;
                        if (!push.Success)
                        {
                            status = "FAILED";
                            errorMessage = push.ErrorMessage;
                        }
                    }

                    createdResponse = new ReviewResponse
                    {
                        Id = Guid.NewGuid(),
                        ReviewId = reviewId,
                        ResponseText = safeReply,
                        ResponseType = "AUTOMATIC",
                        TemplateId = template?.Id,
                        AiGeneratedSuggestion = aiSuggestion,
                        PlatformResponseId = platformResponseId,
                        Status = status,
                        ErrorMessage = errorMessage,
                        SentAt = sentAt,
                        CreatedAt = now
                    };
                    db.ReviewResponses.Add(createdResponse);
                }
            }
        }

        Ticket? createdTicket = null;
        if (actionType == "CREATE_TICKET_ONLY" || selectedRule.AutoCreateTicket)
        {
            var existingTicket = await db.Tickets
                .AnyAsync(t => t.ReviewId == reviewId, cancellationToken);

            if (!existingTicket)
            {
                var priority = TicketPriorityPolicy.FromRating(rating);
                var assigneeId = await RoundRobinAssigneeHelper.PickNextAsync(db, userLookup, cancellationToken);

                createdTicket = new Ticket
                {
                    Id = Guid.NewGuid(),
                    ReviewId = reviewId,
                    StoreId = storeId,
                    CustomerName = resolvedCustomerName ?? "Khách hàng",
                    Title = $"Xử lý tự động đánh giá {rating} sao",
                    Description = reviewText,
                    Priority = priority,
                    Status = "OPEN",
                    AssignedToUserId = assigneeId,
                    DueAt = TicketSlaPolicy.CalculateDueAt(priority, now),
                    IsSlaBreached = false,
                    CreatedAt = now
                };
                db.Tickets.Add(createdTicket);
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Idempotent protection against concurrent worker redeliveries hitting unique indexes
            bool duplicateResponse = await db.ReviewResponses
                .AsNoTracking()
                .AnyAsync(r => r.ReviewId == reviewId && r.ResponseType == "AUTOMATIC", cancellationToken);
            bool duplicateTicket = await db.Tickets
                .AsNoTracking()
                .AnyAsync(t => t.ReviewId == reviewId, cancellationToken);

            if (duplicateResponse || duplicateTicket)
            {
                foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
                return;
            }
            throw;
        }

        if (createdResponse is { Status: "SENT" } && reviewLookup != null)
        {
            await reviewLookup.MarkReviewRepliedAsync(reviewId, cancellationToken);
        }
        else if (createdResponse is { Status: "QUEUED" } && delayedScheduler != null)
        {
            try
            {
                await delayedScheduler.ScheduleAsync(createdResponse.TenantId, createdResponse.Id, createdResponse.SentAt, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger?.LogWarning(ex, "Không thể đăng ký trigger Quartz cho ReviewResponse {ResponseId}; job quét bù sẽ xử lý.", createdResponse.Id);
            }
        }

        if (createdTicket != null && notificationService != null)
        {
            var severity = createdTicket.Priority is "URGENT" or "HIGH" ? "WARNING" : "INFO";
            await notificationService.CreateAndDispatchAsync(
                userId: null,
                storeId: createdTicket.StoreId,
                type: "TICKET_CREATED",
                severity: severity,
                title: $"Ticket mới [{createdTicket.Priority}]: {createdTicket.Title}",
                message: $"Ticket CSKH được mở theo quy tắc tự động ({actionType}) cho {createdTicket.CustomerName}.",
                referenceId: createdTicket.Id,
                referenceType: "TICKET",
                ct: cancellationToken);
        }
    }

    private static HashSet<string> ParseSentiments(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            if (list == null || list.Count == 0)
                return [];

            return list
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim().ToUpperInvariant())
                .ToHashSet();
        }
        catch
        {
            return [];
        }
    }

    private static string DeriveSentimentFromRating(int rating) => rating switch
    {
        <= 2 => "NEG",
        3 => "NEU",
        _ => "POS"
    };
}

