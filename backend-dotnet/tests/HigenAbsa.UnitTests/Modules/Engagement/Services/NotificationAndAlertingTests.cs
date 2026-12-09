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

        // Kiểm chứng SignalR đã đẩy 3 event ReceiveNotification vào đúng group (all-staff / user:{id})
        Assert.Equal(3, context.HubContext.SentMessages.Count);
        Assert.Equal(NotificationHub.AllStaffGroup, context.HubContext.SentMessages[0].Group);
        Assert.Equal("ReceiveNotification", context.HubContext.SentMessages[0].Method);
        Assert.Equal(NotificationHub.UserGroup(userA), context.HubContext.SentMessages[1].Group);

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
}
