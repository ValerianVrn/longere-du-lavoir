using System.Globalization;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Longere.Api.Services.Payments;

namespace Longere.Api.Services.Paniers;

public sealed class BasketLineRequest
{
    public string? Produit { get; init; }
    public int Quantite { get; init; }
    /// <summary>Index in the product's options; required when the product has options.</summary>
    public int? Option { get; init; }
}

public sealed class BasketOrderRequest
{
    public IReadOnlyList<BasketLineRequest>? Lignes { get; init; }
    public string? Date { get; init; }
    public string? Heure { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    /// <summary>Honeypot.</summary>
    public string? Website { get; init; }
}

public sealed record PickupSlotAvailability(string Heure, string Fin, DateTimeOffset Debut, int Restant);

public sealed record PickupDay(string Date, IReadOnlyList<PickupSlotAvailability> Creneaux);

public sealed record BasketAvailability(IReadOnlyList<PickupDay> Jours);

public abstract record BasketOrderResult
{
    public sealed record Created(Booking Booking, string Url) : BasketOrderResult;

    public sealed record Full : BasketOrderResult;

    public sealed record TooLate(DateTimeOffset Deadline) : BasketOrderResult;

    public sealed record PaymentFailed : BasketOrderResult;

    /// <summary>Honeypot filled: answer like a success, store nothing.</summary>
    public sealed record Ignored(string FakeId, string Url) : BasketOrderResult;
}

/// <summary>Takeaway orders (P5): prices from the content, one order per pickup slot place, paid by Stripe Checkout.</summary>
public sealed class BasketOrderService(
    PickupSlots slots,
    CapacityService capacity,
    IBookingStore store,
    PaymentService payments,
    IContentCatalog content,
    ITenantContext tenant,
    TimeProvider clock)
{
    public const int MaxLines = 10;
    public const int MaxQuantity = 9;

    public async Task<BasketAvailability> AvailabilityAsync(CancellationToken ct)
    {
        var upcoming = slots.Upcoming();
        var keys = upcoming.SelectMany(d => d.Slots.Select(s => PickupSlots.CounterKey(s.Date, s.Debut))).ToList();
        var used = await capacity.UsedAsync(keys, ct);
        return new BasketAvailability(upcoming
            .Select(d => new PickupDay(
                d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.Slots.Select(s => new PickupSlotAvailability(
                    s.Label,
                    s.Fin.ToString("HH:mm", CultureInfo.InvariantCulture),
                    ParisTime.ToUtc(s.Date, s.Debut),
                    Math.Max(0, slots.Capacity - used[PickupSlots.CounterKey(s.Date, s.Debut)]))).ToList()))
            .ToList());
    }

    public Validation Validate(BasketOrderRequest r)
    {
        var v = new Validation();
        if (r.Lignes is not { Count: > 0 } lines || lines.Count > MaxLines)
        {
            v.Add("lignes", $"Entre 1 et {MaxLines} produits.");
        }
        else
        {
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var product = content.Paniers.FirstOrDefault(p => p.Id == line.Produit);
                if (product is null)
                {
                    v.Add($"lignes[{i}].produit", "Produit inconnu.");
                    continue;
                }

                v.Range($"lignes[{i}].quantite", line.Quantite, 1, MaxQuantity);
                var optionOk = product.Options.Count == 0
                    ? line.Option is null
                    : line.Option is { } o && o >= 0 && o < product.Options.Count;
                if (!optionOk)
                {
                    v.Add($"lignes[{i}].option", product.Options.Count == 0 ? "Ce produit n'a pas d'option." : "Choisissez une option.");
                }
                else if (line.Option is { } chosen && product.Options[chosen].Epuise)
                {
                    v.Add($"lignes[{i}].option", "Cette option est épuisée.");
                }
            }
        }

        var date = v.Date("date", r.Date);
        if (!TimeOnly.TryParseExact(r.Heure, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var heure))
        {
            v.Add("heure", "Heure au format HH:MM.");
        }
        else if (date is { } d && Slot(d, heure) is null)
        {
            v.Add("heure", "Créneau de retrait indisponible ce jour-là.");
        }

        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        return v;
    }

