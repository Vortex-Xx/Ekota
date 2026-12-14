using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ekota.Api.Services;
using Ekota.Applink;

namespace Ekota.Api.Endpoints;

/// <summary>
/// Applink callbacks. Every handler answers <c>{"statusCode":"S1000","statusDetail":"Success"}</c>, even for a
/// malformed body, and only enqueues: the work runs after the acknowledgement. Bodies are never logged.
/// </summary>
public static class ApplinkCallbacks
{
    public static readonly object Ack = new { statusCode = "S1000", statusDetail = "Success" };

    public static readonly IReadOnlySet<string?> Paths = new HashSet<string?>
    {
        "/sms/receive", "/sms/report", "/ussd/receive", "/subscription/notify",
    };

    public static void MapApplinkCallbacks(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sms/receive", async (HttpRequest req, IntakeQueue queue, RequestDeduper dedupe, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(req, b, settings, lf) && dedupe.FirstSeen(Str(b, "requestId"))
                && Str(b, "sourceAddress") is { Length: > 0 } from && IsAllowedSender(req, from, lf))
            {
                queue.Enqueue(new SmsWork(from, Str(b, "message") ?? string.Empty));
            }
            return Results.Json(Ack);
        });

        app.MapPost("/sms/report", () => Results.Json(Ack));

        app.MapPost("/ussd/receive", async (HttpRequest req, IntakeQueue queue, RequestDeduper dedupe, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(req, b, settings, lf) && dedupe.FirstSeen(Str(b, "requestId"))
                && Str(b, "sourceAddress") is { Length: > 0 } from && IsAllowedSender(req, from, lf)
                && Str(b, "sessionId") is { Length: > 0 } sessionId)
            {
                queue.Enqueue(new UssdWork(from, sessionId, Str(b, "ussdOperation") ?? string.Empty, Str(b, "message") ?? string.Empty));
            }
            return Results.Json(Ack);
        });

        app.MapPost("/subscription/notify", async (HttpRequest req, IntakeQueue queue, RequestDeduper dedupe, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            // The body carries our Applink password: it is compared in constant time and never logged, nor is
            // the raw payload. Applink may deliver the same change twice: dedupe on subscriber + status + time.
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(req, b, settings, lf) && HasOurPassword(b, settings, lf)
                && Str(b, "subscriberId") is { Length: > 0 } subscriber && Str(b, "status") is { Length: > 0 } status
                && IsAllowedSender(req, subscriber, lf)
                && dedupe.FirstSeen($"notify|{subscriber}|{status}|{Str(b, "timeStamp")}"))
            {
                queue.Enqueue(new SubscriptionNotice(subscriber, status));
            }
            return Results.Json(Ack);
        });
    }

    private static async Task<JsonElement?> ReadAsync(HttpRequest req)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(req.Body, cancellationToken: req.HttpContext.RequestAborted);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ignore callbacks without our callback key (when one is configured) or addressed to another application
    /// (when our id is configured). Still acknowledged, so nothing tells a forger which check failed.
    /// </summary>
    private static bool IsOurs(HttpRequest req, JsonElement body, ApplinkSettings settings, ILoggerFactory lf)
    {
        if (settings.CallbackKey is { } expected
            && !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(req.Query["key"].ToString()), Encoding.UTF8.GetBytes(expected)))
        {
            lf.CreateLogger("Ekota.Applink").LogWarning("Ignored a callback without the callback key");
            return false;
        }
        if (string.IsNullOrEmpty(settings.ApplicationId) || Str(body, "applicationId") == settings.ApplicationId) return true;
        lf.CreateLogger("Ekota.Applink").LogWarning("Ignored a callback for a different applicationId");
        return false;
    }

    /// <summary>
    /// Applink does not sign callbacks, but the subscriber notification carries our API key. In Live mode a notice
    /// without it is ignored, so nobody else can write consent records. (The local mock does not send it.)
    /// </summary>
    private static bool HasOurPassword(JsonElement body, ApplinkSettings settings, ILoggerFactory lf)
    {
        if (!settings.IsLive) return true;
        if (CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(Str(body, "password") ?? string.Empty), Encoding.UTF8.GetBytes(settings.Password)))
            return true;
        lf.CreateLogger("Ekota.Applink").LogWarning("Ignored a subscriber notification without our API key");
        return false;
    }

    /// <summary>
    /// Simulator phones (<c>tel:sim-*</c>) are answered over SignalR and skip the reply limit, so a callback may use
    /// one only from the laptop itself (scripts/measure.ps1). Through the public URL they are ignored.
    /// </summary>
    private static bool IsAllowedSender(HttpRequest req, string from, ILoggerFactory lf)
    {
        if (!OutboundMessenger.IsSimulator(from) || AppEndpoints.IsLocalRequest(req.HttpContext)) return true;
        lf.CreateLogger("Ekota.Applink").LogWarning("Ignored a public callback from a simulator address");
        return false;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
