namespace Longere.Api.Services.Mail;

public sealed record EmailAddress(string Email, string? Name = null);

/// <summary>A plain-text transactional email.</summary>
public sealed record EmailMessage(EmailAddress To, string Subject, string Text, EmailAddress? ReplyTo = null);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}
