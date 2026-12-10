using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Longere.Api.Services.ContentEditing;

/// <summary>
/// File names and repository paths of the content API (backlog J2). The API builds every path itself from a known
/// collection and a slug ([a-z0-9-]); only web/src/content/** (JSON) and the images folder can be written.
/// </summary>
public static partial class ContentPaths
{
    public const string ContentRoot = "web/src/content/";
    public const string ImagesRoot = "web/src/assets/images/";
    private const int MaxSlug = 60;

    /// <summary>"Soirée « galettes » d'hiver" → "soiree-galettes-d-hiver"; null when nothing is left.</summary>
    public static string? Slugify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var folded = text.ToLowerInvariant()
            .Replace("œ", "oe", StringComparison.Ordinal)
            .Replace("æ", "ae", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(folded.Length);
        foreach (var c in folded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(c is (>= 'a' and <= 'z') or (>= '0' and <= '9') ? c : '-');
        }

        var slug = DashesRegex().Replace(sb.ToString(), "-").Trim('-');
        if (slug.Length > MaxSlug)
        {
            slug = slug[..MaxSlug];
            slug = slug.Contains('-', StringComparison.Ordinal) ? slug[..slug.LastIndexOf('-')] : slug;
        }

        return slug.Length == 0 ? null : slug;
    }

    public static bool IsSlug(string? value) => value is { Length: > 0 and <= 80 } && SlugRegex().IsMatch(value);

    /// <summary>The repository path of a collection's file, or null when the name is refused.</summary>
    public static string? FilePath(ContentCollectionInfo collection, string fichier)
    {
        if (!IsSlug(fichier))
        {
            return null;
        }

        if (!collection.IsFolder)
        {
            return fichier == collection.FileName ? collection.Chemin : null;
        }

        var path = $"{collection.Chemin}/{fichier}.json";
        return IsAllowed(path) ? path : null;
    }

    /// <summary>Content path of an image ("/images/lavoir.jpg") → repository path, or null when refused.</summary>
    public static string? ImagePath(string chemin)
    {
        if (!chemin.StartsWith("/images/", StringComparison.Ordinal))
        {
            return null;
        }

        var path = ImagesRoot + chemin["/images/".Length..];
        return IsAllowed(path) && !path.EndsWith(".json", StringComparison.Ordinal) ? path : null;
    }

    /// <summary>
    /// Defence in depth before any write: a content JSON file (web/src/content/&lt;file&gt;.json or one folder deep)
    /// or an image directly in the images folder, every segment a slug. No "..", no backslash, no absolute path.
    /// </summary>
    public static bool IsAllowed(string path)
    {
        if (path.StartsWith(ContentRoot, StringComparison.Ordinal))
        {
            var segments = path[ContentRoot.Length..].Split('/');
            return segments.Length is 1 or 2
                && segments[..^1].All(IsSlug)
                && JsonFileRegex().IsMatch(segments[^1]);
        }

        if (path.StartsWith(ImagesRoot, StringComparison.Ordinal))
        {
            return ImageFileRegex().IsMatch(path[ImagesRoot.Length..]);
        }

        return false;
    }

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex SlugRegex();

    [GeneratedRegex("-{2,}")]
    private static partial Regex DashesRegex();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*\\.json$")]
    private static partial Regex JsonFileRegex();

    [GeneratedRegex("^[a-z0-9]+(?:[-_][a-z0-9]+)*\\.(?:jpe?g|png|webp)$")]
    private static partial Regex ImageFileRegex();
}
