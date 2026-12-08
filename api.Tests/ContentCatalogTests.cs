using Longere.Api.Services.Content;

namespace Longere.Api.Tests;

public class ContentCatalogTests
{
    [Fact]
    public void Every_embedded_content_file_parses()
    {
        var files = ContentCatalog.LoadEmbedded();
        Assert.Contains("horaires.json", files.Keys);
        Assert.Contains("site.json", files.Keys);

        var catalog = new ContentCatalog(files);

        Assert.Equal(7, catalog.Horaires.Jours.Count);
        Assert.NotEmpty(catalog.Chambres);
        Assert.All(catalog.Chambres, c => Assert.True(c.PrixNuit > 0 && c.AcomptePct is >= 0 and <= 100));
        Assert.NotEmpty(catalog.Paniers);
        Assert.NotEmpty(catalog.Evenements);
        Assert.False(string.IsNullOrWhiteSpace(catalog.Site.Nom));
    }

    [Fact]
    public void Entry_ids_are_the_file_names()
    {
        var catalog = new ContentCatalog(ContentCatalog.LoadEmbedded());
        Assert.Equal(["lavandiere", "meunier", "pommeraie"], catalog.Chambres.Select(c => c.Id).Order());
    }

    [Fact]
    public void Prices_keep_their_cents()
    {
        var catalog = new ContentCatalog(Fakes.TestContent.Files());
        Assert.Equal(85.5m, catalog.Chambres.Single(c => c.Id == "meunier").PrixNuit);
        Assert.Equal(2m, catalog.Paniers.Single(p => p.Id == "galettes").Options[1].Supplement);
    }
}
