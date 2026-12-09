using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Devis;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

/// <summary>The new admin's overview (backlog H, F15/F16): every type over a period, counts, today's tiles.</summary>
public class AdminOverviewTests
{
    // Tuesday 8 Dec 2026, 10:00 in Paris; 24 covers per service, as in the demo content.
    private readonly TestApp app = new(capacity: 24);
    private static readonly CancellationToken Ct = CancellationToken.None;

    private async Task<Booking> Paid(Booking b) =>
        await app.Bookings.ReplaceAsync(b.WithStatus(BookingStatus.Confirmee, app.Clock.GetUtcNow(), "stripe"), Ct);

    private async Task<Booking> Quote(string date, string nom = "Nolwenn Caradec")
    {
        var outcome = await app.Devis.SendAsync(new DevisRequest
        {
            Date = date,
            Nombre = 40,
            Message = "Repas de mariage",
            Nom = nom,
            Telephone = "0600000000",
            Email = "nolwenn@example.test",
            Langue = "fr",
        }, Ct);
        Assert.Equal(DevisOutcome.Sent, outcome);
        return (await app.Bookings.ListByTypeAsync(BookingType.Devis, Ct)).Single(q => q.Client.Nom == nom);
    }

    private Task<AdminOverview> Overview(string periode, string? type = null) =>
        app.Admin.OverviewAsync(AdminPeriod.Parse(periode)!.Value, type, Ct);

    [Fact]
    public async Task Lists_every_type_in_the_period_sorted_by_date_and_quotes_whatever_the_period()
    {
        await Paid(await app.CreateBasketAsync(TestApp.BasketRequest(date: "2026-12-11", heure: "17:30")));
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10", heure: "19:30"));
        await Paid(await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-12", depart: "2026-12-14")));
        await app.Events.CreateAsync(TestApp.EventRequest(evenement: "fest-noz", places: 2), Ct); // 19 Dec: outside 7 days.
        await Quote("2027-03-06");
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-17")); // Outside 7 days.

        var week = await Overview("7j");

        Assert.Equal("7j", week.Periode);
        Assert.Equal("2026-12-08", week.Du);
        Assert.Equal("2026-12-14", week.Au);
        Assert.Equal([BookingType.Table, BookingType.Panier, BookingType.Chambre, BookingType.Devis], week.Demandes.Select(d => d.Type));
        Assert.Equal(1, week.Compteurs[BookingType.Table]);
        Assert.Equal(1, week.Compteurs[BookingType.Panier]);
        Assert.Equal(1, week.Compteurs[BookingType.Chambre]);
        Assert.Equal(0, week.Compteurs[BookingType.Evenement]);
        Assert.Equal(1, week.Compteurs[BookingType.Devis]);
        Assert.Equal(2, week.ATraiter); // The table request and the new quote.

        var month = await Overview("30j");
        Assert.Equal("2027-01-06", month.Au);
        Assert.Equal(2, month.Compteurs[BookingType.Table]);
        Assert.Equal(1, month.Compteurs[BookingType.Evenement]);
        Assert.Equal(4, month.ATraiter);

        var today = await Overview("jour");
        Assert.Equal("2026-12-08", today.Au);
        Assert.Equal([BookingType.Devis], today.Demandes.Select(d => d.Type));
    }

    [Fact]
    public async Task Quote_rows_carry_the_requested_date_the_message_and_when_it_was_received()
    {
        var q = await Quote("2026-12-20");

        var item = Assert.Single((await Overview("jour")).Demandes);

        Assert.Equal(q.Id, item.Id);
        Assert.Equal(BookingStatus.Nouvelle, item.Statut);
        Assert.Equal(40, item.Quantite);
        Assert.Equal("Repas de mariage", item.Note);
        Assert.Equal("nolwenn@example.test", item.Email);
        Assert.Equal(app.Clock.GetUtcNow(), item.CreeLe);
        Assert.Equal(new DateOnly(2026, 12, 20), DateOnly.FromDateTime(ParisTime.ToParis(item.Debut)));
    }

    [Fact]
    public async Task Unpaid_checkouts_blocks_and_other_tenants_stay_out()
    {
        await app.CreateBasketAsync(); // en_attente_paiement
        await app.Calendar.BlockAsync("meunier", new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), "admin", Ct);
        var other = new TestApp(tenantId: "autre", db: app.Db);
        await other.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10"));

        var week = await Overview("7j");

        Assert.Empty(week.Demandes);
        Assert.All(week.Compteurs.Values, n => Assert.Equal(0, n));
    }

