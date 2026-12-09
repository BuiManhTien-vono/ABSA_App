namespace HigenAbsa.Modules.Reporting.Application.DTOs;

public class DashboardKpiDto
{
    public int TotalReviews { get; set; }
    public int TodayReviews { get; set; }
    public double TodayChangePercent { get; set; }

    public double PosPercent { get; set; }
    public double NeuPercent { get; set; }
    public double NegPercent { get; set; }
    public double PosChangePercent { get; set; }

    public int TotalProducts { get; set; }
    public int ConnectedStores { get; set; }
    public int OpenTickets { get; set; }
}

public class SentimentTrendDto
{
    public string Date { get; set; } = "";
    public int PosCount { get; set; }
    public int NeuCount { get; set; }
    public int NegCount { get; set; }
    public int TotalCount { get; set; }
}

public class PlatformDistributionDto
{
    public string PlatformCode { get; set; } = "";
    public string PlatformName { get; set; } = "";
    public int ReviewCount { get; set; }
    public double Percentage { get; set; }
}

public class NegativeSpikeDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string? StoreName { get; set; }
    public int NegCount { get; set; }
    public int TotalReviews { get; set; }
    public double NegPercent { get; set; }
}

public class RecentReviewDto
{
    public Guid Id { get; set; }
    public string? CommentText { get; set; }
    public byte Rating { get; set; }
    public string? OverallSentiment { get; set; }
    public string? CustomerName { get; set; }
    public string? ProductName { get; set; }
    public string? StoreName { get; set; }
    public DateTimeOffset ReviewCreatedAt { get; set; }
}

public class AspectSummaryDto
{
    public string MacroCategory { get; set; } = "";
    public string MicroAspect { get; set; } = "";
    public int TotalMentions { get; set; }
    public int PositiveMentions { get; set; }
    public int NeutralMentions { get; set; }
    public int NegativeMentions { get; set; }
}

public class KeywordAnalyticsDto
{
    public string Keyword { get; set; } = "";
    public int OccurrenceCount { get; set; }
    public double AvgWeight { get; set; }
    public double NegativeRatio { get; set; }
    public string DominantSentiment { get; set; } = "POS";
}

