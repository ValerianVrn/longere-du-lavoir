using Longere.Api.Services.Devis;
using Longere.Api.Services.Mail;
using Longere.Api.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Longere.Api.Tests;

public class DevisServiceTests
{
    private readonly FakeEmailSender mail = new();
    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));
    private readonly DevisService service;

    public DevisServiceTests()
    {
        service = new DevisService(mail, new MailOptions { MerchantEmail = "patron@example.test" }, clock);
    }

    private static DevisRequest Valid(string? website = null) => new()
    {
        Date = "2026-12-20",
        Nombre = 14,
        Message = "Repas d'anniversaire",
        Nom = "Claire Martin",
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = "fr",
        Website = website,
    };

    [Fact]
    public void Valid_request_passes()
    {
        Assert.True(service.Validate(Valid()).IsValid);
    }

    [Fact]
    public void Rejects_missing_and_out_of_range_fields()
    {
        var v = service.Validate(new DevisRequest { Date = "20/12/2026", Nombre = 0, Langue = "de" });

        Assert.False(v.IsValid);
        Assert.Equal(["date", "nombre", "message", "nom", "telephone", "email", "langue"], v.Errors.Keys);
    }

    [Fact]
    public void Rejects_a_date_in_the_past_in_paris_time()
    {
        // 23:30 UTC on 8 Dec is already 9 Dec in Paris: the 8th is past.
        clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 23, 30, 0, TimeSpan.Zero));
        var v = service.Validate(new DevisRequest
        {
            Date = "2026-12-08",
            Nombre = 10,
            Message = "x",
            Nom = "x",
            Telephone = "0600000000",
            Email = "a@b.fr",
            Langue = "fr",
        });

        Assert.Contains("date", v.Errors.Keys);
    }

    [Theory]
    [InlineData("pas-un-mail")]
    [InlineData("a@b")]
    [InlineData("Claire <claire@example.test>")]
    public void Rejects_invalid_emails(string email)
    {
        var r = Valid();
        var v = service.Validate(new DevisRequest
        {
            Date = r.Date,
            Nombre = r.Nombre,
            Message = r.Message,
            Nom = r.Nom,
            Telephone = r.Telephone,
            Email = email,
            Langue = "fr",
        });

        Assert.Equal(["email"], v.Errors.Keys);
    }

    [Fact]
    public async Task Emails_the_merchant_with_reply_to_the_customer()
    {
        var outcome = await service.SendAsync(Valid(), CancellationToken.None);

        Assert.Equal(DevisOutcome.Sent, outcome);
        var sent = Assert.Single(mail.Sent);
        Assert.Equal("patron@example.test", sent.To.Email);
        Assert.Equal("claire@example.test", sent.ReplyTo?.Email);
        Assert.Contains("14 personnes", sent.Subject);
        Assert.Contains("dimanche 20 décembre 2026", sent.Text);
        Assert.Contains("Repas d'anniversaire", sent.Text);
    }

    [Fact]
    public async Task Honeypot_requests_are_ignored()
    {
        var outcome = await service.SendAsync(Valid(website: "http://spam.example"), CancellationToken.None);

        Assert.Equal(DevisOutcome.Ignored, outcome);
        Assert.Empty(mail.Sent);
    }
}
