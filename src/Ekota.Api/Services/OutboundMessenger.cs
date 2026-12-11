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
        if (IsSimulator(to))
        {
            await RecordAsync(to, message, "sms", final: false);
            return;
        }

        var result = await applink.SendSmsAsync([to], message, ct);
        log.LogInformation("Applink sms-send {StatusCode} requestId={RequestId} to={To}",
            result.StatusCode, result.RequestId, ApplinkClient.MaskAddress(to));
        await RecordAsync(HiddenAddress, HiddenText, "sms", final: false);
    }

    public async Task SendUssdAsync(string to, string sessionId, string message, bool final, CancellationToken ct = default)
    {
        if (IsSimulator(to))
        {
            await RecordAsync(to, message, "ussd", final);
            return;
        }

        var result = await applink.SendUssdAsync(sessionId, to, message, final, ct);
        log.LogInformation("Applink ussd-send {StatusCode} requestId={RequestId} sessionId={SessionId} final={Final}",
            result.StatusCode, result.RequestId, sessionId, final);
        await RecordAsync(HiddenAddress, HiddenText, "ussd", final);
    }

    /// <summary>
    /// The outbox and the <c>outbound</c> event are public (dashboard, tunnel). For a real subscriber they show
    /// only that a message went out: the address, a ref code or a screen naming the factory, next to the
    /// bucketUpdated that follows, would tie a person or a factory to a sealed bucket.
    /// </summary>
    public const string HiddenAddress = "tel:***";
    public const string HiddenText = "(sent via Applink; text not shown)";

    private async Task RecordAsync(string to, string message, string kind, bool final)
    {
        var view = new OutboundView(
            Guid.NewGuid(),
            to,
            message,
            to == HiddenAddress ? "Applink" : "Simulator",
            kind,
            final,
            clock.GetUtcNow());
        outbox.Add(view);
        await live.OutboundAsync(view);
    }
}
