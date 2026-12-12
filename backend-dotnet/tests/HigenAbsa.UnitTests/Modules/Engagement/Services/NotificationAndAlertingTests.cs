using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Engagement.Application.DTOs;
using HigenAbsa.Modules.Engagement.Endpoints;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.UnitTests.Modules.Engagement.Fixtures;

namespace HigenAbsa.UnitTests.Modules.Engagement.Services;

public class NotificationAndAlertingTests
{
    [Fact]
    public async Task NotificationService_CreateReadAndReadAll_SyncsUnreadCountAndPushesViaSignalR()
    {
        // [P2-ENG-01] Kiểm chứng lưu DB engagement.Notifications, đồng bộ unread_count và đẩy ReceiveNotification qua SignalR Hub
        using var context = new EngagementTestContext();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        // 1 thông báo chung (UserId = null) + 1 thông báo riêng cho userA + 1 thông báo riêng cho userB
        var n1 = await context.NotificationService.CreateAndDispatchAsync(
            null, storeId, "NEGATIVE_REVIEW", "WARNING", "Đánh giá 1 sao", "Hàng bị vỡ");
        var n2 = await context.NotificationService.CreateAndDispatchAsync(
            userA, storeId, "TICKET_ASSIGNED", "INFO", "Giao ticket", "Xử lý gấp");
        await context.NotificationService.CreateAndDispatchAsync(
            userB, storeId, "TICKET_ASSIGNED", "INFO", "Giao ticket B", "Riêng của B");

        // UserA thấy 2 thông báo (chung + riêng A) -> unread_count = 2
        var pageA = await context.NotificationService.GetNotificationsAsync(userA, 1, 20, unreadOnly: false);
        Assert.Equal(2, pageA.TotalCount);
        Assert.Equal(2, pageA.UnreadCount);

        // Kiểm chứng SignalR đã đẩy 3 event ReceiveNotification vào đúng group cô lập theo Tenant
        Assert.Equal(3, context.HubContext.SentMessages.Count);
        Assert.Equal(NotificationHub.TenantAllStaffGroup(HigenAbsa.SharedKernel.Tenancy.TenantConstants.DefaultTenantId), context.HubContext.SentMessages[0].Group);
        Assert.Equal("ReceiveNotification", context.HubContext.SentMessages[0].Method);
        Assert.Equal(NotificationHub.TenantUserGroup(HigenAbsa.SharedKernel.Tenancy.TenantConstants.DefaultTenantId, userA), context.HubContext.SentMessages[1].Group);

        // Đánh dấu đã đọc 1 thông báo -> unread_count giảm còn 1, lọc unreadOnly chỉ trả 1 dòng
        await context.NotificationService.MarkAsReadAsync(n2.Id, userA);
        var unreadOnlyA = await context.NotificationService.GetNotificationsAsync(userA, 1, 20, unreadOnly: true);
        Assert.Equal(1, unreadOnlyA.UnreadCount);
        Assert.Single(unreadOnlyA.Items);
        Assert.Equal(n1.Id, unreadOnlyA.Items[0].Id);

        // Đánh dấu tất cả đã đọc -> unread_count = 0
        await context.NotificationService.MarkAllAsReadAsync(userA);
        var afterAllA = await context.NotificationService.GetNotificationsAsync(userA, 1, 20);
        Assert.Equal(0, afterAllA.UnreadCount);
    }

    [Fact]
    public async Task NegativeReviewDetectedAndTicketAssign_DispatchesRealTimeNotifications()
    {
        // [P2-ENG-01] Phát sinh đánh giá 1 sao hoặc giao Ticket -> tự động lưu Notification và bắn SignalR
        using var context = new EngagementTestContext();
        var reviewId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        context.UserLookup.Users[staffId] = new UserContractDto(staffId, "Minh Thư", "thu@higen.vn", "CSKH_STAFF", true);

        await context.NegativeReviewHandler.HandleAsync(new NegativeReviewDetectedIntegrationEvent(
            reviewId, storeId, "Khách A", "", "Đánh giá tiêu cực 1 sao", "Giao sai màu", "URGENT"));

        var ticket = await context.DbContext.Tickets.SingleAsync(t => t.ReviewId == reviewId);
        await context.TicketService.AssignTicketAsync(ticket.Id, staffId);

        var notifications = await context.DbContext.Notifications.OrderBy(n => n.CreatedAt).ToListAsync();
        Assert.Contains(notifications, n => n.Type == "NEGATIVE_REVIEW");
        Assert.Contains(notifications, n => n.Type == "TICKET_CREATED");
        Assert.Contains(notifications, n => n.Type == "TICKET_ASSIGNED" && n.UserId == staffId);
        Assert.True(context.HubContext.SentMessages.Count >= 3);
    }

