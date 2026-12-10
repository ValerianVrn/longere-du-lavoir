using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Longere.Api.Services.Content;
using Longere.Api.Services.ContentEditing;

namespace Longere.Api.Tests.Fakes;

/// <summary>
/// In-memory content branch: files by repository path, Git blob shas, commits recorded for the tests.
/// Seeded with the site's real content (web/src/content) and the images it uses.
/// </summary>
public sealed partial class FakeContentRepository : IContentRepository
{
    private readonly Dictionary<string, byte[]> blobs = [];

    public FakeContentRepository(bool seed = true)
    {
        if (!seed)
        {
            return;
        }

        foreach (var (path, json) in ContentCatalog.LoadEmbedded().Where(f => !f.Key.StartsWith("demo/", StringComparison.Ordinal)))
        {
            Files[$"web/src/content/{path}"] = Encoding.UTF8.GetBytes(json);
        }

        // Every image the content uses, as the repository has them.
        foreach (var image in Files.Values.SelectMany(f => ImageRegex().Matches(Encoding.UTF8.GetString(f))).Select(m => m.Groups[1].Value).Append("lavoir.jpg").ToList())
        {
            Files[$"web/src/assets/images/{image}"] = [0xFF, 0xD8, 0xFF, 0xE0];
        }
    }

    public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    public List<(string Message, IReadOnlyList<ContentChange> Changes)> Commits { get; } = [];

    public List<DeployRun> Runs { get; } = [];

    /// <summary>Runs before a commit is checked, to simulate another save landing first.</summary>
    public Action? BeforeCommit { get; set; }

    public string Head => $"commit{Commits.Count}";

    public static string Sha(byte[] content) =>
        Convert.ToHexStringLower(SHA1.HashData([.. Encoding.ASCII.GetBytes($"blob {content.Length}\0"), .. content]));

    public string Text(string path) => Encoding.UTF8.GetString(Files[path]);

    public Task<RepoSnapshot> SnapshotAsync(CancellationToken ct) =>
        Task.FromResult(new RepoSnapshot(Head, Files.ToDictionary(f => f.Key, f => Sha(f.Value), StringComparer.Ordinal)));

    public Task<byte[]> ReadBlobAsync(string sha, CancellationToken ct) =>
        Task.FromResult(blobs.TryGetValue(sha, out var b) ? b : Files.Values.First(f => Sha(f) == sha));

    public Task<string> CreateBlobAsync(byte[] content, CancellationToken ct)
    {
        var sha = Sha(content);
        blobs[sha] = content;
        return Task.FromResult(sha);
    }

    public Task<string> CommitAsync(string message, IReadOnlyList<ContentChange> changes, CancellationToken ct)
    {
        BeforeCommit?.Invoke();
        foreach (var change in changes)
        {
            var current = Files.TryGetValue(change.Path, out var bytes) ? Sha(bytes) : null;
            if (current != change.ExpectedSha)
            {
                throw new ContentConflictException(change.Path);
            }
        }

        foreach (var change in changes)
        {
            if (change.IsDelete)
            {
                Files.Remove(change.Path);
            }
            else
            {
                Files[change.Path] = change.NewContent ?? blobs[change.NewBlobSha!];
            }
        }

        Commits.Add((message, changes));
        return Task.FromResult(Head);
    }

    public Task<IReadOnlyList<DeployRun>> RecentDeploysAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<DeployRun>>(Runs);

    [GeneratedRegex("\"/images/([^\"/]+)\"")]
    private static partial Regex ImageRegex();
}
