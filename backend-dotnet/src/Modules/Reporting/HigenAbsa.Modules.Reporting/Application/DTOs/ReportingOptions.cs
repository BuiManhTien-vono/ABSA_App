namespace HigenAbsa.Modules.Reporting.Application.DTOs;

public class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromEmail { get; set; } = "noreply@higen-absa.local";
    public string FromName { get; set; } = "HIGEN-ABSA BI";
    public bool UseSsl { get; set; } = true;
}

public class WeeklyDigestOptions
{
    public const string SectionName = "Reporting:WeeklyDigest";

    public bool Enabled { get; set; } = false;
    public string DayOfWeek { get; set; } = "Monday";
    public int Hour { get; set; } = 8;
    public int Minute { get; set; } = 0;
    public List<string> RecipientEmails { get; set; } = [];
}

