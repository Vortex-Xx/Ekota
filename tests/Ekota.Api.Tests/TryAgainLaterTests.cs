using System.Net.Http.Json;
using System.Text.Json;
using Ekota.Core;

namespace Ekota.Api.Tests;

/// <summary>
/// A report that cannot be sealed (custodian down) gets <see cref="Messages.TryAgainLater"/>: as the SMS reply,
/// or as the final (mt-fin) USSD screen. Nothing is stored, and a retry once the custodian is back counts normally.
/// </summary>
public class TryAgainLaterTests
{
    [Fact]
    public async Task SmsReportWhileTheCustodianIsDownAsksToTryAgain()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        factory.Custodian.Down = true;

        var reply = await SmsAsync(client, "sim-01", "ekota 4821 1 1");

        Assert.Equal(Messages.TryAgainLater, reply.GetProperty("message").GetString());
        Assert.Empty(await GetArrayAsync(client, "/api/buckets"));
        Assert.Empty(await GetArrayAsync(client, "/api/db/sealed"));
        AssertLoggedWithoutDetails(factory);

        factory.Custodian.Down = false;
        var retry = await SmsAsync(client, "sim-01", "ekota 4821 1 1");
        Assert.StartsWith(Messages.SmsSealed("\u0001").Split('\u0001')[0], retry.GetProperty("message").GetString());
        Assert.Equal(1, Assert.Single(await GetArrayAsync(client, "/api/buckets")).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task UssdReportWhileTheCustodianIsDownEndsWithTryAgain()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        factory.Custodian.Down = true;

        const string session = "s-try-again";
        await UssdAsync(client, session, "*213*123*4821#", "mo-init");
        await UssdAsync(client, session, "2", "mo-cont");
        var final = await UssdAsync(client, session, "1", "mo-cont");

        Assert.Equal(Messages.TryAgainLater, final.GetProperty("message").GetString());
        Assert.Equal("ussd", final.GetProperty("kind").GetString());
        Assert.True(final.GetProperty("final").GetBoolean()); // every USSD path ends in mt-fin
        Assert.Empty(await GetArrayAsync(client, "/api/buckets"));
        AssertLoggedWithoutDetails(factory);
    }

    private static void AssertLoggedWithoutDetails(EkotaApiFactory factory)
    {
        var line = Assert.Single(factory.Logs.Lines, l => l.StartsWith("Error") && l.Contains("could not be sealed"));
        Assert.Contains("HttpRequestException", line);
        Assert.DoesNotContain("4821", line);  // no report content
        Assert.DoesNotContain("sim-01", line); // no sender
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("Intake") && l.Contains("failed"));
    }

    private static async Task<JsonElement> SmsAsync(HttpClient client, string from, string text)
    {
        var response = await client.PostAsJsonAsync("/api/sim/sms", new { from, text });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("messages").EnumerateArray().Last();
    }

    private static async Task<JsonElement> UssdAsync(HttpClient client, string sessionId, string input, string op)
    {
        var response = await client.PostAsJsonAsync("/api/sim/ussd", new { phone = "sim-01", sessionId, input, op });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("messages").EnumerateArray().Last();
    }

    private static async Task<JsonElement[]> GetArrayAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<JsonElement>(path)).EnumerateArray().ToArray();
}
