using Microsoft.Azure.Cosmos;

namespace Longere.Api.Infrastructure.Cosmos;

/// <summary>
/// The only way the Cosmos stores build queries: every query is restricted to the tenant's partition
/// and filters on tenantId (spec section 9, isolation). TenantQueryTests checks it.
/// </summary>
public static class TenantQuery
{
    public static string Text(string where) => $"SELECT * FROM c WHERE c.tenantId = @tenantId AND ({where})";

    public static QueryDefinition Build(string tenantId, string where, params (string Name, object? Value)[] parameters)
    {
        var query = new QueryDefinition(Text(where)).WithParameter("@tenantId", tenantId);
        foreach (var (name, value) in parameters)
        {
            query = query.WithParameter(name, value);
        }

        return query;
    }

    public static async Task<List<T>> ToListAsync<T>(Container container, string tenantId, QueryDefinition query, CancellationToken ct)
    {
        var results = new List<T>();
        using var iterator = container.GetItemQueryIterator<T>(
            query, requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(tenantId) });
        while (iterator.HasMoreResults)
        {
            results.AddRange(await iterator.ReadNextAsync(ct));
        }

        return results;
    }
}