    [Fact]
    public async Task Type_filters_the_rows_but_not_the_counts()
    {
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10"));
        await Quote("2026-12-20");

        var tables = await Overview("7j", BookingType.Table);

        Assert.Equal([BookingType.Table], tables.Demandes.Select(d => d.Type));
        Assert.Equal(1, tables.Compteurs[BookingType.Devis]);
        Assert.Equal(2, tables.ATraiter);
    }

    [Fact]
    public async Task Tiles_show_today_covers_by_service_arrivals_and_the_next_baskets_to_prepare()
    {
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10", heure: "12:30", couverts: 4));
        var lunch = await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10", heure: "13:00", couverts: 2));
        await app.Admin.ChangeStatusAsync(lunch.Id, BookingStatus.Confirmee, "admin", Ct);
        await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10", heure: "19:30", couverts: 6));
        var refused = await app.CreateTableAsync(TestApp.TableRequest(date: "2026-12-10", heure: "20:00", couverts: 8));
        await app.Admin.ChangeStatusAsync(refused.Id, BookingStatus.Refusee, "admin", Ct);
        await Paid(await app.CreateStayAsync(TestApp.RoomRequest(arrivee: "2026-12-10", depart: "2026-12-12")));
        await app.CreateStayAsync(TestApp.RoomRequest(chambre: "meunier", arrivee: "2026-12-10", depart: "2026-12-11")); // Unpaid.
        await Paid(await app.CreateBasketAsync(TestApp.BasketRequest(date: "2026-12-11", heure: "17:30")));
        await Paid(await app.CreateBasketAsync(TestApp.BasketRequest(date: "2026-12-11", heure: "18:00")));
        await Paid(await app.CreateBasketAsync(TestApp.BasketRequest(date: "2026-12-12", heure: "17:30")));
        app.SetParis(2026, 12, 10, 8, 0);

        var tiles = (await Overview("30j")).Tuiles;

        Assert.Equal("2026-12-10", tiles.Date);
        Assert.Equal(6, tiles.CouvertsMidi);
        Assert.Equal(6, tiles.CouvertsSoir);
        Assert.Equal(1, tiles.ArriveesChambres);
        Assert.Equal("2026-12-11", tiles.PaniersDate);
        Assert.Equal(2, tiles.PaniersAPreparer);
    }

    [Fact]
    public async Task No_baskets_to_prepare_means_today_and_zero()
    {
        var tiles = (await Overview("jour")).Tuiles;

        Assert.Equal("2026-12-08", tiles.PaniersDate);
        Assert.Equal(0, tiles.PaniersAPreparer);
        Assert.Equal(0, tiles.CouvertsMidi);
    }

    [Theory]
    [InlineData("jour", 1)]
    [InlineData("7j", 7)]
    [InlineData("30j", 30)]
    public void Periods_parse_to_a_number_of_days(string value, int days) =>
        Assert.Equal(days, AdminPeriod.Parse(value)!.Value.Days);

    [Theory]
    [InlineData("")]
    [InlineData("semaine")]
    [InlineData("7")]
    public void Unknown_periods_are_rejected(string value) => Assert.Null(AdminPeriod.Parse(value));

    [Theory]
    [InlineData(null, true)]
    [InlineData(BookingType.Table, true)]
    [InlineData(BookingType.Devis, true)]
    [InlineData(BookingType.Evenement, true)]
    [InlineData(BookingType.Blocage, false)]
    [InlineData("tout", false)]
    public void Only_request_types_can_filter(string? type, bool valid) => Assert.Equal(valid, AdminService.IsRequestType(type));

    [Fact]
    public async Task A_handled_quote_can_be_put_back_without_mailing_anyone()
    {
        var q = await Quote("2026-12-20");
        await app.Admin.ChangeStatusAsync(q.Id, BookingStatus.Traitee, "admin", Ct);
        app.Mail.Sent.Clear();

        var back = await app.Admin.ChangeStatusAsync(q.Id, BookingStatus.Nouvelle, "admin", Ct);

        Assert.Equal(BookingStatus.Nouvelle, Assert.IsType<StatusChangeResult.Changed>(back).Booking.Statut);
        Assert.Empty(app.Mail.Sent);
        Assert.Equal(1, (await Overview("jour")).ATraiter);
    }

    [Fact]
    public async Task Only_quotes_can_go_back_to_be_handled()
    {
        var table = await app.CreateTableAsync();
        await app.Admin.ChangeStatusAsync(table.Id, BookingStatus.Confirmee, "admin", Ct);

        Assert.IsType<StatusChangeResult.InvalidTransition>(await app.Admin.ChangeStatusAsync(table.Id, BookingStatus.Nouvelle, "admin", Ct));
        Assert.IsType<StatusChangeResult.InvalidTransition>(await app.Admin.ChangeStatusAsync(table.Id, BookingStatus.Demandee, "admin", Ct));
    }
}
