using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace Longere.Api.Infrastructure;

/// <summary>The user Static Web Apps authenticated, from the x-ms-client-principal header (base64 JSON).</summary>
public sealed record ClientPrincipal(string IdentityProvider, string UserId, string UserDetails, IReadOnlyList<string> UserRoles)
{
    public const string Header = "x-ms-client-principal";
    public const string AdminRole = "admin";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool IsAdmin => UserRoles.Contains(AdminRole, StringComparer.OrdinalIgnoreCase);

    public static ClientPrincipal? From(HttpRequest req)
    {
        if (!req.Headers.TryGetValue(Header, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(value.ToString()));
            var p = JsonSerializer.Deserialize<ClientPrincipal>(json, Json);
            return p is null || string.IsNullOrEmpty(p.UserId) ? null : p with { UserRoles = p.UserRoles ?? [] };
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }
}
