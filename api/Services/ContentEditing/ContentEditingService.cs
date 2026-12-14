using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Longere.Api.Services.ContentEditing;

public sealed record ContentOverview(bool Actif, IReadOnlyList<CollectionView> Collections);

public sealed record CollectionView(string Id, string Titre, string Type, IReadOnlyList<string> Resume, string? Tri, bool Fixe, JsonElement Schema, IReadOnlyList<FileView> Fichiers);

public sealed record FileView(string Fichier, string Sha, JsonNode? Contenu);

public sealed record ContentSaveRequest
{
    public JsonNode? Contenu { get; init; }

    /// <summary>Blob sha of the file when it was loaded; null for a new file.</summary>
    public string? Sha { get; init; }

    /// <summary>Images uploaded with POST /api/gestion/contenu/images, committed with this content.</summary>
    public List<PendingImage>? Images { get; init; }
}

public sealed record PendingImage
{
    public string? Chemin { get; init; }

    public string? Blob { get; init; }
}

public abstract record ContentOutcome
{
    public sealed record Saved(string Fichier, string? Sha, string? Commit) : ContentOutcome;

    public sealed record NotFound(string Message) : ContentOutcome;

    public sealed record Invalid(IDictionary<string, string[]> Errors) : ContentOutcome;

    public sealed record Conflict(string Message) : ContentOutcome;

    public sealed record Forbidden(string Message) : ContentOutcome;
}

public abstract record ImageResult
{
    public sealed record Uploaded(string Chemin, string Blob) : ImageResult;

    public sealed record Invalid(IDictionary<string, string[]> Errors) : ImageResult;
}

/// <summary>etat: en_cours | en_ligne | echec | inconnu (no deploy run yet).</summary>
public sealed record Publication(bool Actif, string? Etat, DateTimeOffset? Depuis);

/// <summary>
/// Content editing from /admin (backlog J2, ADR 0007): reads the content branch, validates against the collection's JSON
/// Schema, and commits one change per save through <see cref="IContentRepository"/>, guarded by the file's blob sha.
/// </summary>
public sealed partial class ContentEditingService(ContentSchemas schemas, IContentRepository repo, ContentEditingOptions options)
{
    /// <summary>File name of a new entry in a folder collection: the API names it from the French title.</summary>
    public const string NewFile = "nouveau";

    public const int MaxImageBytes = 5 * 1024 * 1024;

    private const string Stale = "Modifié entre-temps, rechargez la page";

