using Ekota.Core.Contracts;

// OWNER: Mahir (API workstream). Skeleton only: every Applink callback already acknowledges with S1000,
// which is what Applink requires. Fill in the TODOs following docs/IMPLEMENTATION_PLAN.md.

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173") // Vite dev server
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// TODO(api): register EkotaDbContext (SQLite), ISealService, ICustodianClient (HTTP), IOutboundMessenger,
//            the Applink client (ApplinkOptions from env), and a background queue for callback work.

var app = builder.Build();

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles(); // web/ builds into wwwroot

var ack = new { statusCode = "S1000", statusDetail = "Success" };

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ekota-api" }));

// ---------- Applink callbacks: acknowledge first, then process. Never 500. ----------
app.MapPost("/sms/receive", (HttpRequest req) =>
{
    // TODO(api): read body, dedupe on requestId, enqueue parse -> seal -> reply.
    return Results.Json(ack);
});
app.MapPost("/sms/report", () => Results.Json(ack));
app.MapPost("/ussd/receive", (HttpRequest req) =>
{
    // TODO(api): enqueue USSD state-machine step; reply screen via IOutboundMessenger.SendUssdAsync.
    return Results.Json(ack);
});
app.MapPost("/subscription/notify", () =>
{
    // TODO(api): handle REGISTERED/UNREGISTERED. Redact the "password" field before ANY logging.
    return Results.Json(ack);
});

// ---------- Dashboard API ----------
app.MapGet("/api/buckets", () => Results.Ok(Array.Empty<BucketView>()));      // TODO(api)
app.MapGet("/api/cases", () => Results.Ok(Array.Empty<CaseView>()));          // TODO(api)
app.MapGet("/api/cases/{id:guid}", (Guid id) => Results.NotFound());          // TODO(api)
app.MapGet("/api/db/sealed", () => Results.Ok(Array.Empty<object>()));        // TODO(api): raw sealed rows, ciphertext hex

// ---------- Simulator + demo (development) ----------
app.MapPost("/api/sim/sms", () => Results.Accepted());                        // TODO(api): {from, text}
app.MapPost("/api/sim/ussd", () => Results.Accepted());                       // TODO(api): {phone, sessionId, input, op}
if (app.Environment.IsDevelopment())
{
    app.MapPost("/api/demo/reset", () => Results.NoContent());                // TODO(api)
}

app.MapHub<LiveHub>(LiveEvents.HubPath);
app.MapFallbackToFile("index.html");

app.Run();

public sealed class LiveHub : Microsoft.AspNetCore.SignalR.Hub { }

public partial class Program { } // for WebApplicationFactory in tests
