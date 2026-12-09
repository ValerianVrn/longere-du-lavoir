using System.Text;
using Longere.Api.Infrastructure;
using Longere.Api.Tests.Fakes;
using Microsoft.AspNetCore.Http;

namespace Longere.Api.Tests;

public class ClientPrincipalTests
{
    private static HttpRequest With(string? json)
    {
        var ctx = new DefaultHttpContext();
        if (json is not null)
        {
            ctx.Request.Headers[ClientPrincipal.Header] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        }

        return ctx.Request;
    }

    [Fact]
    public void Admin_role_is_read_from_the_swa_header()
    {
        var p = ClientPrincipal.From(With("""{"identityProvider":"github","userId":"u1","userDetails":"patron","userRoles":["anonymous","authenticated","admin"]}"""));
        Assert.True(p!.IsAdmin);
    }

    [Fact]
    public void Authenticated_user_without_admin_role_is_not_admin()
    {
        var p = ClientPrincipal.From(With("""{"identityProvider":"aad","userId":"u2","userDetails":"x","userRoles":["anonymous","authenticated"]}"""));
        Assert.False(p!.IsAdmin);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("""{"userRoles":["admin"]}""")]
    public void Missing_or_malformed_header_is_anonymous(string? json)
    {
        Assert.Null(ClientPrincipal.From(With(json)));
    }
}

public class RateLimiterTests
{
    [Fact]
    public async Task Allows_a_fixed_number_of_posts_per_ip_and_day()
    {
        var app = new TestApp();
        for (var i = 0; i < Services.RateLimiter.MaxPostsPerDay; i++)
        {
            Assert.True(await app.Limiter.AllowAsync("203.0.113.7", CancellationToken.None));
        }

        Assert.False(await app.Limiter.AllowAsync("203.0.113.7", CancellationToken.None));
        Assert.True(await app.Limiter.AllowAsync("203.0.113.8", CancellationToken.None));

        app.SetParis(2026, 12, 9, 8, 0);
        Assert.True(await app.Limiter.AllowAsync("203.0.113.7", CancellationToken.None));
    }

    [Fact]
    public async Task Raw_ip_is_not_stored()
    {
        var app = new TestApp();
        await app.Limiter.AllowAsync("203.0.113.7", CancellationToken.None);
        Assert.DoesNotContain(app.Db.Counters.Keys, k => k.Id.Contains("203.0.113.7", StringComparison.Ordinal));
    }
}
