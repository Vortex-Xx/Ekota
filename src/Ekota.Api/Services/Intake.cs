using System.Collections.Concurrent;
using System.Threading.Channels;
using Channel = Ekota.Core.Contracts.Channel;
using Ekota.Core;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Ekota.Core.Intake;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Ekota.Api.Services;

public abstract record IntakeWork
{
    /// <summary>Set by the simulator endpoints, which wait for the result. Applink callbacks never wait.</summary>
    public TaskCompletionSource? Done { get; init; }
}

public sealed record SmsWork(string From, string Text) : IntakeWork;

public sealed record UssdWork(string From, string SessionId, string Operation, string Message) : IntakeWork;

/// <summary>Applink's subscriber notification, e.g. after a worker texts <c>START ekota</c> or <c>STOP ekota</c>.</summary>
public sealed record SubscriptionNotice(string From, string Status) : IntakeWork;

/// <summary>Callbacks acknowledge Applink first, then drop work here.</summary>
public sealed class IntakeQueue
{
    private readonly System.Threading.Channels.Channel<IntakeWork> _channel = System.Threading.Channels.Channel.CreateUnbounded<IntakeWork>(new() { SingleReader = true });

    public ChannelReader<IntakeWork> Reader => _channel.Reader;

    public void Enqueue(IntakeWork work) => _channel.Writer.TryWrite(work);

    public Task EnqueueAndWaitAsync(IntakeWork work)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _channel.Writer.TryWrite(work with { Done = done });
        return done.Task;
    }
}

/// <summary>
/// Processes intake one item at a time. A single reader keeps bucket counts and the (tag, x) dedupe
/// race-free without locks, which is plenty for one instance.
/// </summary>
public sealed class IntakeWorker(IntakeQueue queue, IServiceScopeFactory scopes, ILogger<IntakeWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IntakeProcessor>().ProcessAsync(work, stoppingToken);
                log.LogInformation("Intake {Kind} processed in {Ms:0.0} ms",
                    work.GetType().Name, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                work.Done?.TrySetResult();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // Exception type and message only: never the message body or the sender.
                log.LogError("Intake {Kind} failed: {Error}: {Message}", work.GetType().Name, ex.GetType().Name, ex.Message);
                work.Done?.TrySetException(ex);
            }
        }
    }
}

