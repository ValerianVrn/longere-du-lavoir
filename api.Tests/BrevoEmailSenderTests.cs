using System.Net;
using System.Text.Json;
using Longere.Api.Infrastructure.Mail;
using Longere.Api.Services.Mail;

namespace Longere.Api.Tests;

public class BrevoEmailSenderTests
{
    private sealed class CaptureHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status);
        }
    }

    private static readonly MailOptions Options = new() { BrevoApiKey = "test-key", From = "resa@example.test", FromName = "La Longère" };

    [Fact]
    public async Task Posts_the_message_to_brevo_with_the_api_key()
    {
        var handler = new CaptureHandler(HttpStatusCode.Created);
        var sender = new BrevoEmailSender(new HttpClient(handler), Options);

        await sender.SendAsync(
            new EmailMessage(new EmailAddress("claire@example.test", "Claire"), "Sujet", "Texte", new EmailAddress("patron@example.test")),
            CancellationToken.None);

        Assert.Equal(BrevoEmailSender.Endpoint, handler.Request!.RequestUri!.ToString());
        Assert.Equal("test-key", handler.Request.Headers.GetValues("api-key").Single());
        using var json = JsonDocument.Parse(handler.Body!);
        var root = json.RootElement;
        Assert.Equal("resa@example.test", root.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("claire@example.test", root.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("patron@example.test", root.GetProperty("replyTo").GetProperty("email").GetString());
        Assert.Equal("Sujet", root.GetProperty("subject").GetString());
        Assert.Equal("Texte", root.GetProperty("textContent").GetString());
    }

    [Fact]
    public async Task Throws_without_personal_data_when_brevo_refuses()
    {
        var sender = new BrevoEmailSender(new HttpClient(new CaptureHandler(HttpStatusCode.Unauthorized)), Options);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            sender.SendAsync(new EmailMessage(new EmailAddress("claire@example.test"), "Sujet", "Texte"), CancellationToken.None));

        Assert.DoesNotContain("claire", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
