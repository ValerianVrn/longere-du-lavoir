using System.Text.RegularExpressions;

namespace Longere.Api.Services.ContentEditing;

/// <summary>App settings of the content editor (ADR 0007). Without all four, editing is off.</summary>
public sealed record ContentEditingOptions
{
    public string? AppId { get; init; }

    /// <summary>The GitHub App's private key (PEM, PKCS#1 or PKCS#8; "\n" written as two characters is accepted).</summary>
    public string? PrivateKey { get; init; }

    /// <summary>"owner/name".</summary>
    public string? Repo { get; init; }

    /// <summary>The branch content is committed to and deployed from (develop on the dev site).</summary>
    public string? Branch { get; init; }

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(AppId)
        && !string.IsNullOrWhiteSpace(PrivateKey)
        && Repo is not null && Regex.IsMatch(Repo, "^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")
        && !string.IsNullOrWhiteSpace(Branch);
}
