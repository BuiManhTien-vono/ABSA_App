using HigenAbsa.Modules.Reporting.Application.DTOs;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace HigenAbsa.Modules.Reporting.Application.Services;

public sealed record EmailAttachment(string FileName, string ContentType, byte[] Content);

public interface IEmailSender
{
    Task SendAsync(
        IEnumerable<string> toEmails,
        string subject,
        string htmlBody,
        IEnumerable<EmailAttachment>? attachments = null,
        CancellationToken ct = default);
}

public sealed class SmtpEmailSender(
    SmtpOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(
        IEnumerable<string> toEmails,
        string subject,
        string htmlBody,
        IEnumerable<EmailAttachment>? attachments = null,
        CancellationToken ct = default)
    {
        var recipients = toEmails
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => e.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recipients.Count == 0 || string.IsNullOrWhiteSpace(options.Host))
        {
            logger.LogInformation("SMTP host not configured or no recipients; skipping email send ({Subject}).", subject);
            return;
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(options.FromName, options.FromEmail));
        foreach (var email in recipients)
        {
            message.To.Add(MailboxAddress.Parse(email));
        }
        message.Subject = subject;

        var builder = new BodyBuilder { HtmlBody = htmlBody };
        if (attachments != null)
        {
            foreach (var att in attachments)
            {
                builder.Attachments.Add(att.FileName, att.Content, ContentType.Parse(att.ContentType));
            }
        }
        message.Body = builder.ToMessageBody();

        using var client = new SmtpClient();
        var secureSocket = options.UseSsl ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.None;
        await client.ConnectAsync(options.Host, options.Port, secureSocket, ct);

        if (!string.IsNullOrWhiteSpace(options.Username))
        {
            await client.AuthenticateAsync(options.Username, options.Password, ct);
        }

        await client.SendAsync(message, ct);
        await client.DisconnectAsync(true, ct);
        logger.LogInformation("Sent email '{Subject}' to {Count} recipient(s).", subject, recipients.Count);
    }
}

