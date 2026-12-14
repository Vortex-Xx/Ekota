using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Serialization;
using Ekota.Api.Endpoints;
using Ekota.Api.Services;
using Ekota.Applink;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Microsoft.EntityFrameworkCore;

// OWNER: Mahir (API workstream). See docs/IMPLEMENTATION_PLAN.md and docs/API.md.

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// BucketState goes over the wire as "Sealed" | "Open"; issue and scope stay numeric (web/src/lib/contracts.ts).
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter<BucketState>()));
builder.Services.AddSignalR()
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter<BucketState>()));
// No CORS: the API serves the dashboard itself, and in development Vite proxies /api and /hubs, so every browser
// call is same-origin. A policy would only log two "CORS policy execution failed" lines per request.

// Request logging (Microsoft.AspNetCore.Hosting.Diagnostics) writes the full URL, and Applink callback URLs carry
// the callback key (?key=...). Keep framework request and HTTP-client logs at Warning; Ekota logs its own lines.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Routing", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning); // SQL text, every query
builder.Logging.AddFilter("Microsoft.AspNetCore.Http.Result", LogLevel.Warning); // two lines per response
builder.Logging.AddFilter("Microsoft.AspNetCore.StaticFiles", LogLevel.Warning); // one line per dashboard file

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();

// Data
var dbConnection = config["EKOTA_DB"] ?? "Data Source=ekota.db";
builder.Services.AddDbContext<EkotaDbContext>(o => o.UseSqlite(dbConnection));

// Applink (credentials from the environment only; never logged)
var applinkSettings = ApplinkSettings.FromConfiguration(config);
if (!applinkSettings.Validate(out var applinkError)) throw new InvalidOperationException(applinkError);
builder.Services.AddSingleton(applinkSettings);
builder.Services.AddHttpClient<ApplinkClient>();

// Seal: the custodian is a separate process; the API never holds key K.
// k must match the custodian's and be at least 2: with k = 1 every stored share would be the bucket secret itself.
var threshold = Settings.Int(config, "SEAL_THRESHOLD", 5);
if (threshold is < SealSettings.MinThreshold or > SealSettings.MaxThreshold)
{
    throw new InvalidOperationException($"SEAL_THRESHOLD must be {SealSettings.MinThreshold} to {SealSettings.MaxThreshold}, got {threshold}");
}
builder.Services.AddSingleton(new SealSettings { Threshold = threshold });
Action<HttpClient> custodianHttp = c =>
{
    c.BaseAddress = new Uri(config["CUSTODIAN_URL"] ?? "http://localhost:5090");
    c.Timeout = TimeSpan.FromSeconds(10);
};
builder.Services.AddHttpClient<ICustodianClient, HttpCustodianClient>(custodianHttp);
builder.Services.AddScoped<ISealService, SealService>();
// Once started, compare the custodian's k (its /health) with SEAL_THRESHOLD; stop the API if they differ.
builder.Services.AddHttpClient(CustodianThresholdCheck.HttpClientName, custodianHttp);
builder.Services.AddSingleton(new CustodianCheckOptions(RetryInterval: TimeSpan.FromSeconds(2)));
builder.Services.AddHostedService<CustodianThresholdCheck>();

// Intake and outbound
builder.Services.AddSingleton<LiveFeed>();
builder.Services.AddSingleton<OutboxLog>();
builder.Services.AddSingleton<UssdSessionStore>();
builder.Services.AddSingleton<RequestDeduper>();
builder.Services.AddSingleton<ReplyLimiter>();
builder.Services.AddSingleton<IntakeQueue>();
builder.Services.AddScoped<IOutboundMessenger, OutboundMessenger>();
builder.Services.AddScoped<IntakeProcessor>();
builder.Services.AddHostedService<IntakeWorker>();

// Subscription: ekota join / ekota stop, and the monthly reminder (EKOTA_REMINDERS=on to broadcast)
builder.Services.AddSingleton<ConsentHasher>();
builder.Services.AddSingleton<SimSubscribers>();
builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<Reminders>();
builder.Services.AddSingleton(new ReminderOptions(Settings.Flag(config, "EKOTA_REMINDERS")));
builder.Services.AddHostedService<MonthlyReminderScheduler>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EkotaDbContext>();
    db.Database.EnsureCreated();
    db.UpgradeSchema();
}
app.Logger.LogInformation("{Applink}", applinkSettings.Describe());
if (applinkSettings.IsLive && applinkSettings.CallbackKey is null)
{
    // Applink does not sign callbacks (threat model L10): without the key, k forged posts open a bucket.
    app.Logger.LogWarning("APPLINK_CALLBACK_KEY is not set: anyone who finds the public callback URLs can post forged reports. " +
                          "Run .\\scripts\\set-live.ps1 -CallbackBase <public URL> and have Applink register the URLs it copies");
}

// "Server-Timing: app;dur=<ms>" on every response (read by scripts/measure.ps1), and a log line per Applink callback.
app.Use(async (ctx, next) =>
{
    var started = Stopwatch.GetTimestamp();
    ctx.Response.OnStarting(() =>
    {
        ctx.Response.Headers["Server-Timing"] = $"app;dur={Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)}";
        return Task.CompletedTask;
    });
    await next();
    if (ApplinkCallbacks.Paths.Contains(ctx.Request.Path.Value))
    {
        app.Logger.LogInformation("Callback {Path} answered {Status} in {Ms:0.0} ms",
            ctx.Request.Path.Value, ctx.Response.StatusCode, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
});

app.UseDefaultFiles();
app.UseStaticFiles(); // web/ builds into wwwroot

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ekota-api" }));
app.MapApplinkCallbacks();
app.MapDashboardApi();
// The simulator and demo reset answer only on the laptop itself, never through the tunnel, unless
// EKOTA_PUBLIC_SIM=1 opens the simulator (not the reset) to the public URL for judges to try.
app.MapSimulator(allowPublic: Settings.Flag(config, "EKOTA_PUBLIC_SIM"));
if (app.Environment.IsDevelopment())
{
    app.MapDemo();
}

app.MapHub<LiveHub>(LiveEvents.HubPath);
app.MapFallback("/api/{**rest}", () => Results.NotFound()); // an unknown API path is a 404, not the web app
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { } // for WebApplicationFactory in tests
