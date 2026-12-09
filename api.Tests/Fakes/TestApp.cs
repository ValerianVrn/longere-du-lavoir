using Longere.Api.Infrastructure;
using Longere.Api.Infrastructure.InMemory;
using Longere.Api.Services;
using Longere.Api.Services.Admin;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Chambres;
using Longere.Api.Services.Content;
using Longere.Api.Services.Devis;
using Longere.Api.Services.Evenements;
using Longere.Api.Services.Mail;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Payments;
using Longere.Api.Services.Tables;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Longere.Api.Tests.Fakes;

/// <summary>The services wired on in-memory stores, a fake clock (Paris time helpers) and test content.</summary>
public sealed class TestApp
{
    public TestApp(string tenantId = "demo", DateTimeOffset? utcNow = null, InMemoryDatabase? db = null, bool demo = true, int pickupCapacity = 2, string checkIn = "16:00", string checkOut = "11:00", int capacity = 10, int coversMax = 12)
    {
        Tenant = Substitute.For<ITenantContext>();
        Tenant.Id.Returns(tenantId);
        // Tuesday 8 Dec 2026, 10:00 in Paris.
        Clock = new FakeTimeProvider(utcNow ?? new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
        Db = db ?? new InMemoryDatabase();
        Bookings = new InMemoryBookingStore(Db, Tenant);
        Counters = new InMemoryCounterStore(Db, Tenant);
        Content = new ContentCatalog(TestContent.Files(capacity: capacity, coversMax: coversMax, pickupCapacity: pickupCapacity, checkIn: checkIn, checkOut: checkOut));
        Mail = new FakeEmailSender();
        MailOptions = new MailOptions { MerchantEmail = "patron@example.test", SiteUrl = "https://site.example" };
        Notifier = new Notifier(Mail, MailOptions, Content, NullLogger<Notifier>.Instance);
        Capacity = new CapacityService(Counters, Clock);
        Slots = new TableSlots(Content, Clock);
        Tables = new TableBookingService(Slots, Content, Capacity, Bookings, Notifier, Tenant, Clock);
        Admin = new AdminService(Bookings, Capacity, Notifier, Clock);
        Devis = new DevisService(Bookings, Notifier, Tenant, Clock);
        Limiter = new RateLimiter(Capacity, Tenant, Clock);
        Gateway = new FakePaymentGateway();
        PaymentOptions = new PaymentOptions { WebhookSecret = StripeSignature.Secret };
        Payments = new PaymentService(Gateway, PaymentOptions, Bookings, Capacity, Notifier, MailOptions, Tenant, Clock, NullLogger<PaymentService>.Instance);
        Pickup = new PickupSlots(Content, Clock);
        Baskets = new BasketOrderService(Pickup, Capacity, Bookings, Payments, Content, Tenant, Clock);
        Events = new EventBookingService(Capacity, Bookings, Payments, Notifier, Content, Tenant, Clock);
        Rooms = new RoomNights(Content, Clock);
        RoomBookings = new RoomBookingService(Rooms, Capacity, Bookings, Payments, Tenant, Clock);
        Calendar = new RoomCalendarService(Rooms, Capacity, Bookings, new CalendarOptions { Secret = "ical-test-secret" }, MailOptions, Tenant, Clock);
        Demo = new DemoService(new DemoOptions(demo), Bookings, Counters, Slots, Tables, Pickup, Rooms, Events, Capacity, Content, Tenant, Clock);
    }

    public ITenantContext Tenant { get; }
    public FakeTimeProvider Clock { get; }
    public InMemoryDatabase Db { get; }
    public InMemoryBookingStore Bookings { get; }
    public InMemoryCounterStore Counters { get; }
    public ContentCatalog Content { get; }
    public FakeEmailSender Mail { get; }
    public MailOptions MailOptions { get; }
    public Notifier Notifier { get; }
    public CapacityService Capacity { get; }
    public TableSlots Slots { get; }
    public TableBookingService Tables { get; }
    public AdminService Admin { get; }
    public DevisService Devis { get; }
    public DemoService Demo { get; }
    public RateLimiter Limiter { get; }
    public FakePaymentGateway Gateway { get; }
    public PaymentOptions PaymentOptions { get; }
    public PaymentService Payments { get; }
    public PickupSlots Pickup { get; }
    public BasketOrderService Baskets { get; }
    public EventBookingService Events { get; }
    public RoomNights Rooms { get; }
    public RoomBookingService RoomBookings { get; }
    public RoomCalendarService Calendar { get; }

    /// <summary>Sets the clock to a Paris wall-clock time.</summary>
    public void SetParis(int year, int month, int day, int hour, int minute) =>
        Clock.SetUtcNow(ParisTime.ToUtc(new DateOnly(year, month, day), new TimeOnly(hour, minute)));

    public static TableBookingRequest TableRequest(string date = "2026-12-10", string heure = "19:30", int couverts = 4, string langue = "fr") => new()
    {
        Date = date,
        Heure = heure,
        Couverts = couverts,
        Nom = "Claire Martin",
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = langue,
    };

    /// <summary>Friday 11 Dec 2026, 17:30 pickup: galettes (andouille, +2 €) ×2 and a caramel.</summary>
    public static BasketOrderRequest BasketRequest(string date = "2026-12-11", string heure = "17:30", string langue = "fr") => new()
    {
        Lignes =
        [
            new BasketLineRequest { Produit = "galettes", Quantite = 2, Option = 1 },
            new BasketLineRequest { Produit = "caramel", Quantite = 1 },
        ],
        Date = date,
        Heure = heure,
        Nom = "Claire Martin",
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = langue,
    };

    public static EventBookingRequest EventRequest(string evenement = "contes", int places = 3, string langue = "fr") => new()
    {
        Evenement = evenement,
        Places = places,
        Nom = "Claire Martin",
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = langue,
    };

    public static RoomBookingRequest RoomRequest(string chambre = "lavandiere", string arrivee = "2026-12-16", string depart = "2026-12-18", string langue = "fr", int personnes = 2) => new()
    {
        Chambre = chambre,
        Arrivee = arrivee,
        Depart = depart,
        Personnes = personnes,
        Nom = "Claire Martin",
        Telephone = "06 00 00 00 00",
        Email = "claire@example.test",
        Langue = langue,
    };

    public async Task<Booking> CreateStayAsync(RoomBookingRequest? request = null)
    {
        var r = request ?? RoomRequest();
        var validation = RoomBookings.Validate(r);
        Assert.True(validation.IsValid, string.Join("; ", validation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        var result = await RoomBookings.CreateAsync(r, CancellationToken.None);
        return (await Bookings.GetAsync(Assert.IsType<RoomBookingResult.Created>(result).Booking.Id, CancellationToken.None))!;
    }

    public async Task<Booking> CreateBasketAsync(BasketOrderRequest? request = null)
    {
        var r = request ?? BasketRequest();
        var validation = Baskets.Validate(r);
        Assert.True(validation.IsValid, string.Join("; ", validation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        var result = await Baskets.CreateAsync(r, CancellationToken.None);
        return (await Bookings.GetAsync(Assert.IsType<BasketOrderResult.Created>(result).Booking.Id, CancellationToken.None))!;
    }

    public async Task<Booking> CreateTableAsync(TableBookingRequest? request = null)
    {
        var r = request ?? TableRequest();
        var validation = Tables.Validate(r);
        Assert.True(validation.IsValid, string.Join("; ", validation.Errors.Select(e => $"{e.Key}: {string.Join(",", e.Value)}")));
        var result = await Tables.CreateAsync(r, CancellationToken.None);
        return Assert.IsType<TableBookingResult.Created>(result).Booking;
    }
}

/// <summary>Small, stable content for rule tests (independent of the demo content the merchant edits).</summary>
public static class TestContent
{
    public static Dictionary<string, string> Files(int capacity = 10, int coversMax = 12, int pickupCapacity = 2, string checkIn = "16:00", string checkOut = "11:00")
    {
        string Day(string jour, bool midi, bool soir)
        {
            var services = new List<string>();
            if (midi)
            {
                services.Add($$"""{"service":"midi","debut":"12:00","fin":"14:00","derniere_arrivee":"13:30","pas_minutes":30,"capacite":{{capacity}}}""");
            }

            if (soir)
            {
                services.Add($$"""{"service":"soir","debut":"19:00","fin":"21:30","derniere_arrivee":"20:30","pas_minutes":30,"capacite":{{capacity}}}""");
            }

            return $$"""{"jour":"{{jour}}","services":[{{string.Join(",", services)}}]}""";
        }

        var jours = string.Join(",", Day("lundi", false, false), Day("mardi", true, true), Day("mercredi", true, true), Day("jeudi", true, true),
            Day("vendredi", true, true), Day("samedi", true, true), Day("dimanche", true, false));
        return new()
        {
            ["site.json"] = """{"nom":"La Longère","telephone":"+33 2 00 00 00 00","email":"contact@site.example","adresse":"2 chemin","code_postal":"56999","ville":"Kerbrenn","accroche_fr":"x","accroche_en":"x","activite_fr":"x","activite_en":"x","latitude":47,"longitude":-3,"cuisine":"x","gamme_prix":"€€","reseaux":[]}""",
            ["horaires.json"] = $$"""{"jours":[{{jours}}],"fermetures":[{"date":"2026-12-25","motif_fr":"Noël","motif_en":"Christmas"}],"retrait":{"jours":["vendredi","samedi"],"debut":"17:00","fin":"19:00","pas_minutes":30,"commandes_par_creneau":{{pickupCapacity}} },"chambres":{"arrivee":"{{checkIn}}","depart":"{{checkOut}}"},"couverts_max":{{coversMax}} }""",
            ["chambres/lavandiere.json"] = """{"titre_fr":"Lavandière","titre_en":"Lavandière","capacite":2,"prix_nuit":95,"acompte_pct":30}""",
            ["chambres/meunier.json"] = """{"titre_fr":"Meunier","titre_en":"Meunier","capacite":2,"prix_nuit":85.5,"acompte_pct":30}""",
            ["paniers/galettes.json"] = """{"titre_fr":"Galettes, lot de 6","titre_en":"Galettes, pack of 6","prix":21,"options":[{"nom_fr":"Complète","nom_en":"Ham","supplement":0},{"nom_fr":"Andouille","nom_en":"Andouille","supplement":2},{"nom_fr":"Champignons","nom_en":"Mushrooms","supplement":1,"epuise":true}],"delai_commande_h":23}""",
            ["paniers/caramel.json"] = """{"titre_fr":"Caramel","titre_en":"Caramel","prix":6.5,"options":[],"delai_commande_h":23}""",
            ["evenements/contes.json"] = """{"titre_fr":"Soirée contes","titre_en":"Tales evening","date":"2026-12-18","heure":"19:30","places":5,"prix":18}""",
            ["evenements/fest-noz.json"] = """{"titre_fr":"Fest-noz","titre_en":"Fest-noz","date":"2026-12-19","heure":"20:00","places":40,"prix":0}""",
        };
    }
}
