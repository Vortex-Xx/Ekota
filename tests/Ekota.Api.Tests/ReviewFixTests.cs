using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Ekota.Api.Endpoints;
using Ekota.Api.Services;
using Ekota.Applink;
using Ekota.Core;
using Ekota.Core.Contracts;
using Microsoft.Extensions.Configuration;

namespace Ekota.Api.Tests;

/// <summary>Regression tests for the issues found in the 12 Dec code review.</summary>
public class ReviewFixTests
{
    private const string NotWhitelisted = """{"statusCode":"E1343","statusDetail":"Not whitelisted"}""";

    // ---------- Settings ----------

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("YES")]
    public async Task PublicSimulatorFlagAcceptsTheDocumentedOne(string value)
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["EKOTA_PUBLIC_SIM"] = value;
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "hello" })).StatusCode);
    }

    [Fact]
    public void SettingsAreReadLeniently()
    {
        var config = Config(new()
        {
            ["ON1"] = "1", ["ON2"] = " True ", ["OFF1"] = "0", ["OFF2"] = "", ["OFF3"] = "no", ["BAD"] = "maybe",
            ["K"] = "7", ["KEMPTY"] = "", ["KBAD"] = "five",
        });

        Assert.True(Settings.Flag(config, "ON1"));
        Assert.True(Settings.Flag(config, "ON2"));
        Assert.False(Settings.Flag(config, "OFF1"));
        Assert.False(Settings.Flag(config, "OFF2"));
        Assert.False(Settings.Flag(config, "OFF3"));
        Assert.False(Settings.Flag(config, "UNSET"));
        Assert.Throws<InvalidOperationException>(() => Settings.Flag(config, "BAD"));

        Assert.Equal(7, Settings.Int(config, "K", 5));
        Assert.Equal(5, Settings.Int(config, "KEMPTY", 5));
        Assert.Equal(5, Settings.Int(config, "UNSET", 5));
        Assert.Throws<InvalidOperationException>(() => Settings.Int(config, "KBAD", 5));
    }

    [Theory]
    [InlineData("1")]   // k = 1: every stored share would be the bucket secret
    [InlineData("0")]
    [InlineData("51")]
    [InlineData("five")]
    public void AnUnsafeThresholdStopsStartup(string value)
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["SEAL_THRESHOLD"] = value;

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("SEAL_THRESHOLD", ex.ToString());
    }

    // ---------- Logs ----------

    [Fact]
    public async Task LogsNeverCarryTheCallbackKeyBodiesAddressesOrPassword()
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["APPLINK_CALLBACK_KEY"] = "k3y-never-logged";
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive?key=k3y-never-logged", SmsCallback("tel:subscriber-0042abcdef", "body-never-logged", "log-1"));
        await client.PostAsJsonAsync("/ussd/receive?key=k3y-never-logged", new
        {
            version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = "tel:subscriber-0042abcdef",
            message = "*213*123*4821#", sessionId = "s-77", ussdOperation = "mo-init", requestId = "log-2", encoding = "440",
        });
        await factory.Applink.WaitForAsync(2);
        await Task.Delay(200);

        var all = string.Join("\n", factory.Logs.Lines);
        Assert.Contains("Callback /sms/receive answered", all); // the API's own line, path only
        foreach (var secret in new[] { "k3y-never-logged", "body-never-logged", "subscriber-0042abcdef", "test-password" })
        {
            Assert.DoesNotContain(secret, all);
        }
    }

    // ---------- Public surface ----------

    [Fact]
    public async Task PublicCallbacksCannotUseSimulatorPhones()
    {
        using var factory = new EkotaApiFactory();
        var local = factory.CreateClient();
        var tunnelled = factory.CreateClient();
        tunnelled.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        var ack = await tunnelled.PostAsJsonAsync("/sms/receive", SmsCallback("tel:sim-01", "hello", "pub-1"));
        Assert.Equal("S1000", (await ack.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());
        await local.PostAsJsonAsync("/sms/receive", SmsCallback("tel:sim-02", "hello", "loc-1"));

        // The queue is processed in order, so once sim-02 has its reply, sim-01's callback has been handled too.
        await Eventually(async () => (await OutboxAsync(local)).Any(m => To(m) == "tel:sim-02"));
        Assert.DoesNotContain(await OutboxAsync(local), m => To(m) == "tel:sim-01");
    }

    [Fact]
    public async Task RealSubscriberMessagesShowOnlyThatOneWentOut()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:subscriber-77", "hello", "o-1"));
        await factory.Applink.WaitForAsync(1);
        await Eventually(async () => (await OutboxAsync(client)).Length == 1);

        var entry = Assert.Single(await OutboxAsync(client));
        Assert.Equal(OutboundMessenger.HiddenAddress, To(entry));
        Assert.Equal(OutboundMessenger.HiddenText, entry.GetProperty("message").GetString());
        Assert.Equal("Applink", entry.GetProperty("transport").GetString());
        Assert.DoesNotContain(factory.Live.Events, e => e.Payload is OutboundView v
            && (v.To.Contains("subscriber") || v.Message == Messages.SmsHelp));
        // Applink itself still got the real address and text.
        var sent = Assert.Single(factory.Applink.Requests).Body;
        Assert.Equal("tel:subscriber-77", sent.GetProperty("destinationAddresses")[0].GetString());
        Assert.Equal(Messages.SmsHelp, sent.GetProperty("message").GetString());
    }

    [Fact]
    public async Task AFailedApplinkSendIsLoggedAndNotShownAsSent()
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Always = NotWhitelisted;
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:subscriber-1", "hello", "f-1"));
        await factory.Applink.WaitForAsync(1);
        await Eventually(() => Task.FromResult(factory.Logs.Lines.Any(l => l.Contains("Reply failed") && l.Contains("E1343"))));
        Assert.Empty(await OutboxAsync(client));
    }

    [Fact]
    public async Task GoLiveProbeIsHarmlessAndGuardedAndUnknownApiPathsAre404()
    {
        using var factory = new EkotaApiFactory();
        var local = factory.CreateClient();
        var tunnelled = factory.CreateClient();
        tunnelled.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        Assert.Equal(HttpStatusCode.NoContent, (await local.GetAsync("/api/demo/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tunnelled.GetAsync("/api/demo/ping")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tunnelled.PostAsync("/api/nope", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tunnelled.GetAsync("/api/nope/deeper")).StatusCode);
    }

    // ---------- Applink client ----------

    [Fact]
    public async Task AFailedRecipientUnderATopLevelSuccessIsAFailure()
    {
        var stub = new StubApplinkHandler();
        stub.Scripted.Enqueue("""
            {"statusCode":"S1000","statusDetail":"Success.","requestId":"9",
             "destinationResponses":[{"address":"tel:x","statusCode":"E1343","statusDetail":"Not whitelisted"}]}
            """);

        var ex = await Assert.ThrowsAsync<ApplinkException>(() => ApplinkClientFor(stub).SendSmsAsync(["tel:x"], "hi"));
        Assert.Equal("E1343", ex.StatusCode);
    }

    [Fact]
    public async Task SuccessfulOrCodelessRecipientsPass()
    {
        var stub = new StubApplinkHandler();
        stub.Scripted.Enqueue("""{"statusCode":"S1000","requestId":"9","destinationResponses":[{"address":"tel:x","statusCode":"S1000"}]}""");
        stub.Scripted.Enqueue("""{"statusCode":"S1000","destinationResponses":[{"address":"tel:x"}]}""");
        var client = ApplinkClientFor(stub);

        Assert.Equal("S1000", (await client.SendSmsAsync(["tel:x"], "hi")).StatusCode);
        Assert.Equal("S1000", (await client.SendSmsAsync(["tel:x"], "hi")).StatusCode);
    }

    [Fact]
    public async Task ATransientCodeIsRetriedOnceAfterAPause()
    {
        var stub = new StubApplinkHandler();
        stub.Scripted.Enqueue("""{"statusCode":"E1601","statusDetail":"System busy"}""");
        var watch = Stopwatch.StartNew();

        var result = await ApplinkClientFor(stub).SendSmsAsync(["tel:x"], "hi");

        Assert.Equal("S1000", result.StatusCode);
        Assert.Equal(2, stub.Requests.Count);
        Assert.True(watch.Elapsed >= ApplinkClient.RetryDelay - TimeSpan.FromMilliseconds(50));
    }

    [Fact]
    public void MockModeFillsAnEmptyPasswordButLiveModeStillRequiresOne()
    {
        var mock = ApplinkSettings.FromConfiguration(Config(new() { ["APPLINK_MODE"] = "Mock", ["APPLINK_PASSWORD"] = "" }));
        Assert.Equal(ApplinkSettings.MockPassword, mock.Password);

        var live = ApplinkSettings.FromConfiguration(Config(new()
        {
            ["APPLINK_MODE"] = "Live", ["APPLINK_APP_ID"] = "APP_TEST01", ["APPLINK_PASSWORD"] = "",
            ["APPLINK_SMS_SEND_URL"] = "https://api.applink.com.bd/sms/send",
        }));
        Assert.Equal(string.Empty, live.Password);
        Assert.False(live.Validate(out var error));
        Assert.Contains("APPLINK_PASSWORD", error);
    }

    // ---------- Custodian client ----------

    [Fact]
    public async Task CustodianClientSpeaksTheDocumentedContract()
    {
        var stub = new CustodianStub(HttpStatusCode.OK, """{"tag":"ab12","x":"123","y":"456","wrappedDk":"AQID"}""");
        var client = CustodianClientFor(stub);

        var result = await client.IssueAsync("4821|2|1|2026-12", "tel:sim-01", [9, 8, 7]);

        Assert.Equal("/seal/issue", stub.Path);
        Assert.Equal("tok-1", stub.Token);
        Assert.Equal("4821|2|1|2026-12", stub.Body.GetProperty("bucketLabel").GetString());
        Assert.Equal("tel:sim-01", stub.Body.GetProperty("reporterId").GetString());
        Assert.Equal(Convert.ToBase64String([9, 8, 7]), stub.Body.GetProperty("dataKey").GetString());
        Assert.Equal(("ab12", "123", "456"), (result.Tag, result.X, result.Y));
        Assert.Equal([1, 2, 3], result.WrappedDataKey);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"bad token"}""")]
    [InlineData(HttpStatusCode.OK, """{"tag":"ab12","x":"123","wrappedDk":"AQID"}""")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task ACustodianFailureIsAnError(HttpStatusCode status, string body)
    {
        var client = CustodianClientFor(new CustodianStub(status, body));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.IssueAsync("4821|2|1|2026-12", "tel:sim-01", [1]));
    }

    // ---------- Intake and unlock (need the Seal primitives) ----------

    [RequiresSealFact]
    public async Task TheReplyLimitSkipsRepliesButKeepsTheReport()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        for (var i = 0; i < ReplyLimiter.PerSender; i++)
        {
            await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:worker-1", "hello", $"h{i}"));
        }
        await client.PostAsJsonAsync("/sms/receive", SmsCallback("tel:worker-1", "ekota 4821 2 1", "report"));

        await Eventually(async () => (await GetArrayAsync(client, "/api/buckets")).Any(b => b.GetProperty("count").GetInt32() == 1));
        await Task.Delay(200);
        Assert.Equal(ReplyLimiter.PerSender, factory.Applink.Requests.Count);
    }

    [RequiresSealFact]
    public async Task FailedRepliesDoNotStopTheBucketOpening()
    {
        using var factory = new EkotaApiFactory();
        factory.Applink.Always = NotWhitelisted;
        var client = factory.CreateClient();
        for (var i = 1; i <= 5; i++)
        {
            await client.PostAsJsonAsync("/sms/receive", SmsCallback($"tel:worker-{i}", "ekota 4821 2 1", $"r{i}"));
        }

        await Eventually(async () => (await GetArrayAsync(client, "/api/cases")).Length == 1);
        Assert.Equal(5, Assert.Single(await GetArrayAsync(client, "/api/cases")).GetProperty("reportCount").GetInt32());
    }

    [RequiresSealFact]
    public async Task CaseOpenedFiresOncePerCaseAndLateReportsUpdateTheBucket()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        for (var i = 1; i <= 6; i++)
        {
            var response = await client.PostAsJsonAsync("/api/sim/sms", new { from = $"sim-0{i}", text = "ekota 4821 2 1" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Single(factory.Live.Named(LiveEvents.CaseOpened));
        var last = factory.Live.Events.Where(e => e.Method == LiveEvents.BucketUpdated).Select(e => (BucketView)e.Payload!).Last();
        Assert.Equal((6, BucketState.Open), (last.Count, last.State));
    }

    [RequiresSealFact]
    public async Task ThePublicDbViewCannotRebuildABucketSecret()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        for (var i = 1; i <= 5; i++)
        {
            await client.PostAsJsonAsync("/api/sim/sms", new { from = $"sim-0{i}", text = "ekota 4821 2 1" });
        }

        var rows = await GetArrayAsync(client, "/api/db/sealed");
        Assert.Equal(5, rows.Length);
        foreach (var row in rows)
        {
            foreach (var field in new[] { "x", "y" })
            {
                var value = row.GetProperty(field).GetString()!;
                Assert.EndsWith("...", value);
                Assert.Equal(AppEndpoints.PreviewLength + 3, value.Length);
            }
        }
    }

    // ---------- Helpers ----------

    private static object SmsCallback(string from, string message, string requestId) => new
    {
        version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = from, message, requestId, encoding = "0",
    };

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static ApplinkClient ApplinkClientFor(StubApplinkHandler stub) =>
        new(new HttpClient(stub), ApplinkSettings.FromConfiguration(Config(new()
        {
            ["APPLINK_MODE"] = "Mock", ["APPLINK_APP_ID"] = EkotaApiFactory.AppId,
            ["APPLINK_PASSWORD"] = "test-password", ["APPLINK_BASE_URL"] = "http://applink.test",
        })));

    private static HttpCustodianClient CustodianClientFor(CustodianStub stub) =>
        new(new HttpClient(stub) { BaseAddress = new Uri("http://custodian.test") }, Config(new() { ["CUSTODIAN_TOKEN"] = "tok-1" }));

    private static string? To(JsonElement message) => message.GetProperty("to").GetString();

    private static Task<JsonElement[]> OutboxAsync(HttpClient client) => GetArrayAsync(client, "/api/outbox");

    private static async Task<JsonElement[]> GetArrayAsync(HttpClient client, string url) =>
        (await client.GetFromJsonAsync<JsonElement[]>(url))!;

    private static async Task Eventually(Func<Task<bool>> condition, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!await condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail("Condition not met in time");
            await Task.Delay(25);
        }
    }

    private sealed class CustodianStub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public string? Token { get; private set; }
        public JsonElement Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Path = request.RequestUri!.AbsolutePath;
            Token = request.Headers.TryGetValues(HttpCustodianClient.TokenHeader, out var values) ? values.Single() : null;
            Body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement.Clone();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
