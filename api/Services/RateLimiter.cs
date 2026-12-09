using System.Security.Cryptography;
using System.Text;
using Longere.Api.Infrastructure;
using Longere.Api.Services.Bookings;

namespace Longere.Api.Services;

/// <summary>
/// Simple per-IP, per-day limit on public POST routes (spec section 9), on a Cosmos counter.
/// The IP is hashed with the tenant id: the raw address is never stored.
/// </summary>
public sealed class RateLimiter(CapacityService capacity, ITenantContext tenant, TimeProvider clock)
{
    public const int MaxPostsPerDay = 30;

    public async Task<bool> AllowAsync(string? ip, CancellationToken ct)
    {
        var today = ParisTime.Today(clock);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant.Id}|{ip ?? "unknown"}")))[..20];
        var key = $"rate:{today:yyyy-MM-dd}:{hash}";
        var expires = ParisTime.ToUtc(today.AddDays(2), TimeOnly.MinValue);
        return await capacity.TryApplyAsync([new CapacityChange(key, 1, MaxPostsPerDay, expires)], ct) == CapacityResult.Ok;
    }
}
