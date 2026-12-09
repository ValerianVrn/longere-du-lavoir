using Longere.Api.Services.Chambres;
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
        Assert.True(catalog.Horaires.CouvertsMax > 0);
        Assert.Equal(new TimeOnly(16, 0), new RoomNights(catalog, TimeProvider.System).CheckIn);
        Assert.Equal(new TimeOnly(11, 0), new RoomNights(catalog, TimeProvider.System).CheckOut);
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

    [Fact]
    public void Demo_theme_baskets_are_known_only_in_demo_mode()
    {
        var files = ContentCatalog.LoadEmbedded();
        Assert.Contains("demo/gastro.json", files.Keys);

        Assert.DoesNotContain(new ContentCatalog(files).Paniers, p => p.Id == "gastro-coffret");

        var demo = new ContentCatalog(files, includeDemo: true);
        var coffret = demo.Paniers.Single(p => p.Id == "gastro-coffret");
        Assert.Equal(58m, coffret.Prix);
        Assert.Equal(12m, coffret.Options[1].Supplement);
        Assert.Contains(demo.Paniers, p => p.Id == "ferme-legumes");
        Assert.Contains(demo.Paniers, p => p.Id == "galettes"); // the default theme's baskets stay
    }
}
