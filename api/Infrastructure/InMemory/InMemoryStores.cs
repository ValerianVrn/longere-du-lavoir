using Longere.Api.Services.Bookings;

namespace Longere.Api.Infrastructure.InMemory;

/// <summary>
/// In-memory stores with the same semantics as Cosmos (tenant scoping, ETag conditions, atomic batches).
/// Used by unit tests, and by local runs when COSMOS_CONNECTION_STRING is not set (data lost on restart).
/// </summary>
public sealed class InMemoryDatabase
{
    internal readonly object Gate = new();
    internal readonly Dictionary<(string Tenant, string Id), Booking> Bookings = [];
    internal readonly Dictionary<(string Tenant, string Id), Counter> Counters = [];

    internal static string NewETag() => Guid.NewGuid().ToString("N");
}

public sealed class InMemoryBookingStore(InMemoryDatabase db, ITenantContext tenant) : IBookingStore
{
    private string T => tenant.Id;

    public Task<Booking?> GetAsync(string id, CancellationToken ct)
    {
        lock (db.Gate)
        {
            return Task.FromResult(db.Bookings.GetValueOrDefault((T, id)));
        }
    }

    public Task<Booking> CreateAsync(Booking booking, CancellationToken ct)
    {
        Own(booking);
        var stored = booking with { ETag = InMemoryDatabase.NewETag() };
        lock (db.Gate)
        {
            if (!db.Bookings.TryAdd((T, booking.Id), stored))
            {
                throw new InvalidOperationException($"Booking {booking.Id} already exists.");
            }
        }

        return Task.FromResult(stored);
    }

    public Task<Booking> ReplaceAsync(Booking booking, CancellationToken ct)
    {
        Own(booking);
        lock (db.Gate)
        {
            if (!db.Bookings.TryGetValue((T, booking.Id), out var current) || current.ETag != booking.ETag)
            {
                throw new ConcurrencyException($"Booking {booking.Id} changed meanwhile.");
            }

            var stored = booking with { ETag = InMemoryDatabase.NewETag() };
            db.Bookings[(T, booking.Id)] = stored;
            return Task.FromResult(stored);
        }
    }

    public Task<IReadOnlyList<Booking>> ListStartingAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Where(b => b.Debut >= from && b.Debut < to);

    public Task<IReadOnlyList<Booking>> ListOverlappingAsync(string type, string ressourceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Where(b => b.Type == type && b.RessourceId == ressourceId && b.Debut < to && b.Fin > from);

    public Task<IReadOnlyList<Booking>> ListByTypeAsync(string type, CancellationToken ct) =>
        Where(b => b.Type == type);

    public Task<IReadOnlyList<Booking>> ListWithNoteBeforeAsync(DateTimeOffset before, CancellationToken ct) =>
        Where(b => (b.Type is BookingType.Table or BookingType.Devis) && b.Debut < before && b.Note is not null);

    public async Task<Booking?> FindByStripeSessionAsync(string sessionId, CancellationToken ct) =>
        (await Where(b => b.StripeSessionId == sessionId)).FirstOrDefault();

    public Task DeleteAllAsync(CancellationToken ct)
    {
        lock (db.Gate)
        {
            foreach (var key in db.Bookings.Keys.Where(k => k.Tenant == T).ToList())
            {
                db.Bookings.Remove(key);
            }
        }

        return Task.CompletedTask;
    }

    private Task<IReadOnlyList<Booking>> Where(Func<Booking, bool> predicate)
    {
        lock (db.Gate)
        {
            IReadOnlyList<Booking> rows = db.Bookings.Where(kv => kv.Key.Tenant == T).Select(kv => kv.Value).Where(predicate).ToList();
            return Task.FromResult(rows);
        }
    }

    private void Own(Booking b)
    {
        if (b.TenantId != T)
        {
            throw new InvalidOperationException("A booking of another tenant cannot be written.");
        }
    }
}

public sealed class InMemoryCounterStore(InMemoryDatabase db, ITenantContext tenant) : ICounterStore
{
    private string T => tenant.Id;

    /// <summary>Test hook: runs after reads, before the next write, to simulate a concurrent writer.</summary>
    public Func<Task>? BeforeWrite { get; set; }

    public Task<IReadOnlyDictionary<string, Counter>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        lock (db.Gate)
        {
            IReadOnlyDictionary<string, Counter> found = ids
                .Distinct()
                .Where(id => db.Counters.ContainsKey((T, id)))
                .ToDictionary(id => id, id => db.Counters[(T, id)]);
            return Task.FromResult(found);
        }
    }

    public async Task<bool> TryWriteAsync(IReadOnlyList<CounterWrite> writes, CancellationToken ct)
    {
        if (BeforeWrite is { } hook)
        {
            BeforeWrite = null;
            await hook();
        }

        lock (db.Gate)
        {
            foreach (var w in writes)
            {
                var exists = db.Counters.TryGetValue((T, w.Id), out var current);
                if (w.ExpectedETag is null ? exists : !exists || current!.ETag != w.ExpectedETag)
                {
                    return false;
                }
            }

            foreach (var w in writes)
            {
                db.Counters[(T, w.Id)] = new Counter(w.Id, w.Used, InMemoryDatabase.NewETag());
            }

            return true;
        }
    }

    public Task DeleteAllAsync(CancellationToken ct)
    {
        lock (db.Gate)
        {
            foreach (var key in db.Counters.Keys.Where(k => k.Tenant == T).ToList())
            {
                db.Counters.Remove(key);
            }
        }

        return Task.CompletedTask;
    }
}
