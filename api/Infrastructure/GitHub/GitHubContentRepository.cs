using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Services.ContentEditing;

namespace Longere.Api.Infrastructure.GitHub;

/// <summary>
/// The content branch on GitHub, through the site's GitHub App (ADR 0007). Reads go through the Git trees and blobs;
/// a save is blobs → tree (on the head's tree) → commit (parent: the head) → ref update without force. When the ref
/// moved meanwhile (422), the commit is rebuilt on the new head, after checking the expected shas again (3 attempts).
/// </summary>
public sealed class GitHubContentRepository(IHttpClientFactory http, GitHubAppToken auth, ContentEditingOptions options) : IContentRepository
{
    private const int Attempts = 3;
    private static readonly string[] Roots = ["web/src/content", ContentPaths.ImagesRoot.TrimEnd('/')];

    private string Repo => $"repos/{options.Repo}";

    public async Task<RepoSnapshot> SnapshotAsync(CancellationToken ct)
    {
        var (commit, tree) = await HeadAsync(ct);
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var root in Roots)
        {
            foreach (var (path, sha) in await FilesUnderAsync(tree, root, ct))
            {
                files[path] = sha;
            }
        }

        return new RepoSnapshot(commit, files);
    }

    public async Task<byte[]> ReadBlobAsync(string sha, CancellationToken ct)
    {
        var blob = await GetAsync($"{Repo}/git/blobs/{Uri.EscapeDataString(sha)}", ct);
        return Convert.FromBase64String(blob["content"]!.GetValue<string>().Replace("\n", "", StringComparison.Ordinal));
    }

    public async Task<string> CreateBlobAsync(byte[] content, CancellationToken ct)
    {
        var blob = await SendAsync(HttpMethod.Post, $"{Repo}/git/blobs", new JsonObject { ["content"] = Convert.ToBase64String(content), ["encoding"] = "base64" }, ct);
        return blob["sha"]!.GetValue<string>();
    }

    public async Task<string> CommitAsync(string message, IReadOnlyList<ContentChange> changes, CancellationToken ct)
    {
        foreach (var change in changes)
        {
            if (!ContentPaths.IsAllowed(change.Path))
            {
                throw new ArgumentException($"Path outside content and images: {change.Path}", nameof(changes));
            }
        }

        // New bytes become blobs once; the tree entries are rebuilt on each attempt.
        var blobs = new Dictionary<string, string?>(StringComparer.Ordinal);
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var (head, tree) = await HeadAsync(ct);
            var current = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var dir in changes.Select(c => c.Path[..c.Path.LastIndexOf('/')]).Distinct(StringComparer.Ordinal))
            {
                foreach (var (path, sha) in await FilesUnderAsync(tree, dir, ct))
                {
                    current[path] = sha;
                }
            }

            foreach (var change in changes)
            {
                if ((current.TryGetValue(change.Path, out var sha) ? sha : null) != change.ExpectedSha)
                {
                    throw new ContentConflictException(change.Path);
                }
            }

            var entries = new JsonArray();
            foreach (var change in changes)
            {
                if (!blobs.TryGetValue(change.Path, out var blob))
                {
                    blob = change.NewBlobSha ?? (change.NewContent is { } bytes ? await CreateBlobAsync(bytes, ct) : null);
                    blobs[change.Path] = blob;
                }

                entries.Add(new JsonObject { ["path"] = change.Path, ["mode"] = "100644", ["type"] = "blob", ["sha"] = blob });
            }

            var newTree = await SendAsync(HttpMethod.Post, $"{Repo}/git/trees", new JsonObject { ["base_tree"] = tree, ["tree"] = entries }, ct);
            var commit = await SendAsync(HttpMethod.Post, $"{Repo}/git/commits", new JsonObject
            {
                ["message"] = message,
                ["tree"] = newTree["sha"]!.GetValue<string>(),
                ["parents"] = new JsonArray(head),
            }, ct);
            var sha2 = commit["sha"]!.GetValue<string>();

            var token = await auth.GetAsync(ct);
            using var client = http.CreateClient(GitHubAppToken.HttpClientName);
            using var update = await GitHubAppToken.SendRawAsync(client, HttpMethod.Patch, $"{Repo}/git/refs/heads/{options.Branch}", token, new JsonObject { ["sha"] = sha2, ["force"] = false }, ct);
            if (update.IsSuccessStatusCode)
            {
                return sha2;
            }

            if (update.StatusCode != HttpStatusCode.UnprocessableEntity)
            {
                throw new ContentRepositoryException($"GitHub ref update: {(int)update.StatusCode}");
            }

            // 422: not a fast forward, the branch moved. Build again on the new head.
        }

        throw new ContentConflictException(changes[0].Path);
    }

    public async Task<IReadOnlyList<DeployRun>> RecentDeploysAsync(CancellationToken ct)
    {
        var runs = await GetAsync($"{Repo}/actions/runs?branch={Uri.EscapeDataString(options.Branch!)}&event=push&per_page=10", ct);
        return [.. runs["workflow_runs"]!.AsArray().Select(r => new DeployRun(
            r!["status"]!.GetValue<string>(),
            r["conclusion"]?.GetValue<string>(),
            DateTimeOffset.Parse(r["updated_at"]!.GetValue<string>(), CultureInfo.InvariantCulture),
            r["head_sha"]!.GetValue<string>()))];
    }

    private async Task<(string Commit, string Tree)> HeadAsync(CancellationToken ct)
    {
        var reference = await GetAsync($"{Repo}/git/ref/heads/{options.Branch}", ct);
        var commit = reference["object"]!["sha"]!.GetValue<string>();
        var details = await GetAsync($"{Repo}/git/commits/{commit}", ct);
        return (commit, details["tree"]!["sha"]!.GetValue<string>());
    }

    /// <summary>Blobs under a folder of a tree (repository path → sha), walking down one folder at a time; empty when it doesn't exist.</summary>
    private async Task<Dictionary<string, string>> FilesUnderAsync(string rootTree, string dir, CancellationToken ct)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var tree = rootTree;
        foreach (var segment in dir.Split('/'))
        {
            var listing = await GetAsync($"{Repo}/git/trees/{Uri.EscapeDataString(tree)}", ct);
            var entry = listing["tree"]!.AsArray().FirstOrDefault(e => e!["path"]!.GetValue<string>() == segment && e["type"]!.GetValue<string>() == "tree");
            if (entry is null)
            {
                return files;
            }

            tree = entry["sha"]!.GetValue<string>();
        }

        var all = await GetAsync($"{Repo}/git/trees/{Uri.EscapeDataString(tree)}?recursive=1", ct);
        if (all["truncated"]?.GetValue<bool>() == true)
        {
            throw new ContentRepositoryException($"GitHub tree of {dir} truncated");
        }

        foreach (var e in all["tree"]!.AsArray().Where(e => e!["type"]!.GetValue<string>() == "blob"))
        {
            files[$"{dir}/{e!["path"]!.GetValue<string>()}"] = e["sha"]!.GetValue<string>();
        }

        return files;
    }

    private Task<JsonNode> GetAsync(string path, CancellationToken ct) => SendAsync(HttpMethod.Get, path, null, ct);

    private async Task<JsonNode> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken ct)
    {
        var token = await auth.GetAsync(ct);
        using var client = http.CreateClient(GitHubAppToken.HttpClientName);
        return await GitHubAppToken.SendAsync(client, method, path, token, body, ct);
    }
}
