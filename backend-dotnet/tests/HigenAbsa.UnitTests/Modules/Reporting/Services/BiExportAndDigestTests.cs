using System.Text;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Application.Services;
using HigenAbsa.Modules.Reporting.Endpoints;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.UnitTests.Modules.Reporting.Fixtures;

namespace HigenAbsa.UnitTests.Modules.Reporting.Services;

public class BiExportAndDigestTests
{
    private sealed class SpyEmailSender : IEmailSender
    {
        public List<(List<string> To, string Subject, string Body, List<EmailAttachment> Attachments)> Sent { get; } = [];

        public Task SendAsync(
            IEnumerable<string> toEmails,
            string subject,
            string htmlBody,
            IEnumerable<EmailAttachment>? attachments = null,
            CancellationToken ct = default)
        {
            Sent.Add((toEmails.ToList(), subject, htmlBody, attachments?.ToList() ?? []));
            return Task.CompletedTask;
        }
    }

    private static async Task SeedSampleReportingDataAsync(ReportingTestContext context)
    {
        var storeId = Guid.NewGuid();
        var prodId = Guid.NewGuid();
        var revNeg = Guid.NewGuid();
        var revPos = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        context.DbContext.ReadPlatforms.Add(new ReadPlatform { Id = 1, Code = "SHOPEE", Name = "Shopee Việt Nam" });
        context.DbContext.ReadStores.Add(new ReadStoreConnection { Id = storeId, StoreName = "HIGEN Mall", PlatformId = 1, Status = "CONNECTED" });
        context.DbContext.ReadProducts.Add(new ReadProduct { Id = prodId, StoreId = storeId, Name = "Tai nghe AirPro" });

        context.DbContext.ReadReviews.AddRange(
            new ReadReview { Id = revNeg, StoreId = storeId, ProductId = prodId, Rating = 1, CommentText = "Móp hộp, bung chỉ", ReviewCreatedAt = now },
            new ReadReview { Id = revPos, StoreId = storeId, ProductId = prodId, Rating = 5, CommentText = "Rất tốt", ReviewCreatedAt = now });

        context.DbContext.ReadAnalyses.AddRange(
            new ReadReviewAIAnalysis
            {
                Id = Guid.NewGuid(),
                ReviewId = revNeg,
                OverallSentiment = "NEG",
                SentimentScore = 0.94f,
                RootCause = "Đóng gói sơ sài",
                BusinessRecommendation = "Bọc chống sốc 2 lớp cho đơn hàng",
                ProcessedAt = now
            },
            new ReadReviewAIAnalysis
            {
                Id = Guid.NewGuid(),
                ReviewId = revPos,
                OverallSentiment = "POS",
                SentimentScore = 0.96f,
                ProcessedAt = now
            });

        context.DbContext.ReadAspects.AddRange(
            new ReadReviewAspect { Id = 1, ReviewId = revNeg, MacroCategory = "SHIPPING", MicroAspect = "Packaging_Condition", Sentiment = "NEG" },
            new ReadReviewAspect { Id = 2, ReviewId = revPos, MacroCategory = "PRODUCT", MicroAspect = "Performance_Functionality", Sentiment = "POS" });

        context.DbContext.ReadKeywords.Add(
            new ReadReviewKeyword { Id = 1, ReviewId = revNeg, Keyword = "móp hộp", Weight = 1.45f });

        context.DbContext.ReadTickets.AddRange(
            new ReadTicket
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ReviewId = revNeg,
                Title = "Hỗ trợ đổi hộp móp",
                CustomerName = "Minh Khôi",
                Priority = "URGENT",
                Status = "OPEN",
                DueAt = now.AddHours(2),
                IsSlaBreached = false,
                CreatedAt = now
            },
            new ReadTicket
            {
                Id = Guid.NewGuid(),
                StoreId = storeId,
                ReviewId = Guid.NewGuid(),
                Title = "Ticket quá hạn",
                CustomerName = "Lan Vy",
                Priority = "HIGH",
                Status = "IN_PROGRESS",
                DueAt = now.AddHours(-1),
                IsSlaBreached = true,
                CreatedAt = now.AddHours(-7)
            });

