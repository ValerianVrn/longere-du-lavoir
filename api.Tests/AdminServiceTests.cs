using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Evenements;
using Longere.Api.Services.Tables;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public class AdminServiceTests
{
    private readonly TestApp app = new();
    private static readonly DateOnly Thursday = new(2026, 12, 10);

    [Fact]
    public async Task Day_lists_requests_sorted_by_time_with_the_number_to_handle()
    {
        await app.CreateTableAsync(TestApp.TableRequest(heure: "20:00"));
        await app.CreateTableAsync(TestApp.TableRequest(heure: "12:30"));
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-11"));

        var day = await app.Admin.DayAsync(Thursday, CancellationToken.None);

        Assert.Equal(["12:30", "20:00"], day.Demandes.Select(d => d.Heure));
        Assert.Equal(2, day.ATraiter);
        Assert.Contains("Table pour 4 le jeudi 10 décembre à 12:30", day.Demandes[0].Detail);
    }

    [Fact]
    public async Task Accepting_confirms_and_emails_the_customer()
    {
        var b = await app.CreateTableAsync();
        app.Mail.Sent.Clear();

        var result = await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Confirmee, "admin:patron", CancellationToken.None);

        var changed = Assert.IsType<StatusChangeResult.Changed>(result).Booking;
        Assert.Equal(BookingStatus.Confirmee, changed.Statut);
        Assert.Equal(["demandee", "confirmee"], changed.Historique.Select(h => h.Statut));
        var mail = Assert.Single(app.Mail.Sent);
        Assert.StartsWith("C'est confirmé", mail.Subject);
    }

    [Fact]
    public async Task Refusing_releases_the_covers()
    {
        var b = await app.CreateTableAsync(TestApp.TableRequest(couverts: 10));
        await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Refusee, "admin:patron", CancellationToken.None);

        var used = await app.Capacity.UsedAsync([TableSlots.CounterKey(Thursday, "soir")], CancellationToken.None);
        Assert.Equal(0, used.Values.Single());
        Assert.StartsWith("Nous ne pouvons pas", app.Mail.Sent[^1].Subject);
    }

    [Theory]
    [InlineData(BookingStatus.Demandee, BookingStatus.Confirmee, true)]
    [InlineData(BookingStatus.Demandee, BookingStatus.Refusee, true)]
    [InlineData(BookingStatus.Confirmee, BookingStatus.Annulee, true)]
    [InlineData(BookingStatus.Demandee, BookingStatus.Annulee, false)]
    [InlineData(BookingStatus.Refusee, BookingStatus.Confirmee, false)]
    [InlineData(BookingStatus.Confirmee, BookingStatus.Refusee, false)]
    [InlineData(BookingStatus.Annulee, BookingStatus.Confirmee, false)]
    [InlineData(BookingStatus.Nouvelle, BookingStatus.Traitee, true)]
    [InlineData(BookingStatus.Traitee, BookingStatus.Nouvelle, true)]
    [InlineData(BookingStatus.Confirmee, BookingStatus.Demandee, false)]
    [InlineData(BookingStatus.EnAttentePaiement, BookingStatus.Confirmee, false)] // only the Stripe webhook
    public void Merchant_transitions(string from, string to, bool allowed)
    {
        Assert.Equal(allowed, StatusRules.MerchantMay(from, to));
    }

    [Fact]
    public void Payment_transitions()
    {
        Assert.True(StatusRules.PaymentMay(BookingStatus.EnAttentePaiement, BookingStatus.Confirmee));
        Assert.True(StatusRules.PaymentMay(BookingStatus.EnAttentePaiement, BookingStatus.Expiree));
        Assert.False(StatusRules.PaymentMay(BookingStatus.Demandee, BookingStatus.Confirmee));
    }

    [Fact]
    public async Task Invalid_transition_is_reported_and_changes_nothing()
    {
        var b = await app.CreateTableAsync();
        await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Refusee, "admin", CancellationToken.None);

        var result = await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Confirmee, "admin", CancellationToken.None);

        Assert.IsType<StatusChangeResult.InvalidTransition>(result);
        Assert.Equal(BookingStatus.Refusee, (await app.Bookings.GetAsync(b.Id, CancellationToken.None))!.Statut);
    }

    [Fact]
    public async Task Concurrent_change_is_a_conflict()
    {
        var b = await app.CreateTableAsync();
        var stale = (await app.Bookings.GetAsync(b.Id, CancellationToken.None))!;
        await app.Admin.ChangeStatusAsync(b.Id, BookingStatus.Confirmee, "admin", CancellationToken.None);

        await Assert.ThrowsAsync<ConcurrencyException>(() =>
            app.Bookings.ReplaceAsync(stale.WithStatus(BookingStatus.Refusee, DateTimeOffset.UtcNow, "admin"), CancellationToken.None));
    }

    [Fact]
    public async Task Unknown_id_is_not_found()
    {
        Assert.IsType<StatusChangeResult.NotFound>(await app.Admin.ChangeStatusAsync("res_nope", BookingStatus.Confirmee, "admin", CancellationToken.None));
    }

    [Fact]
    public async Task Note_is_erased_the_day_after_the_booking()
    {
        var r = TestApp.TableRequest();
        var b = await app.CreateTableAsync(new TableBookingRequest
        {
            Date = r.Date,
            Heure = r.Heure,
            Couverts = 2,
            Nom = r.Nom,
            Telephone = r.Telephone,
            Email = r.Email,
            Langue = "fr",
            Note = "Allergie aux arachides",
        });

        app.SetParis(2026, 12, 10, 23, 59); // same day: kept
        Assert.Equal(0, await app.Admin.PurgeOldNotesAsync(CancellationToken.None));
        Assert.NotNull((await app.Bookings.GetAsync(b.Id, CancellationToken.None))!.Note);

        app.SetParis(2026, 12, 11, 0, 5); // next day: erased
        Assert.Equal(1, await app.Admin.PurgeOldNotesAsync(CancellationToken.None));
        Assert.Null((await app.Bookings.GetAsync(b.Id, CancellationToken.None))!.Note);
    }

    [Fact]
    public async Task Demo_reset_purges_and_loads_a_sample_day()
    {
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-12"));
        app.Mail.Sent.Clear();

        var day = await app.Demo.ResetAsync(CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 8), day);
        var list = await app.Admin.DayAsync(day, CancellationToken.None);
        Assert.Equal(4, list.Demandes.Count);
        Assert.Equal(3, list.ATraiter);
        var quote = Assert.Single(await app.Admin.QuotesAsync(CancellationToken.None));
        Assert.Equal("nouvelle", quote.Statut);
        Assert.Equal("2026-12-22", quote.Date);
        Assert.Empty(await app.Bookings.ListStartingAsync(ParisTimeHelpers.Start(2026, 12, 12), ParisTimeHelpers.Start(2026, 12, 13), CancellationToken.None));
        Assert.Empty(app.Mail.Sent); // sample data never sends emails

        var friday = await app.Admin.DayAsync(new DateOnly(2026, 12, 11), CancellationToken.None);
        var basket = Assert.Single(friday.Demandes);
        Assert.Equal(("panier", "confirmee", "17:00"), (basket.Type, basket.Statut, basket.Heure));
        Assert.Equal(2100, basket.MontantCentimes); // galettes, first option (no supplement)
        Assert.Empty(app.Gateway.Requests); // no Stripe call
    }

    [Fact]
    public async Task Demo_reset_also_loads_a_paid_stay_event_seat_and_basket_holding_their_capacity()
    {
        await app.Demo.ResetAsync(CancellationToken.None);

        var all = await app.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
        var stay = Assert.Single(all, b => b.Type == BookingType.Chambre);
        var seat = Assert.Single(all, b => b.Type == BookingType.Evenement);
        var basket = Assert.Single(all, b => b.Type == BookingType.Panier);
        Assert.All(new[] { stay, seat, basket }, b =>
        {
            Assert.Equal(BookingStatus.Confirmee, b.Statut);
            Assert.Equal([BookingStatus.EnAttentePaiement, BookingStatus.Confirmee], b.Historique.Select(h => h.Statut));
            Assert.True(b.MontantCentimes > 0);
        });

        // The stay arrives within 7 days (tomorrow) and holds each of its nights.
        var arrival = DateOnly.FromDateTime(ParisTime.ToParis(stay.Debut));
        Assert.Equal(new DateOnly(2026, 12, 9), arrival);
        Assert.NotEmpty(stay.Verrous);
        var nights = await app.Capacity.UsedAsync(stay.Verrous.Select(v => v.Cle).ToList(), CancellationToken.None);
        Assert.All(nights.Values, n => Assert.Equal(1, n));
        Assert.All(stay.Verrous, v => Assert.StartsWith($"nuit:{stay.RessourceId}:", v.Cle));
        Assert.Equal(5700, stay.MontantCentimes); // Lavandière, 2 nights at 95 €, 30 % deposit.

        // The seat is for the next paid event and holds its places.
        Assert.Equal("contes", seat.RessourceId);
        var places = await app.Capacity.UsedAsync([EventBookingService.CounterKey("contes")], CancellationToken.None);
        Assert.Equal(seat.Quantite, places.Values.Single());
        Assert.Equal(1800 * seat.Quantite, seat.MontantCentimes);

        Assert.Empty(app.Mail.Sent);
        Assert.Empty(app.Gateway.Requests);
    }

    [Fact]
    public async Task Demo_reset_is_refused_outside_demo_mode()
    {
        var real = new TestApp(demo: false);
        await Assert.ThrowsAsync<InvalidOperationException>(() => real.Demo.ResetAsync(CancellationToken.None));
    }
}

internal static class ParisTimeHelpers
{
    public static DateTimeOffset Start(int y, int m, int d) => Services.ParisTime.ToUtc(new DateOnly(y, m, d), TimeOnly.MinValue);
}
