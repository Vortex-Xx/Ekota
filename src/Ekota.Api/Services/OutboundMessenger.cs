using Ekota.Applink;
using Ekota.Core.Contracts;

namespace Ekota.Api.Services;

/// <summary>
/// Routes <c>tel:sim-*</c> to the web phone simulator (SignalR) and everything else to Applink.
/// Business logic never knows which transport it used.
/// </summary>
public sealed class OutboundMessenger(
    ApplinkClient applink,
    LiveFeed live,
    OutboxLog outbox,
    TimeProvider clock,
    ILogger<OutboundMessenger> log) : IOutboundMessenger
{
    public const string SimPrefix = "tel:sim-";

    public static bool IsSimulator(string address) => address.StartsWith(SimPrefix, StringComparison.OrdinalIgnoreCase);

    public async Task SendSmsAsync(string to, string message, CancellationToken ct = default)
    {
        await RecordAsync(to, message, "sms", final: false);
        if (IsSimulator(to)) return;

        var result = await applink.SendSmsAsync([to], message, ct);
        log.LogInformation("Applink sms-send {StatusCode} requestId={RequestId} to={To}",
            result.StatusCode, result.RequestId, ApplinkClient.MaskAddress(to));
    }

    public async Task SendUssdAsync(string to, string sessionId, string message, bool final, CancellationToken ct = default)
    {
        await RecordAsync(to, message, "ussd", final);
        if (IsSimulator(to)) return;

        var result = await applink.SendUssdAsync(sessionId, to, message, final, ct);
        log.LogInformation("Applink ussd-send {StatusCode} requestId={RequestId} sessionId={SessionId} final={Final}",
            result.StatusCode, result.RequestId, sessionId, final);
    }

    private async Task RecordAsync(string to, string message, string kind, bool final)
    {
        var sim = IsSimulator(to);
        var view = new OutboundView(
            Guid.NewGuid(),
            sim ? to : ApplinkClient.MaskAddress(to), // real (masked) subscriber ids are masked again for display
            message,
            sim ? "Simulator" : "Applink",
            kind,
            final,
            clock.GetUtcNow());
        outbox.Add(view);
        await live.OutboundAsync(view);
    }
}
