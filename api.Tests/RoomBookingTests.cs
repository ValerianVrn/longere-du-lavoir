using Longere.Api.Services.Bookings;
using Longere.Api.Services.Chambres;
using Longere.Api.Services.Payments;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public sealed class RoomBookingTests
{
    private static async Task<RoomMonth> Month(TestApp app, string room, int year, int month) =>
        (await app.RoomBookings.MonthAsync(room, year, month, CancellationToken.None))!;

    private static bool Free(RoomMonth m, string date) => m.Nuits.Single(n => n.Date == date).Libre;

    [Fact]
    public async Task Stay_takes_nights_from_arrival_to_the_night_before_departure()
    {
        var app = new TestApp();
        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-16", depart: "2026-12-18"));

        var dec = await Month(app, "lavandiere", 2026, 12);
        Assert.True(Free(dec, "2026-12-15"));
        Assert.False(Free(dec, "2026-12-16"));
        Assert.False(Free(dec, "2026-12-17"));
        Assert.True(Free(dec, "2026-12-18")); // departure day: free for the next arrival

        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-18", depart: "2026-12-19"));
        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-14", depart: "2026-12-16"));
        Assert.True(Free(await Month(app, "meunier", 2026, 12), "2026-12-16")); // other room unaffected
    }

    [Theory]
    [InlineData("2026-12-17", "2026-12-19")] // starts inside
    [InlineData("2026-12-15", "2026-12-17")] // ends inside
    [InlineData("2026-12-10", "2026-12-20")] // covers it
    public async Task Overlapping_stays_are_refused(string arrivee, string depart)
    {
        var app = new TestApp();
        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-16", depart: "2026-12-18"));
        var result = await app.RoomBookings.CreateAsync(TestApp.RoomRequest(arrivee: arrivee, depart: depart), CancellationToken.None);
        Assert.IsType<RoomBookingResult.Overlap>(result);
        Assert.Single(app.Gateway.Requests);
    }

    [Fact]
    public async Task Refused_stay_holds_no_night()
    {
        var app = new TestApp();
        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-17", depart: "2026-12-18"));
        await app.RoomBookings.CreateAsync(TestApp.RoomRequest(arrivee: "2026-12-15", depart: "2026-12-18"), CancellationToken.None);
        var dec = await Month(app, "lavandiere", 2026, 12);
        Assert.True(Free(dec, "2026-12-15")); // all or nothing: the free nights of the refused stay stay free
        Assert.True(Free(dec, "2026-12-16"));
    }

    [Fact]
    public async Task Deposit_is_computed_by_the_server()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync();

        // 2 nights × 95 € = 190 €; 30 % = 57 €.
        Assert.Equal(5700, stay.MontantCentimes);
        Assert.Equal(19000, Longere.Api.Services.Mail.Notifier.StayTotal(stay));
        Assert.Equal(BookingStatus.EnAttentePaiement, stay.Statut);
        var line = Assert.Single(Assert.Single(app.Gateway.Requests).Lignes);
        Assert.Equal((5700L, 1), (line.PrixUnitaireCentimes, line.Quantite));
        Assert.StartsWith("Acompte 30 % · Chambre Lavandière, 2 nuit(s)", line.Libelle, StringComparison.Ordinal);
        Assert.Equal("https://site.example/chambres/lavandiere", app.Gateway.Requests[0].CancelUrl);
    }

    [Fact]
    public void Deposit_rounds_to_the_cent()
    {
        var room = new Longere.Api.Services.Content.Chambre("meunier", "Meunier", "Meunier", 2, 85.5m, 30);
        // 3 × 85.50 € = 256.50 €; 30 % = 76.95 €.
        Assert.Equal(new StayPrice(3, 25650, 7695, 17955), RoomBookingService.Price(room, 3));
        var odd = room with { PrixNuit = 33.33m, AcomptePct = 25 };
        Assert.Equal(833, RoomBookingService.Price(odd, 1).AcompteCentimes); // 8.3325 → 8.33
    }

    [Fact]
    public async Task Stay_across_two_months_shows_in_both()
    {
        var app = new TestApp();
        await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-30", depart: "2027-01-02"));
        Assert.False(Free(await Month(app, "lavandiere", 2026, 12), "2026-12-31"));
        var jan = await Month(app, "lavandiere", 2027, 1);
        Assert.False(Free(jan, "2027-01-01"));
        Assert.True(Free(jan, "2027-01-02"));
        Assert.Equal(31, jan.Nuits.Count);
    }

    [Fact]
    public async Task Stay_across_the_dst_change_keeps_its_dates()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2027-03-27", depart: "2027-03-29"));
        Assert.Equal(new DateTimeOffset(2027, 3, 27, 15, 0, 0, TimeSpan.Zero), stay.Debut); // 16:00, UTC+1
        Assert.Equal(new DateTimeOffset(2027, 3, 29, 9, 0, 0, TimeSpan.Zero), stay.Fin); // 11:00, UTC+2
        Assert.Equal((new DateOnly(2027, 3, 27), new DateOnly(2027, 3, 29)), RoomNights.Dates(stay));
        Assert.Equal(2, stay.Verrous.Count);
    }

    [Fact]
    public async Task Past_nights_are_not_free()
    {
        var app = new TestApp(); // Tuesday 8 Dec 2026
        var dec = await Month(app, "lavandiere", 2026, 12);
        Assert.False(Free(dec, "2026-12-07"));
        Assert.True(Free(dec, "2026-12-08")); // tonight
        Assert.Null(await app.RoomBookings.MonthAsync("inconnue", 2026, 12, CancellationToken.None));
    }

    [Theory]
    [InlineData("lavandiere", "2026-12-18", "2026-12-18", "depart")] // no night
    [InlineData("lavandiere", "2026-12-18", "2026-12-16", "depart")]
    [InlineData("lavandiere", "2026-12-07", "2026-12-09", "depart")] // past
    [InlineData("lavandiere", "2026-12-10", "2026-12-25", "depart")] // 15 nights
    [InlineData("lavandiere", "2027-12-10", "2027-12-12", "depart")] // more than a year ahead
    [InlineData("inconnue", "2026-12-16", "2026-12-18", "chambre")]
    [InlineData("lavandiere", "16/12/2026", "2026-12-18", "arrivee")]
    public void Invalid_requests_are_rejected(string chambre, string arrivee, string depart, string field)
    {
        var app = new TestApp();
        Assert.Contains(field, app.RoomBookings.Validate(TestApp.RoomRequest(chambre, arrivee, depart)).Errors.Keys);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)] // Lavandière sleeps 2
    public void Guests_outside_one_to_capacity_are_rejected(int personnes)
    {
        var app = new TestApp();
        Assert.Contains("personnes", app.RoomBookings.Validate(TestApp.RoomRequest(personnes: personnes)).Errors.Keys);
    }

    [Fact]
    public async Task Guests_are_stored_and_shown_to_the_merchant_and_customer()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync(TestApp.RoomRequest(personnes: 1));
        Assert.Equal(1, stay.Quantite);
        Assert.Contains("1 personne", app.Notifier.Summary(stay, english: false), StringComparison.Ordinal);
        Assert.Contains("1 guest", app.Notifier.Summary(stay, english: true), StringComparison.Ordinal);

        var two = await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-20", depart: "2026-12-21"));
        Assert.Equal(2, two.Quantite);
        Assert.Contains("2 personnes", app.Notifier.Summary(two, english: false), StringComparison.Ordinal);

        var paid = new PaymentEvent("evt_g", PaymentEventTypes.Completed, stay.StripeSessionId!, "demo", stay.Id, "paid", stay.MontantCentimes);
        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(paid, CancellationToken.None));
        var item = Assert.Single((await app.Admin.DayAsync(new DateOnly(2026, 12, 16), CancellationToken.None)).Demandes);
        Assert.Equal(1, item.Quantite);
        Assert.Contains("1 personne", item.Detail, StringComparison.Ordinal);
        Assert.Contains(app.Mail.Sent, m => m.To.Email == "claire@example.test" && m.Text.Contains("1 personne", StringComparison.Ordinal));
        Assert.Contains(app.Mail.Sent, m => m.To.Email == "patron@example.test" && m.Text.Contains("1 personne", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_in_and_check_out_times_come_from_the_content()
    {
        var app = new TestApp(checkIn: "15:30", checkOut: "10:00");
        var stay = await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-16", depart: "2026-12-18"));
        Assert.Equal(new DateTimeOffset(2026, 12, 16, 14, 30, 0, TimeSpan.Zero), stay.Debut); // 15:30, UTC+1
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero), stay.Fin);
        Assert.Equal((new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 18)), RoomNights.Dates(stay));

        var e = new PaymentEvent("evt_1", PaymentEventTypes.Completed, stay.StripeSessionId!, "demo", stay.Id, "paid", stay.MontantCentimes);
        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(e, CancellationToken.None));
        var customer = app.Mail.Sent.Single(m => m.To.Email == "claire@example.test");
        Assert.Contains("Arrivée à partir de 15 h 30, départ avant 10 h.", customer.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task English_confirmation_gives_the_times_too()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync(TestApp.RoomRequest(langue: "en"));
        var e = new PaymentEvent("evt_1", PaymentEventTypes.Completed, stay.StripeSessionId!, "demo", stay.Id, "paid", stay.MontantCentimes);
        await app.Payments.HandleAsync(e, CancellationToken.None);
        var customer = app.Mail.Sent.Single(m => m.To.Email == "claire@example.test");
        Assert.Contains("Check-in from 16:00, check-out by 11:00.", customer.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Paid_deposit_confirms_and_tells_the_balance()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync();
        var e = new PaymentEvent("evt_1", PaymentEventTypes.Completed, stay.StripeSessionId!, "demo", stay.Id, "paid", 5700);
        Assert.Equal(WebhookOutcome.Confirmed, await app.Payments.HandleAsync(e, CancellationToken.None));

        var customer = app.Mail.Sent.Single(m => m.To.Email == "claire@example.test");
        Assert.Contains("Acompte payé en ligne : 57 €. Solde à régler sur place : 133 €.", customer.Text, StringComparison.Ordinal);
        Assert.Contains("7 jours ou plus avant l'arrivée", customer.Text, StringComparison.Ordinal);
        var merchant = app.Mail.Sent.Single(m => m.To.Email == "patron@example.test");
        Assert.StartsWith("Réservation de chambre payée", merchant.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Expired_checkout_frees_the_nights()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync();
        var e = new PaymentEvent("evt_2", PaymentEventTypes.Expired, stay.StripeSessionId!, "demo", stay.Id, "unpaid", null);
        Assert.Equal(WebhookOutcome.Expired, await app.Payments.HandleAsync(e, CancellationToken.None));
        await app.CreateStayAsync(); // same nights, free again
    }

    [Fact]
    public async Task Stripe_failure_frees_the_nights()
    {
        var app = new TestApp();
        app.Gateway.Fail = true;
        Assert.IsType<RoomBookingResult.PaymentFailed>(await app.RoomBookings.CreateAsync(TestApp.RoomRequest(), CancellationToken.None));
        app.Gateway.Fail = false;
        await app.CreateStayAsync();
    }
}

public sealed class RoomCalendarTests
{
    [Fact]
    public async Task Blocked_nights_are_not_bookable_and_not_requests()
    {
        var app = new TestApp();
        var block = Assert.IsType<BlockResult.Created>(await app.Calendar.BlockAsync("lavandiere", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 22), "admin:patron", CancellationToken.None)).Block;

        var dec = (await app.RoomBookings.MonthAsync("lavandiere", 2026, 12, CancellationToken.None))!;
        Assert.False(dec.Nuits.Single(n => n.Date == "2026-12-21").Libre);
        Assert.True(dec.Nuits.Single(n => n.Date == "2026-12-22").Libre);
        Assert.IsType<RoomBookingResult.Overlap>(await app.RoomBookings.CreateAsync(TestApp.RoomRequest(arrivee: "2026-12-19", depart: "2026-12-21"), CancellationToken.None));
        Assert.Empty((await app.Admin.DayAsync(new DateOnly(2026, 12, 20), CancellationToken.None)).Demandes);
        Assert.Empty(app.Mail.Sent);

        var listed = Assert.Single((await app.Calendar.RoomsAsync(CancellationToken.None)).Single(r => r.Id == "lavandiere").Blocages);
        Assert.Equal(new RoomBlock(block.Id, "2026-12-20", "2026-12-22"), listed);
    }

    [Fact]
    public async Task Block_over_a_stay_is_refused()
    {
        var app = new TestApp();
        await app.CreateStayAsync();
        Assert.IsType<BlockResult.Overlap>(await app.Calendar.BlockAsync("lavandiere", new DateOnly(2026, 12, 17), new DateOnly(2026, 12, 20), "admin", CancellationToken.None));
        Assert.IsType<BlockResult.NotFound>(await app.Calendar.BlockAsync("inconnue", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 21), "admin", CancellationToken.None));
    }

    [Fact]
    public async Task Unblocking_frees_the_nights_without_email()
    {
        var app = new TestApp();
        var block = Assert.IsType<BlockResult.Created>(await app.Calendar.BlockAsync("lavandiere", new DateOnly(2026, 12, 16), new DateOnly(2026, 12, 18), "admin", CancellationToken.None)).Block;
        var changed = await app.Admin.ChangeStatusAsync(block.Id, BookingStatus.Annulee, "admin", CancellationToken.None);
        Assert.IsType<Longere.Api.Services.Admin.StatusChangeResult.Changed>(changed);
        Assert.Empty(app.Mail.Sent);
        await app.CreateStayAsync(); // 16 → 18 free again
        Assert.Empty((await app.Calendar.RoomsAsync(CancellationToken.None)).Single(r => r.Id == "lavandiere").Blocages);
    }

    [Fact]
    public async Task Feed_lists_taken_nights_as_all_day_events_without_names()
    {
        var app = new TestApp();
        var stay = await app.CreateStayAsync(); // 16 → 18 Dec, awaiting payment
        var expired = await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-24", depart: "2026-12-26"));
        await app.Payments.HandleAsync(new PaymentEvent("evt_x", PaymentEventTypes.Expired, expired.StripeSessionId!, "demo", expired.Id, "unpaid", null), CancellationToken.None);
        await app.Calendar.BlockAsync("lavandiere", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 22), "admin", CancellationToken.None);
        await app.CreateStayAsync(TestApp.RoomRequest("meunier"));

        var ics = (await app.Calendar.FeedAsync("lavandiere", CancellationToken.None))!;

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:", ics, StringComparison.Ordinal);
        Assert.EndsWith("END:VCALENDAR\r\n", ics, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", ics.Replace("\r\n", "", StringComparison.Ordinal), StringComparison.Ordinal); // CRLF only
        Assert.Equal(2, ics.Split("BEGIN:VEVENT").Length - 1); // the stay and the block; not the expired stay, not the other room
        Assert.Contains($"UID:{stay.Id}@site.example\r\n", ics, StringComparison.Ordinal);
        Assert.Contains("DTSTART;VALUE=DATE:20261216\r\nDTEND;VALUE=DATE:20261218\r\nSUMMARY:Réservé", ics, StringComparison.Ordinal);
        Assert.Contains("DTSTART;VALUE=DATE:20261220\r\nDTEND;VALUE=DATE:20261222\r\nSUMMARY:Indisponible", ics, StringComparison.Ordinal);
        Assert.Contains("DTSTAMP:20261208T090000Z", ics, StringComparison.Ordinal);
        Assert.DoesNotContain("Claire", ics, StringComparison.Ordinal);
        Assert.DoesNotContain("example.test", ics, StringComparison.Ordinal);
        Assert.All(ics.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line));
    }

    [Fact]
    public void Token_is_per_room_and_checked_in_constant_time()
    {
        var app = new TestApp();
        var token = app.Calendar.Token("lavandiere")!;
        Assert.Equal(32, token.Length);
        Assert.NotEqual(token, app.Calendar.Token("meunier"));
        Assert.True(app.Calendar.TokenMatches("lavandiere", token));
        Assert.False(app.Calendar.TokenMatches("meunier", token));
        Assert.False(app.Calendar.TokenMatches("lavandiere", null));
        Assert.False(app.Calendar.TokenMatches("lavandiere", token[..^1] + (token[^1] == 'a' ? 'b' : 'a')));
        Assert.Equal($"https://site.example/api/chambres/lavandiere/calendar.ics?token={token}", app.Calendar.FeedUrl("lavandiere"));

        var otherTenant = new TestApp(tenantId: "autre");
        Assert.NotEqual(token, otherTenant.Calendar.Token("lavandiere"));
    }

    [Fact]
    public void Feed_is_disabled_without_a_secret()
    {
        var app = new TestApp();
        var calendar = new RoomCalendarService(app.Rooms, app.Capacity, app.Bookings, new CalendarOptions(), app.MailOptions, app.Tenant, app.Clock);
        Assert.Null(calendar.Token("lavandiere"));
        Assert.Null(calendar.FeedUrl("lavandiere"));
        Assert.False(calendar.TokenMatches("lavandiere", ""));
    }

    [Fact]
    public void Long_lines_are_folded_without_splitting_characters()
    {
        var line = "X-WR-CALNAME:" + new string('é', 60);
        var parts = RoomCalendarService.Fold(line).ToList();
        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.True(System.Text.Encoding.UTF8.GetByteCount(p) <= 75));
        Assert.All(parts.Skip(1), p => Assert.StartsWith(" ", p, StringComparison.Ordinal));
        Assert.Equal(line, string.Concat(parts.Select((p, i) => i == 0 ? p : p[1..])));
        Assert.Equal(@"a\;b\,c\\d\ne", RoomCalendarService.Escape("a;b,c\\d\ne"));
    }
}
