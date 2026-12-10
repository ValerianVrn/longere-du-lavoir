using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Infrastructure.GitHub;

namespace Longere.Api.Tests.Fakes;

/// <summary>
/// The few GitHub REST endpoints the content repository calls, served in memory: App installation and token,
/// refs, commits, trees (built from a flat path → blob map), blobs and Actions runs. Records every request.
/// </summary>
public sealed class FakeGitHub : HttpMessageHandler
{
    private readonly Dictionary<string, Dictionary<string, string>> trees = []; // tree id → files (path → blob sha)
    private readonly Dictionary<string, (string Tree, string? Parent, string Message)> commits = [];
    private int next;

    public FakeGitHub(Dictionary<string, string> files)
    {
        trees["t0"] = new Dictionary<string, string>(files, StringComparer.Ordinal);
        commits["c0"] = ("t0", null, "initial");
        Head = "c0";
    }

    public string Head { get; set; }

    public Dictionary<string, byte[]> Blobs { get; } = [];

    public List<(HttpMethod Method, string Path, string? Auth, JsonNode? Body)> Requests { get; } = [];

    public int TokenRequests { get; private set; }

    public DateTimeOffset TokenExpiry { get; set; } = DateTimeOffset.UtcNow.AddHours(1);

    /// <summary>Moves the branch before the next ref update (another commit landed), once.</summary>
    public Func<string?>? BeforeRefUpdate { get; set; }

    public string AccessToken { get; set; } = "ghs_installation";

    public JsonArray Runs { get; } = [];

    public IReadOnlyDictionary<string, string> HeadFiles => trees[commits[Head].Tree];

    public string HeadMessage => commits[Head].Message;