        await context.DbContext.SaveChangesAsync();
    }

    [Fact]
    public async Task ExportAsync_XlsxAndPdf_ProducesFourSheetExcelMatchingDashboardAndValidUtf8Pdf()
    {
        // [P2-RPT-02] Xuất .xlsx 4 sheet khớp KPI Dashboard + .pdf UTF-8 tiếng Việt hợp lệ
        using var context = new ReportingTestContext();
        await SeedSampleReportingDataAsync(context);

        var exporter = new BiReportExportService(context.DbContext, context.DashboardService);
        var kpi = await context.DashboardService.GetKpiAsync(null, null);

        var xlsxFile = await exporter.ExportAsync("xlsx");
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxFile.ContentType);
        Assert.NotEmpty(xlsxFile.Content);

        using (var ms = new MemoryStream(xlsxFile.Content))
        using (var wb = new XLWorkbook(ms))
        {
            Assert.Equal(4, wb.Worksheets.Count);
            Assert.True(wb.Worksheets.Contains("TongQuan_KPI"));
            Assert.True(wb.Worksheets.Contains("MaTran_Aspect"));
            Assert.True(wb.Worksheets.Contains("SanPham_TuKhoaLoi"));
            Assert.True(wb.Worksheets.Contains("Ticket_SLA"));

            var ws1 = wb.Worksheet("TongQuan_KPI");
            Assert.Equal(kpi.TotalReviews, (int)ws1.Cell(4, 2).GetDouble());
            Assert.Equal(kpi.PosPercent, ws1.Cell(6, 2).GetDouble());

            var ws3 = wb.Worksheet("SanPham_TuKhoaLoi");
            Assert.Contains(ws3.CellsUsed(), c => c.GetString().Contains("móp hộp"));

            var ws4 = wb.Worksheet("Ticket_SLA");
            Assert.Equal(50.0, ws4.Cell(1, 2).GetDouble()); // 1/2 ticket đạt SLA
        }

        var pdfFile = await exporter.ExportAsync("pdf");
        Assert.Equal("application/pdf", pdfFile.ContentType);
        Assert.True(pdfFile.Content.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfFile.Content, 0, 5));
    }

    [Fact]
    public async Task ReportsController_ExportEndpoint_EnforcesRolesAndValidatesFormat()
    {
        // [P2-RPT-02] Kiểm chứng phân quyền MANAGER / ADMIN và validate format
        var exportMethod = typeof(ReportsController).GetMethod(nameof(ReportsController.ExportReport));
        var roleAttr = Assert.IsType<AuthorizeAttribute>(Attribute.GetCustomAttribute(exportMethod!, typeof(AuthorizeAttribute)));
        Assert.Contains("ADMIN", roleAttr.Roles);
        Assert.Contains("STORE_MANAGER", roleAttr.Roles);

        using var context = new ReportingTestContext();
        var exporter = new BiReportExportService(context.DbContext, context.DashboardService);
        var controller = new ReportsController(context.DashboardService, exporter);

        var bad = await controller.ExportReport(format: "docx");
        Assert.IsType<BadRequestObjectResult>(bad);
    }

    [Fact]
    public async Task WeeklyDigestSchedulerWorker_SendWeeklyDigestAndSchedule_SendsBothAttachmentsOnMonday0800()
    {
        // [P2-RPT-02] Job gửi báo cáo tuần chạy đúng 08:00 Thứ 2 (UTC+7) và đính kèm .xlsx + .pdf
        using var context = new ReportingTestContext();
        await SeedSampleReportingDataAsync(context);

        var spyEmail = new SpyEmailSender();
        var services = new ServiceCollection();
        services.AddSingleton(context.DbContext);
        services.AddSingleton<IDashboardService>(context.DashboardService);
        services.AddSingleton<IBiReportExportService>(_ => new BiReportExportService(context.DbContext, context.DashboardService));
        services.AddSingleton<IEmailSender>(spyEmail);
        services.AddSingleton<IUserLookupContract>(context.UserLookup);
        using var sp = services.BuildServiceProvider();

        context.UserLookup.Users[Guid.NewGuid()] = new UserContractDto(
            Guid.NewGuid(), "Quản lý A", "manager@higen.vn", "STORE_MANAGER", true);

        var worker = new WeeklyDigestSchedulerWorker(
            sp.GetRequiredService<IServiceScopeFactory>(),
            new WeeklyDigestOptions { Enabled = true, Hour = 8, Minute = 0 },
            NullLogger<WeeklyDigestSchedulerWorker>.Instance);

        // Kiểm chứng lịch kế tiếp từ Chủ nhật 2026-12-06 20:00 UTC+7 -> Thứ 2 2026-12-07 08:00 UTC+7 (01:00 UTC)
        var sundayVn = new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.FromHours(7)).ToUniversalTime();
        var nextRunVn = worker.ComputeNextRunUtc(sundayVn).ToOffset(TimeSpan.FromHours(7));
        Assert.Equal(DayOfWeek.Monday, nextRunVn.DayOfWeek);
        Assert.Equal(8, nextRunVn.Hour);
        Assert.Equal(0, nextRunVn.Minute);

        var count = await worker.SendWeeklyDigestAsync(DateTimeOffset.UtcNow);
        Assert.Equal(1, count);
        var email = Assert.Single(spyEmail.Sent);
        Assert.Contains("manager@higen.vn", email.To);
        Assert.Equal(2, email.Attachments.Count);
        Assert.Contains(email.Attachments, a => a.FileName.EndsWith(".xlsx"));
        Assert.Contains(email.Attachments, a => a.FileName.EndsWith(".pdf"));
    }

    [Fact]
    public async Task ExportAsync_All17MicroAspectsAndStoreFilter_ExportsFullMatrixAndAccurateTodayCount()
    {
        using var context = new ReportingTestContext();
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        var revA = Guid.NewGuid();
        var revB = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        context.DbContext.ReadPlatforms.Add(new ReadPlatform { Id = 1, Code = "SHOPEE", Name = "Shopee" });
        context.DbContext.ReadStores.AddRange(
            new ReadStoreConnection { Id = storeA, StoreName = "Store A", PlatformId = 1, Status = "CONNECTED" },
            new ReadStoreConnection { Id = storeB, StoreName = "Store B", PlatformId = 1, Status = "CONNECTED" });
        context.DbContext.ReadReviews.AddRange(
            new ReadReview { Id = revA, StoreId = storeA, Rating = 2, CommentText = "Lỗi A", ReviewCreatedAt = now },
            new ReadReview { Id = revB, StoreId = storeB, Rating = 5, CommentText = "Tốt B", ReviewCreatedAt = now });
        context.DbContext.ReadAnalyses.AddRange(
            new ReadReviewAIAnalysis { Id = Guid.NewGuid(), ReviewId = revA, OverallSentiment = "NEG", BusinessRecommendation = "Fix Store A only", ProcessedAt = now },
            new ReadReviewAIAnalysis { Id = Guid.NewGuid(), ReviewId = revB, OverallSentiment = "NEG", BusinessRecommendation = "Fix Store B only", ProcessedAt = now });

        for (int i = 1; i <= 17; i++)
        {
            context.DbContext.ReadAspects.Add(new ReadReviewAspect
            {
                Id = i,
                ReviewId = revA,
                MacroCategory = "PRODUCT",
                MicroAspect = $"MICRO_{i:D2}",
                Sentiment = "NEG"
            });
        }
        await context.DbContext.SaveChangesAsync();

        var exporter = new BiReportExportService(context.DbContext, context.DashboardService);
        var xlsxFile = await exporter.ExportAsync("xlsx", storeId: storeA);
        using var ms = new MemoryStream(xlsxFile.Content);
        using var wb = new XLWorkbook(ms);

        var ws1 = wb.Worksheet("TongQuan_KPI");
        Assert.Equal(1, (int)ws1.Cell(4, 2).GetDouble()); // TotalReviews cho Store A
        Assert.Equal(1, (int)ws1.Cell(5, 2).GetDouble()); // TodayReviews cho Store A (> 0)

        var ws2 = wb.Worksheet("MaTran_Aspect");
        Assert.Equal(18, ws2.LastRowUsed()!.RowNumber()); // 1 header + đủ 17 Micro Aspects
    }
}

