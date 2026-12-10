using System.Text;
using System.Text.Json.Nodes;
using Longere.Api.Services.ContentEditing;
using Longere.Api.Tests.Fakes;

namespace Longere.Api.Tests;

/// <summary>Content editing in /admin (backlog J2, ADR 0007), on the in-memory content branch.</summary>
public class ContentEditingServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F'];
    private static readonly byte[] Png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0];
    private static readonly byte[] Webp = [.. "RIFF"u8, 0x10, 0, 0, 0, .. "WEBPVP8 "u8];

    private readonly FakeContentRepository repo = new();
    private readonly ContentEditingService service;

    public ContentEditingServiceTests()
    {
        service = new ContentEditingService(ContentSchemas.LoadEmbedded(), repo, Options());
    }

    private static ContentEditingOptions Options() =>
        new() { AppId = "123", PrivateKey = "pem", Repo = "owner/site", Branch = "develop" };

    private const string Andouille = "web/src/content/carte/andouille.json";

    private JsonObject Read(string path) => JsonNode.Parse(repo.Text(path))!.AsObject();

    private string Sha(string path) => FakeContentRepository.Sha(repo.Files[path]);

    private static ContentSaveRequest Request(JsonNode contenu, string? sha, params PendingImage[] images) =>
        new() { Contenu = contenu, Sha = sha, Images = [.. images] };

    private static JsonObject NewEvent(string titre = "Soirée galettes", string image = "") => new()
    {
        ["titre_fr"] = titre,
        ["titre_en"] = "Galette night",
        ["description_fr"] = "",
        ["description_en"] = "",
        ["date"] = "2027-01-15",
        ["heure"] = "19:30",
        ["places"] = 30,
        ["prix"] = 12.5,
        ["image"] = new JsonObject { ["image"] = image, ["alt_fr"] = image == "" ? "" : "Une galette", ["alt_en"] = image == "" ? "" : "A galette" },
        ["ordre"] = 3,
    };

    [Fact]
    public void Editing_is_enabled_only_with_the_four_settings()
    {
        Assert.True(Options().Enabled);
        Assert.False((Options() with { AppId = "" }).Enabled);
        Assert.False((Options() with { PrivateKey = null }).Enabled);
        Assert.False((Options() with { Repo = "site" }).Enabled);
        Assert.False((Options() with { Branch = " " }).Enabled);
    }

    [Fact]
    public async Task Overview_lists_every_collection_with_its_files_json_and_blob_sha()
    {
        var overview = await service.OverviewAsync(Ct);

        Assert.True(overview.Actif);
        Assert.Equal(13, overview.Collections.Count);
        var horaires = overview.Collections.Single(c => c.Id == "horaires");
        Assert.Equal("fichier", horaires.Type);
        Assert.Equal("Horaires et fermetures", horaires.Titre);
        var file = Assert.Single(horaires.Fichiers);
        Assert.Equal("horaires", file.Fichier);
        Assert.Equal(Sha("web/src/content/horaires.json"), file.Sha);
        Assert.Equal(7, file.Contenu!["jours"]!.AsArray().Count);

        var carte = overview.Collections.Single(c => c.Id == "carte");
        Assert.Equal("dossier", carte.Type);
        Assert.Contains(carte.Fichiers, f => f.Fichier == "andouille" && f.Sha == Sha(Andouille));
        Assert.Equal("object", carte.Schema.GetProperty("type").GetString());
        Assert.True(overview.Collections.Single(c => c.Id == "legal").Fixe);
    }

    [Fact]
    public async Task Save_commits_the_file_with_the_merchant_message_and_returns_the_new_sha()
    {
        var dish = Read(Andouille);
        dish["prix"] = 11.5;

        var result = Assert.IsType<ContentOutcome.Saved>(await service.SaveAsync("carte", "andouille", Request(dish, Sha(Andouille)), Ct));

        var (message, changes) = Assert.Single(repo.Commits);
        Assert.Equal("content: carte/andouille (espace commerçant)", message);
        Assert.Equal(Andouille, Assert.Single(changes).Path);
        Assert.Equal(11.5, Read(Andouille)["prix"]!.GetValue<double>());
        Assert.Equal("andouille", result.Fichier);
        Assert.Equal(Sha(Andouille), result.Sha);
        Assert.Equal(repo.Head, result.Commit);
    }

    [Fact]
    public async Task Saved_files_keep_the_repository_format_and_the_schema_field_order()
    {
        var original = repo.Text(Andouille);
        var dish = Read(Andouille);
        var reordered = new JsonObject(dish.Reverse().Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())));

        await service.SaveAsync("carte", "andouille", Request(reordered, Sha(Andouille)), Ct);

        Assert.Equal(original, repo.Text(Andouille));
    }

    [Fact]
    public async Task Saving_any_content_file_as_it_is_gives_the_same_bytes_and_commits_nothing()
    {
        var before = repo.Files.ToDictionary(f => f.Key, f => repo.Text(f.Key));
        var overview = await service.OverviewAsync(Ct);
        foreach (var collection in overview.Collections)
        {
            foreach (var file in collection.Fichiers)
            {
                var saved = Assert.IsType<ContentOutcome.Saved>(await service.SaveAsync(collection.Id, file.Fichier, Request(file.Contenu!, file.Sha), Ct));
                Assert.Equal(file.Sha, saved.Sha);
            }
        }

        Assert.Empty(repo.Commits); // Nothing changed: no commit, so no deploy.
        Assert.All(before, f => Assert.Equal(f.Value, repo.Text(f.Key)));
    }

    [Fact]
    public async Task A_stale_sha_is_a_conflict_and_nothing_is_committed()
    {
        var dish = Read(Andouille);
        dish["prix"] = 12;

        var result = await service.SaveAsync("carte", "andouille", Request(dish, "0000000000000000000000000000000000000000"), Ct);

        Assert.Equal("Modifié entre-temps, rechargez la page", Assert.IsType<ContentOutcome.Conflict>(result).Message);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task A_change_landing_between_the_check_and_the_commit_is_a_conflict()
    {
        var dish = Read(Andouille);
        dish["prix"] = 12;
        repo.BeforeCommit = () => repo.Files[Andouille] = Encoding.UTF8.GetBytes(repo.Text(Andouille).Replace("11", "13", StringComparison.Ordinal));

        var result = await service.SaveAsync("carte", "andouille", Request(dish, Sha(Andouille)), Ct);

        Assert.IsType<ContentOutcome.Conflict>(result);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task Invalid_content_is_refused_with_errors_per_field_path()
    {
        var hours = Read("web/src/content/horaires.json");
        hours["jours"]![0]!["services"] = new JsonArray(new JsonObject { ["service"] = "nuit" });
        hours["couverts_max"] = 0;

        var result = await service.SaveAsync("horaires", "horaires", Request(hours, Sha("web/src/content/horaires.json")), Ct);

        var errors = Assert.IsType<ContentOutcome.Invalid>(result).Errors;
        Assert.Contains("Valeur non autorisée.", errors["jours[0].services[0].service"]);
        Assert.Contains("Champ obligatoire.", errors["jours[0].services[0].debut"]);
        Assert.Contains("Plus de 0.", errors["couverts_max"]);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task A_new_file_is_named_from_its_french_title()
    {
        var result = Assert.IsType<ContentOutcome.Saved>(await service.SaveAsync("evenements", "nouveau", Request(NewEvent("Soirée « galettes » d'hiver"), null), Ct));

        Assert.Equal("soiree-galettes-d-hiver", result.Fichier);
        Assert.True(repo.Files.ContainsKey("web/src/content/evenements/soiree-galettes-d-hiver.json"));
        Assert.Equal("content: evenements/soiree-galettes-d-hiver (espace commerçant)", repo.Commits.Single().Message);
    }

    [Fact]
    public async Task A_new_file_whose_name_exists_is_a_conflict()
    {
        var result = await service.SaveAsync("evenements", "nouveau", Request(NewEvent("Fest-noz"), null), Ct);

        Assert.IsType<ContentOutcome.Conflict>(result);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task New_files_are_refused_in_single_file_and_fixed_collections()
    {
        Assert.IsType<ContentOutcome.Invalid>(await service.SaveAsync("horaires", "horaires", Request(Read("web/src/content/horaires.json"), null), Ct));
        var legal = Read("web/src/content/legal/cgv.json");
        legal["titre_fr"] = "Autre page";
        Assert.IsType<ContentOutcome.Forbidden>(await service.SaveAsync("legal", "nouveau", Request(legal, null), Ct));
        Assert.Empty(repo.Commits);
    }

    [Theory]
    [InlineData("inconnue", "andouille")]
    [InlineData("carte", "../site")]
    [InlineData("carte", "..%2Fsite")]
    [InlineData("carte", "/etc/passwd")]
    [InlineData("horaires", "site")]
    public async Task Unknown_collections_and_refused_paths_commit_nothing(string collection, string fichier)
    {
        var result = await service.SaveAsync(collection, fichier, Request(Read(Andouille), Sha(Andouille)), Ct);

        Assert.True(result is ContentOutcome.NotFound or ContentOutcome.Invalid);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task Delete_removes_a_folder_file_guarded_by_its_sha()
    {
        Assert.IsType<ContentOutcome.Conflict>(await service.DeleteAsync("carte", "andouille", "0000000000000000000000000000000000000000", Ct));
        Assert.IsType<ContentOutcome.Saved>(await service.DeleteAsync("carte", "andouille", Sha(Andouille), Ct));

        Assert.False(repo.Files.ContainsKey(Andouille));
        Assert.Equal("content: carte/andouille supprimé (espace commerçant)", repo.Commits.Single().Message);
    }

    [Fact]
    public async Task Delete_is_refused_for_single_files_and_fixed_collections()
    {
        Assert.IsType<ContentOutcome.Forbidden>(await service.DeleteAsync("horaires", "horaires", Sha("web/src/content/horaires.json"), Ct));
        Assert.IsType<ContentOutcome.Forbidden>(await service.DeleteAsync("legal", "cgv", Sha("web/src/content/legal/cgv.json"), Ct));
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task Images_are_recognised_from_their_bytes_and_never_overwrite_a_file()
    {
        var jpeg = Assert.IsType<ImageResult.Uploaded>(await service.UploadImageAsync(Jpeg, "Le lavoir", Ct));
        var png = Assert.IsType<ImageResult.Uploaded>(await service.UploadImageAsync(Png, "Galettes à Lannion", Ct));
        var webp = Assert.IsType<ImageResult.Uploaded>(await service.UploadImageAsync(Webp, null, Ct));

        Assert.Equal("/images/le-lavoir.jpg", jpeg.Chemin);
        Assert.Equal("/images/galettes-a-lannion.png", png.Chemin);
        Assert.Equal("/images/photo.webp", webp.Chemin);
        Assert.Equal("/images/lavoir-2.jpg", Assert.IsType<ImageResult.Uploaded>(await service.UploadImageAsync(Jpeg, "lavoir", Ct)).Chemin);
        Assert.Empty(repo.Commits); // Uploaded as blobs: committed with the content that uses them.
    }

    [Theory]
    [InlineData("GIF89a")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"/>")]
    [InlineData("")]
    public async Task Other_files_are_refused_whatever_their_name(string content)
    {
        var result = await service.UploadImageAsync(Encoding.ASCII.GetBytes(content), "photo.jpg", Ct);
        Assert.Contains("fichier", Assert.IsType<ImageResult.Invalid>(result).Errors.Keys);
    }

    [Fact]
    public async Task Images_over_5_mb_are_refused()
    {
        var big = new byte[(5 * 1024 * 1024) + 1];
        Jpeg.CopyTo(big, 0);
        var result = await service.UploadImageAsync(big, "grande", Ct);
        Assert.Equal(["5 Mo au plus."], Assert.IsType<ImageResult.Invalid>(result).Errors["fichier"]);
    }

    [Fact]
    public async Task An_uploaded_image_and_the_content_using_it_go_in_one_commit()
    {
        var image = Assert.IsType<ImageResult.Uploaded>(await service.UploadImageAsync(Jpeg, "Soirée galettes", Ct));

        var result = await service.SaveAsync("evenements", "nouveau", Request(NewEvent(image: image.Chemin), null, new PendingImage { Chemin = image.Chemin, Blob = image.Blob }), Ct);

        Assert.IsType<ContentOutcome.Saved>(result);
        var commit = Assert.Single(repo.Commits);
        Assert.Equal(["web/src/assets/images/soiree-galettes.jpg", "web/src/content/evenements/soiree-galettes.json"], commit.Changes.Select(c => c.Path).Order(StringComparer.Ordinal));
        Assert.Equal(Jpeg, repo.Files["web/src/assets/images/soiree-galettes.jpg"]);
    }

    [Fact]
    public async Task A_photo_path_with_no_file_is_refused_so_the_build_never_sees_it()
    {
        var result = await service.SaveAsync("evenements", "nouveau", Request(NewEvent(image: "/images/absente.jpg"), null), Ct);

        Assert.Contains("image.image", Assert.IsType<ContentOutcome.Invalid>(result).Errors.Keys);
        Assert.Empty(repo.Commits);
    }

    [Theory]
    [InlineData("/images/../../lib/x.jpg")]
    [InlineData("/images/x.svg")]
    [InlineData("/autre/x.jpg")]
    public async Task Pending_images_outside_the_images_folder_are_refused(string chemin)
    {
        var result = await service.SaveAsync("evenements", "nouveau", Request(NewEvent(), null, new PendingImage { Chemin = chemin, Blob = new string('a', 40) }), Ct);

        Assert.Contains("images[0].chemin", Assert.IsType<ContentOutcome.Invalid>(result).Errors.Keys);
        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task Publication_follows_the_deploy_run_of_the_saved_commit()
    {
        var at = new DateTimeOffset(2026, 12, 10, 14, 5, 0, TimeSpan.Zero);
        Assert.Equal("inconnu", (await service.PublicationAsync(null, Ct)).Etat);

        repo.Runs.Add(new DeployRun("completed", "success", at, "old"));
        Assert.Equal("en_cours", (await service.PublicationAsync("new", Ct)).Etat); // Not started yet.

        repo.Runs.Insert(0, new DeployRun("in_progress", null, at, "new"));
        Assert.Equal("en_cours", (await service.PublicationAsync("new", Ct)).Etat);

        repo.Runs[0] = new DeployRun("completed", "success", at.AddMinutes(2), "new");
        var online = await service.PublicationAsync("new", Ct);
        Assert.Equal("en_ligne", online.Etat);
        Assert.Equal(at.AddMinutes(2), online.Depuis);

        repo.Runs[0] = new DeployRun("completed", "failure", at.AddMinutes(2), "new");
        Assert.Equal("echec", (await service.PublicationAsync("new", Ct)).Etat);
        Assert.Equal("echec", (await service.PublicationAsync(null, Ct)).Etat);
    }
}