    [Fact]
    public void NotificationHubAndController_RequireAuthorize()
    {
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(NotificationHub), typeof(AuthorizeAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(typeof(NotificationController), typeof(AuthorizeAttribute)));
    }

    [Fact]
    public async Task NegativeSpikeDetection_ThreeNegReviewsIn60Min_CreatesCriticalSpikeAndSendsTelegramAndWebhook()
    {
        // [P2-ENG-02] Gửi liên tiếp 3 đánh giá NEG/MIXED cho cùng 1 gian hàng trong 60 phút -> 1 thông báo CRITICAL NEGATIVE_SPIKE + bắn Telegram/Webhook
        using var context = new EngagementTestContext();
        context.AlertingOptions.TelegramBotToken = "test-bot-token";
        context.AlertingOptions.TelegramChatId = "-100999";
        context.AlertingOptions.WebhookUrl = "https://hooks.zalo-oa.local/alert";
        context.AlertingOptions.NegativeSpikeThreshold = 3;
        context.AlertingOptions.NegativeSpikeWindowMinutes = 60;

        var storeId = Guid.NewGuid();
        for (int i = 1; i <= 3; i++)
        {
            await context.ReviewAnalyzedHandler.HandleAsync(new ReviewAnalyzedIntegrationEvent(
                Guid.NewGuid(),
                i == 2 ? "MIXED" : "NEG",
                0.93f,
                $"Lỗi #{i}",
                "Xin lỗi",
                StoreId: storeId,
                Rating: 1));
        }

        var spikes = await context.DbContext.Notifications
            .Where(n => n.StoreId == storeId && n.Type == "NEGATIVE_SPIKE")
            .ToListAsync();
        var spike = Assert.Single(spikes);
        Assert.Equal("CRITICAL", spike.Severity);

        // Kiểm chứng Telegram & Generic Webhook nhận đủ payload cho CRITICAL spike (và các cảnh báo WARNING 1 sao)
        Assert.Contains(context.AlertHttpHandler.Requests, r =>
            r.Uri!.ToString().Contains("/bottest-bot-token/sendMessage") && r.Body.Contains("NEGATIVE_SPIKE") || r.Body.Contains("CRITICAL"));
        Assert.Contains(context.AlertHttpHandler.Requests, r =>
            r.Uri!.ToString() == "https://hooks.zalo-oa.local/alert" && r.Body.Contains("NEGATIVE_SPIKE"));
    }

    [Fact]
    public async Task ExternalAlertWebhookClient_Http500OrNetworkFailure_IsFaultIsolatedAndPersistsTicketAndNotification()
    {
        // [P2-ENG-02] Khi Webhook trả HTTP 500 hoặc ném HttpRequestException -> 0 exception văng ra, Review/Ticket vẫn lưu đầy đủ
        using var context = new EngagementTestContext();
        context.AlertingOptions.TelegramBotToken = "bot-fail";
        context.AlertingOptions.TelegramChatId = "123";
        context.AlertingOptions.WebhookUrl = "https://webhook.broken.local/notify";
        context.AlertHttpHandler.CustomResponder = req =>
            req.RequestUri!.Host.Contains("telegram")
                ? new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
                : throw new HttpRequestException("Network unreachable");

        var reviewId = Guid.NewGuid();
        var storeId = Guid.NewGuid();

        await context.NegativeReviewHandler.HandleAsync(new NegativeReviewDetectedIntegrationEvent(
            reviewId, storeId, "Khách B", "", "Đánh giá 1 sao", "Hàng hỏng hoàn toàn", "URGENT"));

        Assert.Single(context.DbContext.Tickets.Where(t => t.ReviewId == reviewId));
        Assert.Contains(context.DbContext.Notifications, n => n.ReferenceId == reviewId && n.Type == "NEGATIVE_REVIEW");
        Assert.True(context.AlertHttpHandler.Requests.Count >= 2);
    }
}
