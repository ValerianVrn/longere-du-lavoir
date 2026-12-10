using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Infrastructure.GitHub;
using Longere.Api.Services.ContentEditing;
using Longere.Api.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace Longere.Api.Tests;

/// <summary>The GitHub App client of the content API (backlog J2): JWT, installation token, Git Data API commits, Actions runs.</summary>
public class GitHubContentRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly RSA Key = RSA.Create(2048);

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeGitHub github;
    private readonly GitHubContentRepository repo;

    public GitHubContentRepositoryTests()
    {
        var files = new Dictionary<string, string>();
        foreach (var (path, text) in new Dictionary<string, string>
        {
            ["web/src/content/site.json"] = "{\"nom\":\"Longère\"}\n",
            ["web/src/content/carte/andouille.json"] = "{\"prix\":11}\n",
            ["web/src/content/carte/caramel.json"] = "{\"prix\":6}\n",
            ["web/src/assets/images/lavoir.jpg"] = "jpeg",
            ["web/src/pages/index.astro"] = "---",
            ["README.md"] = "# site",
        })
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            var sha = FakeContentRepository.Sha(bytes);
            files[path] = sha;
            Blobs[sha] = bytes;
        }

        github = new FakeGitHub(files);
        foreach (var (sha, bytes) in Blobs)
        {
            github.Blobs[sha] = bytes;
        }

        github.TokenExpiry = clock.GetUtcNow().AddHours(1);
        var token = new GitHubAppToken(new FakeHttpClientFactory(github), Options, clock);
        repo = new GitHubContentRepository(new FakeHttpClientFactory(github), token, Options);
    }

    private Dictionary<string, byte[]> Blobs { get; } = [];

    private static ContentEditingOptions Options => new()
    {
        AppId = "123456",
        PrivateKey = Key.ExportRSAPrivateKeyPem(),
        Repo = "owner/site",
        Branch = "develop",
    };

    private static string Sha(string text) => FakeContentRepository.Sha(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void The_app_jwt_is_signed_with_rs256_and_verified_by_the_public_key()
    {
        var now = new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
        var jwt = GitHubAppToken.CreateJwt("123456", Key.ExportRSAPrivateKeyPem(), now);

        var parts = jwt.Split('.');
        Assert.Equal(3, parts.Length);
        using var publicKey = RSA.Create();
        publicKey.ImportRSAPublicKey(Key.ExportRSAPublicKey(), out _);
        Assert.True(publicKey.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), Base64Url(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        var header = JsonDocument.Parse(Base64Url(parts[0])).RootElement;
        Assert.Equal("RS256", header.GetProperty("alg").GetString());
        Assert.Equal("JWT", header.GetProperty("typ").GetString());
        var payload = JsonDocument.Parse(Base64Url(parts[1])).RootElement;
        Assert.Equal("123456", payload.GetProperty("iss").GetString());
        Assert.Equal(now.AddSeconds(-60).ToUnixTimeSeconds(), payload.GetProperty("iat").GetInt64()); // Clock drift allowance.
        Assert.Equal(now.AddMinutes(9).ToUnixTimeSeconds(), payload.GetProperty("exp").GetInt64()); // GitHub refuses more than 10 minutes.
    }

    [Fact]
    public void A_pkcs8_key_and_escaped_newlines_from_app_settings_are_accepted()
    {
        var pkcs8 = Key.ExportPkcs8PrivateKeyPem();
        Assert.Equal(3, GitHubAppToken.CreateJwt("1", pkcs8, clock.GetUtcNow()).Split('.').Length);
        Assert.Equal(3, GitHubAppToken.CreateJwt("1", Key.ExportRSAPrivateKeyPem().Replace("\n", "\\n", StringComparison.Ordinal), clock.GetUtcNow()).Split('.').Length);
    }

    [Fact]
    public async Task The_installation_token_is_cached_until_shortly_before_it_expires()
    {
        await repo.SnapshotAsync(Ct);
        await repo.SnapshotAsync(Ct);
        Assert.Equal(1, github.TokenRequests);

        // The JWT authenticates the App calls only; every repository call uses the installation token.
        Assert.All(github.Requests.Where(r => r.Path.StartsWith("/repos/owner/site/installation", StringComparison.Ordinal) || r.Path.StartsWith("/app/", StringComparison.Ordinal)),
            r => Assert.StartsWith("Bearer ey", r.Auth, StringComparison.Ordinal));
        Assert.All(github.Requests.Where(r => r.Path.StartsWith("/repos/owner/site/git/", StringComparison.Ordinal)), r => Assert.Equal("Bearer ghs_installation", r.Auth));
        var tokenRequest = github.Requests.Single(r => r.Path.StartsWith("/app/", StringComparison.Ordinal));
        Assert.Equal("site", tokenRequest.Body!["repositories"]![0]!.GetValue<string>());
        Assert.Equal("write", tokenRequest.Body["permissions"]!["contents"]!.GetValue<string>());
        Assert.Equal("read", tokenRequest.Body["permissions"]!["actions"]!.GetValue<string>());

        clock.Advance(TimeSpan.FromMinutes(56)); // Less than 5 minutes left.
        github.TokenExpiry = clock.GetUtcNow().AddHours(1);
        await repo.SnapshotAsync(Ct);
        Assert.Equal(2, github.TokenRequests);
    }

    [Fact]
    public async Task The_snapshot_lists_content_and_images_only_with_their_blob_sha()
    {
        var snapshot = await repo.SnapshotAsync(Ct);

        Assert.Equal(github.Head, snapshot.Commit);
        Assert.Equal(
            ["web/src/assets/images/lavoir.jpg", "web/src/content/carte/andouille.json", "web/src/content/carte/caramel.json", "web/src/content/site.json"],
            snapshot.Files.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Sha("{\"prix\":11}\n"), snapshot.Files["web/src/content/carte/andouille.json"]);
        Assert.Equal("{\"prix\":11}\n", Encoding.UTF8.GetString(await repo.ReadBlobAsync(snapshot.Files["web/src/content/carte/andouille.json"], Ct)));
    }

    [Fact]
    public async Task A_commit_holds_exactly_the_changed_files_on_top_of_the_branch_head()
    {
        var image = await repo.CreateBlobAsync([0xFF, 0xD8, 0xFF], Ct);
        var before = github.Head;

        var commit = await repo.CommitAsync("content: carte/andouille (espace commerçant)",
        [
            new ContentChange("web/src/content/carte/andouille.json", Sha("{\"prix\":11}\n"), null, Encoding.UTF8.GetBytes("{\"prix\":12}\n")),
            new ContentChange("web/src/assets/images/galette.jpg", null, image, null),
            new ContentChange("web/src/content/carte/caramel.json", Sha("{\"prix\":6}\n"), null, null),
        ], Ct);

        Assert.Equal(github.Head, commit);
        Assert.NotEqual(before, commit);
        Assert.Equal("content: carte/andouille (espace commerçant)", github.HeadMessage);
        var files = github.HeadFiles;
        Assert.Equal(Sha("{\"prix\":12}\n"), files["web/src/content/carte/andouille.json"]);
        Assert.Equal(image, files["web/src/assets/images/galette.jpg"]);
        Assert.False(files.ContainsKey("web/src/content/carte/caramel.json"));
        Assert.Equal(Sha("{\"nom\":\"Longère\"}\n"), files["web/src/content/site.json"]);
        Assert.True(files.ContainsKey("README.md"));
        Assert.Single(github.Requests, r => r.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task A_file_changed_on_the_branch_is_a_conflict_and_the_ref_does_not_move()
    {
        github.Push("web/src/content/carte/andouille.json", Sha("{\"prix\":13}\n"));
        var head = github.Head;

        await Assert.ThrowsAsync<ContentConflictException>(() => repo.CommitAsync("m",
            [new ContentChange("web/src/content/carte/andouille.json", Sha("{\"prix\":11}\n"), null, Encoding.UTF8.GetBytes("{\"prix\":12}\n"))], Ct));
        await Assert.ThrowsAsync<ContentConflictException>(() => repo.CommitAsync("m",
            [new ContentChange("web/src/content/carte/caramel.json", null, null, Encoding.UTF8.GetBytes("{}"))], Ct)); // Exists: not new.

        Assert.Equal(head, github.Head);
        Assert.DoesNotContain(github.Requests, r => r.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task Another_file_committed_meanwhile_is_kept_by_building_again_on_the_new_head()
    {
        var bytes = Encoding.UTF8.GetBytes("{\"nom\":\"Autre\"}\n");
        github.Blobs[FakeContentRepository.Sha(bytes)] = bytes;
        github.BeforeRefUpdate = () => github.Push("web/src/content/site.json", FakeContentRepository.Sha(bytes));

        await repo.CommitAsync("m", [new ContentChange("web/src/content/carte/andouille.json", Sha("{\"prix\":11}\n"), null, Encoding.UTF8.GetBytes("{\"prix\":12}\n"))], Ct);

        Assert.Equal(FakeContentRepository.Sha(bytes), github.HeadFiles["web/src/content/site.json"]);
        Assert.Equal(Sha("{\"prix\":12}\n"), github.HeadFiles["web/src/content/carte/andouille.json"]);
        Assert.Equal(2, github.Requests.Count(r => r.Method == HttpMethod.Patch));
    }

    [Fact]
    public async Task A_change_on_the_same_file_landing_before_the_ref_update_is_a_conflict()
    {
        github.BeforeRefUpdate = () => github.Push("web/src/content/carte/andouille.json", Sha("{\"prix\":13}\n"));

        await Assert.ThrowsAsync<ContentConflictException>(() => repo.CommitAsync("m",
            [new ContentChange("web/src/content/carte/andouille.json", Sha("{\"prix\":11}\n"), null, Encoding.UTF8.GetBytes("{\"prix\":12}\n"))], Ct));
    }

    [Theory]
    [InlineData("web/src/pages/index.astro")]
    [InlineData("web/src/content/../pages/index.astro")]
    [InlineData(".github/workflows/deploy-dev.yml")]
    public async Task Paths_outside_content_and_images_are_never_written(string path)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => repo.CommitAsync("m", [new ContentChange(path, null, null, [1])], Ct));
        Assert.DoesNotContain(github.Requests, r => r.Method != HttpMethod.Get);
    }

    [Fact]
    public async Task Recent_deploys_are_the_push_runs_of_the_content_branch()
    {
        github.Runs.Add(new JsonObject { ["status"] = "completed", ["conclusion"] = "success", ["updated_at"] = "2026-12-10T09:02:00Z", ["head_sha"] = "c0" });

        var runs = await repo.RecentDeploysAsync(Ct);

        var run = Assert.Single(runs);
        Assert.Equal(new DeployRun("completed", "success", new DateTimeOffset(2026, 12, 10, 9, 2, 0, TimeSpan.Zero), "c0"), run);
        var request = github.Requests.Last();
        Assert.Contains("branch=develop", request.Path, StringComparison.Ordinal);
        Assert.Contains("event=push", request.Path, StringComparison.Ordinal);
    }

    private static byte[] Base64Url(string s) =>
        Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
}
