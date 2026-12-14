using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Ekota.Applink;
using Ekota.Core;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Ekota.Api.Services;

/// <summary>
/// Keys the consent log. A consent row holds HMAC-SHA256(CONSENT_KEY, address), never the address: with the key,
/// Ekota can show that a given number opted in; without it, a stolen database cannot list who uses Ekota.
/// </summary>
public sealed class ConsentHasher
{
    private readonly byte[] _key;

    public ConsentHasher(IConfiguration config, ILogger<ConsentHasher> log)
    {
        var configured = config["CONSENT_KEY"]?.Trim();
        byte[]? key = null;
        if (!string.IsNullOrEmpty(configured))
        {
            try { key = Convert.FromBase64String(configured); } catch (FormatException) { }
            if (key is not { Length: >= 16 })
            {
                throw new InvalidOperationException("CONSENT_KEY must be base64 of at least 16 random bytes");
            }
        }
        if (key is null)
        {
            // Never a fixed fallback: rows written now can be matched only while this process runs.
            log.LogWarning("CONSENT_KEY is not set; consent records use a key that lasts only until restart");
            key = RandomNumberGenerator.GetBytes(32);
        }
        _key = key;
    }

    /// <summary>The address is opaque (a masked hash on Applink): hashed as given, only trimmed, never case-folded.</summary>
    public string Hash(string address) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(address.Trim())));
}

/// <summary>
/// Simulator phones that texted <c>ekota join</c>, in memory only. Real subscribers live on Applink, and Ekota
/// keeps no list of them.
/// </summary>
public sealed class SimSubscribers
{
    private readonly ConcurrentDictionary<string, byte> _phones = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string phone) => _phones[phone] = 0;
    public void Remove(string phone) => _phones.TryRemove(phone, out _);
    public IReadOnlyList<string> All() => _phones.Keys.OrderBy(p => p, StringComparer.Ordinal).ToList();
    public int Count => _phones.Count;
    public void Clear() => _phones.Clear();
}

/// <summary><c>ekota join</c> and <c>ekota stop</c>: Applink Subscription register and unregister.</summary>
public sealed class SubscriptionService(
    ApplinkClient applink,
    SimSubscribers sims,
    ConsentHasher hasher,
    EkotaDbContext db,
    TimeProvider clock,
    ILogger<SubscriptionService> log)
{
    /// <summary>Changes the subscription, writes the consent record and returns the SMS reply.</summary>
    public async Task<string> ChangeAsync(string from, bool join, CancellationToken ct)
    {
        var simulator = OutboundMessenger.IsSimulator(from);
        string reply, outcome;
        if (simulator)
        {
            if (join) sims.Add(from); else sims.Remove(from);
            outcome = join ? "REGISTERED" : "UNREGISTERED";
            reply = join ? Messages.RemindersOn : Messages.RemindersOff;
        }
        else
        {
            try
            {
                var (result, status) = await applink.SubscribeAsync(from, join, ct);
                log.LogInformation("Applink subscription-send {StatusCode} action={Action} status={Status} subscriber={Subscriber}",
                    result.StatusCode, join ? "join" : "stop", status, ApplinkClient.MaskAddress(from));
                outcome = status.Length > 0 ? status : result.StatusCode;
                reply = join
                    // Anything but REGISTERED (REG_PENDING, INITIAL) is not active yet: say so, promise nothing.
                    ? ApplinkClient.SubscriptionIs(status, "REGISTERED") ? Messages.RemindersOn : Messages.RemindersPending
                    // UNREGISTERED is the wanted state, whether or not the worker had joined before.
                    : ApplinkClient.SubscriptionIs(status, "UNREGISTERED") ? Messages.RemindersOff : Messages.RemindersTryAgain;
            }
            catch (Exception ex) when (ex is ApplinkException or HttpRequestException or InvalidOperationException
                                       || ex is TaskCanceledException && !ct.IsCancellationRequested)
            {
                // InvalidOperationException: the Subscription URL is not configured in Live mode.
                outcome = ex is ApplinkException a ? a.StatusCode : ex.GetType().Name;
                log.LogWarning("Subscription {Action} failed: {Outcome}", join ? "join" : "stop", outcome);
                reply = Messages.RemindersTryAgain;
            }
        }

        db.Consents.Add(new ConsentRecord
        {
            SubscriberHash = hasher.Hash(from),
            Action = join ? "join" : "stop",
            Channel = simulator ? "simulator" : "sms",
            Wording = reply,
            Outcome = outcome,
            Day = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Reminders.Dhaka).DateTime),
        });
        await db.SaveChangesAsync(ct);
        return reply;
    }

    /// <summary>
    /// Records a change Applink reports: the authoritative state, including <c>START ekota</c> / <c>STOP ekota</c>,
    /// which Applink handles itself and Ekota never sees as an SMS. Applink sends its own confirmation, so Ekota
    /// does not reply. Status is compared by prefix ("UNREGISTERED." counts).
    /// </summary>
    public async Task RecordNoticeAsync(string from, string status, CancellationToken ct)
    {
        var action = ApplinkClient.SubscriptionIs(status, "UNREGISTERED") ? "stop"
            : ApplinkClient.SubscriptionIs(status, "REGISTERED") ? "join" : "other";
        db.Consents.Add(new ConsentRecord
        {
            SubscriberHash = hasher.Hash(from),
            Action = action,
            Channel = "applink",
            Wording = "Applink subscriber notification",
            Outcome = status.Trim(),
            Day = DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Reminders.Dhaka).DateTime),
        });
        await db.SaveChangesAsync(ct);
        log.LogInformation("Subscription notice {Action} status={Status} subscriber={Subscriber}",
            action, status.Trim(), ApplinkClient.MaskAddress(from));
    }
}

