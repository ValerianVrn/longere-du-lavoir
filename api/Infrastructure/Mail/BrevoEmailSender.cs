using System.Net.Http.Json;
using Longere.Api.Services.Mail;

namespace Longere.Api.Infrastructure.Mail;

/// <summary>Sends through the Brevo transactional API (https://developers.brevo.com/reference/sendtransacemail).</summary>
public sealed class BrevoEmailSender(HttpClient http, MailOptions options) : IEmailSender
{
    public const string Endpoint = "https://api.brevo.com/v3/smtp/email";

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new
            {
                sender = new { email = options.From, name = options.FromName },
                to = new[] { new { email = message.To.Email, name = message.To.Name } },
                replyTo = message.ReplyTo is null ? null : new { email = message.ReplyTo.Email, name = message.ReplyTo.Name },
                subject = message.Subject,
                textContent = message.Text,
            }),
        };
        request.Headers.Add("api-key", options.BrevoApiKey);
        request.Headers.Add("accept", "application/json");

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            // No recipient or content in the message: personal data never goes to logs.
            throw new HttpRequestException($"Brevo refused the email ({(int)response.StatusCode}).", null, response.StatusCode);
        }
    }
}
