using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Tables;

namespace Longere.Api.Services.Admin;

/// <summary>Demo settings: DEMO_MODE=true allows the reset route (A6). Never true for a real client.</summary>
public sealed record DemoOptions(bool Enabled);

/// <summary>Purges the tenant's data and loads a sample day, close to the mockup (A6).</summary>
public sealed class DemoService(
    DemoOptions options,
    IBookingStore bookings,
    ICounterStore counters,
    TableSlots slots,
    TableBookingService tables,
    PickupSlots pickup,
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
        if (await capacity.TryApplyAsync([new CapacityChange(key, 1, pickup.Capacity, fin.AddDays(1))], ct) == CapacityResult.Ok)
        {
            await bookings.CreateAsync(booking, ct);
        }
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
