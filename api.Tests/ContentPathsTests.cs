using Longere.Api.Services.ContentEditing;

namespace Longere.Api.Tests;

/// <summary>Slugs and repository paths of the content API (backlog J2): only web/src/content/** and the images folder.</summary>
public class ContentPathsTests
{
    private static readonly ContentSchemas Schemas = ContentSchemas.LoadEmbedded();

    [Theory]
    [InlineData("Menu de Noël", "menu-de-noel")]
    [InlineData("  Crêpe « beurre-sucre » ! ", "crepe-beurre-sucre")]
    [InlineData("Œufs & cœur d'artichaut", "oeufs-coeur-d-artichaut")]
    [InlineData("Maëlle", "maelle")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("C:\\Windows", "c-windows")]
    public void Slugify_keeps_lowercase_ascii_letters_digits_and_dashes(string text, string slug) =>
        Assert.Equal(slug, ContentPaths.Slugify(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    [InlineData(null)]
    public void Slugify_returns_null_when_nothing_is_left(string? text) => Assert.Null(ContentPaths.Slugify(text));

    [Fact]
    public void Slugify_cuts_long_titles_on_a_dash()
    {
        var slug = ContentPaths.Slugify(string.Join(' ', Enumerable.Repeat("galette", 20)))!;
        Assert.True(slug.Length <= 60);
        Assert.False(slug.EndsWith('-'));
    }

    [Fact]
    public void A_folder_collection_file_is_its_folder_and_slug()
    {
        Assert.Equal("web/src/content/carte/andouille.json", ContentPaths.FilePath(Schemas.Find("carte")!, "andouille"));
        Assert.Equal("web/src/content/menus-fetes/menu-de-noel.json", ContentPaths.FilePath(Schemas.Find("menus_fetes")!, "menu-de-noel"));
    }

    [Fact]
    public void A_single_file_collection_only_accepts_its_own_name()
    {
        Assert.Equal("web/src/content/horaires.json", ContentPaths.FilePath(Schemas.Find("horaires")!, "horaires"));
        Assert.Null(ContentPaths.FilePath(Schemas.Find("horaires")!, "site"));
    }

    [Theory]
    [InlineData("../site")]
    [InlineData("..")]
    [InlineData("..%2Fsite")]
    [InlineData("..%2fsite")]
    [InlineData("%2e%2e")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("/etc/passwd")]
    [InlineData("C:")]
    [InlineData("andouille.json")]
    [InlineData("Andouille")]
    [InlineData("andouille ")]
    [InlineData("-andouille")]
    [InlineData("")]
    public void Anything_but_a_slug_is_refused(string fichier) => Assert.Null(ContentPaths.FilePath(Schemas.Find("carte")!, fichier));

    [Theory]
    [InlineData("web/src/content/site.json", true)]
    [InlineData("web/src/content/carte/andouille.json", true)]
    [InlineData("web/src/assets/images/lavoir.jpg", true)]
    [InlineData("web/src/assets/images/menu-2.webp", true)]
    [InlineData("web/src/content/../../../.github/workflows/ci.yml", false)]
    [InlineData("web/src/content/carte/../../lib/schemas.ts", false)]
    [InlineData("/web/src/content/site.json", false)]
    [InlineData("web/src/content/carte/a/b.json", false)]
    [InlineData("web/src/content/site.ts", false)]
    [InlineData("web/src/assets/images/x.svg", false)]
    [InlineData("web/src/assets/images/sub/x.jpg", false)]
    [InlineData("web\\src\\content\\site.json", false)]
    [InlineData("web/src/content//site.json", false)]
    [InlineData("web/src/pages/index.astro", false)]
    [InlineData(".github/workflows/deploy-dev.yml", false)]
    public void Only_content_json_and_images_paths_are_allowed(string path, bool allowed) =>
        Assert.Equal(allowed, ContentPaths.IsAllowed(path));
}
