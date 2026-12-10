namespace Longere.Api.Services.ContentEditing;

/// <summary>
/// The content branch of the site's Git repository (ADR 0007). The real implementation is the GitHub App client
/// (Infrastructure/GitHub); tests use an in-memory fake.
/// </summary>
public interface IContentRepository
{
    /// <summary>Content files and images (repository path → Git blob sha) at the head of the content branch.</summary>
    Task<RepoSnapshot> SnapshotAsync(CancellationToken ct);

    Task<byte[]> ReadBlobAsync(string sha, CancellationToken ct);

    /// <summary>Stores bytes as a Git blob without committing them; a later commit can reference the sha.</summary>
    Task<string> CreateBlobAsync(byte[] content, CancellationToken ct);

    /// <summary>
    /// One commit on top of the branch head, never forced. Each change states the blob sha it expects at its path
    /// (null: the file must not exist); when the branch disagrees, throws <see cref="ContentConflictException"/>.
    /// Returns the new commit sha.
    /// </summary>
    Task<string> CommitAsync(string message, IReadOnlyList<ContentChange> changes, CancellationToken ct);

    /// <summary>The latest runs of the deploy workflow (push events on the content branch), newest first.</summary>
    Task<IReadOnlyList<DeployRun>> RecentDeploysAsync(CancellationToken ct);
}

public sealed record RepoSnapshot(string Commit, IReadOnlyDictionary<string, string> Files);

/// <summary>A file written (from bytes or an uploaded blob) or deleted (neither), guarded by the sha expected at its path.</summary>
public sealed record ContentChange(string Path, string? ExpectedSha, string? NewBlobSha, byte[]? NewContent)
{
    public bool IsDelete => NewBlobSha is null && NewContent is null;
}

/// <summary>A GitHub Actions run: status queued | in_progress | completed…, conclusion success | failure | cancelled….</summary>
public sealed record DeployRun(string Status, string? Conclusion, DateTimeOffset UpdatedAt, string HeadSha);

/// <summary>The file changed on the branch since the merchant loaded it.</summary>
public sealed class ContentConflictException(string path) : Exception($"Content changed on the branch: {path}")
{
    public string Path { get; } = path;
}

/// <summary>GitHub answered with an error or could not be reached.</summary>
public sealed class ContentRepositoryException(string message, Exception? inner = null) : Exception(message, inner);
