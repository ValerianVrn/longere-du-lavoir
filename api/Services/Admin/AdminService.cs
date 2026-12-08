using Longere.Api.Services.Bookings;
using Longere.Api.Services.Mail;

namespace Longere.Api.Services.Admin;

public sealed record AdminItem(
    string Id,
    string Type,
    string Statut,
    string Heure,
    DateTimeOffset Debut,
    DateTimeOffset Fin,
    int Quantite,
    string RessourceId,
    string Detail,
    string Nom,
    string Telephone,
    IReadOnlyList<string> DemandesParticulieres,
    string? Note,
    long MontantCentimes);

public sealed record AdminDay(string Date, int ATraiter, IReadOnlyList<AdminItem> Demandes);

public abstract record StatusChangeResult
{
    public sealed record Changed(Booking Booking) : StatusChangeResult;

    public sealed record NotFound : StatusChangeResult;

    public sealed record InvalidTransition(string From, string To) : StatusChangeResult;
}

/// <summary>The merchant's day (A2) and accept/refuse/cancel (A3).</summary>
public sealed class AdminService(IBookingStore store, CapacityService capacity, Notifier notifier, TimeProvider clock)
{
    /// <summary>Statuses shown to the merchant (unpaid and expired checkouts are noise).</summary>
    private static readonly HashSet<string> Visible =
        [BookingStatus.Demandee, BookingStatus.Confirmee, BookingStatus.Refusee, BookingStatus.Annulee];

    public async Task<AdminDay> DayAsync(DateOnly date, CancellationToken ct)
    {
        await PurgeOldNotesAsync(ct);
        var from = ParisTime.ToUtc(date, TimeOnly.MinValue);
        var to = ParisTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        var bookings = await store.ListStartingAsync(from, to, ct);
        var items = bookings
            .Where(b => Visible.Contains(b.Statut))
            .OrderBy(b => b.Debut)
            .ThenBy(b => b.CreeLe)
            .Select(ToItem)
            .ToList();
        return new AdminDay(date.ToString("yyyy-MM-dd"), items.Count(i => i.Statut == BookingStatus.Demandee), items);
    }

    public async Task<StatusChangeResult> ChangeStatusAsync(string id, string statut, string by, CancellationToken ct)
    {
        var booking = await store.GetAsync(id, ct);
        if (booking is null)
        {
            return new StatusChangeResult.NotFound();
        }

        if (!StatusRules.MerchantMay(booking.Statut, statut))
        {
            return new StatusChangeResult.InvalidTransition(booking.Statut, statut);
        }

        // Status first (ETag-guarded), then release: a failure in between over-counts, never over-books.
        var updated = await store.ReplaceAsync(booking.WithStatus(statut, clock.GetUtcNow(), by), ct);
        if (StatusRules.Releases(statut))
        {
            await ReleaseAsync(updated, ct);
        }

        await notifier.StatusChangedAsync(updated, ct);
        return new StatusChangeResult.Changed(updated);
    }

    public Task ReleaseAsync(Booking b, CancellationToken ct) =>
        capacity.TryApplyAsync(
            b.Verrous.Select(v => new CapacityChange(v.Cle, -v.Quantite, int.MaxValue, b.Fin.AddDays(1))).ToList(),
            ct);

    /// <summary>
    /// The free-text note may hold health data: it is erased the day after the booking (spec section 9).
    /// The managed API has no timer trigger, so this runs whenever the merchant opens the admin page or a table is booked.
    /// </summary>
    public async Task<int> PurgeOldNotesAsync(CancellationToken ct)
    {
        var startOfToday = ParisTime.ToUtc(ParisTime.Today(clock), TimeOnly.MinValue);
        var purged = 0;
        foreach (var b in await store.ListWithNoteBeforeAsync(startOfToday, ct))
        {
            try
            {
                await store.ReplaceAsync(b with { Note = null }, ct);
                purged++;
            }
            catch (ConcurrencyException)
            {
                // Changed meanwhile: the next pass erases it.
            }
        }

        return purged;
    }

    private AdminItem ToItem(Booking b) => new(
        b.Id,
        b.Type,
        b.Statut,
        ParisTime.ToParis(b.Debut).ToString("HH:mm"),
        b.Debut,
        b.Fin,
        b.Quantite,
        b.RessourceId,
        notifier.Summary(b, english: false),
        b.Client.Nom,
        b.Client.Telephone,
        b.DemandesParticulieres,
        b.Note,
        b.MontantCentimes);
}
