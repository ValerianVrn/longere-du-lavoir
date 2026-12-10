using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Longere.Api.Services.ContentEditing;

namespace Longere.Api.Infrastructure.GitHub;

/// <summary>
/// Installation token of the site's GitHub App (ADR 0007). The API signs the App's JWT itself (RS256, no package),
/// exchanges it for a token limited to the site's repository (contents write, actions read), and keeps it until
/// 5 minutes before it expires (GitHub gives one hour).
/// </summary>
public sealed class GitHubAppToken(IHttpClientFactory http, ContentEditingOptions options, TimeProvider clock)
{
    public const string HttpClientName = "github";

    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);
    private readonly SemaphoreSlim gate = new(1, 1);
    private string? token;
    private DateTimeOffset expires;
    private long? installationId;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (token is not null && clock.GetUtcNow() < expires - Margin)
            {
                return token;
            }

            var jwt = CreateJwt(options.AppId!, options.PrivateKey!, clock.GetUtcNow());
            using var client = http.CreateClient(HttpClientName);
            if (installationId is null)
            {
                var installation = await SendAsync(client, HttpMethod.Get, $"repos/{options.Repo}/installation", jwt, null, ct);
                installationId = installation["id"]!.GetValue<long>();
            }

            var body = new JsonObject
            {
                ["repositories"] = new JsonArray(options.Repo!.Split('/')[1]),
                ["permissions"] = new JsonObject { ["contents"] = "write", ["actions"] = "read", ["metadata"] = "read" },
            };
            var created = await SendAsync(client, HttpMethod.Post, $"app/installations/{installationId}/access_tokens", jwt, body, ct);
            token = created["token"]!.GetValue<string>();
            expires = DateTimeOffset.Parse(created["expires_at"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);
            return token;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>The App's JWT: issued 60 s in the past (clock drift), valid 9 minutes (GitHub's limit is 10).</summary>
    public static string CreateJwt(string appId, string privateKeyPem, DateTimeOffset now)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem.Replace("\\n", "\n", StringComparison.Ordinal));
        var header = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var payload = Base64Url(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iat = now.AddSeconds(-60).ToUnixTimeSeconds(),
            exp = now.AddMinutes(9).ToUnixTimeSeconds(),
            iss = appId,
        }));
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{payload}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{payload}.{Base64Url(signature)}";
    }

    /// <summary>Sends one GitHub REST call with the given bearer; throws <see cref="ContentRepositoryException"/> on an error status.</summary>
    internal static async Task<JsonNode> SendAsync(HttpClient client, HttpMethod method, string path, string bearer, JsonNode? body, CancellationToken ct)
    {
        using var response = await SendRawAsync(client, method, path, bearer, body, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new ContentRepositoryException($"GitHub {method} {path}: {(int)response.StatusCode}");
        }

        return (await response.Content.ReadFromJsonAsync<JsonNode>(ct))!;
    }

    internal static async Task<HttpResponseMessage> SendRawAsync(HttpClient client, HttpMethod method, string path, string bearer, JsonNode? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("site-content-editor", "1.0"));
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        try
        {
            return await client.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ContentRepositoryException($"GitHub {method} {path}: unreachable", ex);
        }
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
