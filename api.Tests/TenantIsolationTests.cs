using Longere.Api.Infrastructure.Cosmos;
using Longere.Api.Infrastructure.InMemory;
using Longere.Api.Services.Bookings;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

public class TenantIsolationTests
{
    [Fact]
    public void Every_cosmos_query_filters_on_the_tenant()
    {
        Assert.StartsWith("SELECT * FROM c WHERE c.tenantId = @tenantId AND (", TenantQuery.Text("c.debut >= @from"));
        var query = TenantQuery.Build("demo", "true");
        Assert.Contains(query.GetQueryParameters(), p => p.Name == "@tenantId" && (string)p.Value == "demo");
    }

    [Fact]
    public void Cosmos_stores_build_queries_only_through_TenantQuery()
    {
        // Guard against a future "new QueryDefinition(...)" that would skip the tenant filter.
        var folder = Path.Combine(RepoRoot(), "api", "Infrastructure", "Cosmos");
        foreach (var file in Directory.GetFiles(folder, "*.cs").Where(f => !f.EndsWith("TenantQuery.cs", StringComparison.Ordinal)))
        {
            var code = File.ReadAllText(file);
            Assert.DoesNotContain("new QueryDefinition", code);
            Assert.DoesNotContain("GetItemLinqQueryable", code);
        }
    }

    [Fact]
    public async Task A_tenant_never_sees_another_tenants_bookings_or_counters()
    {
        var db = new InMemoryDatabase();
        var demo = new TestApp("demo", db: db);
        var other = new TestApp("autre", db: db);
        var b = await demo.CreateTableAsync(TestApp.TableRequest(couverts: 10));

        Assert.Null(await other.Bookings.GetAsync(b.Id, CancellationToken.None));
        Assert.Empty(await other.Bookings.ListStartingAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None));
        // Same slot is still free for the other tenant.
        await other.CreateTableAsync(TestApp.TableRequest(couverts: 10));
        await other.Demo.ResetAsync(CancellationToken.None);
        Assert.NotNull(await demo.Bookings.GetAsync(b.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Writing_a_booking_of_another_tenant_is_refused()
    {
        var app = new TestApp("demo");
        var b = await app.CreateTableAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => app.Bookings.CreateAsync(b with { Id = "res_x", TenantId = "autre" }, CancellationToken.None));
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "longere-du-lavoir.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
