using System.Globalization;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Longere.Api.Services.Mail;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Payments;

namespace Longere.Api.Services.Evenements;

public sealed class EventBookingRequest
{
    public string? Evenement { get; init; }
    public int Places { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    /// <summary>Honeypot.</summary>
    public string? Website { get; init; }
}

public sealed record EventAvailability(string Id, int Restant);

public abstract record EventBookingResult
{
    /// <summary>Free event: a request for the merchant (A3). Paid event: <paramref name="Url"/> leads to Stripe Checkout.</summary>
    public sealed record Created(Booking Booking, string? Url) : EventBookingResult;

    public sealed record Full : EventBookingResult;

    public sealed record PaymentFailed : EventBookingResult;

    /// <summary>Honeypot filled: answer like a success, store nothing.</summary>
    public sealed record Ignored(string FakeId) : EventBookingResult;
}

/// <summary>Seats for an evening (P6): free events are accepted by hand, paid ones are confirmed by the Stripe webhook.</summary>
public sealed class EventBookingService(
    CapacityService capacity,
    IBookingStore store,
    PaymentService payments,
    Notifier notifier,
    IContentCatalog content,
    ITenantContext tenant,
    TimeProvider clock)
{
    public const int MaxPlaces = 10;

    /// <summary>Used for the end time, so for retention.</summary>
    private static readonly TimeSpan Duration = TimeSpan.FromHours(3);

    public static string CounterKey(string eventId) => $"evenement:{eventId}";

    public IReadOnlyList<Evenement> Upcoming() =>
        content.Evenements.Where(e => Start(e) > clock.GetUtcNow()).OrderBy(Start).ToList();

    public async Task<IReadOnlyList<EventAvailability>> AvailabilityAsync(CancellationToken ct)
    {
        var events = Upcoming();
        var used = await capacity.UsedAsync(events.Select(e => CounterKey(e.Id)).ToList(), ct);
        return events.Select(e => new EventAvailability(e.Id, Math.Max(0, e.Places - used[CounterKey(e.Id)]))).ToList();
    }

    public Validation Validate(EventBookingRequest r)
    {
        var v = new Validation();
        if (Upcoming().All(e => e.Id != r.Evenement))
        {
            v.Add("evenement", "Soirée inconnue ou passée.");
        }

        v.Range("places", r.Places, 1, MaxPlaces);
        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        return v;
    }

    public async Task<EventBookingResult> CreateAsync(EventBookingRequest r, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(r.Website))
        {
            return new EventBookingResult.Ignored(Ids.New());
        }

        var ev = content.Evenements.Single(e => e.Id == r.Evenement);
        var paid = ev.Prix > 0;
        var booking = NewBooking(r, ev, paid);
        if (await capacity.TryApplyAsync([new CapacityChange(CounterKey(ev.Id), r.Places, ev.Places, booking.Fin.AddDays(1))], ct) == CapacityResult.Full)
        {
            return new EventBookingResult.Full();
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

        if (!paid)
        {
            await notifier.BookingReceivedAsync(booking, ct);
            return new EventBookingResult.Created(booking, null);
        }

        var english = r.Langue == "en";
        var line = new CheckoutLine(english ? ev.TitreEn : ev.TitreFr, BasketOrderService.Cents(ev.Prix), r.Places);
        var url = await payments.StartCheckoutAsync(booking, [line], english ? "/en/events" : "/agenda", ct);
        return url is null ? new EventBookingResult.PaymentFailed() : new EventBookingResult.Created(booking, url);
    }

    private static DateTimeOffset Start(Evenement e) =>
        ParisTime.ToUtc(
            DateOnly.ParseExact(e.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeOnly.ParseExact(e.Heure, "HH:mm", CultureInfo.InvariantCulture));

    private Booking NewBooking(EventBookingRequest r, Evenement ev, bool paid)
    {
        var now = clock.GetUtcNow();
        var debut = Start(ev);
        var fin = debut + Duration;
        var statut = paid ? BookingStatus.EnAttentePaiement : BookingStatus.Demandee;
        return new Booking
        {
            Id = Ids.New(),
            TenantId = tenant.Id,
            Type = BookingType.Evenement,
            Statut = statut,
            RessourceId = ev.Id,
            Debut = debut,
            Fin = fin,
            Quantite = r.Places,
            MontantCentimes = paid ? BasketOrderService.Cents(ev.Prix) * r.Places : 0,
            Client = new Client(r.Nom!.Trim(), r.Telephone!.Trim(), r.Email!.Trim(), r.Langue!),
            Historique = [new HistoryEntry(statut, now, "client")],
            Verrous = [new Verrou(CounterKey(ev.Id), r.Places)],
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
    }
}
