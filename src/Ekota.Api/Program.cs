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
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173") // Vite dev server
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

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
builder.Services.AddSingleton(new SealSettings { Threshold = config.GetValue("SEAL_THRESHOLD", 5) });
builder.Services.AddHttpClient<ICustodianClient, HttpCustodianClient>(c =>
{
    c.BaseAddress = new Uri(config["CUSTODIAN_URL"] ?? "http://localhost:5090");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<ISealService, SealService>();

// Intake and outbound
builder.Services.AddSingleton<LiveFeed>();
builder.Services.AddSingleton<OutboxLog>();
builder.Services.AddSingleton<UssdSessionStore>();
builder.Services.AddSingleton<RequestDeduper>();
builder.Services.AddSingleton<IntakeQueue>();
builder.Services.AddScoped<IOutboundMessenger, OutboundMessenger>();
builder.Services.AddScoped<IntakeProcessor>();
builder.Services.AddHostedService<IntakeWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<EkotaDbContext>().Database.EnsureCreated();
}
app.Logger.LogInformation("{Applink}", applinkSettings.Describe());

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles(); // web/ builds into wwwroot

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ekota-api" }));
app.MapApplinkCallbacks();
app.MapDashboardApi();
app.MapSimulator();
if (app.Environment.IsDevelopment())
{
    app.MapDemo();
}

app.MapHub<LiveHub>(LiveEvents.HubPath);
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { } // for WebApplicationFactory in tests
