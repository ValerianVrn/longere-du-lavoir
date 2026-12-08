using Longere.Api.Services.Bookings;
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
