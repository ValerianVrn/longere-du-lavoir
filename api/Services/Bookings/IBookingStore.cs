namespace Longere.Api.Services.Bookings;

/// <summary>Thrown when a conditional write loses against a concurrent one (ETag mismatch): mapped to 409.</summary>
public sealed class ConcurrencyException(string message) : Exception(message);

/// <summary>Bookings of the current tenant. Implementations scope every read and write to <c>tenantId</c>.</summary>
public interface IBookingStore
{
    Task<Booking?> GetAsync(string id, CancellationToken ct);

    /// <summary>Creates the document and returns it with its ETag.</summary>
    Task<Booking> CreateAsync(Booking booking, CancellationToken ct);

    /// <summary>Replaces the document if its ETag still matches <see cref="Booking.ETag"/>; otherwise throws <see cref="ConcurrencyException"/>.</summary>
    Task<Booking> ReplaceAsync(Booking booking, CancellationToken ct);

    /// <summary>Bookings whose start is in [from, to[ (UTC).</summary>
    Task<IReadOnlyList<Booking>> ListStartingAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>Bookings of a resource overlapping [from, to[ (UTC).</summary>
    Task<IReadOnlyList<Booking>> ListOverlappingAsync(string type, string ressourceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);

    /// <summary>Every document of a type (quote requests: a few per month, kept 90 days).</summary>
    Task<IReadOnlyList<Booking>> ListByTypeAsync(string type, CancellationToken ct);

    /// <summary>Table bookings and quote requests that started before <paramref name="before"/> and still have a free-text note (purge at D+1).</summary>
    Task<IReadOnlyList<Booking>> ListWithNoteBeforeAsync(DateTimeOffset before, CancellationToken ct);

    Task<Booking?> FindByStripeSessionAsync(string sessionId, CancellationToken ct);

    /// <summary>Deletes every booking of the tenant (demo reset).</summary>
    Task DeleteAllAsync(CancellationToken ct);
}

public sealed record Counter(string Id, int Used, string? ETag);

/// <param name="ExpectedETag">null: the counter must not exist yet.</param>
public sealed record CounterWrite(string Id, int Used, string? ExpectedETag, int TtlSeconds);

/// <summary>Capacity counters (container "locks"), written all-or-nothing with ETag conditions.</summary>
public interface ICounterStore
{
    Task<IReadOnlyDictionary<string, Counter>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct);

    /// <summary>Applies every write atomically. Returns false if any ETag condition fails (someone else wrote first).</summary>
    Task<bool> TryWriteAsync(IReadOnlyList<CounterWrite> writes, CancellationToken ct);

    Task DeleteAllAsync(CancellationToken ct);
}
