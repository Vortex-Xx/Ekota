using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ekota.Api.Services;
using Ekota.Applink;
using Ekota.Core;
using Ekota.Core.Data;
using Ekota.Core.Intake;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ekota.Api.Tests;

/// <summary>Applink Subscription: ekota join / ekota stop, the consent log, and the monthly reminder.</summary>
public class SubscriptionTests
{
    // ---------- Parser ----------

    [Theory]
    [InlineData("ekota join"), InlineData("EKOTA JOIN"), InlineData("  ekota   join "), InlineData("join")]
    public void JoinParses(string text) => Assert.IsType<SmsJoin>(SmsParser.Parse(text));

    [Theory]
    [InlineData("ekota stop"), InlineData("Ekota Stop"), InlineData("stop")]
    public void StopParses(string text) => Assert.IsType<SmsStop>(SmsParser.Parse(text));

    [Theory]
    [InlineData("ekota join now"), InlineData("ekota joins"), InlineData("ekota stop 1")]
    public void NearMissesGetTheHelpText(string text) => Assert.IsType<SmsInvalid>(SmsParser.Parse(text));

    // ---------- Simulator phones ----------

    [Fact]
    public async Task SimulatorPhoneJoinsAndStopsWithoutCallingApplink()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();

        Assert.Equal(Messages.RemindersOn, await SimReplyAsync(client, "sim-01", "ekota join"));
        Assert.Equal(1, (await RemindersAsync(client)).GetProperty("simulatorSubscribers").GetInt32());

