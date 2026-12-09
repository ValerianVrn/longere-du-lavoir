using System.Globalization;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Longere.Api.Services.Paniers;
using Longere.Api.Services.Payments;

namespace Longere.Api.Services.Chambres;

public sealed class RoomBookingRequest
{
    public string? Chambre { get; init; }
    public string? Arrivee { get; init; }
    public string? Depart { get; init; }
    /// <summary>Number of guests, 1 to the room's capacity (D8). Stored as the booking's quantity.</summary>
    public int Personnes { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    /// <summary>Honeypot.</summary>
    public string? Website { get; init; }
}

public sealed record NightAvailability(string Date, bool Libre);

public sealed record RoomMonth(string Chambre, string Mois, IReadOnlyList<NightAvailability> Nuits);

/// <summary>Price of a stay, computed by the server from the content (amounts in cents, computed in decimal).</summary>
public sealed record StayPrice(int Nuits, long TotalCentimes, long AcompteCentimes, long SoldeCentimes);

public abstract record RoomBookingResult
{
    public sealed record Created(Booking Booking, string Url) : RoomBookingResult;

    /// <summary>A night of the stay is taken (stay, payment in progress or block).</summary>
    public sealed record Overlap : RoomBookingResult;

    public sealed record PaymentFailed : RoomBookingResult;

    /// <summary>Honeypot filled: answer like a success, store nothing.</summary>
    public sealed record Ignored(string FakeId, string Url) : RoomBookingResult;
}

/// <summary>Room stays (P4): 30 % deposit (spec 13.2) paid through Stripe Checkout, confirmed by the webhook only.</summary>
public sealed class RoomBookingService(
    RoomNights rooms,
    CapacityService capacity,
    IBookingStore store,
    PaymentService payments,
    ITenantContext tenant,
    TimeProvider clock)
{
    public static StayPrice Price(Chambre room, int nights)
    {
        var total = room.PrixNuit * nights;
        var deposit = Math.Round(total * room.AcomptePct / 100m, 2, MidpointRounding.AwayFromZero);
        var totalCents = BasketOrderService.Cents(total);
        var depositCents = BasketOrderService.Cents(deposit);
        return new StayPrice(nights, totalCents, depositCents, totalCents - depositCents);
    }

    /// <returns>Null when the room is unknown.</returns>
    public async Task<RoomMonth?> MonthAsync(string roomId, int year, int month, CancellationToken ct)
    {
        if (rooms.Room(roomId) is null)
        {
            return null;
        }

        var first = new DateOnly(year, month, 1);
        var nights = Enumerable.Range(0, DateTime.DaysInMonth(year, month)).Select(first.AddDays).ToList();
        var used = await capacity.UsedAsync(nights.Select(n => RoomNights.CounterKey(roomId, n)).ToList(), ct);
        var today = rooms.Today;
        var last = today.AddDays(RoomNights.MaxDaysAhead);
        return new RoomMonth(
            roomId,
            first.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            nights.Select(n => new NightAvailability(
                n.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                n >= today && n <= last && used[RoomNights.CounterKey(roomId, n)] == 0)).ToList());
    }

    public Validation Validate(RoomBookingRequest r)
    {
        var v = new Validation();
        if (rooms.Room(r.Chambre) is not { } room)
        {
            v.Add("chambre", "Chambre inconnue.");
        }
        else
        {
            v.Range("personnes", r.Personnes, 1, room.Capacite);
        }

        var arrival = v.Date("arrivee", r.Arrivee);
        var departure = v.Date("depart", r.Depart);
        if (arrival is { } a && departure is { } d && rooms.Check(a, d) is { } error)
        {
            v.Add("depart", error);
        }

        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        return v;
    }

    /// <summary>Holds the nights, stores the stay as awaiting payment and creates the Checkout session. Call <see cref="Validate"/> first.</summary>
    public async Task<RoomBookingResult> CreateAsync(RoomBookingRequest r, CancellationToken ct)
    {
        var english = r.Langue == "en";
        if (!string.IsNullOrEmpty(r.Website))
        {
            var fake = Ids.New();
            return new RoomBookingResult.Ignored(fake, english ? $"/en/thank-you?ref={fake}" : $"/merci?ref={fake}");
        }

        var room = rooms.Room(r.Chambre)!;
        var arrival = DateOnly.ParseExact(r.Arrivee!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var departure = DateOnly.ParseExact(r.Depart!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var nights = RoomNights.Nights(arrival, departure);
        var price = Price(room, nights.Count);
        var booking = NewBooking(r, room, arrival, departure, price);

        var changes = nights.Select(n => new CapacityChange(RoomNights.CounterKey(room.Id, n), 1, 1, booking.Fin.AddDays(1))).ToList();
        if (await capacity.TryApplyAsync(changes, ct) == CapacityResult.Full)
        {
            return new RoomBookingResult.Overlap();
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

        var title = english ? room.TitreEn : room.TitreFr;
        var label = english
            ? $"{room.AcomptePct} % deposit · {title} room, {nights.Count} night(s) from {arrival.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
            : $"Acompte {room.AcomptePct} % · Chambre {title}, {nights.Count} nuit(s) à partir du {arrival.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";
        var cancel = english ? $"/en/rooms/{room.Id}" : $"/chambres/{room.Id}";
        var url = await payments.StartCheckoutAsync(booking, [new CheckoutLine(label, price.AcompteCentimes, 1)], cancel, ct);
        return url is null ? new RoomBookingResult.PaymentFailed() : new RoomBookingResult.Created(booking, url);
    }

    private Booking NewBooking(RoomBookingRequest r, Chambre room, DateOnly arrival, DateOnly departure, StayPrice price)
    {
        var now = clock.GetUtcNow();
        var fin = RoomNights.End(departure);
        return new Booking
        {
            Id = Ids.New(),
            TenantId = tenant.Id,
            Type = BookingType.Chambre,
            Statut = BookingStatus.EnAttentePaiement,
            RessourceId = room.Id,
            Debut = RoomNights.Start(arrival),
            Fin = fin,
            Quantite = r.Personnes,
            // The stay itself (nights × price) is kept for the merchant; the amount charged online is the deposit.
            Options = [new BookingLine(room.Id, $"Chambre {room.TitreFr}", price.Nuits, null, BasketOrderService.Cents(room.PrixNuit))],
            MontantCentimes = price.AcompteCentimes,
            Client = new Client(r.Nom!.Trim(), r.Telephone!.Trim(), r.Email!.Trim(), r.Langue!),
            Historique = [new HistoryEntry(BookingStatus.EnAttentePaiement, now, "client")],
            Verrous = RoomNights.Nights(arrival, departure).Select(n => new Verrou(RoomNights.CounterKey(room.Id, n), 1)).ToList(),
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
    }
}
