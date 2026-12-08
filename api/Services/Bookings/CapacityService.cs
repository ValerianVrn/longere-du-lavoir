namespace Longere.Api.Services.Bookings;

public enum CapacityResult
{
    Ok,
    Full,
}

public sealed record CapacityChange(string Key, int Delta, int Capacity, DateTimeOffset ExpiresAt);

/// <summary>
/// Reserves or releases places on capacity counters (table slots, room nights, event seats, pickup slots).
/// Optimistic concurrency: read, check, conditional write; on an ETag conflict, read again.
/// Two requests for the last place: one wins, the other sees the slot full (409).
/// </summary>
public sealed class CapacityService(ICounterStore counters, TimeProvider clock)
{
    private const int MaxAttempts = 5;

    public async Task<IReadOnlyDictionary<string, int>> UsedAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var current = await counters.GetManyAsync(keys, ct);
        return keys.ToDictionary(k => k, k => current.TryGetValue(k, out var c) ? c.Used : 0);
    }

    /// <summary>Gives back the places a booking held (refused, cancelled or expired).</summary>
    public Task ReleaseAsync(Booking b, CancellationToken ct) =>
        TryApplyAsync(b.Verrous.Select(v => new CapacityChange(v.Cle, -v.Quantite, int.MaxValue, b.Fin.AddDays(1))).ToList(), ct);

    public async Task<CapacityResult> TryApplyAsync(IReadOnlyList<CapacityChange> changes, CancellationToken ct)
    {
        if (changes.Count == 0)
        {
            return CapacityResult.Ok;
        }

        var now = clock.GetUtcNow();
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var current = await counters.GetManyAsync(changes.Select(c => c.Key).ToList(), ct);
            var writes = new List<CounterWrite>(changes.Count);
            foreach (var change in changes)
            {
                current.TryGetValue(change.Key, out var counter);
                var used = (counter?.Used ?? 0) + change.Delta;
                if (change.Delta > 0 && used > change.Capacity)
                {
                    return CapacityResult.Full;
                }

                var ttl = (int)Math.Max(3600, (change.ExpiresAt - now).TotalSeconds);
                writes.Add(new CounterWrite(change.Key, Math.Max(0, used), counter?.ETag, ttl));
            }

            if (await counters.TryWriteAsync(writes, ct))
            {
                return CapacityResult.Ok;
            }
        }

        throw new ConcurrencyException("Too many concurrent writes on the same capacity counters.");
    }
}
