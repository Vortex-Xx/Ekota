using System.Net.Http.Json;
using System.Text.Json;
using Ekota.Core;
using Ekota.Core.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Ekota.Api.Tests;

/// <summary>
/// The API-side fixes from Teammate 1's review of the API's seal usage (docs/THREAT_MODEL.md, section 7):
/// R5, the startup check that the custodian's k equals SEAL_THRESHOLD, and R4, unlocking through SealOpener.
/// </summary>
public class SealReviewTests
{
    // ---------- R5: custodian k must equal SEAL_THRESHOLD ----------

    [Fact]
    public async Task MatchingThresholdKeepsTheApiRunning()
    {
        using var factory = new EkotaApiFactory();
        factory.CreateClient();

        await Eventually(() => HasLog(factory, "Information", "Custodian threshold k=5 matches SEAL_THRESHOLD"));
        Assert.False(IsStopping(factory));
    }

    [Fact]
    public async Task DifferentThresholdStopsTheApi()
    {
        using var factory = new EkotaApiFactory();
        factory.CustodianHealth.Threshold = 3;
        factory.CreateClient();

        await Eventually(() => IsStopping(factory));
        Assert.True(HasLog(factory, "Critical", "SEAL_THRESHOLD is 5 here but the custodian uses k=3"));
    }

    [Fact]
    public async Task WaitsForACustodianThatIsStillStarting()
    {
        using var factory = new EkotaApiFactory();
        factory.CustodianHealth.FailuresBeforeAnswer = 3;
        factory.CreateClient();

        await Eventually(() => HasLog(factory, "Information", "matches SEAL_THRESHOLD"));
        Assert.True(factory.CustodianHealth.Calls >= 4);
        Assert.Single(factory.Logs.Lines, l => l.Contains("Custodian not answering"));
        Assert.False(IsStopping(factory));
    }

    [Fact]
    public async Task HealthWithoutAThresholdOnlyWarns()
    {
        using var factory = new EkotaApiFactory();
        factory.CustodianHealth.Threshold = null; // e.g. CUSTODIAN_URL pointing at the API itself
        factory.CreateClient();

        await Eventually(() => HasLog(factory, "Warning", "did not report its threshold k"));
        Assert.False(IsStopping(factory));
    }

    // ---------- R4: unlock through SealOpener ----------

    [Fact]
    public async Task TamperedReportLeavesTheBucketSealed()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        for (var i = 1; i <= 4; i++) await ReportAsync(client, $"sim-0{i}");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EkotaDbContext>();
            var row = db.SealedReports.OrderBy(r => r.Id).Skip(1).First();
            var tampered = (byte[])row.Ciphertext.Clone();
            tampered[0] ^= 0x01;
            row.Ciphertext = tampered;
            await db.SaveChangesAsync();
        }

        var reply = await ReportAsync(client, "sim-05");

        Assert.StartsWith(Messages.SmsSealed("\u0001").Split('\u0001')[0], reply); // the fifth reporter still gets their ref
        await AssertStillSealedAsync(client, factory, "Row 1: the payload failed authentication");
    }

    [Fact]
    public async Task SharesFromADifferentKLeaveTheBucketSealed()
    {
        using var factory = new EkotaApiFactory();
        factory.Custodian = new FakeCustodian(threshold: 6); // the custodian's polynomial needs 6 points, the API has k = 5
        var client = factory.CreateClient();
        for (var i = 1; i <= 5; i++) await ReportAsync(client, $"sim-0{i}");

        await AssertStillSealedAsync(client, factory, "the data key did not unwrap");
    }

    // ---------- helpers ----------

    private static async Task AssertStillSealedAsync(HttpClient client, EkotaApiFactory factory, string reason)
    {
        var bucket = Assert.Single(await GetArrayAsync(client, "/api/buckets"));
        Assert.Equal(5, bucket.GetProperty("count").GetInt32());
        Assert.Equal("Sealed", bucket.GetProperty("state").GetString());
        Assert.Empty(await GetArrayAsync(client, "/api/cases"));

        var caseOpened = Messages.SmsCaseOpened("\u0001").Split('\u0001');
        Assert.DoesNotContain(await GetArrayAsync(client, "/api/outbox"), m =>
            m.GetProperty("message").GetString() is { } text && text.StartsWith(caseOpened[0]) && text.EndsWith(caseOpened[1]));
        Assert.Empty(factory.Live.Named("caseOpened"));

        var error = Assert.Single(factory.Logs.Lines, l => l.StartsWith("Error") && l.Contains("did not open"));
        Assert.Contains("holds 5 reports (k=5)", error);
        Assert.Contains(reason, error);
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("Intake SmsWork failed"));
    }

    private static async Task<string> ReportAsync(HttpClient client, string phone)
    {
        var response = await client.PostAsJsonAsync("/api/sim/sms", new { from = phone, text = "ekota 4821 1 1" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("messages").EnumerateArray().Last().GetProperty("message").GetString()!;
    }

    private static async Task<JsonElement[]> GetArrayAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<JsonElement>(path)).EnumerateArray().ToArray();

    /// <summary>
    /// True once the API has been asked to stop. Under WebApplicationFactory the minimal-hosting app really runs
    /// <c>app.Run()</c>, so a stopped API also disposes its services.
    /// </summary>
    private static bool IsStopping(EkotaApiFactory factory)
    {
        try
        {
            return factory.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    private static bool HasLog(EkotaApiFactory factory, string level, string text) =>
        factory.Logs.Lines.Any(l => l.StartsWith(level + " ") && l.Contains(text));

    private static async Task Eventually(Func<bool> condition, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail("Condition not met in time");
            await Task.Delay(20);
        }
    }
}
