using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TourV.Application.Abstractions;

namespace TourV.Infrastructure.Email;

public sealed class SmtpOptions
{
    public const string Section = "Smtp";

    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "TourV <no-reply@tourv.local>";
}

/// <summary>Used when Smtp:Host is not configured (development): the email, including the OTP, goes to the log.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        logger.LogWarning("DEV EMAIL (no SMTP configured) to {To}: {Subject}\n{Body}", toEmail, subject, body);
        return Task.CompletedTask;
    }
}

public sealed class SmtpEmailSender(IOptions<SmtpOptions> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    /// <summary>
    /// SmtpClient.Timeout only covers the synchronous Send, so the async send gets its own limit,
    /// kept under the app's 30 s receive timeout so the user sees the "try again" message.
    /// </summary>
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(20);

    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl };
        if (!string.IsNullOrEmpty(o.UserName))
            client.Credentials = new NetworkCredential(o.UserName, o.Password);

        using var message = new MailMessage
        {
            From = new MailAddress(o.From), Subject = subject, Body = body,
            SubjectEncoding = Encoding.UTF8, BodyEncoding = Encoding.UTF8, // Vietnamese text
        };
        message.To.Add(toEmail);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await client.SendMailAsync(message, timeout.Token);
            logger.LogInformation("Email \"{Subject}\" sent through {Host}", subject, o.Host);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // The body holds the OTP code, so it is never logged here.
            logger.LogError(ex, "Sending email \"{Subject}\" through {Host}:{Port} failed", subject, o.Host, o.Port);
            throw;
        }
    }
}
