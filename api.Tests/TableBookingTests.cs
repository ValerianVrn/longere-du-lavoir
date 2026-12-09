using Longere.Api.Services;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Tables;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public class TableBookingTests
{
    private readonly TestApp app = new();

    [Fact]
    public async Task Request_is_stored_as_demandee_and_holds_the_covers()
    {
        var b = await app.CreateTableAsync(TestApp.TableRequest(couverts: 4));

        Assert.Equal(BookingStatus.Demandee, b.Statut);
        Assert.Equal("demo", b.TenantId);
        var availability = await app.Tables.AvailabilityAsync(new DateOnly(2026, 12, 10), CancellationToken.None);
        var slot = availability!.Services.Single(s => s.Service == "soir").Creneaux.Single(c => c.Heure == "19:30");
        Assert.Equal(6, slot.Restant);
    }

    [Fact]
    public async Task Capacity_is_for_the_whole_service_not_per_arrival_slot()
    {
        // Capacity 10 covers per service (I1): 6 at 19:00 leave 4 for the whole dinner, lunch untouched.
        var b = await app.CreateTableAsync(TestApp.TableRequest(heure: "19:00", couverts: 6));

        Assert.Equal([new Verrou("table:2026-12-10:soir", 6)], b.Verrous);
        var availability = await app.Tables.AvailabilityAsync(new DateOnly(2026, 12, 10), CancellationToken.None);
        Assert.All(availability!.Services.Single(s => s.Service == "soir").Creneaux, c => Assert.Equal(4, c.Restant));
        Assert.All(availability.Services.Single(s => s.Service == "midi").Creneaux, c => Assert.Equal(10, c.Restant));
        Assert.IsType<TableBookingResult.Full>(await app.Tables.CreateAsync(TestApp.TableRequest(heure: "20:30", couverts: 5), CancellationToken.None));
        Assert.IsType<TableBookingResult.Created>(await app.Tables.CreateAsync(TestApp.TableRequest(heure: "12:00", couverts: 10), CancellationToken.None));
    }

    [Fact]
    public void Counter_key_is_per_date_and_service() =>
        Assert.Equal("table:2026-12-10:midi", TableSlots.CounterKey(new DateOnly(2026, 12, 10), "midi"));

    [Fact]
    public void Maximum_covers_per_booking_comes_from_the_content()
    {
        var app8 = new TestApp(coversMax: 8);

        Assert.True(app8.Tables.Validate(TestApp.TableRequest(couverts: 8)).IsValid);
        Assert.Contains("couverts", app8.Tables.Validate(TestApp.TableRequest(couverts: 9)).Errors.Keys);
        Assert.Equal(8, app8.Content.Horaires.CouvertsMax);
    }

    [Fact]
    public async Task Customer_gets_request_received_and_merchant_gets_the_request()
    {
        await app.CreateTableAsync(TestApp.TableRequest(langue: "en"));

        Assert.Equal(2, app.Mail.Sent.Count);
        var customer = app.Mail.Sent[0];
        Assert.Equal("claire@example.test", customer.To.Email);
        Assert.StartsWith("Request received", customer.Subject); // in the language of the request (P9)
        Assert.Contains("Thursday 10 December at 19:30", customer.Text);
        var merchant = app.Mail.Sent[1];
        Assert.Equal("patron@example.test", merchant.To.Email);
        Assert.Contains("Nouvelle demande de table", merchant.Subject);
        Assert.Contains("https://site.example/admin", merchant.Text);
    }

    [Fact]
    public async Task Full_slot_is_refused()
    {
        await app.CreateTableAsync(TestApp.TableRequest(couverts: 8));
        var r = TestApp.TableRequest(couverts: 3);

        var result = await app.Tables.CreateAsync(r, CancellationToken.None);

        Assert.IsType<TableBookingResult.Full>(result);
        Assert.Single(await app.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None));
    }

    [Fact]
    public async Task Last_place_disputed_by_two_requests_goes_to_one_only()
    {
        await app.CreateTableAsync(TestApp.TableRequest(couverts: 8));
        // Between our read and our write, another request takes the last two covers.
        app.Counters.BeforeWrite = async () =>
            Assert.IsType<TableBookingResult.Created>(await app.Tables.CreateAsync(TestApp.TableRequest(couverts: 2), CancellationToken.None));

        var result = await app.Tables.CreateAsync(TestApp.TableRequest(couverts: 2), CancellationToken.None);

        Assert.IsType<TableBookingResult.Full>(result);
        var used = await app.Capacity.UsedAsync([TableSlots.CounterKey(new DateOnly(2026, 12, 10), "soir")], CancellationToken.None);
        Assert.Equal(10, used.Values.Single());
    }

    [Fact]
    public void Validation_rejects_unknown_slot_closed_day_and_bad_fields()
    {
        Assert.Contains("heure", app.Tables.Validate(TestApp.TableRequest(heure: "19:45")).Errors.Keys);
        Assert.Contains("heure", app.Tables.Validate(TestApp.TableRequest(date: "2026-12-14")).Errors.Keys); // Monday
        Assert.Contains("heure", app.Tables.Validate(TestApp.TableRequest(date: "2026-12-25")).Errors.Keys); // closure
        Assert.Contains("couverts", app.Tables.Validate(TestApp.TableRequest(couverts: 13)).Errors.Keys);
        Assert.Contains("couverts", app.Tables.Validate(TestApp.TableRequest(couverts: 0)).Errors.Keys);
    }

    [Fact]
    public void Special_requests_come_from_a_closed_list_without_allergies()
    {
        var ok = TestApp.TableRequest();
        Assert.True(app.Tables.Validate(new TableBookingRequest
        {
            Date = ok.Date,
            Heure = ok.Heure,
            Couverts = 2,
            Nom = ok.Nom,
            Telephone = ok.Telephone,
            Email = ok.Email,
            Langue = "fr",
            DemandesParticulieres = ["chaise-haute", "poussette", "fauteuil-roulant"],
        }).IsValid);

        var allergy = app.Tables.Validate(new TableBookingRequest
        {
            Date = ok.Date,
            Heure = ok.Heure,
            Couverts = 2,
            Nom = ok.Nom,
            Telephone = ok.Telephone,
            Email = ok.Email,
            Langue = "fr",
            DemandesParticulieres = ["allergie"],
        });
        Assert.Contains("demandesParticulieres", allergy.Errors.Keys);
    }

    [Fact]
    public void Note_is_limited_to_500_characters()
    {
        var r = TestApp.TableRequest();
        var v = app.Tables.Validate(new TableBookingRequest
        {
            Date = r.Date,
            Heure = r.Heure,
            Couverts = 2,
            Nom = r.Nom,
            Telephone = r.Telephone,
            Email = r.Email,
            Langue = "fr",
            Note = new string('a', 501),
        });
        Assert.Equal(["note"], v.Errors.Keys);
    }

    [Fact]
    public async Task Honeypot_answers_like_a_success_and_stores_nothing()
    {
        var r = TestApp.TableRequest();
        var result = await app.Tables.CreateAsync(
            new TableBookingRequest { Date = r.Date, Heure = r.Heure, Couverts = 2, Nom = r.Nom, Telephone = r.Telephone, Email = r.Email, Langue = "fr", Website = "x" },
            CancellationToken.None);

        Assert.IsType<TableBookingResult.Ignored>(result);
        Assert.Empty(await app.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None));
        Assert.Empty(app.Mail.Sent);
    }

    [Theory]
    [InlineData("2026-12-10", "19:30", "2026-12-10T18:30:00Z")] // winter: UTC+1
    [InlineData("2027-03-27", "19:30", "2027-03-27T18:30:00Z")] // last day of winter time
    [InlineData("2027-03-28", "19:30", "2027-03-28T17:30:00Z")] // DST starts on 28 Mar 2027: UTC+2
    [InlineData("2027-10-31", "12:00", "2027-10-31T11:00:00Z")] // back to winter time on 31 Oct 2027
    public void Paris_times_are_stored_in_utc_across_dst_changes(string date, string time, string expectedUtc)
    {
        var utc = ParisTime.ToUtc(DateOnly.Parse(date), TimeOnly.Parse(time));
        Assert.Equal(DateTimeOffset.Parse(expectedUtc), utc);
        Assert.Equal(TimeSpan.Zero, utc.Offset);
    }

    [Fact]
    public async Task Retention_is_90_days_after_the_end()
    {
        var b = await app.CreateTableAsync();
        var deletedAt = app.Clock.GetUtcNow().AddSeconds(b.Ttl);
        Assert.Equal(b.Fin.AddDays(90), deletedAt, TimeSpan.FromSeconds(1));
    }
}
