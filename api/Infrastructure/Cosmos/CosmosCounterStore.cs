using System.Text.Json.Serialization;
using Longere.Api.Services.Bookings;
using Microsoft.Azure.Cosmos;

namespace Longere.Api.Infrastructure.Cosmos;

/// <summary>Capacity counters in the "locks" container. Multi-counter writes use a transactional batch (same partition: the tenant).</summary>
public sealed class CosmosCounterStore(CosmosSetup setup, ITenantContext tenant) : ICounterStore
{
    private sealed record CounterDoc(string Id, string TenantId, int Used, int Ttl)
    {
        [JsonPropertyName("_etag")]
        public string? ETag { get; init; }
    }

    private string T => tenant.Id;

    private async Task<Container> ContainerAsync() => (await setup.ContainersAsync()).Locks;

    public async Task<IReadOnlyDictionary<string, Counter>> GetManyAsync(IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<string, Counter>();
        }

        var docs = await TenantQuery.ToListAsync<CounterDoc>(
            await ContainerAsync(), T, TenantQuery.Build(T, "ARRAY_CONTAINS(@ids, c.id)", ("@ids", ids.ToArray())), ct);
        return docs.ToDictionary(d => d.Id, d => new Counter(d.Id, d.Used, d.ETag));
    }

    public async Task<bool> TryWriteAsync(IReadOnlyList<CounterWrite> writes, CancellationToken ct)
    {
        var batch = (await ContainerAsync()).CreateTransactionalBatch(new PartitionKey(T));
        foreach (var w in writes)
        {
            var doc = new CounterDoc(w.Id, T, w.Used, w.TtlSeconds);
            batch = w.ExpectedETag is null
                ? batch.CreateItem(doc)
                : batch.ReplaceItem(w.Id, doc, new TransactionalBatchItemRequestOptions { IfMatchEtag = w.ExpectedETag });
        }

        using var response = await batch.ExecuteAsync(ct);
        return response.IsSuccessStatusCode;
    }

    public async Task DeleteAllAsync(CancellationToken ct)
    {
        var container = await ContainerAsync();
        var docs = await TenantQuery.ToListAsync<CounterDoc>(container, T, TenantQuery.Build(T, "true"), ct);
        foreach (var d in docs)
        {
            await container.DeleteItemAsync<CounterDoc>(d.Id, new PartitionKey(T), cancellationToken: ct);
        }
    }
}
