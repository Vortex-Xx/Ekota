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

    public static void MapApplinkCallbacks(this IEndpointRouteBuilder app)
    {
        app.MapPost("/sms/receive", async (HttpRequest req, IntakeQueue queue, RequestDeduper dedupe, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(b, settings, lf) && dedupe.FirstSeen(Str(b, "requestId"))
                && Str(b, "sourceAddress") is { Length: > 0 } from)
            {
                queue.Enqueue(new SmsWork(from, Str(b, "message") ?? string.Empty));
            }
            return Results.Json(Ack);
        });

        app.MapPost("/sms/report", () => Results.Json(Ack));

        app.MapPost("/ussd/receive", async (HttpRequest req, IntakeQueue queue, RequestDeduper dedupe, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(b, settings, lf) && dedupe.FirstSeen(Str(b, "requestId"))
                && Str(b, "sourceAddress") is { Length: > 0 } from
                && Str(b, "sessionId") is { Length: > 0 } sessionId)
            {
                queue.Enqueue(new UssdWork(from, sessionId, Str(b, "ussdOperation") ?? string.Empty, Str(b, "message") ?? string.Empty));
            }
            return Results.Json(Ack);
        });

        app.MapPost("/subscription/notify", async (HttpRequest req, ApplinkSettings settings, ILoggerFactory lf) =>
        {
            // The body carries our Applink password: read only the two fields we need, log neither the
            // raw payload nor the password.
            var body = await ReadAsync(req);
            if (body is { } b && IsOurs(b, settings, lf))
            {
                lf.CreateLogger("Ekota.Subscription").LogInformation("Subscription notify status={Status} subscriber={Subscriber}",
                    Str(b, "status"), ApplinkClient.MaskAddress(Str(b, "subscriberId")));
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

    /// <summary>Ignore callbacks addressed to another application (when our id is configured).</summary>
    private static bool IsOurs(JsonElement body, ApplinkSettings settings, ILoggerFactory lf)
    {
        if (string.IsNullOrEmpty(settings.ApplicationId) || Str(body, "applicationId") == settings.ApplicationId) return true;
        lf.CreateLogger("Ekota.Applink").LogWarning("Ignored a callback for a different applicationId");
        return false;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
