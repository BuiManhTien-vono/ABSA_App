using ClosedXML.Excel;
using HigenAbsa.Modules.Reporting.Application.DTOs;
using HigenAbsa.Modules.Reporting.Infrastructure;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HigenAbsa.Modules.Reporting.Application.Services;

public sealed record BiExportFileResult(byte[] Content, string ContentType, string FileName);

public interface IBiReportExportService
{
    Task<BiExportFileResult> ExportAsync(
        string format,
        DateTime? from = null,
        DateTime? to = null,
        Guid? storeId = null,
        CancellationToken ct = default);
}

/// <summary>
/// P2-RPT-02: Xuất báo cáo Quản trị BI định dạng Excel (.xlsx 4 sheet) và PDF Executive Summary (UTF-8 tiếng Việt).
/// </summary>
public sealed class BiReportExportService(
    ReportingDbContext db,
    IDashboardService dashboardService) : IBiReportExportService
{
    static BiReportExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;
    }

    public async Task<BiExportFileResult> ExportAsync(
        string format,
        DateTime? from = null,
        DateTime? to = null,
        Guid? storeId = null,
        CancellationToken ct = default)
    {
        var fmt = (format ?? "xlsx").Trim().ToLowerInvariant();
        if (fmt is not ("xlsx" or "pdf"))
            throw new ArgumentException($"Unsupported export format '{format}'. Supported formats: xlsx, pdf.");

        var snapshot = await BuildSnapshotAsync(from, to, storeId, ct);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmm");

        if (fmt == "xlsx")
        {
            var bytes = GenerateExcel(snapshot);
            return new BiExportFileResult(
                bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"higen_absa_bi_report_{stamp}.xlsx");
        }
        else
        {
            var bytes = GeneratePdf(snapshot);
            return new BiExportFileResult(
                bytes,
                "application/pdf",
                $"higen_absa_executive_summary_{stamp}.pdf");
        }
    }

    private async Task<BiReportSnapshot> BuildSnapshotAsync(
        DateTime? from, DateTime? to, Guid? storeId, CancellationToken ct)
    {
        var reviewsQuery = db.ReadReviews.AsNoTracking().AsQueryable();
        if (storeId.HasValue) reviewsQuery = reviewsQuery.Where(r => r.StoreId == storeId.Value);
        if (from.HasValue)
        {
            var fromOffset = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            reviewsQuery = reviewsQuery.Where(r => r.ReviewCreatedAt >= fromOffset);
        }
        if (to.HasValue)
        {
            var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero
                ? to.Value.Date.AddDays(1).AddTicks(-1)
                : to.Value;
            var toOffset = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            reviewsQuery = reviewsQuery.Where(r => r.ReviewCreatedAt <= toOffset);
        }

        var filteredReviews = await reviewsQuery.ToListAsync(ct);
        var reviewIds = filteredReviews.Select(r => r.Id).ToHashSet();

        // Khi không lọc theo storeId, dùng trực tiếp DashboardService để số liệu KPI khớp 100% với Dashboard
        DashboardKpiDto kpi;
        List<PlatformDistributionDto> platformDist;
        if (!storeId.HasValue)
        {
            kpi = await dashboardService.GetKpiAsync(from, to);
            platformDist = await dashboardService.GetPlatformDistributionAsync(from, to);
        }
        else
        {
            var analysesForStore = await db.ReadAnalyses.AsNoTracking()
                .Where(a => reviewIds.Contains(a.ReviewId))
                .ToListAsync(ct);

            var totalAnalyzed = analysesForStore.Count;
            var pos = analysesForStore.Count(a => a.OverallSentiment == "POS");
            var neu = analysesForStore.Count(a => a.OverallSentiment == "NEU");
            var neg = analysesForStore.Count(a => a.OverallSentiment == "NEG");

            var now = DateTimeOffset.UtcNow;
            var todayStart = new DateTimeOffset(now.Year, now.Month, now.Day, 0, 0, 0, TimeSpan.Zero);
            var yesterdayStart = todayStart.AddDays(-1);
            var todayReviews = await db.ReadReviews.AsNoTracking()
                .CountAsync(r => r.StoreId == storeId.Value && r.ReviewCreatedAt >= todayStart, ct);
            var yesterdayReviews = await db.ReadReviews.AsNoTracking()
                .CountAsync(r => r.StoreId == storeId.Value && r.ReviewCreatedAt >= yesterdayStart && r.ReviewCreatedAt < todayStart, ct);
            var todayChangePercent = yesterdayReviews > 0
                ? Math.Round(100.0 * (todayReviews - yesterdayReviews) / yesterdayReviews, 1)
                : todayReviews > 0 ? 100.0 : 0;

            kpi = new DashboardKpiDto
            {
                TotalReviews = filteredReviews.Count,
                TodayReviews = todayReviews,
                TodayChangePercent = todayChangePercent,
                PosPercent = totalAnalyzed > 0 ? Math.Round(100.0 * pos / totalAnalyzed, 1) : 0,
                NeuPercent = totalAnalyzed > 0 ? Math.Round(100.0 * neu / totalAnalyzed, 1) : 0,
                NegPercent = totalAnalyzed > 0 ? Math.Round(100.0 * neg / totalAnalyzed, 1) : 0,
                TotalProducts = await db.ReadProducts.AsNoTracking().CountAsync(p => p.StoreId == storeId.Value, ct),
                ConnectedStores = await db.ReadStores.AsNoTracking().CountAsync(s => s.Id == storeId.Value && s.Status == "CONNECTED", ct),
                OpenTickets = await db.ReadTickets.AsNoTracking().CountAsync(t => t.StoreId == storeId.Value && (t.Status == "OPEN" || t.Status == "IN_PROGRESS"), ct)
            };

            var stores = await db.ReadStores.AsNoTracking().Where(s => s.Id == storeId.Value).ToListAsync(ct);
            var platforms = await db.ReadPlatforms.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p, ct);
            var sObj = stores.FirstOrDefault();
            if (sObj != null && platforms.TryGetValue(sObj.PlatformId, out var plat))
            {
                platformDist = [new PlatformDistributionDto
                {
                    PlatformCode = plat.Code,
                    PlatformName = plat.Name,
                    ReviewCount = filteredReviews.Count,
                    Percentage = filteredReviews.Count > 0 ? 100.0 : 0
                }];
            }
            else
            {
                platformDist = [];
            }
        }

        // Điểm hài lòng theo sàn (Satisfaction % POS + avg rating)
        var platformRatings = await (
            from r in db.ReadReviews.AsNoTracking()
            join s in db.ReadStores.AsNoTracking() on r.StoreId equals (Guid?)s.Id
            join p in db.ReadPlatforms.AsNoTracking() on s.PlatformId equals p.Id
            where (!storeId.HasValue || r.StoreId == storeId.Value)
            select new { p.Code, p.Name, r.Rating, r.Id, r.ReviewCreatedAt })
            .ToListAsync(ct);

        if (from.HasValue)
        {
            var fromOff = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            platformRatings = platformRatings.Where(x => x.ReviewCreatedAt >= fromOff).ToList();
        }
        if (to.HasValue)
        {
            var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero
                ? to.Value.Date.AddDays(1).AddTicks(-1)
                : to.Value;
            var toOff = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            platformRatings = platformRatings.Where(x => x.ReviewCreatedAt <= toOff).ToList();
        }

        var platformAvgRating = platformRatings
            .GroupBy(x => x.Code)
            .ToDictionary(g => g.Key, g => Math.Round(g.Average(i => (double)i.Rating), 2));

        // Sheet 2: Ma trận 5 Macro / 17 Micro Aspect (đủ 17 Micro Aspect, có lọc storeId/from/to)
        var aspects = await dashboardService.GetAspectSummaryAsync(storeId, maxItems: null, dateFrom: from, dateTo: to);

        // Sheet 3: Top sản phẩm bị phàn nàn & từ khóa lỗi nổi bật (áp dụng đúng storeId, from, to)
        List<NegativeSpikeDto> complainedProducts;
        if (!storeId.HasValue && !from.HasValue && !to.HasValue)
        {
            complainedProducts = await dashboardService.GetNegativeSpikesAsync(30);
        }
        else
        {
            var spikeQuery =
                from a in db.ReadAnalyses.AsNoTracking()
                join r in db.ReadReviews.AsNoTracking() on a.ReviewId equals r.Id
                join p in db.ReadProducts.AsNoTracking() on r.ProductId equals p.Id
                join s in db.ReadStores.AsNoTracking() on r.StoreId equals (Guid?)s.Id
                where (a.OverallSentiment == "NEG" || a.OverallSentiment == "MIXED")
                      && r.ProductId != null
                      && (!storeId.HasValue || r.StoreId == storeId.Value)
                select new { p.Id, p.Name, s.StoreName, r.ReviewCreatedAt };

            if (from.HasValue)
            {
                var fromOff = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
                spikeQuery = spikeQuery.Where(x => x.ReviewCreatedAt >= fromOff);
            }
            if (to.HasValue)
            {
                var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1).AddTicks(-1) : to.Value;
                var toOff = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
                spikeQuery = spikeQuery.Where(x => x.ReviewCreatedAt <= toOff);
            }

            var groupedNeg = await spikeQuery
                .GroupBy(x => new { x.Id, x.Name, x.StoreName })
                .Select(g => new { ProductId = g.Key.Id, ProductName = g.Key.Name, g.Key.StoreName, NegCount = g.Count() })
                .OrderByDescending(x => x.NegCount)
                .Take(10)
                .ToListAsync(ct);

            var topProductIds = groupedNeg.Select(x => (Guid?)x.ProductId).Distinct().ToList();
            var totalQuery = db.ReadReviews.AsNoTracking().Where(r => r.ProductId != null && topProductIds.Contains(r.ProductId));
            if (storeId.HasValue) totalQuery = totalQuery.Where(r => r.StoreId == storeId.Value);
            if (from.HasValue)
            {
                var fromOff = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
                totalQuery = totalQuery.Where(r => r.ReviewCreatedAt >= fromOff);
            }
            if (to.HasValue)
            {
                var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1).AddTicks(-1) : to.Value;
                var toOff = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
                totalQuery = totalQuery.Where(r => r.ReviewCreatedAt <= toOff);
            }

            var totalsByProduct = await totalQuery
                .GroupBy(r => r.ProductId!.Value)
                .Select(g => new { ProductId = g.Key, Total = g.Count() })
                .ToDictionaryAsync(x => x.ProductId, x => x.Total, ct);

            complainedProducts = groupedNeg.Select(x =>
            {
                var total = totalsByProduct.GetValueOrDefault(x.ProductId, 0);
                return new NegativeSpikeDto
                {
                    ProductId = x.ProductId,
                    ProductName = x.ProductName,
                    StoreName = x.StoreName,
                    NegCount = x.NegCount,
                    TotalReviews = total,
                    NegPercent = total > 0 ? Math.Round(100.0 * x.NegCount / total, 1) : 0
                };
            }).ToList();
        }
        var topNegKeywords = await dashboardService.GetKeywordAnalyticsAsync(storeId, null, from, to, "NEG", 20);

        // Sheet 4: Danh sách Ticket CSKH & tỷ lệ đạt chuẩn SLA
        var ticketQuery = db.ReadTickets.AsNoTracking().AsQueryable();
        if (storeId.HasValue) ticketQuery = ticketQuery.Where(t => t.StoreId == storeId.Value);
        if (from.HasValue)
        {
            var fromOff = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            ticketQuery = ticketQuery.Where(t => t.CreatedAt >= fromOff);
        }
        if (to.HasValue)
        {
            var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1).AddTicks(-1) : to.Value;
            var toOff = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            ticketQuery = ticketQuery.Where(t => t.CreatedAt <= toOff);
        }
        var tickets = await ticketQuery.OrderByDescending(t => t.CreatedAt).Take(500).ToListAsync(ct);
        int breachedCount = tickets.Count(t => t.IsSlaBreached);
        double slaComplianceRate = tickets.Count > 0
            ? Math.Round(100.0 * (tickets.Count - breachedCount) / tickets.Count, 1)
            : 100.0;

        // Khuyến nghị AI nổi bật cho PDF (áp dụng đúng storeId, from, to)
        var recQuery =
            from a in db.ReadAnalyses.AsNoTracking()
            join rv in db.ReadReviews.AsNoTracking() on a.ReviewId equals rv.Id
            where !string.IsNullOrEmpty(a.BusinessRecommendation)
                  && (a.OverallSentiment == "NEG" || a.OverallSentiment == "MIXED")
                  && (!storeId.HasValue || rv.StoreId == storeId.Value)
            select new { a.BusinessRecommendation, a.ProcessedAt, rv.ReviewCreatedAt };

        if (from.HasValue)
        {
            var fromOff = new DateTimeOffset(DateTime.SpecifyKind(from.Value, DateTimeKind.Utc));
            recQuery = recQuery.Where(x => x.ReviewCreatedAt >= fromOff);
        }
        if (to.HasValue)
        {
            var effectiveTo = to.Value.TimeOfDay == TimeSpan.Zero ? to.Value.Date.AddDays(1).AddTicks(-1) : to.Value;
            var toOff = new DateTimeOffset(DateTime.SpecifyKind(effectiveTo, DateTimeKind.Utc));
            recQuery = recQuery.Where(x => x.ReviewCreatedAt <= toOff);
        }

        var recommendations = await recQuery
            .OrderByDescending(x => x.ProcessedAt)
            .Select(x => x.BusinessRecommendation!)
            .Distinct()
            .Take(6)
            .ToListAsync(ct);

        return new BiReportSnapshot(
            From: from,
            To: to,
            StoreId: storeId,
            Kpi: kpi,
            PlatformDist: platformDist,
            PlatformAvgRating: platformAvgRating,
            Aspects: aspects,
            ComplainedProducts: complainedProducts,
            TopNegKeywords: topNegKeywords,
            Tickets: tickets,
            SlaComplianceRate: slaComplianceRate,
            BreachedCount: breachedCount,
            AiRecommendations: recommendations);
    }

    private static byte[] GenerateExcel(BiReportSnapshot data)
    {
        using var wb = new XLWorkbook();

        // Sheet 1: Tổng quan KPI & điểm hài lòng theo sàn
        var ws1 = wb.Worksheets.Add("TongQuan_KPI");
        ws1.Cell(1, 1).Value = "BÁO CÁO TỔNG QUAN KPI & ĐIỂM HÀI LÒNG THEO SÀN (HIGEN-ABSA)";
        ws1.Cell(1, 1).Style.Font.Bold = true;
        ws1.Cell(1, 1).Style.Font.FontSize = 13;

        var kpiRows = new (string Label, object Value)[]
        {
            ("Tổng đánh giá", data.Kpi.TotalReviews),
            ("Đánh giá hôm nay", data.Kpi.TodayReviews),
            ("Tỷ lệ Tích cực (%)", data.Kpi.PosPercent),
            ("Tỷ lệ Trung tính (%)", data.Kpi.NeuPercent),
            ("Tỷ lệ Tiêu cực (%)", data.Kpi.NegPercent),
            ("Tổng sản phẩm", data.Kpi.TotalProducts),
            ("Gian hàng đang kết nối", data.Kpi.ConnectedStores),
            ("Ticket đang mở", data.Kpi.OpenTickets),
            ("Tỷ lệ đạt chuẩn SLA (%)", data.SlaComplianceRate)
        };

        ws1.Cell(3, 1).Value = "Chỉ số KPI";
        ws1.Cell(3, 2).Value = "Giá trị";
        ws1.Range(3, 1, 3, 2).Style.Font.Bold = true;

        int r = 4;
        foreach (var (label, val) in kpiRows)
        {
            ws1.Cell(r, 1).Value = label;
            ws1.Cell(r, 2).Value = XLCellValue.FromObject(val);
            r++;
        }

        r += 1;
        ws1.Cell(r, 1).Value = "Mã sàn";
        ws1.Cell(r, 2).Value = "Tên sàn";
        ws1.Cell(r, 3).Value = "Số đánh giá";
        ws1.Cell(r, 4).Value = "Tỷ trọng (%)";
        ws1.Cell(r, 5).Value = "Điểm hài lòng TB (Sao)";
        ws1.Range(r, 1, r, 5).Style.Font.Bold = true;
        r++;

        foreach (var p in data.PlatformDist)
        {
            ws1.Cell(r, 1).Value = p.PlatformCode;
            ws1.Cell(r, 2).Value = p.PlatformName;
            ws1.Cell(r, 3).Value = p.ReviewCount;
            ws1.Cell(r, 4).Value = p.Percentage;
            ws1.Cell(r, 5).Value = data.PlatformAvgRating.GetValueOrDefault(p.PlatformCode, 0);
            r++;
        }
        TryAdjustColumnsToContents(ws1);

        // Sheet 2: Ma trận 5 Macro / 17 Micro Aspect theo POS/NEU/NEG
        var ws2 = wb.Worksheets.Add("MaTran_Aspect");
        ws2.Cell(1, 1).Value = "Nhóm Macro";
        ws2.Cell(1, 2).Value = "Khía cạnh Micro";
        ws2.Cell(1, 3).Value = "Tổng lượt nhắc";
        ws2.Cell(1, 4).Value = "Tích cực (POS)";
        ws2.Cell(1, 5).Value = "Trung tính (NEU)";
        ws2.Cell(1, 6).Value = "Tiêu cực (NEG)";
        ws2.Range(1, 1, 1, 6).Style.Font.Bold = true;

        int r2 = 2;
        foreach (var a in data.Aspects)
        {
            ws2.Cell(r2, 1).Value = a.MacroCategory;
            ws2.Cell(r2, 2).Value = a.MicroAspect;
            ws2.Cell(r2, 3).Value = a.TotalMentions;
            ws2.Cell(r2, 4).Value = a.PositiveMentions;
            ws2.Cell(r2, 5).Value = a.NeutralMentions;
            ws2.Cell(r2, 6).Value = a.NegativeMentions;
            r2++;
        }
        TryAdjustColumnsToContents(ws2);

        // Sheet 3: Top sản phẩm bị phàn nàn & từ khóa lỗi nổi bật
        var ws3 = wb.Worksheets.Add("SanPham_TuKhoaLoi");
        ws3.Cell(1, 1).Value = "TOP SẢN PHẨM BỊ PHÀN NÀN";
        ws3.Cell(1, 1).Style.Font.Bold = true;
        ws3.Cell(2, 1).Value = "Sản phẩm";
        ws3.Cell(2, 2).Value = "Gian hàng";
        ws3.Cell(2, 3).Value = "Số đánh giá NEG";
        ws3.Cell(2, 4).Value = "Tổng đánh giá";
        ws3.Cell(2, 5).Value = "Tỷ lệ NEG (%)";
        ws3.Range(2, 1, 2, 5).Style.Font.Bold = true;

        int r3 = 3;
        foreach (var sp in data.ComplainedProducts)
        {
            ws3.Cell(r3, 1).Value = sp.ProductName;
            ws3.Cell(r3, 2).Value = sp.StoreName ?? "";
            ws3.Cell(r3, 3).Value = sp.NegCount;
            ws3.Cell(r3, 4).Value = sp.TotalReviews;
            ws3.Cell(r3, 5).Value = sp.NegPercent;
            r3++;
        }

        r3 += 1;
        ws3.Cell(r3, 1).Value = "TỪ KHÓA LỖI NỔI BẬT";
        ws3.Cell(r3, 1).Style.Font.Bold = true;
        r3++;
        ws3.Cell(r3, 1).Value = "Từ khóa";
        ws3.Cell(r3, 2).Value = "Số lần xuất hiện";
        ws3.Cell(r3, 3).Value = "Trọng số TB";
        ws3.Cell(r3, 4).Value = "Tỷ lệ tiêu cực";
        ws3.Cell(r3, 5).Value = "Cảm xúc chủ đạo";
        ws3.Range(r3, 1, r3, 5).Style.Font.Bold = true;
        r3++;

        foreach (var kw in data.TopNegKeywords)
        {
            ws3.Cell(r3, 1).Value = kw.Keyword;
            ws3.Cell(r3, 2).Value = kw.OccurrenceCount;
            ws3.Cell(r3, 3).Value = kw.AvgWeight;
            ws3.Cell(r3, 4).Value = kw.NegativeRatio;
            ws3.Cell(r3, 5).Value = kw.DominantSentiment;
            r3++;
        }
        TryAdjustColumnsToContents(ws3);

        // Sheet 4: Danh sách Ticket CSKH & tỷ lệ đạt chuẩn SLA
        var ws4 = wb.Worksheets.Add("Ticket_SLA");
        ws4.Cell(1, 1).Value = "Tỷ lệ đạt chuẩn SLA (%)";
        ws4.Cell(1, 2).Value = data.SlaComplianceRate;
        ws4.Cell(1, 3).Value = "Số Ticket vi phạm SLA";
        ws4.Cell(1, 4).Value = data.BreachedCount;
        ws4.Range(1, 1, 1, 4).Style.Font.Bold = true;

        ws4.Cell(3, 1).Value = "Mã Ticket";
        ws4.Cell(3, 2).Value = "Tiêu đề";
        ws4.Cell(3, 3).Value = "Khách hàng";
        ws4.Cell(3, 4).Value = "Ưu tiên";
        ws4.Cell(3, 5).Value = "Trạng thái";
        ws4.Cell(3, 6).Value = "Hạn SLA";
        ws4.Cell(3, 7).Value = "Vi phạm SLA";
        ws4.Range(3, 1, 3, 7).Style.Font.Bold = true;

        int r4 = 4;
        foreach (var t in data.Tickets)
        {
            ws4.Cell(r4, 1).Value = t.Id.ToString();
            ws4.Cell(r4, 2).Value = t.Title;
            ws4.Cell(r4, 3).Value = t.CustomerName ?? "";
            ws4.Cell(r4, 4).Value = t.Priority;
            ws4.Cell(r4, 5).Value = t.Status;
            ws4.Cell(r4, 6).Value = t.DueAt?.ToString("yyyy-MM-dd HH:mm") ?? "";
            ws4.Cell(r4, 7).Value = t.IsSlaBreached ? "VI PHẠM" : "ĐẠT SLA";
            r4++;
        }
        TryAdjustColumnsToContents(ws4);

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void TryAdjustColumnsToContents(IXLWorksheet ws)
    {
        try
        {
            ws.Columns().AdjustToContents();
        }
        catch
        {
            ws.Columns().Width = 22;
        }
    }

    private static byte[] GeneratePdf(BiReportSnapshot data)
    {
        var fontFamily = OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans";
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily(fontFamily));

                page.Header().Column(col =>
                {
                    col.Item().Text("HIGEN-ABSA — BÁO CÁO TÓM TẮT ĐIỀU HÀNH (EXECUTIVE SUMMARY)")
                        .FontSize(14).Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().Text($"Ngày xuất: {DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)):dd/MM/yyyy HH:mm} (UTC+7)")
                        .FontSize(9).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(4).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text("1. Tổng quan KPI & SLA").FontSize(12).Bold();
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.RelativeColumn();
                            c.RelativeColumn();
                        });
                        table.Cell().Border(0.5f).Padding(5).Text($"Tổng đánh giá: {data.Kpi.TotalReviews}").SemiBold();
                        table.Cell().Border(0.5f).Padding(5).Text($"Tích cực: {data.Kpi.PosPercent}%").FontColor(Colors.Green.Darken2);
                        table.Cell().Border(0.5f).Padding(5).Text($"Tiêu cực: {data.Kpi.NegPercent}%").FontColor(Colors.Red.Darken2);
                        table.Cell().Border(0.5f).Padding(5).Text($"Đạt SLA: {data.SlaComplianceRate}%").SemiBold();
                    });

                    col.Item().Text("2. Top Từ khóa phàn nàn nổi bật").FontSize(12).Bold();
                    if (data.TopNegKeywords.Count == 0)
                    {
                        col.Item().Text("Chưa ghi nhận từ khóa phàn nàn nổi bật trong kỳ báo cáo.").Italic();
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(3);
                                c.RelativeColumn(1);
                                c.RelativeColumn(1);
                            });
                            table.Header(h =>
                            {
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Từ khóa").Bold();
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Tần suất").Bold();
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Trọng số").Bold();
                            });
                            foreach (var kw in data.TopNegKeywords.Take(10))
                            {
                                table.Cell().BorderBottom(0.5f).Padding(4).Text(kw.Keyword);
                                table.Cell().BorderBottom(0.5f).Padding(4).Text(kw.OccurrenceCount.ToString());
                                table.Cell().BorderBottom(0.5f).Padding(4).Text(kw.AvgWeight.ToString("0.00"));
                            }
                        });
                    }

                    col.Item().Text("3. Khuyến nghị hành động từ AI").FontSize(12).Bold();
                    if (data.AiRecommendations.Count == 0)
                    {
                        col.Item().Text("Tiếp tục duy trì chất lượng đóng gói và tốc độ phản hồi CSKH.").Italic();
                    }
                    else
                    {
                        foreach (var rec in data.AiRecommendations)
                        {
                            col.Item().Text($"• {rec}");
                        }
                    }
                });

                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("HIGEN-ABSA Enterprise BI • Trang ");
                    t.CurrentPageNumber();
                });
            });
        });

        return doc.GeneratePdf();
    }

    private sealed record BiReportSnapshot(
        DateTime? From,
        DateTime? To,
        Guid? StoreId,
        DashboardKpiDto Kpi,
        List<PlatformDistributionDto> PlatformDist,
        Dictionary<string, double> PlatformAvgRating,
        List<AspectSummaryDto> Aspects,
        List<NegativeSpikeDto> ComplainedProducts,
        List<KeywordAnalyticsDto> TopNegKeywords,
        List<ReadTicket> Tickets,
        double SlaComplianceRate,
        int BreachedCount,
        List<string> AiRecommendations);
}

