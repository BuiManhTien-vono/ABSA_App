using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Inference.Application.Core;
using HigenAbsa.Modules.Inference.Application.DTOs;
using HigenAbsa.Modules.Inference.Application.Services;
using HigenAbsa.Modules.Inference.Infrastructure;

namespace HigenAbsa.UnitTests.Modules.Inference.Services;

/// <summary>
/// Bộ kiểm thử chuyên biệt xác minh giải pháp khắc phục HC-03 (Mất cân bằng nhãn NEU &amp; NEG yếu):
/// - Cân bằng ngưỡng chọn cảm xúc (PickBalancedSentiment &amp; PickBalancedOverall)
/// - Mở rộng DomainOverrides cho lớp NEG yếu, NEU và Spam nhận xu
/// - Luồng Human-in-the-Loop LabelFeedback &amp; Export JSONL cho tái huấn luyện ViSoBERT v9
/// </summary>
public class ImbalancedLabelHandlingTests
{
    private static LabelConfig BuildSampleConfig() => new()
    {
        Macros = ["PRODUCT", "SHIPPING", "SERVICE", "PRICE", "OTHERS"],
        Micros = ["Performance_Functionality", "Spam_Noise", "AfterSales_Complaint"],
        Sentiments = ["POS", "NEG", "NEU"],
        MicroSentiments =
        [
            "Performance_Functionality__POS",
            "Performance_Functionality__NEG",
            "Performance_Functionality__NEU",
            "Spam_Noise__POS",
            "Spam_Noise__NEG",
            "Spam_Noise__NEU",
            "AfterSales_Complaint__POS",
            "AfterSales_Complaint__NEG",
            "AfterSales_Complaint__NEU",
        ],
        Overalls = ["POS", "NEG", "NEU", "MIXED"]
    };

    [Fact]
    public void PickBalancedSentiment_NegativeBeatsThresholdWithHigherNormalizedMargin_SelectsNeg()
    {
        var cfg = BuildSampleConfig();
        // POS=0.70 (ngưỡng 0.65 -> margin chuẩn hóa 0.143), NEG=0.74 (ngưỡng 0.62 -> margin chuẩn hóa 0.316)
        float[] scores     = [0.70f, 0.74f, 0.10f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f];
        float[] thresholds = [0.65f, 0.62f, 0.48f, 0.85f, 0.75f, 0.42f, 0.62f, 0.60f, 0.48f];

        var picked = InferenceService.PickBalancedSentiment("Performance_Functionality", scores, thresholds, cfg);

        Assert.Equal("NEG", picked.Sentiment);
        Assert.True(picked.Passed);
    }

    [Fact]
    public void PickBalancedSentiment_AmbiguousLowPosAndNeg_FallsBackToNeutralInsteadOfForcingPos()
    {
        var cfg = BuildSampleConfig();
        // Cả POS và NEG đều thấp (<0.55) và sát nhau -> phải chọn NEU thay vì thiên vị POS
        float[] scores     = [0.42f, 0.38f, 0.34f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f];
        float[] thresholds = [0.65f, 0.62f, 0.48f, 0.85f, 0.75f, 0.42f, 0.62f, 0.60f, 0.48f];

        var picked = InferenceService.PickBalancedSentiment("Performance_Functionality", scores, thresholds, cfg);

        Assert.Equal("NEU", picked.Sentiment);
    }

    [Fact]
    public void PickBalancedSentiment_SpamNoise_NeverOutputsPositive()
    {
        var cfg = BuildSampleConfig();
        float[] scores     = [0.1f, 0.1f, 0.1f, 0.60f, 0.10f, 0.45f, 0.1f, 0.1f, 0.1f];
        float[] thresholds = [0.65f, 0.62f, 0.48f, 0.85f, 0.75f, 0.42f, 0.62f, 0.60f, 0.48f];

        var picked = InferenceService.PickBalancedSentiment("Spam_Noise", scores, thresholds, cfg);

        Assert.Equal("NEU", picked.Sentiment);
    }

    [Fact]
    public void PickBalancedOverall_CompetingPosAndNeg_SelectsMixedAndLowScoresSelectNeu()
    {
        string[] labels = ["POS", "NEG", "NEU", "MIXED"];

        var mixed = InferenceService.PickBalancedOverall([0.41f, 0.37f, 0.12f, 0.10f], labels);
        Assert.Equal("MIXED", mixed.Label);

        var neutral = InferenceService.PickBalancedOverall([0.36f, 0.32f, 0.28f, 0.04f], labels);
        Assert.Equal("NEU", neutral.Label);
    }

