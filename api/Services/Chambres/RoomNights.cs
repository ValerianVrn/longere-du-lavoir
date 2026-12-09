using System.Globalization;
using Longere.Api.Services.Content;

namespace Longere.Api.Services.Chambres;

/// <summary>
/// Room calendar rules. A stay occupies the nights [arrival, departure[: the departure day is free for the next arrival.
/// Each night of a room is a capacity counter of 1, shared by stays (paid or awaiting payment) and merchant blocks.
/// </summary>
public sealed class RoomNights(IContentCatalog content, TimeProvider clock)
{
    public const int MaxNights = 14;
    public const int MaxDaysAhead = 365;

    /// <summary>Check-in time in Paris (content, D7), used for the stored start (admin list, emails).</summary>
    public TimeOnly CheckIn => TimeOnly.ParseExact(content.Horaires.Chambres.Arrivee, "HH:mm", CultureInfo.InvariantCulture);

    /// <summary>Check-out time in Paris (content, D7), used for the stored end (retention).</summary>
    public TimeOnly CheckOut => TimeOnly.ParseExact(content.Horaires.Chambres.Depart, "HH:mm", CultureInfo.InvariantCulture);

    public IReadOnlyList<Chambre> All => content.Chambres;

    public Chambre? Room(string? id) => content.Chambres.FirstOrDefault(c => c.Id == id);

    public static string CounterKey(string roomId, DateOnly night) =>
        $"nuit:{roomId}:{night.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    public static IReadOnlyList<DateOnly> Nights(DateOnly arrival, DateOnly departure)
    {
        var nights = new List<DateOnly>();
        for (var d = arrival; d < departure; d = d.AddDays(1))
        {
            nights.Add(d);
        }

        return nights;
    }

    public DateOnly Today => ParisTime.Today(clock);

    /// <summary>Checks a stay's dates; returns an error message or null.</summary>
    public string? Check(DateOnly arrival, DateOnly departure)
    {
        if (departure <= arrival)
        {
            return "Le départ doit suivre l'arrivée.";
        }

        if (arrival < Today)
        {
            return "Date d'arrivée passée.";
        }

        if (arrival > Today.AddDays(MaxDaysAhead))
        {
            return "Réservation possible jusqu'à un an à l'avance.";
        }

        return departure.DayNumber - arrival.DayNumber > MaxNights ? $"{MaxNights} nuits au plus." : null;
    }

    public DateTimeOffset Start(DateOnly arrival) => ParisTime.ToUtc(arrival, CheckIn);

    public DateTimeOffset End(DateOnly departure) => ParisTime.ToUtc(departure, CheckOut);

    /// <summary>Arrival and departure dates (Paris) of a stored stay or block.</summary>
    public static (DateOnly Arrival, DateOnly Departure) Dates(Bookings.Booking b) =>
        (DateOnly.FromDateTime(ParisTime.ToParis(b.Debut)), DateOnly.FromDateTime(ParisTime.ToParis(b.Fin)));
}
