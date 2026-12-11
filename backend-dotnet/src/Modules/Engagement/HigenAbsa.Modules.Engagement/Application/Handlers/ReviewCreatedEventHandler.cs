using System.Text.Json;
using HigenAbsa.Modules.Engagement.Application.Services;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Domain;
using HigenAbsa.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.Engagement.Application.Handlers;

/// <summary>
/// P2-ENG-00: Bộ xử lý tự động phản hồi khi có đánh giá mới:
/// - Ưu tiên Rule: StoreId cụ thể > Toàn cục -> Có lọc ApplySentimentsJson -> Khoảng sao hẹp nhất
/// - Rẽ nhánh 4 ActionType: AUTO_REPLY_IMMEDIATELY, AUTO_REPLY_DELAYED, DRAFT_FOR_REVIEW, CREATE_TICKET_ONLY
/// - Nối Hybrid LLM (HC-04) khi UseAiGenerative = true với fallback về template đã render biến
/// - Cắt gọn <= 500 ký tự ở ranh giới từ và hỗ trợ AutoCreateTicket
/// </summary>
public sealed class ReviewCreatedEventHandler(
    EngagementDbContext db,
    IReviewLookupContract? reviewLookup = null,
    IStoreLookupContract? storeLookup = null,
    IInferenceLookupContract? inferenceLookup = null,
    IAiReplyContract? aiReply = null,
    ILogger<ReviewCreatedEventHandler>? logger = null,
    INotificationService? notificationService = null) : IIntegrationEventHandler<ReviewCreatedIntegrationEvent>
{
    public async Task HandleAsync(
        ReviewCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken = default)
    {
        var candidateRules = await db.AutomationRules
            .Where(r => r.IsEnabled && (r.StoreId == null || r.StoreId == integrationEvent.StoreId))
            .Where(r => integrationEvent.Rating >= r.MinRating && integrationEvent.Rating <= r.MaxRating)
            .ToListAsync(cancellationToken);

        if (candidateRules.Count == 0)
            return;

        // Xác định cảm xúc đánh giá nếu có Rule lọc theo ApplySentimentsJson
        string? resolvedSentiment = null;
        bool needsSentimentLookup = candidateRules.Any(r => ParseSentiments(r.ApplySentimentsJson).Count > 0);
        if (needsSentimentLookup)
        {
            var analysis = inferenceLookup != null
                ? await inferenceLookup.GetAnalysisByReviewIdAsync(integrationEvent.ReviewId, cancellationToken)
                : null;
            resolvedSentiment = analysis?.OverallSentiment?.ToUpperInvariant()
                ?? DeriveSentimentFromRating(integrationEvent.Rating);
        }

        // Lọc theo ApplySentimentsJson và chọn Rule theo đúng thứ tự ưu tiên:
        // (1) StoreId != null > StoreId == null -> (2) Có lọc ApplySentimentsJson -> (3) Khoảng sao hẹp nhất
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

        ReviewContractDto? reviewDto = reviewLookup != null
            ? await reviewLookup.GetByIdAsync(integrationEvent.ReviewId, cancellationToken)
            : null;
        StoreContractDto? storeDto = storeLookup != null
            ? await storeLookup.GetByIdAsync(integrationEvent.StoreId, cancellationToken)
            : null;

        var customerName = !string.IsNullOrWhiteSpace(integrationEvent.CustomerName)
            ? integrationEvent.CustomerName.Trim()
            : reviewDto?.CustomerName;
        var productName = !string.IsNullOrWhiteSpace(integrationEvent.ProductName)
            ? integrationEvent.ProductName.Trim()
            : reviewDto?.ProductName;
        var storeName = !string.IsNullOrWhiteSpace(integrationEvent.StoreName)
            ? integrationEvent.StoreName.Trim()
            : storeDto?.StoreName;

        if (actionType != "CREATE_TICKET_ONLY")
        {
            var existingResponse = await db.ReviewResponses
                .AnyAsync(r => r.ReviewId == integrationEvent.ReviewId, cancellationToken);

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
                            integrationEvent.ReviewText,
                            integrationEvent.Rating,
                            customerName,
                            productName,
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
                            integrationEvent.ReviewId);
                    }
                }

                if (string.IsNullOrWhiteSpace(replyText) && template != null)
                {
                    replyText = TemplateRenderer.Render(
                        template.ContentTemplate,
                        customerName: customerName,
                        storeName: storeName,
                        productName: productName,
                        rating: integrationEvent.Rating,
                        reviewText: integrationEvent.ReviewText);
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

                    db.ReviewResponses.Add(new ReviewResponse
                    {
                        Id = Guid.NewGuid(),
                        ReviewId = integrationEvent.ReviewId,
                        ResponseText = safeReply,
                        ResponseType = "AUTOMATIC",
                        TemplateId = template?.Id,
                        AiGeneratedSuggestion = aiSuggestion,
                        Status = status,
                        SentAt = sentAt,
                        CreatedAt = now
                    });
                }
            }
        }

        Ticket? createdTicket = null;
        if (actionType == "CREATE_TICKET_ONLY" || selectedRule.AutoCreateTicket)
        {
            var existingTicket = await db.Tickets
                .AnyAsync(t => t.ReviewId == integrationEvent.ReviewId, cancellationToken);

            if (!existingTicket)
            {
                var priority = TicketPriorityPolicy.FromRating(integrationEvent.Rating);

                createdTicket = new Ticket
                {
                    Id = Guid.NewGuid(),
                    ReviewId = integrationEvent.ReviewId,
                    StoreId = integrationEvent.StoreId,
                    CustomerName = customerName ?? "Khách hàng",
                    Title = $"Xử lý tự động đánh giá {integrationEvent.Rating} sao",
                    Description = integrationEvent.ReviewText,
                    Priority = priority,
                    Status = "OPEN",
                    DueAt = TicketSlaPolicy.CalculateDueAt(priority, now),
                    IsSlaBreached = false,
                    CreatedAt = now
                };
                db.Tickets.Add(createdTicket);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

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
