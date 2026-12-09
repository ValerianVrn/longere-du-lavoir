using System.Net;
using Longere.Api.Services.Bookings;
using Microsoft.Azure.Cosmos;

namespace Longere.Api.Infrastructure.Cosmos;

public sealed class CosmosBookingStore(CosmosSetup setup, ITenantContext tenant) : IBookingStore
{
    private string T => tenant.Id;

    private async Task<Container> ContainerAsync() => (await setup.ContainersAsync()).Bookings;

    private Booking Own(Booking b) => b.TenantId == T
        ? b
        : throw new InvalidOperationException("A booking of another tenant cannot be written.");

    public async Task<Booking?> GetAsync(string id, CancellationToken ct)
    {
        try
        {
            var response = await (await ContainerAsync()).ReadItemAsync<Booking>(id, new PartitionKey(T), cancellationToken: ct);
            return response.Resource with { ETag = response.ETag };
        }
        catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<Booking> CreateAsync(Booking booking, CancellationToken ct)
    {
        var response = await (await ContainerAsync()).CreateItemAsync(Own(booking) with { ETag = null }, new PartitionKey(T), cancellationToken: ct);
        return response.Resource with { ETag = response.ETag };
    }

    public async Task<Booking> ReplaceAsync(Booking booking, CancellationToken ct)
    {
        try
        {
            var response = await (await ContainerAsync()).ReplaceItemAsync(
                Own(booking) with { ETag = null },
                booking.Id,
                new PartitionKey(T),
                new ItemRequestOptions { IfMatchEtag = booking.ETag },
                ct);
            return response.Resource with { ETag = response.ETag };
        }
        catch (CosmosException ex) when (ex.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound)
        {
            throw new ConcurrencyException($"Booking {booking.Id} changed meanwhile.");
        }
    }

    public Task<IReadOnlyList<Booking>> ListStartingAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        QueryAsync("c.debut >= @from AND c.debut < @to", ct, ("@from", from), ("@to", to));

    public Task<IReadOnlyList<Booking>> ListOverlappingAsync(string type, string ressourceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        QueryAsync(
            "c.type = @type AND c.ressourceId = @ressourceId AND c.debut < @to AND c.fin > @from",
            ct,
            ("@type", type),
            ("@ressourceId", ressourceId),
            ("@from", from),
            ("@to", to));

    public Task<IReadOnlyList<Booking>> ListByTypeAsync(string type, CancellationToken ct) =>
        QueryAsync("c.type = @type", ct, ("@type", type));

    public Task<IReadOnlyList<Booking>> ListWithNoteBeforeAsync(DateTimeOffset before, CancellationToken ct) =>
        QueryAsync(
            "(c.type = @table OR c.type = @devis) AND c.debut < @before AND IS_STRING(c.note)",
            ct,
            ("@table", BookingType.Table),
            ("@devis", BookingType.Devis),
            ("@before", before));

    public async Task<Booking?> FindByStripeSessionAsync(string sessionId, CancellationToken ct) =>
        (await QueryAsync("c.stripeSessionId = @session", ct, ("@session", sessionId))).FirstOrDefault();

    public async Task DeleteAllAsync(CancellationToken ct)
    {
        var container = await ContainerAsync();
        foreach (var b in await QueryAsync("true", ct))
        {
            await container.DeleteItemAsync<Booking>(b.Id, new PartitionKey(T), cancellationToken: ct);
        }
    }

    private async Task<IReadOnlyList<Booking>> QueryAsync(string where, CancellationToken ct, params (string, object?)[] parameters)
    {
        var parameterValues = parameters
            .Select(p => (p.Item1, p.Item2 is DateTimeOffset d ? UtcDateTimeOffsetConverter.ToText(d) : p.Item2))
            .ToArray();
        return await TenantQuery.ToListAsync<Booking>(await ContainerAsync(), T, TenantQuery.Build(T, where, parameterValues), ct);
    }
}
