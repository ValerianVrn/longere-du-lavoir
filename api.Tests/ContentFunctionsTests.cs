using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Functions;
using Longere.Api.Infrastructure;
using Longere.Api.Services.ContentEditing;
using Longere.Api.Tests.Fakes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Longere.Api.Tests;

/// <summary>The HTTP layer of /api/gestion/contenu (backlog J2): admin role, disabled mode, status codes.</summary>
public class ContentFunctionsTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string Admin = """{"identityProvider":"github","userId":"u1","userDetails":"patron","userRoles":["anonymous","authenticated","admin"]}""";
    private const string Visitor = """{"identityProvider":"aad","userId":"u2","userDetails":"x","userRoles":["anonymous","authenticated"]}""";

    private readonly FakeContentRepository repo = new();

    private ContentFunctions Functions(bool enabled = true) => new(new ContentEditingService(
        ContentSchemas.LoadEmbedded(),
        repo,
        enabled ? new ContentEditingOptions { AppId = "1", PrivateKey = "pem", Repo = "owner/site", Branch = "develop" } : new ContentEditingOptions()));

    private static HttpRequest Request(string? principal = Admin, string? body = null, byte[]? bytes = null, string query = "")
    {
        var ctx = new DefaultHttpContext();
        if (principal is not null)
        {
            ctx.Request.Headers[ClientPrincipal.Header] = Convert.ToBase64String(Encoding.UTF8.GetBytes(principal));
        }

        ctx.Request.Body = new MemoryStream(bytes ?? Encoding.UTF8.GetBytes(body ?? ""));
        ctx.Request.QueryString = new QueryString(query);
        return ctx.Request;
    }

    private static int Status(IActionResult result) => result switch
    {
        ObjectResult o => o.StatusCode ?? 200,
        StatusCodeResult s => s.StatusCode,
        _ => throw new InvalidOperationException(result.GetType().Name),
    };

    private static JsonNode Body(IActionResult result) => JsonSerializer.SerializeToNode(((ObjectResult)result).Value, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Fact]
    public async Task Every_route_needs_the_admin_role()
    {
        var f = Functions();
        foreach (var principal in new string?[] { null, Visitor })
        {
            var expected = principal is null ? 401 : 403;
            Assert.Equal(expected, Status(await f.Liste(Request(principal), Ct)));
            Assert.Equal(expected, Status(await f.Enregistrer(Request(principal, "{}"), "carte", "andouille", Ct)));
            Assert.Equal(expected, Status(await f.Supprimer(Request(principal, query: "?sha=x"), "carte", "andouille", Ct)));
            Assert.Equal(expected, Status(await f.Image(Request(principal, bytes: [0xFF, 0xD8, 0xFF]), Ct)));
            Assert.Equal(expected, Status(await f.Publication(Request(principal), Ct)));
        }

        Assert.Empty(repo.Commits);
    }

    [Fact]
    public async Task Without_the_settings_reads_say_inactive_and_writes_answer_503()
    {
        var f = Functions(enabled: false);

        Assert.False(Body(await f.Liste(Request(), Ct))["actif"]!.GetValue<bool>());
        Assert.False(Body(await f.Publication(Request(), Ct))["actif"]!.GetValue<bool>());
        Assert.Equal(503, Status(await f.Enregistrer(Request(body: "{}"), "carte", "andouille", Ct)));
        Assert.Equal(503, Status(await f.Supprimer(Request(query: "?sha=x"), "carte", "andouille", Ct)));
        Assert.Equal(503, Status(await f.Image(Request(bytes: [0xFF, 0xD8, 0xFF]), Ct)));
    }

    [Fact]
    public async Task Save_maps_outcomes_to_200_400_404_and_409()
    {
        var f = Functions();
        var dish = JsonNode.Parse(repo.Text("web/src/content/carte/andouille.json"))!;
        var sha = FakeContentRepository.Sha(repo.Files["web/src/content/carte/andouille.json"]);
        dish["prix"] = 11.5;
        string Json(string? s) => new JsonObject { ["contenu"] = dish.DeepClone(), ["sha"] = s }.ToJsonString();

        Assert.Equal(400, Status(await f.Enregistrer(Request(body: "pas du json"), "carte", "andouille", Ct)));
        Assert.Equal(404, Status(await f.Enregistrer(Request(body: Json(sha)), "inconnue", "andouille", Ct)));
        Assert.Equal(400, Status(await f.Enregistrer(Request(body: Json(sha)), "carte", "..%2Fsite", Ct)));
        var conflict = await f.Enregistrer(Request(body: Json(new string('0', 40))), "carte", "andouille", Ct);
        Assert.Equal(409, Status(conflict));
        Assert.Equal("Modifié entre-temps, rechargez la page", ((ProblemDetails)((ObjectResult)conflict).Value!).Title);

        var ok = await f.Enregistrer(Request(body: Json(sha)), "carte", "andouille", Ct);
        Assert.Equal(200, Status(ok));
        Assert.Equal("andouille", Body(ok)["fichier"]!.GetValue<string>());
        Assert.Equal(repo.Head, Body(ok)["commit"]!.GetValue<string>());
    }

    [Fact]
    public async Task Validation_errors_come_back_as_a_validation_problem_per_field()
    {
        var f = Functions();
        var dish = JsonNode.Parse(repo.Text("web/src/content/carte/andouille.json"))!;
        dish["prix"] = -1;
        var sha = FakeContentRepository.Sha(repo.Files["web/src/content/carte/andouille.json"]);

        var result = await f.Enregistrer(Request(body: new JsonObject { ["contenu"] = dish, ["sha"] = sha }.ToJsonString()), "carte", "andouille", Ct);

        Assert.Equal(400, Status(result));
        var problem = Assert.IsType<ValidationProblemDetails>(((ObjectResult)result).Value);
        Assert.Contains("prix", problem.Errors.Keys);
    }

    [Fact]
    public async Task An_image_upload_returns_its_content_path_and_blob()
    {
        var result = await Functions().Image(Request(bytes: [0xFF, 0xD8, 0xFF, 0xE0, 0, 0], query: "?nom=Galette%20du%20jour"), Ct);

        Assert.Equal(200, Status(result));
        Assert.Equal("/images/galette-du-jour.jpg", Body(result)["chemin"]!.GetValue<string>());
        Assert.Equal(40, Body(result)["blob"]!.GetValue<string>().Length);
    }

    [Fact]
    public async Task Publication_reports_the_state_of_the_deploy()
    {
        repo.Runs.Add(new DeployRun("completed", "success", new DateTimeOffset(2026, 12, 10, 13, 5, 0, TimeSpan.Zero), "abc"));

        var body = Body(await Functions().Publication(Request(query: "?commit=abc"), Ct));

        Assert.True(body["actif"]!.GetValue<bool>());
        Assert.Equal("en_ligne", body["etat"]!.GetValue<string>());
        Assert.NotNull(body["depuis"]);
    }
}
