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
    long MontantCentimes,
    string Email,
    DateTimeOffset CreeLe);

/// <summary>A group quote request in /admin (D2). <see cref="Message"/> is null once erased (day after the date).</summary>
public sealed record AdminQuote(
    string Id,
    string Statut,
    string Date,
    int Nombre,
    string Nom,
    string Telephone,
    string Email,
    string Langue,
    string? Message,
    DateTimeOffset CreeLe);

public sealed record AdminDay(string Date, int ATraiter, IReadOnlyList<AdminItem> Demandes);

/// <summary>Admin period (backlog H, I4): today, tomorrow, 7 days or 30 days. <see cref="Offset"/> is its first day after today.</summary>
public readonly record struct AdminPeriod(string Name, int Days, int Offset = 0)
{
    public static AdminPeriod? Parse(string? value) => value switch
    {
        "jour" => new AdminPeriod("jour", 1),
        "demain" => new AdminPeriod("demain", 1, 1),
        "7j" => new AdminPeriod("7j", 7),
        "30j" => new AdminPeriod("30j", 30),
        _ => null,
    };
}

/// <summary>
/// Summary tiles for the period's first day (today, or tomorrow with "demain"): covers per service (requested or confirmed
/// tables, lunch before 16:00), paid room arrivals, and the paid baskets of the next pickup day from that day that has some
/// (that day when there are none).
/// </summary>
public sealed record AdminTiles(string Date, int CouvertsMidi, int CouvertsSoir, int ArriveesChambres, string PaniersDate, int PaniersAPreparer);

