using Longere.Api.Infrastructure;
using Longere.Api.Infrastructure.Cosmos;
using Longere.Api.Services.Bookings;
using NSubstitute;

namespace Longere.Api.Tests;

/// <summary>
/// Against the Cosmos DB Linux emulator (see CLAUDE.md). Skipped when no emulator answers on
/// COSMOS_TEST_ENDPOINT (default http://localhost:8081/), e.g. in CI. The SDK needs Newtonsoft.Json
/// at runtime, which comes with Stripe.net (ADR 0002).
/// </summary>
[Trait("Category", "Cosmos")]
public sealed class CosmosIntegrationTests : IAsyncLifetime
{
    // Well-known emulator key (public, documented by Microsoft): test configuration only.
    private const string EmulatorKey = "C2y6yDjf5/R+ob0N8A7Cgv30VRDJIWEHLM+4QDU5DE2nQ9nDuVTqobD4b8mGGyPMbIZnqyMsEcaGQy67XIw/Jw==";
    private static readonly string Endpoint = Environment.GetEnvironmentVariable("COSMOS_TEST_ENDPOINT") ?? "http://localhost:8081/";

    private CosmosSetup? setup;
    private bool available;

    public async ValueTask InitializeAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            available = (await http.GetAsync(Endpoint, TestContext.Current.CancellationToken)).IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            available = false;
        }

        if (available && CosmosSetup.SdkDependenciesPresent)
        {
            setup = new CosmosSetup(new CosmosOptions
            {
                ConnectionString = $"AccountEndpoint={Endpoint};AccountKey={EmulatorKey};",
                Database = "longere-tests",
                GatewayMode = true,
            });
        }
    }

    public ValueTask DisposeAsync()
    {
        setup?.Dispose();
        return ValueTask.CompletedTask;
    }

    private static ITenantContext Tenant(string id)
    {
        var t = Substitute.For<ITenantContext>();
        t.Id.Returns(id);
        return t;
    }

    private (CosmosBookingStore Bookings, CosmosCounterStore Counters) Stores(string tenant)
    {
        Assert.SkipUnless(CosmosSetup.SdkDependenciesPresent, "Newtonsoft.Json missing at runtime (ADR 0002)");
        Assert.SkipUnless(available, $"No Cosmos emulator at {Endpoint}");
        return (new CosmosBookingStore(setup!, Tenant(tenant)), new CosmosCounterStore(setup!, Tenant(tenant)));
    }

    private static Booking NewBooking(string tenant, DateTimeOffset debut) => new()
    {
        Id = Ids.New(),
        TenantId = tenant,
        Type = BookingType.Table,
        Statut = BookingStatus.Demandee,
        RessourceId = "table",
        Debut = debut,
        Fin = debut.AddHours(2),
        Quantite = 2,
        Client = new Client("Test", "0600000000", "test@example.test", "fr"),
        CreeLe = DateTimeOffset.UtcNow,
        Ttl = 3600,
        Note = "note",
    };

    [Fact]
    public async Task Create_read_and_conditional_replace()
    {
        var tenant = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (store, _) = Stores(tenant);
        var created = await store.CreateAsync(NewBooking(tenant, new DateTimeOffset(2026, 12, 20, 18, 30, 0, TimeSpan.Zero)), CancellationToken.None);
        Assert.NotNull(created.ETag);

        var read = await store.GetAsync(created.Id, CancellationToken.None);
        Assert.Equal(created.Debut, read!.Debut);
        Assert.Equal("Test", read.Client.Nom);

        var updated = await store.ReplaceAsync(read.WithStatus(BookingStatus.Confirmee, DateTimeOffset.UtcNow, "admin"), CancellationToken.None);
        Assert.Equal(BookingStatus.Confirmee, updated.Statut);

        // The stale copy loses: ETag condition fails (412) and surfaces as a conflict (409).
        await Assert.ThrowsAsync<ConcurrencyException>(() =>
            store.ReplaceAsync(read.WithStatus(BookingStatus.Refusee, DateTimeOffset.UtcNow, "admin"), CancellationToken.None));
    }

    [Fact]
    public async Task Date_range_queries_follow_time_order()
    {
        var tenant = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (store, _) = Stores(tenant);
        var day = new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);
        var early = await store.CreateAsync(NewBooking(tenant, day.AddHours(11)), CancellationToken.None);
        var late = await store.CreateAsync(NewBooking(tenant, day.AddHours(19)), CancellationToken.None);
        await store.CreateAsync(NewBooking(tenant, day.AddDays(1).AddHours(11)), CancellationToken.None);

        var list = await store.ListStartingAsync(day, day.AddDays(1), CancellationToken.None);
        Assert.Equal([early.Id, late.Id], list.OrderBy(b => b.Debut).Select(b => b.Id));

        var overlapping = await store.ListOverlappingAsync(BookingType.Table, "table", day.AddHours(20), day.AddHours(22), CancellationToken.None);
        Assert.Equal([late.Id], overlapping.Select(b => b.Id));

        var withNote = await store.ListWithNoteBeforeAsync(day.AddHours(12), CancellationToken.None);
        Assert.Equal([early.Id], withNote.Select(b => b.Id));

        var devis = await store.CreateAsync(NewBooking(tenant, day.AddHours(1)) with { Type = BookingType.Devis, Statut = BookingStatus.Nouvelle }, CancellationToken.None);
        Assert.Equal([devis.Id], (await store.ListByTypeAsync(BookingType.Devis, CancellationToken.None)).Select(b => b.Id));
        Assert.Equal([devis.Id, early.Id], (await store.ListWithNoteBeforeAsync(day.AddHours(12), CancellationToken.None)).OrderBy(b => b.Debut).Select(b => b.Id));
    }

    [Fact]
    public async Task Counters_are_written_all_or_nothing_with_etags()
    {
        var tenant = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (_, counters) = Stores(tenant);

        Assert.True(await counters.TryWriteAsync([new CounterWrite("a", 1, null, 3600), new CounterWrite("b", 1, null, 3600)], CancellationToken.None));
        // Creating "a" again must fail (someone created it first).
        Assert.False(await counters.TryWriteAsync([new CounterWrite("a", 2, null, 3600)], CancellationToken.None));

        var current = await counters.GetManyAsync(["a", "b"], CancellationToken.None);
        // One stale ETag in the batch: nothing is applied.
        Assert.False(await counters.TryWriteAsync(
            [new CounterWrite("a", 5, current["a"].ETag, 3600), new CounterWrite("b", 5, "\"stale\"", 3600)], CancellationToken.None));
        var after = await counters.GetManyAsync(["a", "b"], CancellationToken.None);
        Assert.Equal(1, after["a"].Used);
        Assert.Equal(1, after["b"].Used);

        Assert.True(await counters.TryWriteAsync(
            [new CounterWrite("a", 5, after["a"].ETag, 3600), new CounterWrite("b", 6, after["b"].ETag, 3600)], CancellationToken.None));
        var final = await counters.GetManyAsync(["a", "b"], CancellationToken.None);
        Assert.Equal(5, final["a"].Used);
        Assert.Equal(6, final["b"].Used);
    }

    [Fact]
    public async Task Tenants_are_isolated()
    {
        var t1 = "t-" + Guid.NewGuid().ToString("N")[..8];
        var t2 = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (s1, c1) = Stores(t1);
        var (s2, c2) = Stores(t2);
        var b = await s1.CreateAsync(NewBooking(t1, DateTimeOffset.UtcNow), CancellationToken.None);
        await c1.TryWriteAsync([new CounterWrite("slot", 3, null, 3600)], CancellationToken.None);

        Assert.Null(await s2.GetAsync(b.Id, CancellationToken.None));
        Assert.Empty(await s2.ListStartingAsync(DateTimeOffset.MinValue.AddYears(2000), DateTimeOffset.UtcNow.AddYears(1), CancellationToken.None));
        Assert.Empty(await c2.GetManyAsync(["slot"], CancellationToken.None));

        await s2.DeleteAllAsync(CancellationToken.None);
        await c2.DeleteAllAsync(CancellationToken.None);
        Assert.NotNull(await s1.GetAsync(b.Id, CancellationToken.None));
        Assert.Single(await c1.GetManyAsync(["slot"], CancellationToken.None));
    }

    [Fact]
    public async Task Ttl_is_enabled_on_containers_and_written_on_documents()
    {
        var tenant = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (bookings, counters) = Stores(tenant);
        var (bookingsContainer, locksContainer) = await setup!.ContainersAsync();
        var b = await bookings.CreateAsync(NewBooking(tenant, DateTimeOffset.UtcNow) with { Ttl = 7200 }, CancellationToken.None);
        Assert.True(await counters.TryWriteAsync([new CounterWrite("slot", 1, null, 3600)], CancellationToken.None));

        foreach (var container in new[] { bookingsContainer, locksContainer })
        {
            var props = (await container.ReadContainerAsync(cancellationToken: TestContext.Current.CancellationToken)).Resource;
            Assert.Equal(-1, props.DefaultTimeToLive);
        }

        var pk = new Microsoft.Azure.Cosmos.PartitionKey(tenant);
        var rawBooking = (await bookingsContainer.ReadItemAsync<System.Text.Json.Nodes.JsonObject>(b.Id, pk, cancellationToken: TestContext.Current.CancellationToken)).Resource;
        Assert.Equal(7200, (int)rawBooking["ttl"]!);
        var rawCounter = (await locksContainer.ReadItemAsync<System.Text.Json.Nodes.JsonObject>("slot", pk, cancellationToken: TestContext.Current.CancellationToken)).Resource;
        Assert.Equal(3600, (int)rawCounter["ttl"]!);
    }

    [Fact]
    public async Task Ttl_deletes_expired_documents()
    {
        // The vnext-preview emulator keeps expired documents (checked 8 Dec 2026, 30 s wait); the test above checks our side
        // (container TTL on, ttl on each document). Run this one against a real account with COSMOS_TEST_TTL=true.
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("COSMOS_TEST_TTL") == "true",
            "The Cosmos emulator doesn't expire documents: set COSMOS_TEST_TTL=true against a real Cosmos account.");
        var tenant = "t-" + Guid.NewGuid().ToString("N")[..8];
        var (_, counters) = Stores(tenant);
        Assert.True(await counters.TryWriteAsync([new CounterWrite("short", 1, null, 2)], CancellationToken.None));

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && (await counters.GetManyAsync(["short"], CancellationToken.None)).Count > 0)
        {
            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }

        Assert.Empty(await counters.GetManyAsync(["short"], CancellationToken.None));
    }
}