        Assert.Equal(Messages.RemindersOff, await SimReplyAsync(client, "sim-01", "ekota stop"));
        Assert.Equal(0, (await RemindersAsync(client)).GetProperty("simulatorSubscribers").GetInt32());
        Assert.Empty(factory.Applink.Requests);
    }

    [Fact]
    public async Task ConsentLogKeepsAHashNeverTheNumber()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        await SimReplyAsync(client, "sim-01", "ekota join");
        await SimReplyAsync(client, "sim-01", "ekota stop");

        var consents = await WithDbAsync(factory, db => db.Consents.OrderBy(c => c.Id).ToListAsync());
        Assert.Equal(["join", "stop"], consents.Select(c => c.Action));
        Assert.All(consents, c =>
        {
            Assert.Matches("^[0-9A-F]{64}$", c.SubscriberHash);
            Assert.Equal("simulator", c.Channel);
        });
        Assert.Equal(consents[0].SubscriberHash, consents[1].SubscriberHash); // the same phone hashes the same
        Assert.Equal([Messages.RemindersOn, Messages.RemindersOff], consents.Select(c => c.Wording));
        Assert.Equal(-1, factory.ReadDatabaseFiles().AsSpan().IndexOf("sim-01"u8));
    }

    // ---------- Real subscribers, through Applink ----------

    [Theory]
    [InlineData("REGISTERED", true, "1")]
    [InlineData("REGISTERED.", true, "1")]
    [InlineData("REG_PENDING", false, "1")]
    public async Task JoinRegistersWithApplink(string status, bool active, string action)
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Scripted.Enqueue($$"""{"version":"1.0","statusCode":"S1000","statusDetail":"Success.","subscriptionStatus":"{{status}}"}""");
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:masked-0042", "ekota join", "j-1"));
        var requests = await factory.Applink.WaitForAsync(2);

        Assert.Equal("/subscription/send", requests[0].Path);
        Assert.Equal(action, requests[0].Body.GetProperty("action").GetString());
        Assert.Equal("tel:masked-0042", requests[0].Body.GetProperty("subscriberId").GetString()); // sent back as received
        Assert.Equal(EkotaApiFactory.AppId, requests[0].Body.GetProperty("applicationId").GetString());
        Assert.Equal("/sms/send", requests[1].Path);
        Assert.Equal(active ? Messages.RemindersOn : Messages.RemindersPending, requests[1].Body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task StopUnregistersWithApplink()
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Scripted.Enqueue("""{"version":"1.0","statusCode":"S1000","statusDetail":"not registered","subscriptionStatus":"UNREGISTERED."}""");
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:masked-0042", "ekota stop", "s-1"));
        var requests = await factory.Applink.WaitForAsync(2);

        Assert.Equal("0", requests[0].Body.GetProperty("action").GetString());
        Assert.Equal(Messages.RemindersOff, requests[1].Body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task ApplinkRefusalAsksToTryAgainAndIsRecorded()
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Scripted.Enqueue("""{"statusCode":"E1313","statusDetail":"Authentication failed."}""");
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:masked-0042", "ekota join", "f-1"));
        var requests = await factory.Applink.WaitForAsync(2);

        Assert.Equal(Messages.RemindersTryAgain, requests[1].Body.GetProperty("message").GetString());
        var consent = Assert.Single(await WithDbAsync(factory, db => db.Consents.ToListAsync()));
        Assert.Equal(("E1313", "sms"), (consent.Outcome, consent.Channel));
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("masked-0042"));
    }

    // ---------- The reminder ----------

    [Fact]
    public async Task DemoReminderReachesOnlySimulatorPhonesThatJoined()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        await SimReplyAsync(client, "sim-01", "ekota join");
        await SimReplyAsync(client, "sim-02", "ekota join");
        await SimReplyAsync(client, "sim-03", "ekota 4821 1 1");

        var sent = await client.PostAsync("/api/demo/reminder", null);
        Assert.Equal(2, (await sent.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sent").GetInt32());

        var outbox = (await client.GetFromJsonAsync<JsonElement[]>("/api/outbox"))!;
        var reminded = outbox.Where(m => m.GetProperty("message").GetString() == Messages.MonthlyReminder)
            .Select(m => m.GetProperty("to").GetString()!).Order().ToArray();
        Assert.Equal(["tel:sim-01", "tel:sim-02"], reminded);
        Assert.Empty(factory.Applink.Requests); // never tel:all from the demo
    }

    [Fact]
    public async Task DemoReminderAndResetStayOnTheLaptop()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/demo/reminder", null)).StatusCode);
    }

    [Fact]
    public async Task ResetForgetsSimulatorSignUpsButKeepsRealConsentRecords()
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Scripted.Enqueue("""{"statusCode":"S1000","statusDetail":"Success.","subscriptionStatus":"REGISTERED"}""");
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:masked-0042", "ekota join", "r-1"));
        await factory.Applink.WaitForAsync(2);
        await SimReplyAsync(client, "sim-01", "ekota join");

        await client.PostAsync("/api/demo/reset", null);

        Assert.Equal(0, (await RemindersAsync(client)).GetProperty("simulatorSubscribers").GetInt32());
        var left = Assert.Single(await WithDbAsync(factory, db => db.Consents.ToListAsync()));
        Assert.Equal("sms", left.Channel);
    }

    [Fact]
    public async Task MonthlyRunBroadcastsOnceAfterCheckingTheBaseSize()
    {
        using var factory = Enabled();
        factory.Applink.Scripted.Enqueue("""{"version":"1.0","statusCode":"S1000","statusDetail":"Success.","baseSize":"42"}""");
        var client = factory.CreateClient();
        await SimReplyAsync(client, "sim-01", "ekota join");

        var due = new DateTimeOffset(2026, 12, 1, 4, 30, 0, TimeSpan.Zero); // 10:30 in Dhaka
        var run = await RunAsync(factory, due);

        Assert.NotNull(run);
        Assert.Equal(("2026-12", 42, "S1000", 1), (run.Month, run.BaseSize, run.Outcome, run.SimulatorRecipients));
        var requests = factory.Applink.Requests.ToArray();
        Assert.Equal(["/subscription/query-base", "/sms/send"], requests.Select(r => r.Path));
        Assert.Equal("tel:all", Assert.Single(requests[1].Body.GetProperty("destinationAddresses").EnumerateArray()).GetString());
        Assert.Equal(Messages.MonthlyReminder, requests[1].Body.GetProperty("message").GetString());

        Assert.Null(await RunAsync(factory, due.AddHours(5))); // the same month never goes twice
        Assert.Equal(2, factory.Applink.Requests.Count);
        Assert.Equal("2026-12", (await RemindersAsync(client)).GetProperty("lastRun").GetProperty("month").GetString());
    }

    [Fact]
    public async Task NoSubscribersMeansNoBroadcast()
    {
        using var factory = Enabled();
        factory.Applink.Scripted.Enqueue("""{"statusCode":"S1000","statusDetail":"Success.","baseSize":0}"""); // a bare number too
        factory.CreateClient();

        var run = await RunAsync(factory, new DateTimeOffset(2026, 12, 2, 6, 0, 0, TimeSpan.Zero));

        Assert.Equal(("no subscribers", 0), (run!.Outcome, run.BaseSize));
        Assert.Equal(["/subscription/query-base"], factory.Applink.Requests.Select(r => r.Path));
    }

    [Theory]
    [InlineData(2026, 12, 1, 3, 0)]   // 09:00 in Dhaka: too early
    [InlineData(2026, 12, 4, 6, 0)]   // the 4th: too late, wait for next month
    [InlineData(2026, 11, 30, 17, 0)] // 23:00 on the 30th in Dhaka
    public async Task OutsideTheWindowNothingIsSent(int y, int m, int d, int h, int min)
    {
        using var factory = Enabled();
        factory.CreateClient();
        Assert.Null(await RunAsync(factory, new DateTimeOffset(y, m, d, h, min, 0, TimeSpan.Zero)));
        Assert.Empty(factory.Applink.Requests);
    }

    [Fact]
    public async Task RemindersAreOffUnlessSwitchedOn()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        Assert.Null(await RunAsync(factory, new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero)));
        Assert.Empty(factory.Applink.Requests);
        Assert.False((await RemindersAsync(client)).GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task OrdinarySendsStillRefuseTelAll()
    {
        var stub = new StubApplinkHandler();
        var client = new ApplinkClient(new HttpClient(stub), ApplinkSettings.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["APPLINK_MODE"] = "Mock", ["APPLINK_BASE_URL"] = "http://applink.test" })
            .Build()));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SendSmsAsync(["tel:all"], "x"));
        Assert.Empty(stub.Requests);
    }

    [Theory]
    [InlineData("UNREGISTERED.", "REGISTERED", false)]
    [InlineData(" registered. ", "REGISTERED", true)]
    [InlineData("UNREGISTERED.", "UNREGISTERED", true)]
    [InlineData(null, "REGISTERED", false)]
    public void SubscriptionStatusComparesByPrefix(string? status, string expected, bool match) =>
        Assert.Equal(match, ApplinkClient.SubscriptionIs(status, expected));

    // ---------- Schema ----------

    [Fact]
    public void UpgradeAddsTheNewTablesExactlyAsEnsureCreatedWould()
    {
        var fresh = Path.Combine(Path.GetTempPath(), $"ekota-fresh-{Guid.NewGuid():N}.db");
        var old = Path.Combine(Path.GetTempPath(), $"ekota-old-{Guid.NewGuid():N}.db");
        try
        {
            using (var db = Context(fresh)) db.Database.EnsureCreated();
            using (var db = Context(old))
            {
                db.Database.EnsureCreated();
                db.Database.ExecuteSqlRaw("""DROP TABLE "Consents"; DROP TABLE "ReminderRuns";""");
                db.UpgradeSchema();
                db.UpgradeSchema(); // safe to run on every start
            }
            foreach (var table in new[] { "Consents", "ReminderRuns" })
            {
                Assert.Equal(Columns(fresh, table), Columns(old, table));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var path in new[] { fresh, old }) File.Delete(path);
        }
    }

    // ---------- Helpers ----------

    // ---------- Applink subscriber notification (START ekota / STOP ekota) ----------

    [Fact]
    public async Task ApplinkNoticeIsRecordedAsConsentWithoutTheNumberAndWithoutAReply()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();

        var ack = await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0077", "REGISTERED", "2612141530"));
        Assert.Equal("S1000", (await ack.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());
        await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0077", "UNREGISTERED.", "2612141545"));

        var consents = await WaitForConsentsAsync(factory, 2);
        Assert.Equal(["join", "stop"], consents.Select(c => c.Action));
        Assert.Equal(["REGISTERED", "UNREGISTERED."], consents.Select(c => c.Outcome));
        Assert.All(consents, c =>
        {
            Assert.Equal("applink", c.Channel);
            Assert.Matches("^[0-9A-F]{64}$", c.SubscriberHash);
        });
        Assert.Equal(-1, factory.ReadDatabaseFiles().AsSpan().IndexOf("masked-0077"u8));
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("masked-0077") || l.Contains("test-password"));
        Assert.Empty(factory.Applink.Requests); // Applink confirms to the worker itself: Ekota sends nothing
    }

    [Fact]
    public async Task RepeatedNoticeIsRecordedOnce()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0078", "REGISTERED", "2612141530"));
        await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0078", "REGISTERED", "2612141530"));
        await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0078", "UNREGISTERED", "2612141600"));

        var consents = await WaitForConsentsAsync(factory, 2);
        await Task.Delay(200);
        Assert.Equal(2, (await WithDbAsync(factory, db => db.Consents.ToListAsync())).Count);
    }

    [Theory]
    [InlineData("test-password", 1)]
    [InlineData("wrong-password", 0)]
    [InlineData(null, 0)]
    public async Task InLiveModeOnlyANoticeCarryingOurApiKeyCounts(string? password, int recorded)
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["APPLINK_MODE"] = "Live";
        factory.Overrides["APPLINK_SMS_SEND_URL"] = "http://applink.test/sms/send";
        var client = factory.CreateClient();

        var ack = await client.PostAsJsonAsync("/subscription/notify", Notice("tel:masked-0079", "REGISTERED", "2612141530", password));
        Assert.Equal("S1000", (await ack.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());

        if (recorded > 0) await WaitForConsentsAsync(factory, recorded);
        else await Task.Delay(300);
        Assert.Equal(recorded, (await WithDbAsync(factory, db => db.Consents.ToListAsync())).Count);
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("test-password") || l.Contains("wrong-password"));
    }

    private static Dictionary<string, string?> Notice(string subscriber, string status, string timeStamp, string? password = "test-password")
    {
        var body = new Dictionary<string, string?>
        {
            ["timeStamp"] = timeStamp, ["version"] = "1.0", ["applicationId"] = EkotaApiFactory.AppId,
            ["subscriberId"] = subscriber, ["frequency"] = "monthly", ["status"] = status,
        };
        if (password is not null) body["password"] = password;
        return body;
    }

    private static async Task<List<ConsentRecord>> WaitForConsentsAsync(EkotaApiFactory factory, int count)
    {
        for (var i = 0; i < 100; i++)
        {
            var consents = await WithDbAsync(factory, db => db.Consents.OrderBy(c => c.Id).ToListAsync());
            if (consents.Count >= count) return consents;
            await Task.Delay(50);
        }
        throw new TimeoutException($"Expected {count} consent records");
    }

    private static EkotaApiFactory Enabled()
    {
        var factory = new EkotaApiFactory();
        factory.Overrides["EKOTA_REMINDERS"] = "on";
        return factory;
    }

    private static async Task<ReminderRun?> RunAsync(EkotaApiFactory factory, DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<Reminders>().RunIfDueAsync(now, CancellationToken.None);
    }

    private static async Task<T> WithDbAsync<T>(EkotaApiFactory factory, Func<EkotaDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<EkotaDbContext>());
    }

    private static async Task<string?> SimReplyAsync(HttpClient client, string phone, string text)
    {
        var response = await client.PostAsJsonAsync("/api/sim/sms", new { from = phone, text });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("message").GetString()).LastOrDefault();
    }

    private static async Task<JsonElement> RemindersAsync(HttpClient client) =>
        await client.GetFromJsonAsync<JsonElement>("/api/reminders");

    private static object SmsCallback(string from, string message, string requestId) => new
    {
        version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = from, message, requestId, encoding = "0",
    };

    private static EkotaDbContext Context(string path) =>
        new(new DbContextOptionsBuilder<EkotaDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options);

    private static List<string> Columns(string path, string table)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info(\"{table}\")";
        using var reader = command.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read())
        {
            columns.Add($"{reader.GetString(1)}|{reader.GetString(2)}|notnull={reader.GetInt32(3)}|pk={reader.GetInt32(5)}");
        }
        return columns;
    }
}
