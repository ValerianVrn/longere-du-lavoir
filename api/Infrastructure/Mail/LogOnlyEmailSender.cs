using Longere.Api.Services.Mail;
using Microsoft.Extensions.Logging;

namespace Longere.Api.Infrastructure.Mail;

/// <summary>Used when BREVO_API_KEY is not set (local runs, demo without mail): logs the subject only, never recipients or content.</summary>
public sealed class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        logger.LogInformation("Email not sent (no BREVO_API_KEY): {Subject}", message.Subject);
        return Task.CompletedTask;
    }
}
