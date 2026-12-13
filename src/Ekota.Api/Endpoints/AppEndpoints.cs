using System.Net;
using System.Text.RegularExpressions;
using Ekota.Api.Services;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Ekota.Api.Endpoints;

public static partial class AppEndpoints
{
    // ---------- Dashboard API (see web/src/lib/contracts.ts) ----------
    public static void MapDashboardApi(this IEndpointRouteBuilder app)
    {
        // Sealed buckets show only tag and count: factory, issue and scope appear only on a case.
        app.MapGet("/api/buckets", async (EkotaDbContext db) =>
            (await db.Buckets.AsNoTracking().ToListAsync())
                .OrderBy(b => b.State).ThenByDescending(b => b.Count).ThenBy(b => b.Tag)
                .Select(b => new BucketView(b.Tag, b.Count, b.Threshold, b.State)));

        app.MapGet("/api/cases", async (EkotaDbContext db) =>
            (await db.Cases.AsNoTracking().ToListAsync())
                .OrderByDescending(c => c.OpenedAt)
                .Select(c => c.ToView()));

        app.MapGet("/api/cases/{id:guid}", async (Guid id, EkotaDbContext db) =>
            await db.Cases.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id) is { } c
                ? Results.Ok(c.ToView())
                : Results.NotFound());

        app.MapGet("/api/factories", async (EkotaDbContext db) =>
            await db.Factories.AsNoTracking().OrderBy(f => f.Code).ToListAsync());

        // The "even we can't read it" view: raw sealed rows, byte fields as hex. The share points x and y are cut
        // short: once a bucket opens its k shares would all be here, and anyone could rebuild the bucket secret
        // and read each reporter's reply address.
        app.MapGet("/api/db/sealed", async (EkotaDbContext db) =>
            (await db.SealedReports.AsNoTracking().OrderByDescending(r => r.Id).Take(500).ToListAsync())
                .Select(r => new SealedRowView(
                    r.Id, r.Tag, Preview(r.X), Preview(r.Y),
                    Convert.ToHexString(r.WrappedDk), Convert.ToHexString(r.Nonce), Convert.ToHexString(r.Ciphertext),
                    r.CreatedDay.ToString("yyyy-MM-dd"), r.Channel.ToString(), r.OpenedAt is not null)));

        app.MapGet("/api/outbox", (OutboxLog outbox) => outbox.Recent());

