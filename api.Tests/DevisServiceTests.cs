using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Devis;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public class DevisServiceTests
{
    // Tuesday 8 Dec 2026, 11:00 in Paris.
    private readonly TestApp app = new(utcNow: new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

    private DevisService Service => app.Devis;

    private static DevisRequest Valid(string? website = null, string date = "2026-12-20", string nom = "Claire Martin") => new()
    {
        Date = date,
        Nombre = 14,
        Message = "Repas d'anniversaire",
        Nom = nom,
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = "fr",
        Website = website,
    };

    private Task<IReadOnlyList<Booking>> Stored() => app.Bookings.ListByTypeAsync(BookingType.Devis, CancellationToken.None);

    [Fact]
    public void Valid_request_passes()
    {
        Assert.True(Service.Validate(Valid()).IsValid);
    }

    [Fact]
    public void Rejects_missing_and_out_of_range_fields()
    {
        var v = Service.Validate(new DevisRequest { Date = "20/12/2026", Nombre = 0, Langue = "de" });

        Assert.False(v.IsValid);
        Assert.Equal(["date", "nombre", "message", "nom", "telephone", "email", "langue"], v.Errors.Keys);
    }

    [Fact]
    public void Rejects_a_date_in_the_past_in_paris_time()
    {
        // 23:30 UTC on 8 Dec is already 9 Dec in Paris: the 8th is past.
        app.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 23, 30, 0, TimeSpan.Zero));
        var v = Service.Validate(Valid(date: "2026-12-08"));

        Assert.Contains("date", v.Errors.Keys);
    }

    [Theory]
    [InlineData("pas-un-mail")]
    [InlineData("a@b")]
    [InlineData("Claire <claire@example.test>")]
    public void Rejects_invalid_emails(string email)
    {
        var r = Valid();
        var v = Service.Validate(new DevisRequest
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
    public async Task Emails_the_merchant_with_reply_to_the_customer_and_the_admin_link()
    {
        var outcome = await Service.SendAsync(Valid(), CancellationToken.None);

        Assert.Equal(DevisOutcome.Sent, outcome);
        var sent = Assert.Single(app.Mail.Sent);
        Assert.Equal("patron@example.test", sent.To.Email);
        Assert.Equal("claire@example.test", sent.ReplyTo?.Email);
        Assert.Contains("14 personnes", sent.Subject);
        Assert.Contains("dimanche 20 décembre 2026", sent.Text);
        Assert.Contains("Repas d'anniversaire", sent.Text);
        Assert.Contains("https://site.example/admin", sent.Text);
    }

    [Fact]
    public async Task Stores_a_new_quote_request_kept_90_days_after_the_date()
    {
        await Service.SendAsync(Valid(), CancellationToken.None);

        var d = Assert.Single(await Stored());
        Assert.Equal("demo", d.TenantId);
        Assert.StartsWith("dev_", d.Id);
        Assert.Equal(BookingStatus.Nouvelle, d.Statut);
        Assert.Equal(14, d.Quantite);
        Assert.Equal("Repas d'anniversaire", d.Note);
        Assert.Equal("Claire Martin", d.Client.Nom);
        Assert.Equal(new DateOnly(2026, 12, 20), DateOnly.FromDateTime(ParisTime.ToParis(d.Debut)));
        var purgeAt = app.Clock.GetUtcNow().AddSeconds(d.Ttl);
        Assert.Equal(ParisTime.ToUtc(new DateOnly(2026, 12, 21), TimeOnly.MinValue).AddDays(90), purgeAt);
    }

    [Fact]
    public async Task Honeypot_requests_are_ignored()
    {
        var outcome = await Service.SendAsync(Valid(website: "http://spam.example"), CancellationToken.None);

        Assert.Equal(DevisOutcome.Ignored, outcome);
        Assert.Empty(app.Mail.Sent);
        Assert.Empty(await Stored());
    }

    [Fact]
    public async Task Admin_lists_new_requests_first_and_marks_them_done_without_mailing_the_customer()
    {
        await Service.SendAsync(Valid(date: "2026-12-24", nom: "Plus tard"), CancellationToken.None);
        await Service.SendAsync(Valid(date: "2026-12-20", nom: "Bientôt"), CancellationToken.None);
        await Service.SendAsync(Valid(date: "2026-12-15", nom: "Traitée"), CancellationToken.None);
        var done = (await Stored()).Single(d => d.Client.Nom == "Traitée");
        app.Mail.Sent.Clear();

        var changed = await app.Admin.ChangeStatusAsync(done.Id, BookingStatus.Traitee, "admin:patron", CancellationToken.None);

        Assert.IsType<StatusChangeResult.Changed>(changed);
        Assert.Empty(app.Mail.Sent);
        var list = await app.Admin.QuotesAsync(CancellationToken.None);
        Assert.Equal(["Bientôt", "Plus tard", "Traitée"], list.Select(q => q.Nom));
        Assert.Equal(2, list.Count(q => q.Statut == BookingStatus.Nouvelle));
        var first = list[0];
        Assert.Equal("2026-12-20", first.Date);
        Assert.Equal(14, first.Nombre);
        Assert.Equal("claire@example.test", first.Email);
        Assert.Equal("Repas d'anniversaire", first.Message);

        // Done is final, and a quote request is not a booking.
        Assert.IsType<StatusChangeResult.InvalidTransition>(await app.Admin.ChangeStatusAsync(done.Id, BookingStatus.Traitee, "admin", CancellationToken.None));
        Assert.IsType<StatusChangeResult.InvalidTransition>(await app.Admin.ChangeStatusAsync(first.Id, BookingStatus.Confirmee, "admin", CancellationToken.None));
        Assert.Empty((await app.Admin.DayAsync(new DateOnly(2026, 12, 20), CancellationToken.None)).Demandes);
    }

    [Fact]
    public async Task Message_is_erased_the_day_after_the_requested_date()
    {
        await Service.SendAsync(Valid(), CancellationToken.None);

        app.SetParis(2026, 12, 20, 23, 59);
        Assert.Equal(0, await app.Admin.PurgeOldNotesAsync(CancellationToken.None));

        app.SetParis(2026, 12, 21, 0, 5);
        Assert.Equal(1, await app.Admin.PurgeOldNotesAsync(CancellationToken.None));
        Assert.Null(Assert.Single(await Stored()).Note);
        Assert.Null(Assert.Single(await app.Admin.QuotesAsync(CancellationToken.None)).Message);
    }

    [Fact]
    public async Task A_tenant_never_sees_another_tenants_quote_requests()
    {
        await Service.SendAsync(Valid(), CancellationToken.None);
        var other = new TestApp("autre", db: app.Db);

        Assert.Empty(await other.Admin.QuotesAsync(CancellationToken.None));
    }
}