/// <summary>Flow A (SMS) and Flow B (USSD) from the plan. Transport-agnostic.</summary>
public sealed class IntakeProcessor(
    ISealService seal,
    IOutboundMessenger messenger,
    UssdSessionStore sessions,
    EkotaDbContext db,
    LiveFeed live,
    ReplyLimiter limiter,
    SubscriptionService subscriptions,
    ILogger<IntakeProcessor> log,
    TimeProvider clock)
{
    private static readonly TimeSpan Bst = TimeSpan.FromHours(6);

    public Task ProcessAsync(IntakeWork work, CancellationToken ct) => work switch
    {
        SmsWork sms => ProcessSmsAsync(sms, ct),
        UssdWork ussd => ProcessUssdAsync(ussd, ct),
        SubscriptionNotice notice => subscriptions.RecordNoticeAsync(notice.From, notice.Status, ct),
        _ => Task.CompletedTask,
    };

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Bst).DateTime);

    private async Task ProcessSmsAsync(SmsWork work, CancellationToken ct)
    {
        // Every inbound SMS costs us an outbound one. Cap replies per sender and overall, so a flood of forged
        // callbacks cannot turn Ekota into an SMS cannon. Only the reply is skipped: the report itself is always
        // handled, so a flood cannot crowd out a real worker. The simulator is exempt.
        var mayReply = OutboundMessenger.IsSimulator(work.From) || limiter.Allow(work.From);
        if (!mayReply) log.LogWarning("Reply skipped: reply limit reached");

        switch (SmsParser.Parse(work.Text))
        {
            case SmsReport r:
                if (!await db.Factories.AnyAsync(f => f.Code == r.FactoryCode, ct))
                {
                    // Most likely a typo: say how to report rather than seal it into a bucket that never opens.
                    if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, Messages.SmsHelp, ct));
                    break;
                }
                var outcome = await SealAndPublishAsync(new ReportIntake(r.FactoryCode, r.Issue, r.Scope, work.From, Channel.Sms, Today), ct);
                if (outcome is null)
                {
                    if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, Messages.TryAgainLater, ct));
                    break;
                }
                if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, Messages.SmsSealed(outcome.RefCode), ct));
                if (outcome.Opened && !outcome.WasDuplicate) await seal.TryOpenAsync(outcome.Tag, ct);
                break;

            case SmsStatus s:
                var state = await db.RefCodes
                    .Where(x => x.RefCode == s.RefCode)
                    .Join(db.Buckets, x => x.Tag, b => b.Tag, (_, b) => (BucketState?)b.State)
                    .FirstOrDefaultAsync(ct);
                var reply = state switch
                {
                    BucketState.Open => Messages.SmsStatusOpen(s.RefCode),
                    BucketState.Sealed => Messages.SmsStatusSealed(s.RefCode), // never reveals the count
                    _ => Messages.SmsHelp,
                };
                if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, reply, ct));
                break;

            case SmsCommand opt when opt is SmsJoin or SmsStop:
                // The change happens even when the reply is capped: the worker asked for it.
                var change = await subscriptions.ChangeAsync(work.From, join: opt is SmsJoin, ct);
                if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, change, ct));
                break;

            default:
                if (mayReply) await ReplyAsync(() => messenger.SendSmsAsync(work.From, Messages.SmsHelp, ct));
                break;
        }
    }

    private async Task ProcessUssdAsync(UssdWork work, CancellationToken ct)
    {
        var key = $"{work.From}|{work.SessionId}";
        UssdStep step;
        switch (work.Operation)
        {
            case "mo-init":
                step = UssdFlow.Start(work.Message, await KnownFactoriesAsync(ct));
                break;
            case "mo-cont":
                step = UssdFlow.Next(sessions.Get(key), work.Message, await KnownFactoriesAsync(ct));
                break;
            default:
                sessions.Remove(key); // the platform ended or aborted the session
                return;
        }

        switch (step)
        {
            case UssdContinue c:
                sessions.Set(key, c.Session);
                await messenger.SendUssdAsync(work.From, work.SessionId, c.Screen, final: false, ct);
                break;

            case UssdEnd e:
                sessions.Remove(key);
                await messenger.SendUssdAsync(work.From, work.SessionId, e.Screen, final: true, ct);
                break;

            case UssdSubmit s:
                sessions.Remove(key);
                var outcome = await SealAndPublishAsync(new ReportIntake(s.FactoryCode, s.Issue, s.Scope, work.From, Channel.Ussd, Today), ct);
                if (outcome is null)
                {
                    // Every USSD path must end in mt-fin, so the reporter still gets a final screen.
                    await ReplyAsync(() => messenger.SendUssdAsync(work.From, work.SessionId, Messages.TryAgainLater, final: true, ct));
                    break;
                }
                await ReplyAsync(() => messenger.SendUssdAsync(work.From, work.SessionId, Messages.UssdSealed(outcome.RefCode), final: true, ct));
                if (outcome.Opened && !outcome.WasDuplicate) await seal.TryOpenAsync(outcome.Tag, ct);
                break;
        }
    }

    /// <summary>The factory registry (the <c>Factories</c> table): a report names one of these or is asked again.</summary>
    private async Task<Func<string, bool>> KnownFactoriesAsync(CancellationToken ct)
    {
        var codes = await db.Factories.Select(f => f.Code).ToListAsync(ct);
        return codes.ToHashSet(StringComparer.Ordinal).Contains;
    }

    /// <summary>
    /// Sends the reply to a report that is already sealed. A failed send (E1343 not whitelisted, Applink down) is
    /// logged, not thrown: the report stands and the bucket must still open when it reaches k.
    /// </summary>
    private async Task ReplyAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Reply failed: {Error}: {Message}", ex.GetType().Name, ex.Message);
        }
    }

    /// <summary>
    /// Seals the report and pushes the new count. Returns null when sealing failed (custodian down, refusing or
    /// timing out; a database error): that is logged without the body or the sender, and the caller tells the
    /// reporter to try again later. A failed seal stores nothing, so a retry counts normally.
    /// </summary>
    private async Task<SealOutcome?> SealAndPublishAsync(ReportIntake report, CancellationToken ct)
    {
        SealOutcome outcome;
        try
        {
            outcome = await seal.SealAsync(report, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError("Report could not be sealed; reporter asked to try again later: {Error}: {Message}",
                ex.GetType().Name, ex.Message);
            return null;
        }
        // An opening bucket is pushed by TryOpenAsync, together with caseOpened.
        if (!outcome.WasDuplicate && !outcome.Opened)
        {
            await live.BucketUpdatedAsync(new BucketView(outcome.Tag, outcome.Count, outcome.Threshold, BucketState.Sealed));
        }
        return outcome;
    }
}

