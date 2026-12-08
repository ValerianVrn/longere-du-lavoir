using Microsoft.Extensions.Configuration;

namespace Longere.Api.Infrastructure;

/// <summary>The tenant this deployment serves. Comes from configuration, never from the request.</summary>
public interface ITenantContext
{
    string Id { get; }
}

public sealed class TenantContext : ITenantContext
{
    public const string SettingName = "TENANT_ID";

    public TenantContext(IConfiguration configuration)
    {
        var id = configuration[SettingName];
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new InvalidOperationException($"The {SettingName} app setting is missing: set it in local.settings.json or the Static Web App settings.");
        }

        Id = id.Trim();
    }

    public string Id { get; }
}
