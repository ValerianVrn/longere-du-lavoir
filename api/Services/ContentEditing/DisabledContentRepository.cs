namespace Longere.Api.Services.ContentEditing;

/// <summary>Registered when the GitHub App settings are missing: the functions answer before reaching it.</summary>
public sealed class DisabledContentRepository : IContentRepository
{
    public Task<RepoSnapshot> SnapshotAsync(CancellationToken ct) => throw Off();

    public Task<byte[]> ReadBlobAsync(string sha, CancellationToken ct) => throw Off();

    public Task<string> CreateBlobAsync(byte[] content, CancellationToken ct) => throw Off();

    public Task<string> CommitAsync(string message, IReadOnlyList<ContentChange> changes, CancellationToken ct) => throw Off();

    public Task<IReadOnlyList<DeployRun>> RecentDeploysAsync(CancellationToken ct) => throw Off();

    private static InvalidOperationException Off() => new("Content editing is off: GITHUB_APP_ID, GITHUB_APP_PRIVATE_KEY, GITHUB_REPO and CONTENT_BRANCH are required.");
}
