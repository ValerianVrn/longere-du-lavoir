using Longere.Api;
using Longere.Api.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Longere.Api.Tests;

public class TenantContextTests
{
    private static IConfiguration Config(string? tenant) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [TenantContext.SettingName] = tenant })
        .Build();

    [Fact]
    public void Reads_tenant_from_configuration()
    {
        Assert.Equal("demo", new TenantContext(Config("demo")).Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Fails_when_tenant_is_missing(string? tenant)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new TenantContext(Config(tenant)));
        Assert.Contains("TENANT_ID", ex.Message);
    }

    [Fact]
    public void AddApi_fails_at_registration_when_tenant_is_missing()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApi(Config(null)));
    }
}