    [Fact]
    public void DomainOverrides_WeakNegAndSpamClasses_AreDetectedAccurately()
    {
        const string text =
            "Máy mới dùng đã hỏng không lên nguồn, nhựa mỏng ọp ẹp, shop giao sai màu và từ chối bảo hành, shipper thái độ cọc.";
        var overrides = DomainOverrides.DetectDomainOverrides(text);

        Assert.Contains(overrides, o => o.Micro == "Performance_Functionality" && o.Sentiment == "NEG");
        Assert.Contains(overrides, o => o.Micro == "Material_BuildQuality" && o.Sentiment == "NEG");
        Assert.Contains(overrides, o => o.Micro == "Appearance_Design" && o.Sentiment == "NEG");
        Assert.Contains(overrides, o => o.Micro == "AfterSales_Complaint" && o.Sentiment == "NEG");
        Assert.Contains(overrides, o => o.Micro == "Courier_Attitude" && o.Sentiment == "NEG");

        var spamOverrides = DomainOverrides.DetectDomainOverrides("Hình ảnh chỉ mang tính chất nhận xu thôi ạ.");
        Assert.Contains(spamOverrides, o => o.Micro == "Spam_Noise" && o.Sentiment == "NEU");
    }

    [Fact]
    public void DomainOverrides_NeutralAspectCues_DetectNeutralSentimentsAcrossAspects()
    {
        const string text =
            "Sản phẩm dùng tạm ổn, chất liệu bình thường, đóng gói đơn giản, giao hàng đúng dự kiến, ổn trong tầm giá.";
        var overrides = DomainOverrides.DetectDomainOverrides(text);

        Assert.Contains(overrides, o => o.Micro == "Performance_Functionality" && o.Sentiment == "NEU");
        Assert.Contains(overrides, o => o.Micro == "Material_BuildQuality" && o.Sentiment == "NEU");
        Assert.Contains(overrides, o => o.Micro == "External_Packaging" && o.Sentiment == "NEU");
        Assert.Contains(overrides, o => o.Micro == "Delivery_Speed" && o.Sentiment == "NEU");
        Assert.Contains(overrides, o => o.Micro == "Price_Performance_Ratio" && o.Sentiment == "NEU");
    }

    [Fact]
    public async Task LabelFeedbackService_SubmitStatsAndExportJsonl_WorksEndToEnd()
    {
        var options = new DbContextOptionsBuilder<InferenceDbContext>()
            .UseInMemoryDatabase($"HigenLabelFeedbackTest_{Guid.NewGuid()}")
            .Options;

        await using var db = new InferenceDbContext(options);
        var service = new LabelFeedbackService(db);

        var created = await service.SubmitFeedbackAsync(new SubmitLabelFeedbackRequest
        {
            ReviewText = "Sản phẩm dùng tạm ổn, không quá xuất sắc nhưng chấp nhận được.",
            PredictedOverall = "POS",
            CorrectedOverall = "NEU",
            Aspects =
            [
                new CorrectedAspectItem { Micro = "Performance_Functionality", Sentiment = "NEU" }
            ],
            Notes = "Sửa nhãn POS -> NEU cho tập train v9"
        }, Guid.NewGuid());

        Assert.Equal("NEU", created.CorrectedOverall);
        Assert.Single(created.Aspects);
        Assert.Equal("PRODUCT", created.Aspects[0].Macro); // Tự suy diễn Macro từ Taxonomy

        var stats = await service.GetFeedbackStatsAsync();
        Assert.Equal(1, stats.TotalSamples);
        Assert.Equal(1, stats.PendingExportCount);
        Assert.Equal(1, stats.ByOverall["NEU"]);
        Assert.Equal(1, stats.ByMicroSentiment["Performance_Functionality__NEU"]);

        var jsonl = await service.ExportTrainingJsonlAsync(onlyUnexported: true, markExported: true);
        Assert.False(string.IsNullOrWhiteSpace(jsonl));

        using var doc = JsonDocument.Parse(jsonl.Trim());
        Assert.Equal("NEU", doc.RootElement.GetProperty("overall").GetString());
        Assert.Equal("human_feedback", doc.RootElement.GetProperty("source").GetString());

        var statsAfterExport = await service.GetFeedbackStatsAsync();
        Assert.Equal(0, statsAfterExport.PendingExportCount);
    }
}
