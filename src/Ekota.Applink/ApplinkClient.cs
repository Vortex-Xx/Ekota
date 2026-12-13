using System.Net.Http.Json;
using System.Text.Json;

namespace Ekota.Applink;

/// <summary>
/// Typed Applink client, adapted from the official C# template (Applink-as-a-Skill).
/// One <see cref="PostAsync"/> helper injects credentials and branches on <c>statusCode</c>, never on the
/// HTTP status (Applink returns HTTP 200 for errors). SERVER-SIDE ONLY.
/// </summary>
public sealed class ApplinkClient
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    public const string ApiVersion = "1.0";

    /// <summary>Wait before the single retry of a transient code (system busy, throttled).</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>Platform-side failures worth one retry.</summary>
    public static readonly IReadOnlySet<string> Transient = new HashSet<string>
    {
        "E1318", "E1341", "E1601", "E1602", "E1603",
    };

    private readonly HttpClient _http;
    private readonly ApplinkSettings _settings;

    public ApplinkClient(HttpClient http, ApplinkSettings settings)
    {
        _http = http;
        _http.Timeout = Timeout;
        _settings = settings;
    }

    /// <summary>
    /// The only place <c>tel:</c> is added. A value that already starts with <c>tel:</c> is returned
    /// verbatim: inbound addresses are masked hashes and must be sent back exactly as received.
    /// Plain numbers (e.g. the whitelisted test phone) are normalised to <c>tel:880…</c> without "+".
    /// </summary>
    public static string ToTelAddress(string address)
    {
        var trimmed = (address ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new ArgumentException("[applink] Empty subscriber address", nameof(address));
        if (trimmed.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) return "tel:" + trimmed[4..];

        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal)) digits = digits[2..];
        if (digits.StartsWith('0')) digits = "880" + digits[1..];
        return "tel:" + digits;
    }

    /// <summary>For logs only. Never log a raw subscriber address.</summary>
    public static string MaskAddress(string? address)
    {
        var body = address ?? string.Empty;
        if (body.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) body = body[4..];
        return body.Length <= 6 ? "tel:***" : $"tel:{body[..3]}***{body[^3..]}";
    }

    /// <summary>MT SMS. <c>destinationAddresses</c> is always an array.</summary>
    public Task<ApplinkResponse> SendSmsAsync(IEnumerable<string> to, string message, CancellationToken ct = default)
    {
        var recipients = to.Select(ToTelAddress).ToList();
        if (recipients.Any(r => r.Equals(Broadcast, StringComparison.OrdinalIgnoreCase)))
        {
            // A broadcast reaches every subscriber: it has its own, separately authorised path.
            throw new ArgumentException("[applink] Use BroadcastSmsAsync for tel:all.", nameof(to));
        }

        return PostAsync("sms-send", new Dictionary<string, object?>
        {
            ["version"] = ApiVersion,
            ["message"] = message,
            ["destinationAddresses"] = recipients,
        }, ct);
    }

    /// <summary>The address that sends an SMS to the application's whole subscriber base.</summary>
    public const string Broadcast = "tel:all";

    /// <summary>
    /// SMS to every subscriber (<c>tel:all</c>). Only the monthly reminder calls this, after checking the base size,
    /// as the Applink skill requires. Never reachable from an inbound message.
    /// </summary>
    public Task<ApplinkResponse> BroadcastSmsAsync(string message, CancellationToken ct = default) =>
        PostAsync("sms-send", new Dictionary<string, object?>
        {
            ["version"] = ApiVersion,
            ["message"] = message,
            ["destinationAddresses"] = new[] { Broadcast },
        }, ct);

    /// <summary>
    /// Register (<paramref name="join"/> true, action "1") or unregister (action "0") one subscriber. The outcome
    /// is <c>subscriptionStatus</c>, not the status code: compare it with <see cref="SubscriptionIs"/>.
    /// </summary>
    public async Task<(ApplinkResponse Result, string SubscriptionStatus)> SubscribeAsync(string subscriberId, bool join, CancellationToken ct = default)
    {
        var (result, data) = await PostRawAsync("subscription-send", new Dictionary<string, object?>
        {
            ["subscriberId"] = ToTelAddress(subscriberId),
            ["action"] = join ? "1" : "0",
        }, ct).ConfigureAwait(false);
        return (result, Text(data, "subscriptionStatus") ?? string.Empty);
    }

    /// <summary>The number of registered subscribers. Applink sends it as a string; a bare number is accepted too.</summary>
    public async Task<int> QueryBaseSizeAsync(CancellationToken ct = default)
    {
        var (_, data) = await PostRawAsync("subscription-query-base", new Dictionary<string, object?>(), ct).ConfigureAwait(false);
        return int.TryParse(Text(data, "baseSize"), out var size) ? size
            : throw new ApplinkException("S1000", "baseSize missing or not a number", "subscription-query-base");
    }

    /// <summary>
    /// Compares a <c>subscriptionStatus</c> by prefix, trimmed and upper-cased: the published samples carry a trailing
    /// dot ("UNREGISTERED."). <c>REGISTERED</c> never matches <c>UNREGISTERED</c>.
    /// </summary>
    public static bool SubscriptionIs(string? status, string expected) =>
        (status ?? string.Empty).Trim().ToUpperInvariant().StartsWith(expected, StringComparison.Ordinal);

    /// <summary>One USSD screen. Echo the platform's sessionId; end every path with mt-fin.</summary>
    public Task<ApplinkResponse> SendUssdAsync(string sessionId, string to, string message, bool final, CancellationToken ct = default) =>
        PostAsync("ussd-send", new Dictionary<string, object?>
        {
            ["version"] = ApiVersion,
            ["message"] = message,
            ["sessionId"] = sessionId,
            ["ussdOperation"] = final ? "mt-fin" : "mt-cont",
            ["destinationAddress"] = ToTelAddress(to),
            ["encoding"] = "440",
        }, ct);

    private async Task<ApplinkResponse> PostAsync(string service, Dictionary<string, object?> body, CancellationToken ct) =>
        (await PostRawAsync(service, body, ct).ConfigureAwait(false)).Result;

    /// <summary>A string field, or a bare number written as text (the platform sends numbers as strings).</summary>
    private static string? Text(JsonElement data, string name) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;

    private async Task<(ApplinkResponse Result, JsonElement Data)> PostRawAsync(string service, Dictionary<string, object?> body, CancellationToken ct)
    {
        var url = _settings.RequireEndpoint(service);

        // A dictionary on purpose: keys are written verbatim, exactly as the contract spells them.
        body["applicationId"] = _settings.ApplicationId;
        body["password"] = _settings.Password;

        for (var attempt = 1; ; attempt++)
        {
            using var response = await _http.PostAsJsonAsync(url, body, ct).ConfigureAwait(false);

            // No EnsureSuccessStatusCode(): the outcome is statusCode in the body.
            JsonElement data;
            try
            {
                data = await response.Content.ReadFromJsonAsync<JsonElement>(ct).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                throw new ApplinkException("", $"Unreadable response (HTTP {(int)response.StatusCode})", service);
            }

            var result = ApplinkResponse.From(data);
            if (result.StatusCode == "S1000")
            {
                // A top-level S1000 can still carry a failed recipient (E1343 not whitelisted, for one).
                // Ekota sends to one address at a time, so any failed entry is a failed send.
                if (ApplinkResponse.FailedDestination(data) is { } failed)
                {
                    throw new ApplinkException(failed.StatusCode, failed.StatusDetail, service);
                }
                return (result, data);
            }
            if (attempt == 1 && Transient.Contains(result.StatusCode))
            {
                await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
                continue;
            }
            throw new ApplinkException(result.StatusCode, result.StatusDetail, service);
        }
    }
}

public sealed record ApplinkResponse(string StatusCode, string StatusDetail, string? RequestId)
{
    public static ApplinkResponse From(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) return new("", "", null);
        return new(Str(data, "statusCode") ?? "", Str(data, "statusDetail") ?? "", Str(data, "requestId"));
    }

    /// <summary>The first <c>destinationResponses</c> entry whose statusCode is not S1000, if any.</summary>
    public static ApplinkResponse? FailedDestination(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("destinationResponses", out var entries)
            || entries.ValueKind != JsonValueKind.Array) return null;
        foreach (var entry in entries.EnumerateArray())
        {
            var item = From(entry);
            if (item.StatusCode.Length > 0 && item.StatusCode != "S1000") return item; // no code: nothing to judge
        }
        return null;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

public sealed class ApplinkException(string statusCode, string statusDetail, string service)
    : Exception($"[applink] {service} failed: {statusCode} {statusDetail}")
{
    public string StatusCode { get; } = statusCode;
    public string StatusDetail { get; } = statusDetail;
    public string Service { get; } = service;
}
