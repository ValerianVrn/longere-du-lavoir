using System.Globalization;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Content;
using Longere.Api.Services.Mail;

namespace Longere.Api.Services.Tables;

public sealed class TableBookingRequest
{
    public string? Date { get; init; }
    public string? Heure { get; init; }
    public int Couverts { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    public IReadOnlyList<string>? DemandesParticulieres { get; init; }
    public string? Note { get; init; }
    /// <summary>Honeypot.</summary>
    public string? Website { get; init; }
}

public sealed record SlotAvailability(string Heure, int Restant);

public sealed record ServiceAvailability(string Service, IReadOnlyList<SlotAvailability> Creneaux);

public sealed record TableAvailability(string Date, bool Ferme, string? MotifFr, string? MotifEn, IReadOnlyList<ServiceAvailability> Services);

public abstract record TableBookingResult
{
    public sealed record Created(Booking Booking) : TableBookingResult;

    public sealed record Full : TableBookingResult;

    /// <summary>Honeypot filled: answer like a success, store nothing.</summary>
    public sealed record Ignored(string FakeId) : TableBookingResult;
}

/// <summary>Table requests (P3): always validated by hand by the merchant (spec 13.3), capacity held while pending.</summary>
public sealed class TableBookingService(
    TableSlots slots,
    IContentCatalog content,
    CapacityService capacity,
    IBookingStore store,
    Notifier notifier,
    ITenantContext tenant,
    TimeProvider clock)
{
    public const int MaxNote = 500;

    /// <summary>Most covers in one booking (horaires.json <c>couverts_max</c>); larger groups ask for a quote.</summary>
    public int MaxCovers => content.Horaires.CouvertsMax;
    public static readonly IReadOnlySet<string> SpecialRequests = new HashSet<string> { "chaise-haute", "poussette", "fauteuil-roulant" };

    /// <summary>Length of a table booking, used for its end time (and so its retention).</summary>
    private static readonly TimeSpan Duration = TimeSpan.FromHours(2);

    public async Task<TableAvailability?> AvailabilityAsync(DateOnly date, CancellationToken ct)
    {
        var closure = slots.Closure(date);
        var bookable = slots.Bookable(date);
        var used = await capacity.UsedAsync(bookable.Select(s => TableSlots.CounterKey(date, s.Service)).Distinct().ToList(), ct);
        // Every slot of a service shows the service's remaining covers.
        var services = bookable
            .GroupBy(s => s.Service)
            .Select(g => new ServiceAvailability(
                g.Key,
                g.Select(s => new SlotAvailability(s.Label, Math.Max(0, s.Capacite - used[TableSlots.CounterKey(date, s.Service)]))).ToList()))
            .ToList();
        return new TableAvailability(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), closure is not null || slots.All(date).Count == 0, closure?.MotifFr, closure?.MotifEn, services);
    }

    public Validation Validate(TableBookingRequest r)
    {
        var v = new Validation();
        var date = v.Date("date", r.Date);
        if (!TimeOnly.TryParseExact(r.Heure, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var heure))
        {
            v.Add("heure", "Heure au format HH:MM.");
        }
        else if (date is { } d && !slots.Bookable(d).Any(s => s.Heure == heure))
        {
            v.Add("heure", "Créneau indisponible ce jour-là.");
        }

        v.Range("couverts", r.Couverts, 1, MaxCovers);
        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        v.Optional("note", r.Note, MaxNote);
        if (r.DemandesParticulieres is { } tags && (tags.Count > SpecialRequests.Count || tags.Any(t => !SpecialRequests.Contains(t))))
        {
            v.Add("demandesParticulieres", "Valeur inconnue.");
        }

        return v;
    }

    /// <summary>Creates the request. Call <see cref="Validate"/> first.</summary>
    public async Task<TableBookingResult> CreateAsync(TableBookingRequest r, CancellationToken ct, bool notify = true)
    {
        if (!string.IsNullOrEmpty(r.Website))
        {
            return new TableBookingResult.Ignored(Ids.New());
        }

        var date = DateOnly.ParseExact(r.Date!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var heure = TimeOnly.ParseExact(r.Heure!, "HH:mm", CultureInfo.InvariantCulture);
        var slot = slots.All(date).Single(s => s.Heure == heure);
        var booking = NewBooking(r, date, slot);

        var key = TableSlots.CounterKey(date, slot.Service);
        var expires = booking.Fin.AddDays(1);
        if (await capacity.TryApplyAsync([new CapacityChange(key, r.Couverts, slot.Capacite, expires)], ct) == CapacityResult.Full)
        {
            return new TableBookingResult.Full();
        }

        try
        {
            booking = await store.CreateAsync(booking, ct);
        }
        catch
        {
            await capacity.TryApplyAsync([new CapacityChange(key, -r.Couverts, int.MaxValue, expires)], CancellationToken.None);
            throw;
        }

        if (notify)
        {
            await notifier.BookingReceivedAsync(booking, ct);
        }

        return new TableBookingResult.Created(booking);
    }

    private Booking NewBooking(TableBookingRequest r, DateOnly date, TableSlot slot)
    {
        var now = clock.GetUtcNow();
        var debut = ParisTime.ToUtc(date, slot.Heure);
        var fin = debut + Duration;
        return new Booking
        {
            Id = Ids.New(),
            TenantId = tenant.Id,
            Type = BookingType.Table,
            Statut = BookingStatus.Demandee,
            RessourceId = "table",
            Debut = debut,
            Fin = fin,
            Quantite = r.Couverts,
            DemandesParticulieres = (r.DemandesParticulieres ?? []).Distinct().ToList(),
            Note = string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim(),
            Client = new Client(r.Nom!.Trim(), r.Telephone!.Trim(), r.Email!.Trim(), r.Langue!),
            Historique = [new HistoryEntry(BookingStatus.Demandee, now, "client")],
            Verrous = [new Verrou(TableSlots.CounterKey(date, slot.Service), r.Couverts)],
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
    }
}
