using System.Text.Json.Serialization;

namespace Longere.Api.Services.Bookings;

public static class BookingType
{
    public const string Table = "table";
    public const string Chambre = "chambre";
    public const string Panier = "panier";
    public const string Evenement = "evenement";
    /// <summary>Room nights blocked by the merchant (A4). No customer: never emailed, never shown as a request.</summary>
    public const string Blocage = "blocage";
    /// <summary>Group quote request (P7, D2): no capacity, never confirmed, only marked as done by the merchant.</summary>
    public const string Devis = "devis";
}

public static class BookingStatus
{
    public const string Demandee = "demandee";
    public const string EnAttentePaiement = "en_attente_paiement";
    public const string Confirmee = "confirmee";
    public const string Refusee = "refusee";
    public const string Annulee = "annulee";
    public const string Expiree = "expiree";
    /// <summary>Quote request not handled yet.</summary>
    public const string Nouvelle = "nouvelle";
    /// <summary>Quote request handled by the merchant (final).</summary>
    public const string Traitee = "traitee";
}

public sealed record Client(string Nom, string Telephone, string Email, string Langue);

public sealed record HistoryEntry(string Statut, DateTimeOffset Le, string Par);

/// <summary>Places held on a capacity counter, released when the booking is refused, cancelled or expires.</summary>
public sealed record Verrou(string Cle, int Quantite);

public sealed record BookingLine(string ProduitId, string Libelle, int Quantite, int? Option, long PrixUnitaireCentimes);

/// <summary>A document of the Cosmos container "bookings" (partition key /tenantId). Spec section 5.2.</summary>
public sealed record Booking
{
    public required string Id { get; init; }
    public required string TenantId { get; init; }
    public required string Type { get; init; }
    public required string Statut { get; init; }
    public required string RessourceId { get; init; }
    /// <summary>UTC.</summary>
    public required DateTimeOffset Debut { get; init; }
    /// <summary>UTC.</summary>
    public required DateTimeOffset Fin { get; init; }
    public int Quantite { get; init; }
    public IReadOnlyList<BookingLine> Options { get; init; } = [];
    public IReadOnlyList<string> DemandesParticulieres { get; init; } = [];
    public string? Note { get; init; }
    public long MontantCentimes { get; init; }
    public string? StripeSessionId { get; init; }
    public required Client Client { get; init; }
    public IReadOnlyList<HistoryEntry> Historique { get; init; } = [];
    public IReadOnlyList<Verrou> Verrous { get; init; } = [];
    public required DateTimeOffset CreeLe { get; init; }
    /// <summary>Seconds until Cosmos deletes the document: 90 days after <see cref="Fin"/>, recomputed on each write.</summary>
    public int Ttl { get; init; }

    [JsonPropertyName("_etag")]
    public string? ETag { get; init; }

    public Booking WithStatus(string statut, DateTimeOffset at, string by) => this with
    {
        Statut = statut,
        Historique = [.. Historique, new HistoryEntry(statut, at, by)],
    };
}

public static class Retention
{
    public static readonly TimeSpan AfterEnd = TimeSpan.FromDays(90);

    /// <summary>TTL in seconds so the document disappears 90 days after the end of the booking (GDPR purge, spec 5.2).</summary>
    public static int TtlSeconds(DateTimeOffset fin, DateTimeOffset now) =>
        (int)Math.Max(3600, Math.Ceiling((fin + AfterEnd - now).TotalSeconds));
}
