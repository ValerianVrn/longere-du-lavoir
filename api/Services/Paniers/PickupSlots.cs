using System.Globalization;
using Longere.Api.Services.Content;

namespace Longere.Api.Services.Paniers;

public sealed record PickupSlot(DateOnly Date, TimeOnly Debut, TimeOnly Fin)
{
    public string Label => Debut.ToString("HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>Takeaway pickup slots from horaires.json → retrait. Exceptional closures apply.</summary>
public sealed class PickupSlots(IContentCatalog content, TimeProvider clock)
{
    /// <summary>How far ahead a basket can be ordered.</summary>
    public const int MaxDaysAhead = 21;

    private static readonly string[] Weekdays = ["lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi", "dimanche"];

    public int Capacity => content.Horaires.Retrait.CommandesParCreneau;

    public IReadOnlyList<PickupSlot> All(DateOnly date)
    {
        var r = content.Horaires.Retrait;
        var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (!r.Jours.Contains(Weekdays[((int)date.DayOfWeek + 6) % 7]) || content.Horaires.Fermetures.Any(f => f.Date == key))
        {
            return [];
        }

        var slots = new List<PickupSlot>();
        var end = Time(r.Fin);
        for (var t = Time(r.Debut); t.AddMinutes(r.PasMinutes) <= end && t.AddMinutes(r.PasMinutes) > t; t = t.AddMinutes(r.PasMinutes))
        {
            slots.Add(new PickupSlot(date, t, t.AddMinutes(r.PasMinutes)));
        }

        return slots;
    }

    /// <summary>Pickup days from today, within the order window, with their slots that haven't started yet.</summary>
    public IReadOnlyList<(DateOnly Date, IReadOnlyList<PickupSlot> Slots)> Upcoming()
    {
        var now = ParisTime.Now(clock);
        var today = DateOnly.FromDateTime(now);
        var result = new List<(DateOnly, IReadOnlyList<PickupSlot>)>();
        for (var d = today; d <= today.AddDays(MaxDaysAhead); d = d.AddDays(1))
        {
            var slots = All(d).Where(s => d > today || s.Debut > TimeOnly.FromDateTime(now)).ToList();
            if (slots.Count > 0)
            {
                result.Add((d, slots));
            }
        }

        return result;
    }

    /// <summary>Last moment to order for a pickup slot: its start minus the longest notice of the basket's products.</summary>
    public static DateTimeOffset Deadline(PickupSlot slot, int noticeHours) =>
        ParisTime.ToUtc(slot.Date, slot.Debut).AddHours(-noticeHours);

    public static string CounterKey(DateOnly date, TimeOnly time) => $"retrait:{date:yyyy-MM-dd}:{time:HH\\:mm}";

    private static TimeOnly Time(string hhmm) => TimeOnly.ParseExact(hhmm, "HH:mm", CultureInfo.InvariantCulture);
}