    private static readonly JsonSerializerOptions Write = new()
    {
        WriteIndented = true,
        NewLine = "\n", // The default is the host's: CRLF on Windows would rewrite every line of the file in Git.
        IndentSize = 2,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public bool Enabled => options.Enabled;

    public async Task<ContentOverview> OverviewAsync(CancellationToken ct)
    {
        var snapshot = await repo.SnapshotAsync(ct);
        using var gate = new SemaphoreSlim(8);
        var views = new List<CollectionView>();
        foreach (var c in schemas.Collections)
        {
            var paths = snapshot.Files.Keys
                .Where(p => c.IsFolder ? Path.GetDirectoryName(p)?.Replace('\\', '/') == c.Chemin && p.EndsWith(".json", StringComparison.Ordinal) : p == c.Chemin)
                .Order(StringComparer.Ordinal)
                .ToList();
            var files = await Task.WhenAll(paths.Select(async p =>
            {
                await gate.WaitAsync(ct);
                try
                {
                    var bytes = await repo.ReadBlobAsync(snapshot.Files[p], ct);
                    return new FileView(Path.GetFileNameWithoutExtension(p), snapshot.Files[p], JsonNode.Parse(bytes));
                }
                finally
                {
                    gate.Release();
                }
            }));
            views.Add(new CollectionView(c.Id, c.Titre, c.Type, c.Resume, c.Tri, c.Fixe, c.Schema, files));
        }

        return new ContentOverview(true, views);
    }

    public async Task<ContentOutcome> SaveAsync(string collection, string fichier, ContentSaveRequest request, CancellationToken ct)
    {
        if (schemas.Find(collection) is not { } c)
        {
            return new ContentOutcome.NotFound("Rubrique inconnue");
        }

        var isNew = request.Sha is null;
        if (isNew && !c.IsFolder)
        {
            return Invalid("sha", "Champ obligatoire.");
        }

        if (isNew && c.Fixe)
        {
            return new ContentOutcome.Forbidden("On ne peut pas ajouter de page dans cette rubrique");
        }

        if (request.Contenu is not JsonObject contenu)
        {
            return Invalid(JsonSchemaValidator.Root, "Champ obligatoire.");
        }

        if (isNew)
        {
            if (fichier != NewFile)
            {
                return Invalid("fichier", $"Nouvelle fiche : « {NewFile} ».");
            }

            fichier = ContentPaths.Slugify(c.Resume.Count > 0 ? contenu[c.Resume[0]]?.GetValueKind() == JsonValueKind.String ? contenu[c.Resume[0]]!.GetValue<string>() : null : null) ?? "";
        }

        var errors = new Validation();
        foreach (var (field, messages) in JsonSchemaValidator.Validate(c.Schema, contenu))
        {
            foreach (var message in messages)
            {
                errors.Add(field, message);
            }
        }

        var path = ContentPaths.FilePath(c, fichier);
        if (path is null)
        {
            if (isNew)
            {
                errors.Add(c.Resume.Count > 0 ? c.Resume[0] : "fichier", "Donnez un titre avec au moins une lettre ou un chiffre.");
            }
            else
            {
                return Invalid("fichier", "Nom de fichier refusé.");
            }
        }

        var images = CheckPendingImages(request.Images ?? [], errors);
        if (!errors.IsValid)
        {
            return new ContentOutcome.Invalid(errors.Errors);
        }

        var snapshot = await repo.SnapshotAsync(ct);
        foreach (var (field, chemin) in ImageReferences(contenu, ""))
        {
            if (ContentPaths.ImagePath(chemin) is not { } imagePath || !(snapshot.Files.ContainsKey(imagePath) || images.Any(i => i.Path == imagePath)))
            {
                errors.Add(field, "Photo introuvable : ajoutez-la à nouveau.");
            }
        }

        if (!errors.IsValid)
        {
            return new ContentOutcome.Invalid(errors.Errors);
        }

        snapshot.Files.TryGetValue(path!, out var current);
        if (isNew && current is not null)
        {
            return new ContentOutcome.Conflict("Une fiche porte déjà ce nom : changez le titre.");
        }

        if (!isNew && current != request.Sha)
        {
            return new ContentOutcome.Conflict(Stale);
        }

        var bytes = Serialize(Ordered(contenu, c.Schema)!);
        var sha = BlobSha(bytes);
        if (sha == current && images.Count == 0)
        {
            return new ContentOutcome.Saved(fichier, sha, null); // Nothing changed: no commit, no deploy.
        }

        List<ContentChange> changes = [new ContentChange(path!, current, null, bytes), .. images.Select(i => new ContentChange(i.Path, null, i.Blob, null))];
        try
        {
            var commit = await repo.CommitAsync($"content: {c.Id}/{fichier} (espace commerçant)", changes, ct);
            return new ContentOutcome.Saved(fichier, sha, commit);
        }
        catch (ContentConflictException ex) when (ex.Path != path)
        {
            return new ContentOutcome.Conflict("Une photo porte déjà ce nom : ajoutez-la à nouveau.");
        }
        catch (ContentConflictException)
        {
            return new ContentOutcome.Conflict(isNew ? "Une fiche porte déjà ce nom : changez le titre." : Stale);
        }
    }

    public async Task<ContentOutcome> DeleteAsync(string collection, string fichier, string? sha, CancellationToken ct)
    {
        if (schemas.Find(collection) is not { } c)
        {
            return new ContentOutcome.NotFound("Rubrique inconnue");
        }

        if (!c.IsFolder || c.Fixe)
        {
            return new ContentOutcome.Forbidden("On ne peut pas supprimer cette page");
        }

        if (ContentPaths.FilePath(c, fichier) is not { } path)
        {
            return Invalid("fichier", "Nom de fichier refusé.");
        }

        if (string.IsNullOrEmpty(sha))
        {
            return Invalid("sha", "Champ obligatoire.");
        }

        try
        {
            var commit = await repo.CommitAsync($"content: {c.Id}/{fichier} supprimé (espace commerçant)", [new ContentChange(path, sha, null, null)], ct);
            return new ContentOutcome.Saved(fichier, null, commit);
        }
        catch (ContentConflictException)
        {
            return new ContentOutcome.Conflict(Stale);
        }
    }

    /// <summary>Checks the bytes (JPEG, PNG or WebP), picks a free file name from <paramref name="nom"/> and stores the blob; nothing is committed yet.</summary>
    public async Task<ImageResult> UploadImageAsync(byte[] bytes, string? nom, CancellationToken ct)
    {
        if (bytes.Length > MaxImageBytes)
        {
            return new ImageResult.Invalid(new Dictionary<string, string[]> { ["fichier"] = ["5 Mo au plus."] });
        }

        if (ImageExtension(bytes) is not { } extension)
        {
            return new ImageResult.Invalid(new Dictionary<string, string[]> { ["fichier"] = ["Photo JPEG, PNG ou WebP seulement."] });
        }

        var name = ContentPaths.Slugify(nom is null ? null : Path.GetFileNameWithoutExtension(nom)) ?? "photo";
        var snapshot = await repo.SnapshotAsync(ct);
        var file = $"{name}.{extension}";
        for (var i = 2; snapshot.Files.ContainsKey(ContentPaths.ImagesRoot + file); i++)
        {
            file = $"{name}-{i}.{extension}";
        }

        var blob = await repo.CreateBlobAsync(bytes, ct);
        return new ImageResult.Uploaded($"/images/{file}", blob);
    }

    /// <summary>The deploy of <paramref name="commit"/> (the merchant's last save), or the latest deploy.</summary>
    public async Task<Publication> PublicationAsync(string? commit, CancellationToken ct)
    {
        var runs = await repo.RecentDeploysAsync(ct);
        var run = commit is null ? runs.FirstOrDefault() : runs.FirstOrDefault(r => r.HeadSha == commit);
        if (run is null)
        {
            // The push of this commit has not started its run yet.
            return new Publication(true, commit is null ? "inconnu" : "en_cours", null);
        }

        return run.Status != "completed"
            ? new Publication(true, "en_cours", null)
            : new Publication(true, run.Conclusion == "success" ? "en_ligne" : "echec", run.UpdatedAt);
    }

    /// <summary>Git's blob id: SHA-1 of "blob &lt;length&gt;\0" and the bytes, as GitHub reports it.</summary>
    public static string BlobSha(byte[] content) =>
        Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {content.Length}\0"), .. content]));

    /// <summary>The repository's format: 2-space indent, UTF-8 characters as they are, final newline.</summary>
    public static byte[] Serialize(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(Write) + "\n");

    /// <summary>Properties in the schema's order (stable diffs), unknown ones last; arrays item by item.</summary>
    private static JsonNode? Ordered(JsonNode? node, JsonElement schema)
    {
        switch (node)
        {
            case JsonObject o when schema.TryGetProperty("properties", out var props):
                var names = props.EnumerateObject().Select(p => p.Name).ToList();
                var ordered = new JsonObject();
                foreach (var (name, value) in o.OrderBy(p => names.IndexOf(p.Key) is var i and >= 0 ? i : int.MaxValue))
                {
                    ordered[name] = Ordered(value?.DeepClone(), props.TryGetProperty(name, out var child) ? child : default);
                }

                return ordered;
            case JsonArray a when schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("items", out var items):
                return new JsonArray([.. a.Select(item => Ordered(item?.DeepClone(), items))]);
            default:
                return node?.DeepClone();
        }
    }

    /// <summary>Every "/images/…" value of a property named "image" (photos, event posters, credits), with its field path.</summary>
    private static IEnumerable<(string Field, string Chemin)> ImageReferences(JsonNode? node, string path)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (name, value) in o)
                {
                    var field = path.Length == 0 ? name : $"{path}.{name}";
                    if (name == "image" && value?.GetValueKind() == JsonValueKind.String && value.GetValue<string>() is { Length: > 0 } chemin)
                    {
                        yield return (field, chemin);
                    }
                    else
                    {
                        foreach (var r in ImageReferences(value, field))
                        {
                            yield return r;
                        }
                    }
                }

                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    foreach (var r in ImageReferences(a[i], $"{path}[{i}]"))
                    {
                        yield return r;
                    }
                }

                break;
        }
    }

    private static List<(string Path, string Blob)> CheckPendingImages(List<PendingImage> images, Validation errors)
    {
        var checkedImages = new List<(string, string)>();
        for (var i = 0; i < images.Count; i++)
        {
            var path = images[i].Chemin is { } chemin ? ContentPaths.ImagePath(chemin) : null;
            if (path is null)
            {
                errors.Add($"images[{i}].chemin", "Chemin /images/<fichier> (jpg, png ou webp) attendu.");
            }

            if (images[i].Blob is not { } blob || !ShaRegex().IsMatch(blob))
            {
                errors.Add($"images[{i}].blob", "Identifiant de photo invalide.");
            }
            else if (path is not null)
            {
                checkedImages.Add((path, blob));
            }
        }

        return checkedImages;
    }

    private static string? ImageExtension(byte[] b) => b switch
    {
        [0xFF, 0xD8, 0xFF, ..] => "jpg",
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "png",
        [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => "webp",
        _ => null,
    };

    private static ContentOutcome.Invalid Invalid(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    [GeneratedRegex("^[0-9a-f]{40}$")]
    private static partial Regex ShaRegex();
}
