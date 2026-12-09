using System.Text.Json;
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
}
