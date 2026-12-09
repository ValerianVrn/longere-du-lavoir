using System.Globalization;
using Longere.Api.Services.Content;

namespace Longere.Api.Services.Tables;

/// <param name="Capacite">Covers for the whole service, shared by all its arrival slots.</param>
public sealed record TableSlot(string Service, TimeOnly Heure, int Capacite)
{
    public string Label => Heure.ToString("HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Bookable table slots of a day, from horaires.json (weekly hours, exceptional closures).</summary>
public sealed class TableSlots(IContentCatalog content, TimeProvider clock)
{
    /// <summary>How far ahead a table can be booked.</summary>
    public const int MaxDaysAhead = 60;

    public Fermeture? Closure(DateOnly date) =>
        content.Horaires.Fermetures.FirstOrDefault(f => f.Date == date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>Every slot of the day, past ones included; empty on a closed day.</summary>
    public IReadOnlyList<TableSlot> All(DateOnly date)
    {
        if (Closure(date) is not null)
        {
            return [];
        }

        // horaires.jours starts on Monday.
        var index = ((int)date.DayOfWeek + 6) % 7;
        var day = content.Horaires.Jours[index];
        var slots = new List<TableSlot>();
        foreach (var service in day.Services)
        {
            var last = Time(service.DerniereArrivee);
            for (var t = Time(service.Debut); t <= last; t = t.AddMinutes(service.PasMinutes))
            {
                slots.Add(new TableSlot(service.Service, t, service.Capacite));
                if (t.AddMinutes(service.PasMinutes) < t)
                {
                    break; // midnight wrap guard
                }
            }
        }

        return slots;
    }

    /// <summary>Slots still bookable now: not in the past (Europe/Paris), within the booking window.</summary>
    public IReadOnlyList<TableSlot> Bookable(DateOnly date)
    {
        var now = ParisTime.Now(clock);
        var today = DateOnly.FromDateTime(now);
        if (date < today || date > today.AddDays(MaxDaysAhead))
        {
            return [];
        }

        var slots = All(date);
        return date == today ? slots.Where(s => s.Heure > TimeOnly.FromDateTime(now)).ToList() : slots;
    }

    /// <summary>One covers counter per date and service (spec 15.1): <c>capacite</c> is for the whole lunch or dinner.</summary>
    public static string CounterKey(DateOnly date, string service) =>
        $"table:{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}:{service}";

    private static TimeOnly Time(string hhmm) => TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);
}
