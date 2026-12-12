using System.Text.Json;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Events;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.CoreSync.Endpoints;

[ApiController]
[Route("api/v1/webhooks")]
public sealed class MarketplaceWebhooksController(
    CoreSyncDbContext db,
    IMarketplaceConnectorResolver resolver,
    IInMemoryEventBus eventBus,
    ILogger<MarketplaceWebhooksController> logger) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("{platformCode}")]
    public async Task<IActionResult> ReceiveWebhook(string platformCode, CancellationToken ct = default)
    {
        var connector = resolver.Resolve(platformCode);
        if (connector == null)
            return NotFound(new { detail = $"Unsupported platform '{platformCode}'." });

        using var reader = new StreamReader(Request.Body);
        var rawBody = await reader.ReadToEndAsync(ct);

        var signature = Request.Headers["X-Marketplace-Signature"].FirstOrDefault()
                        ?? Request.Headers["Authorization"].FirstOrDefault();

        if (!connector.VerifyWebhookSignature(rawBody, signature))
            return Unauthorized(new { detail = "Invalid webhook HMAC signature." });

        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(rawBody) ? "{}" : rawBody);
            var root = doc.RootElement;

            if (root.TryGetProperty("store_id", out var sidEl) &&
                Guid.TryParse(sidEl.GetString(), out var storeId) &&
                root.TryGetProperty("comment_text", out var commentEl) &&
                !string.IsNullOrWhiteSpace(commentEl.GetString()))
            {
                var store = await db.StoreConnections.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(s => s.Id == storeId, ct);
                if (store != null)
                {
                    var extId = root.TryGetProperty("platform_review_id", out var pidEl) && !string.IsNullOrWhiteSpace(pidEl.GetString())
                        ? pidEl.GetString()!
                        : $"{connector.PlatformCode}_WH_{Guid.NewGuid():N}"[..24];
                    byte rating = root.TryGetProperty("rating", out var rEl) && rEl.TryGetByte(out var rVal)
                        ? (byte)Math.Clamp((int)rVal, 1, 5) : (byte)5;

                    var exists = await db.Reviews.IgnoreQueryFilters()
                        .AnyAsync(r => r.TenantId == store.TenantId && r.PlatformReviewId == extId, ct);
                    if (!exists)
                    {
                        var review = new Review
                        {
                            TenantId = store.TenantId,
                            StoreId = store.Id,
                            PlatformReviewId = extId,
                            Rating = rating,
                            CommentText = commentEl.GetString()!,
                            ReviewCreatedAt = DateTimeOffset.UtcNow,
                            SyncedAt = DateTimeOffset.UtcNow,
                            Status = "PENDING"
                        };
                        db.Reviews.Add(review);
                        await db.SaveChangesAsync(ct);
                        await eventBus.PublishAsync(new ReviewCreatedIntegrationEvent(
                            review.Id, store.Id, review.Rating, review.CommentText ?? "", review.ReviewCreatedAt)
                        {
                            TenantId = store.TenantId,
                            StoreName = store.StoreName
                        }, ct);
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Webhook JSON payload malformed for {Platform}.", connector.PlatformCode);
            return BadRequest(new { detail = "Malformed JSON payload." });
        }

        return Ok(new { accepted = true, platform = connector.PlatformCode });
    }
}
