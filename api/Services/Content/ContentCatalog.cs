using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Longere.Api.Services.Content;

/// <summary>Editorial content embedded in the assembly at build time (web/src/content/**/*.json).</summary>
public interface IContentCatalog
{
    SiteInfo Site { get; }
    Horaires Horaires { get; }
    IReadOnlyList<Chambre> Chambres { get; }
    IReadOnlyList<Panier> Paniers { get; }
    IReadOnlyList<Evenement> Evenements { get; }
}

public sealed class ContentCatalog : IContentCatalog
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = false,
    };

    public ContentCatalog()
        : this(LoadEmbedded())
    {
    }

    /// <param name="files">Content files by path relative to web/src/content, e.g. "chambres/meunier.json".</param>
    public ContentCatalog(IReadOnlyDictionary<string, string> files)
    {
        Site = Read<SiteInfo>(files, "site.json");
        Horaires = Read<Horaires>(files, "horaires.json");
        Chambres = ReadCollection<Chambre>(files, "chambres");
        Paniers = ReadCollection<Panier>(files, "paniers");
        Evenements = ReadCollection<Evenement>(files, "evenements");
    }

    public SiteInfo Site { get; }
    public Horaires Horaires { get; }
    public IReadOnlyList<Chambre> Chambres { get; }
    public IReadOnlyList<Panier> Paniers { get; }
    public IReadOnlyList<Evenement> Evenements { get; }

    public static IReadOnlyDictionary<string, string> LoadEmbedded()
    {
        var assembly = typeof(ContentCatalog).Assembly;
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("content/", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            files[name["content/".Length..].Replace('\\', '/')] = reader.ReadToEnd();
        }

        return files;
    }

    private static T Read<T>(IReadOnlyDictionary<string, string> files, string path)
    {
        if (!files.TryGetValue(path, out var json))
        {
            throw new InvalidOperationException($"Missing content file {path}.");
        }

        return JsonSerializer.Deserialize<T>(json, Json) ?? throw new InvalidOperationException($"Empty content file {path}.");
    }

    /// <summary>One entry per file; the entry id is the file name, as in Astro's glob loader.</summary>
    private static List<T> ReadCollection<T>(IReadOnlyDictionary<string, string> files, string folder)
    {
        var prefix = folder + "/";
        return files
            .Where(f => f.Key.StartsWith(prefix, StringComparison.Ordinal) && f.Key.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f =>
            {
                var node = JsonNode.Parse(f.Value)!.AsObject();
                node["id"] = Path.GetFileNameWithoutExtension(f.Key);
                return node.Deserialize<T>(Json) ?? throw new InvalidOperationException($"Empty content file {f.Key}.");
            })
            .ToList();
    }
}
