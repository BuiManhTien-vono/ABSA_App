using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.Engagement.Application.Services;

public interface INegativeSpikeDetector
{
    Task RecordAndCheckSpikeAsync(
        Guid storeId,
        Guid reviewId,
        string sentiment,
        int? rating,
        string? title,
        string? description,
        CancellationToken ct = default);
}

/// <summary>
/// P2-ENG-02: Phát hiện đột biến đánh giá tiêu cực/hỗn hợp (NEG/MIXED) theo cửa sổ thời gian
/// và phát cảnh báo CRITICAL loại NEGATIVE_SPIKE.
/// </summary>
public sealed class NegativeSpikeDetector(
    EngagementDbContext db,
    INotificationService notificationService,
    AlertingOptions? options = null,
    ITenantSettingsContract? tenantSettings = null,
    ITenantProvider? tenantProvider = null) : INegativeSpikeDetector
{
    private readonly AlertingOptions _options = options ?? new AlertingOptions();

    public async Task RecordAndCheckSpikeAsync(
        Guid storeId,
        Guid reviewId,
        string sentiment,
        int? rating,
        string? title,
        string? description,
        CancellationToken ct = default)
    {
        if (storeId == Guid.Empty) return;

        var normalized = (sentiment ?? "").Trim().ToUpperInvariant();
        if (normalized is not ("NEG" or "MIXED"))
            return;

        var alreadyRecorded = await db.Notifications
            .AnyAsync(n => n.ReferenceId == reviewId && n.Type == "NEGATIVE_REVIEW", ct);

        if (!alreadyRecorded)
        {
            var severity = (rating ?? 1) <= 2 ? "WARNING" : "INFO";
            await notificationService.CreateAndDispatchAsync(
                userId: null,
                storeId: storeId,
                type: "NEGATIVE_REVIEW",
                severity: severity,
                title: string.IsNullOrWhiteSpace(title) ? $"Đánh giá {normalized} mới" : title,
                message: string.IsNullOrWhiteSpace(description) ? $"Phát hiện đánh giá {normalized}." : description,
                referenceId: reviewId,
                referenceType: "REVIEW",
                ct: ct);
        }

        var tenantCfg = (tenantSettings != null && tenantProvider != null)
            ? await tenantSettings.GetAlertingConfigAsync(tenantProvider.CurrentTenantId, ct)
            : null;
        int threshold = Math.Max(1, tenantCfg?.NegativeSpikeThreshold ?? _options.NegativeSpikeThreshold);
        int windowMinutes = Math.Max(1, tenantCfg?.NegativeSpikeWindowMinutes ?? _options.NegativeSpikeWindowMinutes);
        var windowStart = DateTimeOffset.UtcNow.AddMinutes(-windowMinutes);

        var recentNegCount = await db.Notifications
            .CountAsync(n =>
                n.StoreId == storeId &&
                n.Type == "NEGATIVE_REVIEW" &&
                n.CreatedAt >= windowStart, ct);

        if (recentNegCount < threshold)
            return;

        var spikeAlreadyAlerted = await db.Notifications
            .AnyAsync(n =>
                n.StoreId == storeId &&
                n.Type == "NEGATIVE_SPIKE" &&
                n.CreatedAt >= windowStart, ct);

        if (spikeAlreadyAlerted)
            return;

        await notificationService.CreateAndDispatchAsync(
            userId: null,
            storeId: storeId,
            type: "NEGATIVE_SPIKE",
            severity: "CRITICAL",
            title: $"Cảnh báo đột biến đánh giá tiêu cực ({recentNegCount} lượt)",
            message: $"Gian hàng ghi nhận {recentNegCount} đánh giá tiêu cực/hỗn hợp trong {windowMinutes} phút qua.",
            referenceId: storeId,
            referenceType: "STORE",
            ct: ct);
    }
}