/// <summary>
/// The new admin's view (F15/F16): requests of every type starting in the period (quotes whatever the period), sorted by date,
/// with the counts per type and the number to handle over the whole period, whatever <see cref="Type"/> filters.
/// </summary>
public sealed record AdminOverview(
    string Periode,
    string Du,
    string Au,
    string? Type,
    int ATraiter,
    IReadOnlyDictionary<string, int> Compteurs,
    AdminTiles Tuiles,
    IReadOnlyList<AdminItem> Demandes);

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

    /// <summary>Request types the admin lists and filters on (blocks are not requests).</summary>
    public static readonly string[] RequestTypes =
        [BookingType.Table, BookingType.Chambre, BookingType.Panier, BookingType.Evenement, BookingType.Devis];

    public static bool IsRequestType(string? type) => type is null || RequestTypes.Contains(type);

    /// <summary>Baskets are looked ahead this far for the "to prepare" tile, whatever the period.</summary>
    private const int BasketLookAheadDays = 8;

    private static readonly TimeOnly LunchEnds = new(16, 0);

    public async Task<AdminOverview> OverviewAsync(AdminPeriod period, string? type, CancellationToken ct)
    {
        await PurgeOldNotesAsync(ct);
        var first = ParisTime.Today(clock).AddDays(period.Offset);
        var from = ParisTime.ToUtc(first, TimeOnly.MinValue);
        var to = ParisTime.ToUtc(first.AddDays(period.Days), TimeOnly.MinValue);
        // One query over the period (and the basket look-ahead), one for quotes: both on the tenant's partition.
        var horizon = ParisTime.ToUtc(first.AddDays(Math.Max(period.Days, BasketLookAheadDays)), TimeOnly.MinValue);
        var dated = (await store.ListStartingAsync(from, horizon, ct))
            .Where(b => Visible.Contains(b.Statut) && b.Type is not (BookingType.Blocage or BookingType.Devis))
            .ToList();
        var quotes = await store.ListByTypeAsync(BookingType.Devis, ct);

        var all = dated.Where(b => b.Debut < to)
            .Concat(quotes.Where(q => q.Statut is BookingStatus.Nouvelle or BookingStatus.Traitee))
            .OrderBy(b => b.Debut)
            .ThenBy(b => b.CreeLe)
            .ToList();

        return new AdminOverview(
            period.Name,
            first.ToString("yyyy-MM-dd"),
            first.AddDays(period.Days - 1).ToString("yyyy-MM-dd"),
            type,
            all.Count(b => b.Statut is BookingStatus.Demandee or BookingStatus.Nouvelle),
            RequestTypes.ToDictionary(t => t, t => all.Count(b => b.Type == t)),
            Tiles(first, dated),
            [.. all.Where(b => type is null || b.Type == type).Select(ToItem)]);
    }

    private static AdminTiles Tiles(DateOnly day, IReadOnlyList<Booking> dated)
    {
        DateOnly Day(Booking b) => DateOnly.FromDateTime(ParisTime.ToParis(b.Debut));
        var tables = dated.Where(b => b.Type == BookingType.Table && Day(b) == day
            && b.Statut is BookingStatus.Demandee or BookingStatus.Confirmee).ToList();
        bool Lunch(Booking b) => TimeOnly.FromDateTime(ParisTime.ToParis(b.Debut)) < LunchEnds;
        var baskets = dated.Where(b => b.Type == BookingType.Panier && b.Statut == BookingStatus.Confirmee)
            .GroupBy(Day)
            .OrderBy(g => g.Key)
            .FirstOrDefault();
        return new AdminTiles(
            day.ToString("yyyy-MM-dd"),
            tables.Where(Lunch).Sum(b => b.Quantite),
            tables.Where(b => !Lunch(b)).Sum(b => b.Quantite),
            dated.Count(b => b.Type == BookingType.Chambre && b.Statut == BookingStatus.Confirmee && Day(b) == day),
            (baskets?.Key ?? day).ToString("yyyy-MM-dd"),
            baskets?.Count() ?? 0);
    }

    public async Task<AdminDay> DayAsync(DateOnly date, CancellationToken ct)
    {
        await PurgeOldNotesAsync(ct);
        var from = ParisTime.ToUtc(date, TimeOnly.MinValue);
        var to = ParisTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        var bookings = await store.ListStartingAsync(from, to, ct);
        var items = bookings
            .Where(b => Visible.Contains(b.Statut) && b.Type != BookingType.Blocage)
            .OrderBy(b => b.Debut)
            .ThenBy(b => b.CreeLe)
            .Select(ToItem)
            .ToList();
        return new AdminDay(date.ToString("yyyy-MM-dd"), items.Count(i => i.Statut == BookingStatus.Demandee), items);
    }

    /// <summary>Quote requests: new ones first (soonest date first), then handled ones (latest date first).</summary>
    public async Task<IReadOnlyList<AdminQuote>> QuotesAsync(CancellationToken ct)
    {
        await PurgeOldNotesAsync(ct);
        var quotes = await store.ListByTypeAsync(BookingType.Devis, ct);
        var fresh = quotes.Where(q => q.Statut == BookingStatus.Nouvelle).OrderBy(q => q.Debut).ThenBy(q => q.CreeLe);
        var done = quotes.Where(q => q.Statut != BookingStatus.Nouvelle).OrderByDescending(q => q.Debut);
        return [.. fresh.Concat(done).Select(q => new AdminQuote(
            q.Id,
            q.Statut,
            DateOnly.FromDateTime(ParisTime.ToParis(q.Debut)).ToString("yyyy-MM-dd"),
            q.Quantite,
            q.Client.Nom,
            q.Client.Telephone,
            q.Client.Email,
            q.Client.Langue,
            q.Note,
            q.CreeLe))];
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
            await capacity.ReleaseAsync(updated, ct);
        }

        // Blocks have no customer; a handled quote request is answered by the merchant directly.
        if (updated.Type is not (BookingType.Blocage or BookingType.Devis))
        {
            await notifier.StatusChangedAsync(updated, ct);
        }

        return new StatusChangeResult.Changed(updated);
    }

    /// <summary>
    /// The free-text note (table note, quote message) may hold health data: it is erased the day after the booking (spec section 9).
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
        b.MontantCentimes,
        b.Client.Email,
        b.CreeLe);
}
