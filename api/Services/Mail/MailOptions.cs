namespace Longere.Api.Services.Mail;

/// <summary>Mail settings (app settings MAIL_FROM, MAIL_FROM_NAME, MERCHANT_EMAIL, BREVO_API_KEY).</summary>
public sealed class MailOptions
{
    public string? BrevoApiKey { get; init; }
    public string From { get; init; } = "no-reply@example.invalid";
    public string FromName { get; init; } = "Réservations";
    public string MerchantEmail { get; init; } = "merchant@example.invalid";
    /// <summary>Public site URL, used for links in emails.</summary>
    public string SiteUrl { get; init; } = "http://localhost:4280";
}