        // Monthly reminder status. Reads only what Ekota already has: a page load never makes an Applink call.
        app.MapGet("/api/reminders", async (ReminderOptions options, SimSubscribers sims, EkotaDbContext db) =>
        {
            var last = await db.ReminderRuns.AsNoTracking().OrderByDescending(r => r.Month).FirstOrDefaultAsync();
            return new RemindersView(options.Enabled, sims.Count,
                last is null ? null : new ReminderRunView(last.Month, last.BaseSize, last.SimulatorRecipients, last.Outcome));
        });
    }

    /// <summary>The first <see cref="PreviewLength"/> characters of a share coordinate, then an ellipsis.</summary>
    public static string Preview(string value) =>
        value.Length <= PreviewLength ? value : value[..PreviewLength] + "...";

    public const int PreviewLength = 12;

    // ---------- Simulator (web phone) ----------
    public static void MapSimulator(this IEndpointRouteBuilder app, bool allowPublic)
    {
        var sim = app.MapGroup("/api/sim");
        if (!allowPublic) sim.AddEndpointFilter(LocalOnly);

        // POST /api/sim/sms {from: "sim-01", text: "ekota 4821 1 1"} -> {messages: OutboundView[]}
        sim.MapPost("/sms", async (SimSms body, IntakeQueue queue, OutboxLog outbox, TimeProvider clock) =>
        {
            if (SimAddress(body.From) is not { } from) return BadSim();
            var started = clock.GetUtcNow();
            await queue.EnqueueAndWaitAsync(new SmsWork(from, body.Text ?? string.Empty));
            return Results.Ok(new { from, messages = outbox.For(from, started) });
        });

        // POST /api/sim/ussd {phone: "sim-01", sessionId, input, op: "mo-init"|"mo-cont"} -> {sessionId, messages}
        sim.MapPost("/ussd", async (SimUssd body, IntakeQueue queue, OutboxLog outbox, TimeProvider clock) =>
        {
            if (SimAddress(body.Phone) is not { } from) return BadSim();
            if (body.Op is not ("mo-init" or "mo-cont")) return Results.BadRequest(new { error = "op must be mo-init or mo-cont" });
            var sessionId = string.IsNullOrWhiteSpace(body.SessionId) ? Guid.NewGuid().ToString("N") : body.SessionId.Trim();
            var started = clock.GetUtcNow();
            await queue.EnqueueAndWaitAsync(new UssdWork(from, sessionId, body.Op, body.Input ?? string.Empty));
            return Results.Ok(new { sessionId, messages = outbox.For(from, started) });
        });
    }

    // ---------- Demo ----------
    public static void MapDemo(this IEndpointRouteBuilder app)
    {
        var demo = app.MapGroup("/api/demo").AddEndpointFilter(LocalOnly);

        // A harmless probe for scripts/golive-check.ps1: 204 on the laptop, 403 through the tunnel.
        demo.MapGet("/ping", () => Results.NoContent());

        // Clears reports, buckets, cases, refs and the simulator's reminder sign-ups; keeps factories. Never reachable through the tunnel.
        // This month's reminder, to the simulator phones that texted "ekota join" and to nobody else: the Applink
        // broadcast (tel:all) only ever goes out from the monthly schedule.
        demo.MapPost("/reminder", async (Reminders reminders, CancellationToken ct) =>
            Results.Ok(new { sent = await reminders.SendToSimulatorsAsync(ct) }));

        demo.MapPost("/reset", async (EkotaDbContext db, OutboxLog outbox, UssdSessionStore sessions, SimSubscribers sims) =>
        {
            await db.RefCodes.ExecuteDeleteAsync();
            await db.SealedReports.ExecuteDeleteAsync();
            await db.Cases.ExecuteDeleteAsync();
            await db.Buckets.ExecuteDeleteAsync();
            await db.Consents.Where(c => c.Channel == "simulator").ExecuteDeleteAsync(); // real consent records stay
            outbox.Clear();
            sessions.Clear();
            sims.Clear();
            return Results.NoContent();
        });
    }

    /// <summary>
    /// True only for a request made on this machine: a loopback peer, a localhost Host header, and none of the
    /// headers a reverse proxy or tunnel (Caddy, ngrok, cloudflared) adds. The Vite dev proxy passes.
    /// </summary>
    public static bool IsLocalRequest(HttpContext ctx)
    {
        var headers = ctx.Request.Headers;
        if (ProxyHeaders.Any(headers.ContainsKey)) return false;
        if (ctx.Connection.RemoteIpAddress is { } remote && !IPAddress.IsLoopback(remote)) return false;
        return ctx.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]" or "::1";
    }

    private static readonly string[] ProxyHeaders =
        ["X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "Forwarded", "X-Real-IP", "CF-Connecting-IP", "Via"];

    private static ValueTask<object?> LocalOnly(EndpointFilterInvocationContext ctx, EndpointFilterDelegate next) =>
        IsLocalRequest(ctx.HttpContext)
            ? next(ctx)
            : ValueTask.FromResult<object?>(Results.Json(new { error = "available on the demo laptop only" }, statusCode: 403));

    /// <summary>
    /// The simulator may only use <c>tel:sim-*</c> addresses, so it can never make the API text a real phone.
    /// Accepts "sim-01" or "tel:sim-01".
    /// </summary>
    public static string? SimAddress(string? value)
    {
        var v = (value ?? string.Empty).Trim();
        if (!v.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) v = "tel:" + v;
        v = "tel:" + v[4..].ToLowerInvariant();
        return SimAddressRegex().IsMatch(v) ? v : null;
    }

    [GeneratedRegex("^tel:sim-[a-z0-9-]{1,32}$")]
    private static partial Regex SimAddressRegex();

    private static IResult BadSim() => Results.BadRequest(new { error = "simulator addresses look like sim-01" });
}

public sealed record SimSms(string? From, string? Text);

public sealed record SimUssd(string? Phone, string? SessionId, string? Input, string? Op);

public sealed record SealedRowView(
    long Id, string Tag, string X, string Y, string WrappedDk, string Nonce, string Ciphertext,
    string CreatedDay, string Channel, bool Opened);

public sealed record RemindersView(bool Enabled, int SimulatorSubscribers, ReminderRunView? LastRun);

public sealed record ReminderRunView(string Month, int? BaseSize, int SimulatorRecipients, string Outcome);