    /// <summary>A new commit on the branch changing one file, as if pushed by someone else.</summary>
    public string Push(string path, string blobSha)
    {
        var files = new Dictionary<string, string>(HeadFiles, StringComparer.Ordinal) { [path] = blobSha };
        var tree = $"t{++next}";
        trees[tree] = files;
        var commit = $"c{next}";
        commits[commit] = (tree, Head, "push");
        Head = commit;
        return commit;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
        var path = request.RequestUri!.AbsolutePath;
        var query = request.RequestUri.Query;
        Requests.Add((request.Method, path + query, request.Headers.Authorization?.ToString(), body));
        Assert.Equal("2022-11-28", request.Headers.GetValues("X-GitHub-Api-Version").Single());
        Assert.NotEmpty(request.Headers.UserAgent);

        const string repo = "/repos/owner/site";
        var m = request.Method.Method;
        return (m, path) switch
        {
            ("GET", $"{repo}/installation") => Json(new JsonObject { ["id"] = 42 }),
            ("POST", "/app/installations/42/access_tokens") => Token(),
            ("GET", $"{repo}/git/ref/heads/develop") => Json(new JsonObject { ["object"] = new JsonObject { ["sha"] = Head } }),
            ("GET", _) when path.StartsWith($"{repo}/git/commits/", StringComparison.Ordinal) =>
                Json(new JsonObject { ["sha"] = path[(path.LastIndexOf('/') + 1)..], ["tree"] = new JsonObject { ["sha"] = commits[path[(path.LastIndexOf('/') + 1)..]].Tree } }),
            ("GET", _) when path.StartsWith($"{repo}/git/trees/", StringComparison.Ordinal) => Tree(path[(path.LastIndexOf('/') + 1)..], query.Contains("recursive=1", StringComparison.Ordinal)),
            ("GET", _) when path.StartsWith($"{repo}/git/blobs/", StringComparison.Ordinal) =>
                Json(new JsonObject { ["content"] = WrapBase64(Blobs[path[(path.LastIndexOf('/') + 1)..]]), ["encoding"] = "base64" }),
            ("POST", $"{repo}/git/blobs") => CreateBlob(body!),
            ("POST", $"{repo}/git/trees") => CreateTree(body!),
            ("POST", $"{repo}/git/commits") => CreateCommit(body!),
            ("PATCH", $"{repo}/git/refs/heads/develop") => UpdateRef(body!),
            ("GET", $"{repo}/actions/runs") => Json(new JsonObject { ["workflow_runs"] = Runs.DeepClone() }),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"Not Found"}""") },
        };
    }

    private HttpResponseMessage Token()
    {
        TokenRequests++;
        return Json(new JsonObject { ["token"] = AccessToken, ["expires_at"] = TokenExpiry.ToString("yyyy-MM-ddTHH:mm:ssZ") });
    }

    /// <summary>Tree ids are "t{n}" (root) or "t{n}:{dir}" (a folder of that tree, "/" written "~").</summary>
    private HttpResponseMessage Tree(string id, bool recursive)
    {
        id = Uri.UnescapeDataString(id);
        var (tree, dir) = id.Contains(':', StringComparison.Ordinal) ? (id[..id.IndexOf(':', StringComparison.Ordinal)], id[(id.IndexOf(':', StringComparison.Ordinal) + 1)..].Replace('~', '/')) : (id, "");
        var prefix = dir == "" ? "" : dir + "/";
        var entries = new JsonArray();
        var seen = new HashSet<string>();
        foreach (var (file, sha) in trees[tree].Where(f => f.Key.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            var rest = file[prefix.Length..];
            var slash = rest.IndexOf('/', StringComparison.Ordinal);
            if (recursive || slash < 0)
            {
                entries.Add(new JsonObject { ["path"] = rest, ["type"] = "blob", ["sha"] = sha, ["mode"] = "100644" });
            }

            if (slash >= 0 && seen.Add(rest[..slash]))
            {
                entries.Add(new JsonObject { ["path"] = rest[..slash], ["type"] = "tree", ["sha"] = $"{tree}:{(prefix + rest[..slash]).Replace('/', '~')}", ["mode"] = "040000" });
            }
        }

        return Json(new JsonObject { ["sha"] = id, ["tree"] = entries, ["truncated"] = false });
    }

    private HttpResponseMessage CreateBlob(JsonNode body)
    {
        Assert.Equal("base64", body["encoding"]!.GetValue<string>());
        var bytes = Convert.FromBase64String(body["content"]!.GetValue<string>());
        var sha = FakeContentRepository.Sha(bytes);
        Blobs[sha] = bytes;
        return Json(new JsonObject { ["sha"] = sha }, HttpStatusCode.Created);
    }

    private HttpResponseMessage CreateTree(JsonNode body)
    {
        var baseTree = body["base_tree"]!.GetValue<string>();
        var files = new Dictionary<string, string>(trees[baseTree], StringComparer.Ordinal);
        foreach (var entry in body["tree"]!.AsArray())
        {
            Assert.Equal("100644", entry!["mode"]!.GetValue<string>());
            Assert.Equal("blob", entry["type"]!.GetValue<string>());
            var path = entry["path"]!.GetValue<string>();
            Assert.True(entry.AsObject().ContainsKey("sha"), "Every tree entry states its sha (null deletes).");
            if (entry["sha"] is null)
            {
                files.Remove(path);
            }
            else
            {
                Assert.True(Blobs.ContainsKey(entry["sha"]!.GetValue<string>()) || files.ContainsValue(entry["sha"]!.GetValue<string>()), "Unknown blob");
                files[path] = entry["sha"]!.GetValue<string>();
            }
        }

        var id = $"t{++next}";
        trees[id] = files;
        return Json(new JsonObject { ["sha"] = id }, HttpStatusCode.Created);
    }

    private HttpResponseMessage CreateCommit(JsonNode body)
    {
        var id = $"c{++next}";
        var parents = body["parents"]!.AsArray();
        Assert.Single(parents);
        Assert.Null(body["author"]); // The App is the author.
        commits[id] = (body["tree"]!.GetValue<string>(), parents[0]!.GetValue<string>(), body["message"]!.GetValue<string>());
        return Json(new JsonObject { ["sha"] = id }, HttpStatusCode.Created);
    }

    private HttpResponseMessage UpdateRef(JsonNode body)
    {
        Assert.False(body["force"]!.GetValue<bool>());
        if (BeforeRefUpdate is { } move)
        {
            BeforeRefUpdate = null;
            move();
        }

        var sha = body["sha"]!.GetValue<string>();
        if (commits[sha].Parent != Head)
        {
            return Json(new JsonObject { ["message"] = "Update is not a fast forward" }, HttpStatusCode.UnprocessableEntity);
        }

        Head = sha;
        return Json(new JsonObject { ["object"] = new JsonObject { ["sha"] = sha } });
    }

    private static string WrapBase64(byte[] bytes)
    {
        var b64 = Convert.ToBase64String(bytes);
        var sb = new StringBuilder();
        for (var i = 0; i < b64.Length; i += 60)
        {
            sb.Append(b64, i, Math.Min(60, b64.Length - i)).Append('\n');
        }

        return sb.ToString();
    }

    private static HttpResponseMessage Json(JsonNode node, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(node.ToJsonString(), Encoding.UTF8, "application/json") };
}

/// <summary>Hands out clients on a fake handler, as IHttpClientFactory does with the named "github" client.</summary>
public sealed class FakeHttpClientFactory(FakeGitHub github) : IHttpClientFactory
{
    public HttpClient CreateClient(string name)
    {
        Assert.Equal(GitHubAppToken.HttpClientName, name);
        var client = new HttpClient(github, disposeHandler: false) { BaseAddress = new Uri("https://api.github.com/") };
        return client;
    }
}
