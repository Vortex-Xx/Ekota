using System.Net.Http.Json;
using Ekota.Core.Contracts;

namespace Ekota.Api.Services;

/// <summary>
/// Calls the key custodian (a separate process holding key K): <c>POST {CUSTODIAN_URL}/seal/issue</c>
/// with <c>X-Custodian-Token</c>. Request <c>{bucketLabel, reporterId, dataKey}</c>, response
/// <c>{tag, x, y, wrappedDk}</c>; byte fields are base64. Bodies are never logged.
/// </summary>
public sealed class HttpCustodianClient(HttpClient http, IConfiguration config) : ICustodianClient
{
    public const string TokenHeader = "X-Custodian-Token";

    public async Task<SealIssueResult> IssueAsync(string bucketLabel, string reporterId, byte[] dataKey, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/seal/issue")
        {
            Content = JsonContent.Create(new IssueRequest(bucketLabel, reporterId, Convert.ToBase64String(dataKey))),
        };
        request.Headers.Add(TokenHeader, config["CUSTODIAN_TOKEN"] ?? string.Empty);

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Custodian /seal/issue returned HTTP {(int)response.StatusCode}");
        }

        var body = await response.Content.ReadFromJsonAsync<IssueResponse>(ct)
            ?? throw new InvalidOperationException("Custodian returned an empty body");
        return new SealIssueResult(body.Tag, body.X, body.Y, Convert.FromBase64String(body.WrappedDk));
    }

    private sealed record IssueRequest(string BucketLabel, string ReporterId, string DataKey);

    private sealed record IssueResponse(string Tag, string X, string Y, string WrappedDk);
}