/// <summary>USSD session state keyed on sender + sessionId, 2-minute sliding TTL, memory only.</summary>
public sealed class UssdSessionStore(TimeProvider clock)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);
    private readonly ConcurrentDictionary<string, (UssdSession Session, DateTimeOffset Expires)> _items = new();

    public UssdSession? Get(string key)
    {
        if (!_items.TryGetValue(key, out var entry)) return null;
        if (entry.Expires > clock.GetUtcNow()) return entry.Session;
        _items.TryRemove(key, out _);
        return null;
    }

    public void Set(string key, UssdSession session)
    {
        var now = clock.GetUtcNow();
        if (_items.Count > 1000)
        {
            foreach (var (k, v) in _items) if (v.Expires <= now) _items.TryRemove(k, out _);
        }
        _items[key] = (session, now + Ttl);
    }

    public void Remove(string key) => _items.TryRemove(key, out _);

    public void Clear() => _items.Clear();
}

/// <summary>
/// Sliding-window limits on replies to inbound SMS: <see cref="PerSender"/> per sender per
/// <see cref="Window"/>, and <see cref="GlobalPerMinute"/> overall. Case-open notifications are not limited.
/// </summary>
public sealed class ReplyLimiter(TimeProvider clock)
{
    public const int PerSender = 5;
    public const int GlobalPerMinute = 120;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, Queue<DateTimeOffset>> _bySender = new();
    private readonly Queue<DateTimeOffset> _global = new();
    private readonly object _gate = new();

    public bool Allow(string sender)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            Prune(_global, now - TimeSpan.FromMinutes(1));
            if (_global.Count >= GlobalPerMinute) return false;

            if (!_bySender.TryGetValue(sender, out var times))
            {
                if (_bySender.Count > 10_000) PruneAll(now);
                _bySender[sender] = times = new Queue<DateTimeOffset>();
            }
            Prune(times, now - Window);
            if (times.Count >= PerSender) return false;

            times.Enqueue(now);
            _global.Enqueue(now);
            return true;
        }
    }

    private void PruneAll(DateTimeOffset now)
    {
        foreach (var (key, times) in _bySender.ToList())
        {
            Prune(times, now - Window);
            if (times.Count == 0) _bySender.Remove(key);
        }
    }

    private static void Prune(Queue<DateTimeOffset> times, DateTimeOffset cutoff)
    {
        while (times.Count > 0 && times.Peek() <= cutoff) times.Dequeue();
    }
}

/// <summary>Applink may deliver a callback more than once: process each requestId once.</summary>
public sealed class RequestDeduper(IMemoryCache cache)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(30);
    private readonly object _gate = new();

    /// <summary>True the first time a requestId is seen. A missing requestId is always processed.</summary>
    public bool FirstSeen(string? requestId)
    {
        if (string.IsNullOrEmpty(requestId)) return true;
        lock (_gate)
        {
            if (cache.TryGetValue("applink-req:" + requestId, out _)) return false;
            cache.Set("applink-req:" + requestId, true, Window);
            return true;
        }
    }
}
