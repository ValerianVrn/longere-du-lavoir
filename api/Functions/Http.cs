using System.Text.Json;
using Longere.Api.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Longere.Api.Functions;

/// <summary>Shared helpers for thin HTTP functions.</summary>
internal static class Http
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Reads a JSON body; null when the body is missing or malformed.</summary>
    public static async Task<T?> ReadJsonAsync<T>(HttpRequest req, CancellationToken ct)
        where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(req.Body, Json, ct);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IActionResult Invalid(IDictionary<string, string[]> errors) =>
        new BadRequestObjectResult(new ValidationProblemDetails(errors) { Title = "Requête invalide", Status = 400 });

    public static IActionResult MalformedBody() =>
        new BadRequestObjectResult(new ProblemDetails { Title = "Corps de requête JSON attendu", Status = 400 });

    public static IActionResult Problem(int status, string title) =>
        new ObjectResult(new ProblemDetails { Title = title, Status = status }) { StatusCode = status };

    public static IActionResult TooManyRequests() => Problem(429, "Trop de demandes aujourd'hui depuis cette connexion. Appelez-nous.");

    /// <summary>
    /// Defence in depth for /api/gestion/* (admin routes; Functions reserves the "admin" prefix): staticwebapp.config.json already restricts the route to the admin role,
    /// the function checks x-ms-client-principal again. Returns null when the caller is an admin.
    /// </summary>
    public static IActionResult? RequireAdmin(HttpRequest req, out ClientPrincipal? principal)
    {
        principal = ClientPrincipal.From(req);
        if (principal is null)
        {
            return Problem(401, "Connexion requise");
        }

        return principal.IsAdmin ? null : Problem(403, "Rôle admin requis");
    }

    /// <summary>Caller IP as forwarded by Static Web Apps (first X-Forwarded-For entry, port removed).</summary>
    public static string? ClientIp(HttpRequest req)
    {
        var forwarded = req.Headers["x-forwarded-for"].ToString();
        var first = forwarded.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            ?? req.HttpContext.Connection.RemoteIpAddress?.ToString();
        if (first is null)
        {
            return null;
        }

        // "1.2.3.4:5678" → "1.2.3.4"; IPv6 addresses contain several colons and are kept as they are.
        return first.Count(c => c == ':') == 1 ? first[..first.IndexOf(':', StringComparison.Ordinal)] : first.Trim('[', ']');
    }

    public static DateOnly? QueryDate(HttpRequest req, string name) =>
        DateOnly.TryParseExact(req.Query[name].ToString(), "yyyy-MM-dd", out var d) ? d : null;
}