    /// <summary>Creates the order and its Checkout session. Call <see cref="Validate"/> first.</summary>
    public async Task<BasketOrderResult> CreateAsync(BasketOrderRequest r, CancellationToken ct)
    {
        var english = r.Langue == "en";
        if (!string.IsNullOrEmpty(r.Website))
        {
            var fake = Ids.New("cmd");
            return new BasketOrderResult.Ignored(fake, english ? $"/en/thank-you?ref={fake}" : $"/merci?ref={fake}");
        }

        var date = DateOnly.ParseExact(r.Date!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var slot = Slot(date, TimeOnly.ParseExact(r.Heure!, "HH:mm", CultureInfo.InvariantCulture))!;
        var lines = r.Lignes!.Select(l => (Request: l, Product: content.Paniers.Single(p => p.Id == l.Produit))).ToList();

        var deadline = PickupSlots.Deadline(slot, lines.Max(l => l.Product.DelaiCommandeH));
        if (clock.GetUtcNow() > deadline)
        {
            return new BasketOrderResult.TooLate(deadline);
        }

        var bookingLines = lines.Select(l => ToLine(l.Request, l.Product, english: false)).ToList();
        var booking = NewBooking(r, slot, bookingLines);
        var key = PickupSlots.CounterKey(slot.Date, slot.Debut);
        if (await capacity.TryApplyAsync([new CapacityChange(key, 1, slots.Capacity, booking.Fin.AddDays(1))], ct) == CapacityResult.Full)
        {
            return new BasketOrderResult.Full();
        }

        try
        {
            booking = await store.CreateAsync(booking, ct);
        }
        catch
        {
            await capacity.ReleaseAsync(booking, CancellationToken.None);
            throw;
        }

        var checkout = lines
            .Select(l => ToLine(l.Request, l.Product, english))
            .Select(l => new CheckoutLine(l.Libelle, l.PrixUnitaireCentimes, l.Quantite))
            .ToList();
        var url = await payments.StartCheckoutAsync(booking, checkout, english ? "/en/baskets/basket" : "/paniers/panier", ct);
        return url is null ? new BasketOrderResult.PaymentFailed() : new BasketOrderResult.Created(booking, url);
    }

    public static long Cents(decimal euros) => (long)Math.Round(euros * 100m, MidpointRounding.AwayFromZero);

    private PickupSlot? Slot(DateOnly date, TimeOnly heure) =>
        slots.Upcoming().Where(d => d.Date == date).SelectMany(d => d.Slots).FirstOrDefault(s => s.Debut == heure);

    private static BookingLine ToLine(BasketLineRequest l, Panier p, bool english)
    {
        var option = l.Option is { } o ? p.Options[o] : null;
        var title = english ? p.TitreEn : p.TitreFr;
        var label = option is null ? title : $"{title} ({(english ? option.NomEn : option.NomFr)})";
        return new BookingLine(p.Id, label, l.Quantite, l.Option, Cents(p.Prix + (option?.Supplement ?? 0m)));
    }

    private Booking NewBooking(BasketOrderRequest r, PickupSlot slot, IReadOnlyList<BookingLine> lines)
    {
        var now = clock.GetUtcNow();
        var debut = ParisTime.ToUtc(slot.Date, slot.Debut);
        var fin = ParisTime.ToUtc(slot.Date, slot.Fin);
        return new Booking
        {
            Id = Ids.New("cmd"),
            TenantId = tenant.Id,
            Type = BookingType.Panier,
            Statut = BookingStatus.EnAttentePaiement,
            RessourceId = "retrait",
            Debut = debut,
            Fin = fin,
            Quantite = lines.Sum(l => l.Quantite),
            Options = lines,
            MontantCentimes = lines.Sum(l => l.PrixUnitaireCentimes * l.Quantite),
            Client = new Client(r.Nom!.Trim(), r.Telephone!.Trim(), r.Email!.Trim(), r.Langue!),
            Historique = [new HistoryEntry(BookingStatus.EnAttentePaiement, now, "client")],
            Verrous = [new Verrou(PickupSlots.CounterKey(slot.Date, slot.Debut), 1)],
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
    }
}
