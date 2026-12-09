using System.Globalization;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;
using Longere.Api.Services.Mail;

namespace Longere.Api.Services.Devis;

public sealed class DevisRequest
{
    public string? Date { get; init; }
    public int Nombre { get; init; }
    public string? Message { get; init; }
    public string? Nom { get; init; }
    public string? Telephone { get; init; }
    public string? Email { get; init; }
    public string? Langue { get; init; }
    /// <summary>Honeypot: hidden from people, filled by bots.</summary>
    public string? Website { get; init; }
}

public enum DevisOutcome
{
    Sent,
    Ignored,
}

/// <summary>
/// Group quote request (P7, D2): validated, stored as a <c>devis</c> document listed in /admin, and emailed to the merchant.
/// The message is free text: it is erased the day after the requested date, like the table note (spec section 9).
/// </summary>
public sealed class DevisService(IBookingStore store, Notifier notifier, ITenantContext tenant, TimeProvider clock)
{
    public Validation Validate(DevisRequest r)
    {
        var v = new Validation();
        var date = v.Date("date", r.Date);
        if (date is { } d && d < ParisTime.Today(clock))
        {
            v.Add("date", "La date est passée.");
        }

        v.Range("nombre", r.Nombre, 1, 200);
        v.Required("message", r.Message, 2000);
        v.Required("nom", r.Nom, 100);
        v.Phone("telephone", r.Telephone);
        v.Email("email", r.Email);
        v.Language("langue", r.Langue);
        return v;
    }

    /// <summary>Stores the request and emails the merchant. Call <see cref="Validate"/> first.</summary>
    public async Task<DevisOutcome> SendAsync(DevisRequest r, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(r.Website))
        {
            return DevisOutcome.Ignored;
        }

        var date = DateOnly.ParseExact(r.Date!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var now = clock.GetUtcNow();
        var fin = ParisTime.ToUtc(date.AddDays(1), TimeOnly.MinValue);
        var devis = await store.CreateAsync(
            new Booking
            {
                Id = Ids.New("dev"),
                TenantId = tenant.Id,
                Type = BookingType.Devis,
                Statut = BookingStatus.Nouvelle,
                RessourceId = "groupe",
                Debut = ParisTime.ToUtc(date, TimeOnly.MinValue),
                Fin = fin,
                Quantite = r.Nombre,
                Note = r.Message!.Trim(),
                Client = new Client(r.Nom!.Trim(), r.Telephone!.Trim(), r.Email!.Trim(), r.Langue!),
                Historique = [new HistoryEntry(BookingStatus.Nouvelle, now, "client")],
                CreeLe = now,
                Ttl = Retention.TtlSeconds(fin, now),
            },
            ct);
        await notifier.QuoteRequestedAsync(devis, ct);
        return DevisOutcome.Sent;
    }
}
