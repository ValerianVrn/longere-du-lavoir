using System.Text.Json;

namespace Longere.Api.Services.ContentEditing;

/// <summary>One content collection the merchant edits in /admin, from api/content-schemas.json (written by the web build, ADR 0007).</summary>
/// <param name="Chemin">Repository path: the JSON file of a single-file collection, or the folder of a folder collection.</param>
/// <param name="Resume">Fields shown in the admin list; the first one names new files.</param>
/// <param name="Fixe">Entries can be edited, not added or deleted (the legal pages: their ids are routes).</param>
public sealed record ContentCollectionInfo(
    string Id,
    string Titre,
    bool IsFolder,
    string Chemin,
    IReadOnlyList<string> Resume,
    string? Tri,
    bool Fixe,
    JsonElement Schema)
{
    public string Type => IsFolder ? "dossier" : "fichier";

    /// <summary>The file name of a single-file collection without ".json" ("horaires").</summary>
    public string? FileName => IsFolder ? null : Path.GetFileNameWithoutExtension(Chemin);
}

/// <summary>The JSON Schemas of the content collections, embedded in the API (api/content-schemas.json).</summary>
public sealed class ContentSchemas
{
    private ContentSchemas(string imagesDirectory, IReadOnlyList<ContentCollectionInfo> collections)
    {
        ImagesDirectory = imagesDirectory;
        Collections = collections;
    }

    /// <summary>"web/src/assets/images": where content images live (ADR 0005); the content stores "/images/&lt;file&gt;".</summary>
    public string ImagesDirectory { get; }

    public IReadOnlyList<ContentCollectionInfo> Collections { get; }

    public ContentCollectionInfo? Find(string id) => Collections.FirstOrDefault(c => c.Id == id);

    public static ContentSchemas LoadEmbedded()
    {
        using var stream = typeof(ContentSchemas).Assembly.GetManifestResourceStream("content-schemas.json")
            ?? throw new InvalidOperationException("content-schemas.json is not embedded: run npm run build in web/.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static ContentSchemas Parse(string json)
    {
        var root = JsonDocument.Parse(json).RootElement.Clone();
        var collections = root.GetProperty("collections").EnumerateObject().Select(p =>
        {
            var c = p.Value;
            return new ContentCollectionInfo(
                p.Name,
                c.GetProperty("titre").GetString()!,
                c.GetProperty("type").GetString() == "dossier",
                c.GetProperty("chemin").GetString()!,
                c.TryGetProperty("resume", out var r) ? [.. r.EnumerateArray().Select(e => e.GetString()!)] : [],
                c.TryGetProperty("tri", out var t) ? t.GetString() : null,
                c.TryGetProperty("fixe", out var f) && f.GetBoolean(),
                c.GetProperty("schema"));
        }).ToList();
        return new ContentSchemas(root.GetProperty("images").GetString()!, collections);
    }
}
