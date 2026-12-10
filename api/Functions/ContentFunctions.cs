using Longere.Api.Services.ContentEditing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Longere.Api.Functions;

/// <summary>
/// Content editing from /admin (backlog J2, ADR 0007), under /api/gestion/contenu. Admin role re-checked on every route.
/// Without the GitHub App settings, reads answer { "actif": false } and writes 503.
/// </summary>
public sealed class ContentFunctions(ContentEditingService content)
{
    [Function("ContenuListe")]
    public async Task<IActionResult> Liste(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "gestion/contenu")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        if (!content.Enabled)
        {
            return new OkObjectResult(new { actif = false });
        }

        return await GitHubAsync(async () => new OkObjectResult(await content.OverviewAsync(ct)));
    }

    [Function("ContenuEnregistrer")]
    public async Task<IActionResult> Enregistrer(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "gestion/contenu/{collection}/{fichier}")] HttpRequest req,
        string collection,
        string fichier,
        CancellationToken ct)
    {
        if ((Http.RequireAdmin(req, out _) ?? Disabled()) is { } denied)
        {
            return denied;
        }

        var input = await Http.ReadJsonAsync<ContentSaveRequest>(req, ct);
        if (input is null)
        {
            return Http.MalformedBody();
        }

        return await GitHubAsync(async () => Map(await content.SaveAsync(collection, fichier, input, ct)));
    }

    [Function("ContenuSupprimer")]
    public async Task<IActionResult> Supprimer(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", Route = "gestion/contenu/{collection}/{fichier}")] HttpRequest req,
        string collection,
        string fichier,
        CancellationToken ct)
    {
        if ((Http.RequireAdmin(req, out _) ?? Disabled()) is { } denied)
        {
            return denied;
        }

        return await GitHubAsync(async () => Map(await content.DeleteAsync(collection, fichier, req.Query["sha"].FirstOrDefault(), ct)));
    }

    /// <summary>The image bytes as the body (resized in the browser), ?nom= its title for the file name.</summary>
    [Function("ContenuImage")]
    public async Task<IActionResult> Image(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "gestion/contenu/images")] HttpRequest req,
        CancellationToken ct)
    {
        if ((Http.RequireAdmin(req, out _) ?? Disabled()) is { } denied)
        {
            return denied;
        }

        // Read one byte more than the limit, so a larger file is refused without reading all of it.
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await req.Body.ReadAsync(chunk, ct)) > 0 && buffer.Length <= ContentEditingService.MaxImageBytes)
        {
            buffer.Write(chunk, 0, read);
        }

        return await GitHubAsync(async () => await content.UploadImageAsync(buffer.ToArray(), req.Query["nom"].FirstOrDefault(), ct) switch
        {
            ImageResult.Uploaded u => new OkObjectResult(new { chemin = u.Chemin, blob = u.Blob }),
            ImageResult.Invalid i => Http.Invalid(i.Errors),
            _ => Http.Problem(500, "Erreur"),
        });
    }

    /// <summary>?commit= the sha returned by the last save: en_cours until its deploy run ends.</summary>
    [Function("ContenuPublication")]
    public async Task<IActionResult> Publication(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "gestion/contenu/publication")] HttpRequest req,
        CancellationToken ct)
    {
        if (Http.RequireAdmin(req, out _) is { } denied)
        {
            return denied;
        }

        if (!content.Enabled)
        {
            return new OkObjectResult(new Publication(false, null, null));
        }

        return await GitHubAsync(async () => new OkObjectResult(await content.PublicationAsync(req.Query["commit"].FirstOrDefault(), ct)));
    }

    private IActionResult? Disabled() =>
        content.Enabled ? null : Http.Problem(503, "La modification du contenu n'est pas activée sur ce site");

    private static IActionResult Map(ContentOutcome result) => result switch
    {
        ContentOutcome.Saved s => new OkObjectResult(new { fichier = s.Fichier, sha = s.Sha, commit = s.Commit }),
        ContentOutcome.Invalid i => Http.Invalid(i.Errors),
        ContentOutcome.NotFound n => Http.Problem(404, n.Message),
        ContentOutcome.Conflict c => Http.Problem(409, c.Message),
        ContentOutcome.Forbidden f => Http.Problem(403, f.Message),
        _ => Http.Problem(500, "Erreur"),
    };

    /// <summary>GitHub down or refusing (key revoked, App uninstalled): 502, nothing changed.</summary>
    private static async Task<IActionResult> GitHubAsync(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (ContentRepositoryException)
        {
            return Http.Problem(502, "GitHub ne répond pas : rien n'a été modifié. Réessayez dans un instant.");
        }
    }
}
