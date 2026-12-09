using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;

namespace Longere.Api.Services.Chambres;

public sealed class CalendarOptions
{
    /// <summary>Secret the per-room iCal tokens are derived from (ICAL_SECRET). Empty: feeds are disabled.</summary>
    public string? Secret { get; init; }
}

public sealed record RoomBlock(string Id, string Debut, string Fin);

public sealed record RoomAdmin(string Id, string Titre, string? Ical, IReadOnlyList<RoomBlock> Blocages);

public abstract record BlockResult
{
    public sealed record Created(Booking Block) : BlockResult;

    public sealed record NotFound : BlockResult;

    public sealed record Overlap : BlockResult;
}

/// <summary>Merchant blocks (A4) and the read-only iCal feed per room for Booking and Airbnb (T4, RFC 5545).</summary>
public sealed class RoomCalendarService(
    RoomNights rooms,
    CapacityService capacity,
    IBookingStore store,
    CalendarOptions options,
    Mail.MailOptions site,
    ITenantContext tenant,
    TimeProvider clock)
{
    /// <summary>Statuses whose nights are taken in the feed (a stay awaiting payment holds its nights too).</summary>
    private static readonly HashSet<string> Busy = [BookingStatus.Confirmee, BookingStatus.EnAttentePaiement];

    public async Task<BlockResult> BlockAsync(string roomId, DateOnly start, DateOnly end, string by, CancellationToken ct)
    {
        var room = rooms.Room(roomId);
        if (room is null)
        {
            return new BlockResult.NotFound();
        }

        var now = clock.GetUtcNow();
        var fin = RoomNights.End(end);
        var block = new Booking
        {
            Id = Ids.New("blq"),
            TenantId = tenant.Id,
            Type = BookingType.Blocage,
            Statut = BookingStatus.Confirmee,
            RessourceId = room.Id,
            Debut = RoomNights.Start(start),
            Fin = fin,
            Quantite = end.DayNumber - start.DayNumber,
            Client = new Client("Dates bloquées", string.Empty, string.Empty, "fr"),
            Historique = [new HistoryEntry(BookingStatus.Confirmee, now, by)],
            Verrous = RoomNights.Nights(start, end).Select(n => new Verrou(RoomNights.CounterKey(room.Id, n), 1)).ToList(),
            CreeLe = now,
            Ttl = Retention.TtlSeconds(fin, now),
        };
        var changes = block.Verrous.Select(v => new CapacityChange(v.Cle, 1, 1, fin.AddDays(1))).ToList();
        if (await capacity.TryApplyAsync(changes, ct) == CapacityResult.Full)
        {
            return new BlockResult.Overlap();
        }

        try
        {
            return new BlockResult.Created(await store.CreateAsync(block, ct));
        }
        catch
        {
            await capacity.ReleaseAsync(block, CancellationToken.None);
            throw;
        }
    }

    /// <summary>Rooms with their upcoming blocks and feed URL, for /admin.</summary>
    public async Task<IReadOnlyList<RoomAdmin>> RoomsAsync(CancellationToken ct)
    {
        var from = ParisTime.ToUtc(rooms.Today, TimeOnly.MinValue);
        var to = from.AddDays(RoomNights.MaxDaysAhead + 1);
        var result = new List<RoomAdmin>();
        foreach (var room in rooms.All)
        {
            var blocks = (await store.ListOverlappingAsync(BookingType.Blocage, room.Id, from, to, ct))
                .Where(b => b.Statut == BookingStatus.Confirmee)
                .OrderBy(b => b.Debut)
                .Select(b =>
                {
                    var (a, d) = RoomNights.Dates(b);
                    return new RoomBlock(b.Id, Iso(a), Iso(d));
                })
                .ToList();
            result.Add(new RoomAdmin(room.Id, room.TitreFr, FeedUrl(room.Id), blocks));
        }

        return result;
    }

    public string? Token(string roomId)
    {
        if (string.IsNullOrWhiteSpace(options.Secret))
        {
            return null;
        }

        var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Secret), Encoding.UTF8.GetBytes($"ical:{tenant.Id}:{roomId}"));
        return Convert.ToHexStringLower(mac.AsSpan(0, 16));
    }

    public bool TokenMatches(string roomId, string? token)
    {
        var expected = Token(roomId);
        return expected is not null && token is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(token));
    }

    public string? FeedUrl(string roomId) =>
        Token(roomId) is { } token ? $"{site.SiteUrl.TrimEnd('/')}/api/chambres/{roomId}/calendar.ics?token={token}" : null;

    /// <summary>
    /// The room's taken nights as all-day events (DTEND exclusive = departure day, as for [arrival, departure[).
    /// No customer data: every event reads "Réservé" or "Indisponible".
    /// </summary>
    /// <returns>Null when the room is unknown.</returns>
    public async Task<string?> FeedAsync(string roomId, CancellationToken ct)
    {
        var room = rooms.Room(roomId);
        if (room is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var from = ParisTime.ToUtc(rooms.Today.AddDays(-30), TimeOnly.MinValue);
        var to = from.AddDays(RoomNights.MaxDaysAhead + 31);
        var items = new List<Booking>();
        items.AddRange(await store.ListOverlappingAsync(BookingType.Chambre, room.Id, from, to, ct));
        items.AddRange(await store.ListOverlappingAsync(BookingType.Blocage, room.Id, from, to, ct));
        var host = new Uri(site.SiteUrl).Host;
        var stamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

        var ics = new StringBuilder();
        void Line(string text)
        {
            foreach (var part in Fold(text))
            {
                ics.Append(part).Append("\r\n");
            }
        }

        Line("BEGIN:VCALENDAR");
        Line("VERSION:2.0");
        Line($"PRODID:-//{Escape(host)}//Chambres//FR");
        Line("CALSCALE:GREGORIAN");
        Line("METHOD:PUBLISH");
        Line($"X-WR-CALNAME:{Escape($"Chambre {room.TitreFr}")}");
        foreach (var b in items.Where(b => Busy.Contains(b.Statut)).OrderBy(b => b.Debut))
        {
            var (arrival, departure) = RoomNights.Dates(b);
            Line("BEGIN:VEVENT");
            Line($"UID:{b.Id}@{host}");
            Line($"DTSTAMP:{stamp}");
            Line($"DTSTART;VALUE=DATE:{arrival.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}");
            Line($"DTEND;VALUE=DATE:{departure.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}");
            Line($"SUMMARY:{(b.Type == BookingType.Blocage ? "Indisponible" : "Réservé")}");
            Line("TRANSP:OPAQUE");
            Line("END:VEVENT");
        }

        Line("END:VCALENDAR");
        return ics.ToString();
    }

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>RFC 5545 §3.3.11 TEXT escaping.</summary>
    public static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", @"\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>RFC 5545 §3.1: lines longer than 75 octets are folded (CRLF + space), never inside a UTF-8 sequence.</summary>
    public static IEnumerable<string> Fold(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        if (bytes.Length <= 75)
        {
            yield return line;
            yield break;
        }

        var start = 0;
        var limit = 75;
        while (start < bytes.Length)
        {
            var length = Math.Min(limit, bytes.Length - start);
            while (start + length < bytes.Length && (bytes[start + length] & 0xC0) == 0x80)
            {
                length--; // don't split a multi-byte character
            }

            var chunk = Encoding.UTF8.GetString(bytes, start, length);
            yield return start == 0 ? chunk : " " + chunk;
            start += length;
            limit = 74; // the leading space counts
        }
    }
}
