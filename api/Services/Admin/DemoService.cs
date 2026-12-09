using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Chambres;
using Longere.Api.Services.Content;
using Longere.Api.Services.Evenements;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Tables;

namespace Longere.Api.Services.Admin;

/// <summary>Demo settings: DEMO_MODE=true allows the reset route (A6). Never true for a real client.</summary>
public sealed record DemoOptions(bool Enabled);

/// <summary>
/// Purges the tenant's data and loads a sample day, close to the mockup (A6), plus a paid stay, event seat and basket so every
/// admin tab has content (I6). Paid items are stored as if the Stripe webhook had confirmed them: no Stripe call, no email,
/// capacity held like real ones.
/// </summary>
public sealed class DemoService(
    DemoOptions options,
    IBookingStore bookings,
    ICounterStore counters,
    TableSlots slots,
    TableBookingService tables,
    PickupSlots pickup,
    RoomNights rooms,
    EventBookingService events,
    CapacityService capacity,
    IContentCatalog content,
    ITenantContext tenant,
    TimeProvider clock)
{
    public bool Enabled => options.Enabled;

    public async Task<DateOnly> ResetAsync(CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new InvalidOperationException("Demo reset is disabled (DEMO_MODE is not true).");
        }

        await bookings.DeleteAllAsync(ct);
        await counters.DeleteAllAsync(ct);

        var day = NextOpenDay(ParisTime.Today(clock));
        var all = slots.All(day);
        var midi = all.Where(s => s.Service == "midi").ToList();
        var soir = all.Where(s => s.Service == "soir").ToList();

        await SeedTableAsync(day, midi, 1, 4, "Anne Morvan", "06 00 00 01 12", [], null, accept: false, ct);
        await SeedTableAsync(day, midi, 2, 2, "Thomas Riou", "06 00 00 02 34", [], null, accept: true, ct);
        await SeedTableAsync(day, soir, 1, 6, "Julie Tanguy", "06 00 00 05 90", ["chaise-haute"], "Anniversaire de notre fille", accept: false, ct);
        await SeedTableAsync(day, soir, 2, 2, "Paul Jégou", "06 00 00 06 21", [], null, accept: false, ct);
        await SeedPaidBasketAsync(ct);
        await SeedPaidStayAsync(ParisTime.Today(clock).AddDays(1), ct);
        await SeedPaidSeatAsync(ct);
        await SeedQuoteAsync(ct);
        return day;
    }

    private DateOnly NextOpenDay(DateOnly from)
    {
        for (var d = from; d < from.AddDays(14); d = d.AddDays(1))
        {
            if (slots.All(d).Count > 0)
            {
                return d;
            }
        }

        return from;
    }

    /// <summary>A group quote request two weeks ahead, not handled yet (no email).</summary>
    private async Task SeedQuoteAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var date = ParisTime.Today(clock).AddDays(14);
        var fin = ParisTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        await bookings.CreateAsync(
            new Booking
            {
                Id = Ids.New("dev"),
                TenantId = tenant.Id,
                Type = BookingType.Devis,
                Statut = BookingStatus.Nouvelle,
                RessourceId = "groupe",
                Debut = ParisTime.ToUtc(date, TimeOnly.MinValue),
                Fin = fin,
                Quantite = 18,
                Note = "Repas de fin d'année de notre association, avec un menu unique si possible.",
                Client = new Client("Gwenaëlle Le Bihan", "06 00 00 07 45", "gwen@example.test", "fr"),
                Historique = [new HistoryEntry(BookingStatus.Nouvelle, now, "demo")],
                CreeLe = now,
                Ttl = Retention.TtlSeconds(fin, now),
            },
            ct);
    }

    /// <summary>A basket already paid, on the first pickup slot that's still open (no Stripe call).</summary>
    private async Task SeedPaidBasketAsync(CancellationToken ct)
    {
        var slot = pickup.Upcoming().SelectMany(d => d.Slots).FirstOrDefault();
        var product = content.Paniers.OrderBy(p => p.Options.Count == 0).FirstOrDefault();
        if (slot is null || product is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var option = product.Options.Count > 0 ? 0 : (int?)null;
        var label = option is null ? product.TitreFr : $"{product.TitreFr} ({product.Options[0].NomFr})";
        var unit = BasketOrderService.Cents(product.Prix + (option is null ? 0m : product.Options[0].Supplement));
        var fin = ParisTime.ToUtc(slot.Date, slot.Fin);
        var key = PickupSlots.CounterKey(slot.Date, slot.Debut);
        var booking = new Booking
        {
            Id = Ids.New("cmd"),
            TenantId = tenant.Id,
            Type = BookingType.Panier,
            Statut = BookingStatus.Confirmee,
            RessourceId = "retrait",
            Debut = ParisTime.ToUtc(slot.Date, slot.Debut),
            Fin = fin,
            Quantite = 1,
            Options = [new BookingLine(product.Id, label, 1, option, unit)],
            MontantCentimes = unit,
            StripeSessionId = "cs_demo",
            Client = new Client("Lucie Le Gall", "06 00 00 07 45", "lucie@example.test", "fr"),
            Historique = [new HistoryEntry(BookingStatus.EnAttentePaiement, now, "client"), new HistoryEntry(BookingStatus.Confirmee, now, "demo")],
            Verrous = [new Verrou(key, 1)],
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
        await SeedPaidAsync(booking, [new CapacityChange(key, 1, pickup.Capacity, fin.AddDays(1))], ct);
    }

    /// <summary>A two-night stay arriving on <paramref name="arrival"/>, deposit paid, in the first room free those nights.</summary>
    private async Task SeedPaidStayAsync(DateOnly arrival, CancellationToken ct)
    {
        var departure = arrival.AddDays(2);
        var nights = RoomNights.Nights(arrival, departure);
        var now = clock.GetUtcNow();
        var fin = rooms.End(departure);
        foreach (var room in rooms.All)
        {
            var price = RoomBookingService.Price(room, nights.Count);
            var verrous = nights.Select(n => new Verrou(RoomNights.CounterKey(room.Id, n), 1)).ToList();
            var booking = Paid(new Booking
            {
                Id = Ids.New(),
                TenantId = tenant.Id,
                Type = BookingType.Chambre,
                Statut = BookingStatus.Confirmee,
                RessourceId = room.Id,
                Debut = rooms.Start(arrival),
                Fin = fin,
                Quantite = Math.Min(2, room.Capacite),
                Options = [new BookingLine(room.Id, $"Chambre {room.TitreFr}", price.Nuits, null, BasketOrderService.Cents(room.PrixNuit))],
                MontantCentimes = price.AcompteCentimes,
                Client = new Client("Hélène Guillou", "06 00 00 08 63", "helene@example.test", "fr"),
                Verrous = verrous,
                CreeLe = now,
                Ttl = Retention.TtlSeconds(fin, now),
            });
            if (await SeedPaidAsync(booking, verrous.Select(v => new CapacityChange(v.Cle, 1, 1, fin.AddDays(1))).ToList(), ct))
            {
                return;
            }
        }
    }

    /// <summary>Two seats paid for the next paid event (the next event when none is paid).</summary>
    private async Task SeedPaidSeatAsync(CancellationToken ct)
    {
        var upcoming = events.Upcoming();
        var ev = upcoming.FirstOrDefault(e => e.Prix > 0) ?? upcoming.FirstOrDefault();
        if (ev is null)
        {
            return;
        }

        const int seats = 2;
        var debut = EventBookingService.Start(ev);
        var fin = debut + EventBookingService.Duration;
        var key = EventBookingService.CounterKey(ev.Id);
        var booking = Paid(new Booking
        {
            Id = Ids.New(),
            TenantId = tenant.Id,
            Type = BookingType.Evenement,
            Statut = BookingStatus.Confirmee,
            RessourceId = ev.Id,
            Debut = debut,
            Fin = fin,
            Quantite = seats,
            MontantCentimes = BasketOrderService.Cents(ev.Prix) * seats,
            Client = new Client("Erwan Le Floch", "06 00 00 09 17", "erwan@example.test", "fr"),
            Verrous = [new Verrou(key, seats)],
            CreeLe = clock.GetUtcNow(),
            Ttl = Retention.TtlSeconds(fin, clock.GetUtcNow()),
        });
        await SeedPaidAsync(booking, [new CapacityChange(key, seats, ev.Places, fin.AddDays(1))], ct);
    }

    /// <summary>Confirmed as by the Stripe webhook (paid items) or accepted by the merchant (free event).</summary>
    private Booking Paid(Booking b)
    {
        var now = clock.GetUtcNow();
        var first = b.MontantCentimes > 0 ? BookingStatus.EnAttentePaiement : BookingStatus.Demandee;
        return b with
        {
            StripeSessionId = b.MontantCentimes > 0 ? "cs_demo" : null,
            Historique = [new HistoryEntry(first, now, "client"), new HistoryEntry(BookingStatus.Confirmee, now, "demo")],
        };
    }

    /// <summary>Holds the capacity, then stores the booking; nothing is stored when the capacity is taken.</summary>
    private async Task<bool> SeedPaidAsync(Booking booking, IReadOnlyList<CapacityChange> changes, CancellationToken ct)
    {
        if (await capacity.TryApplyAsync(changes, ct) != CapacityResult.Ok)
        {
            return false;
        }

        await bookings.CreateAsync(booking, ct);
        return true;
    }

    private async Task SeedTableAsync(
        DateOnly day, IReadOnlyList<TableSlot> service, int index, int covers, string name, string phone,
        IReadOnlyList<string> requests, string? note, bool accept, CancellationToken ct)
    {
        if (service.Count == 0)
        {
            return;
        }

        var slot = service[Math.Min(index, service.Count - 1)];
        var request = new TableBookingRequest
        {
            Date = day.ToString("yyyy-MM-dd"),
            Heure = slot.Label,
            Couverts = covers,
            Nom = name,
            Telephone = phone,
            Email = $"{name.Split(' ')[0].ToLowerInvariant()}@example.test",
            Langue = "fr",
            DemandesParticulieres = requests,
            Note = note,
        };
        if (await tables.CreateAsync(request, ct, notify: false) is TableBookingResult.Created { Booking: var b } && accept)
        {
            await bookings.ReplaceAsync(b.WithStatus(BookingStatus.Confirmee, clock.GetUtcNow(), "demo"), ct);
        }
    }
}