/// <summary>EKOTA_REMINDERS=on turns on the monthly broadcast. Off by default: tel:all reaches every subscriber.</summary>
public sealed record ReminderOptions(bool Enabled);

/// <summary>The monthly reminder: one Applink broadcast to every subscriber, plus the simulator phones that joined.</summary>
public sealed class Reminders(
    ApplinkClient applink,
    SimSubscribers sims,
    IOutboundMessenger messenger,
    EkotaDbContext db,
    ReminderOptions options,
    ILogger<Reminders> log)
{
    public static readonly TimeSpan Dhaka = TimeSpan.FromHours(6);

    /// <summary>Sends this month's reminder if it is due: the 1st to the 3rd of the month, from 10:00 Dhaka time.</summary>
    public async Task<ReminderRun?> RunIfDueAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (!options.Enabled) return null;
        var local = now.ToOffset(Dhaka);
        if (local.Day > 3 || local.Hour < 10) return null;
        var month = local.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (await db.ReminderRuns.AnyAsync(r => r.Month == month, ct)) return null;

        // Claim the month before sending: after a crash it is skipped, never sent twice.
        var run = new ReminderRun { Month = month, StartedAt = now, Outcome = "sending" };
        db.ReminderRuns.Add(run);
        await db.SaveChangesAsync(ct);

        try
        {
            // The skill's rule for tel:all: check the base size first.
            run.BaseSize = await applink.QueryBaseSizeAsync(ct);
            if (run.BaseSize > 0)
            {
                var result = await applink.BroadcastSmsAsync(Messages.MonthlyReminder, ct);
                run.Outcome = result.StatusCode;
                log.LogInformation("Monthly reminder {Month}: Applink sms-send {StatusCode} requestId={RequestId} to {BaseSize} subscribers",
                    month, result.StatusCode, result.RequestId, run.BaseSize);
            }
            else
            {
                run.Outcome = "no subscribers";
                log.LogInformation("Monthly reminder {Month}: no Applink subscribers, nothing broadcast", month);
            }
        }
        catch (Exception ex) when (ex is ApplinkException or HttpRequestException or InvalidOperationException
                                   || ex is TaskCanceledException && !ct.IsCancellationRequested)
        {
            run.Outcome = ex is ApplinkException a ? a.StatusCode : ex.GetType().Name;
            log.LogError("Monthly reminder {Month} not broadcast: {Outcome}", month, run.Outcome);
        }

        run.SimulatorRecipients = await SendToSimulatorsAsync(ct);
        await db.SaveChangesAsync(ct);
        return run;
    }

    /// <summary>The reminder to the simulator phones that joined, and to nobody else. Returns how many got it.</summary>
    public async Task<int> SendToSimulatorsAsync(CancellationToken ct)
    {
        var phones = sims.All();
        foreach (var phone in phones) await messenger.SendSmsAsync(phone, Messages.MonthlyReminder, ct);
        return phones.Count;
    }
}

/// <summary>Checks every 30 minutes whether this month's reminder is due. Does nothing unless EKOTA_REMINDERS=on.</summary>
public sealed class MonthlyReminderScheduler(
    IServiceScopeFactory scopes,
    ReminderOptions options,
    TimeProvider clock,
    ILogger<MonthlyReminderScheduler> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled)
        {
            log.LogInformation("Monthly reminder is off (set EKOTA_REMINDERS=on to broadcast on the 1st)");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<Reminders>().RunIfDueAsync(clock.GetUtcNow(), stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError("Monthly reminder check failed: {Error}: {Message}", ex.GetType().Name, ex.Message);
            }
            await Task.Delay(Interval, clock, stoppingToken);
        }
    }
}
