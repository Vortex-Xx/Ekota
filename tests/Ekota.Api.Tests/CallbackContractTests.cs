using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Ekota.Core;

namespace Ekota.Api.Tests;

public class CallbackContractTests(EkotaApiFactory factory) : IClassFixture<EkotaApiFactory>
{
    public static IEnumerable<object[]> Cases() =>
        from path in new[] { "/sms/receive", "/sms/report", "/ussd/receive", "/subscription/notify" }
        from body in new[] { "", "{", "not json", "[]", "null", "{}", "{\"requestId\":5}", "{\"sourceAddress\":null}" }
        select new object[] { path, body };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task EveryCallbackAcknowledgesWithS1000EvenForMalformedBodies(string path, string body)
    {
        var response = await factory.CreateClient().PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("S1000", json.GetProperty("statusCode").GetString());
        Assert.Equal("Success", json.GetProperty("statusDetail").GetString());
    }
}

/// <summary>What the API sends to Applink, checked against the contract. Needs no seal.</summary>
public class ApplinkOutboundTests : IDisposable
{
    private readonly EkotaApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task InvalidSmsGetsHelpSentToTheMaskedAddressVerbatim()
    {
        const string masked = "tel:AZ110lQ6ABCdef+/==";
        await PostAsync("/sms/receive", Sms(masked, "hello", "req-1"));

        var (path, body) = Assert.Single(await _factory.Applink.WaitForAsync(1));
        Assert.Equal("/sms/send", path);
        Assert.Equal("1.0", body.GetProperty("version").GetString());
        Assert.Equal(EkotaApiFactory.AppId, body.GetProperty("applicationId").GetString());
        Assert.Equal("test-password", body.GetProperty("password").GetString());
        Assert.Equal(Messages.SmsHelp, body.GetProperty("message").GetString());
        var to = body.GetProperty("destinationAddresses");
        Assert.Equal(JsonValueKind.Array, to.ValueKind);
        Assert.Equal(masked, Assert.Single(to.EnumerateArray()).GetString());
    }

    [Fact]
    public async Task RepeatedRequestIdIsProcessedOnce()
    {
        await PostAsync("/sms/receive", Sms("tel:abc123", "hello", "req-dup"));
        await PostAsync("/sms/receive", Sms("tel:abc123", "hello", "req-dup"));
        await _factory.Applink.WaitForAsync(1);
        await Task.Delay(300);
        Assert.Single(_factory.Applink.Requests);
    }

    [Fact]
    public async Task CallbackForAnotherApplicationIsIgnored()
    {
        await PostAsync("/sms/receive", new { applicationId = "APP_OTHER", sourceAddress = "tel:abc", message = "hello", requestId = "r9", version = "1.0", encoding = "0" });
        await Task.Delay(300);
        Assert.Empty(_factory.Applink.Requests);
    }

    [Fact]
    public async Task UssdDialShowsScreen1WithTheSameSessionId()
    {
        await PostAsync("/ussd/receive", new
        {
            version = "1.0", applicationId = EkotaApiFactory.AppId, message = "*213*123*4821#", requestId = "u1",
            sessionId = "1330929317043", ussdOperation = "mo-init", sourceAddress = "tel:masked-xyz", encoding = "440",
        });

        var (path, body) = Assert.Single(await _factory.Applink.WaitForAsync(1));
        Assert.Equal("/ussd/send", path);
        Assert.Equal("1330929317043", body.GetProperty("sessionId").GetString());
        Assert.Equal("mt-cont", body.GetProperty("ussdOperation").GetString());
        Assert.Equal("tel:masked-xyz", body.GetProperty("destinationAddress").GetString());
        Assert.Equal("440", body.GetProperty("encoding").GetString());
        Assert.Equal("1.0", body.GetProperty("version").GetString());
        Assert.Equal(Messages.UssdScreen1("4821"), body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task UssdNoProblemEndsWithMtFin()
    {
        var session = new { sessionId = "s-2", sourceAddress = "tel:masked-abc" };
        await PostAsync("/ussd/receive", Ussd(session.sourceAddress, session.sessionId, "mo-init", "*213*123*4821#", "u2"));
        await _factory.Applink.WaitForAsync(1);
        await PostAsync("/ussd/receive", Ussd(session.sourceAddress, session.sessionId, "mo-cont", "1", "u3"));

        var requests = await _factory.Applink.WaitForAsync(2);
        Assert.Equal("mt-fin", requests[1].Body.GetProperty("ussdOperation").GetString());
        Assert.Equal(Messages.UssdThanks, requests[1].Body.GetProperty("message").GetString());
    }

    [Theory]
    [InlineData("8801711000000")]
    [InlineData("tel:8801711000000")]
    [InlineData("sim-01; drop")]
    [InlineData("")]
    public async Task SimulatorRefusesRealAddresses(string from)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/sim/sms", new { from, text = "hello" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_factory.Applink.Requests);
    }

    [Fact]
    public async Task SimulatorSmsRepliesThroughTheSimulatorNotApplink()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "ekota status 7Q2K" });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        var message = Assert.Single(json.GetProperty("messages").EnumerateArray());
        Assert.Equal("tel:sim-01", message.GetProperty("to").GetString());
        Assert.Equal("Simulator", message.GetProperty("transport").GetString());
        Assert.Equal(Messages.SmsHelp, message.GetProperty("message").GetString()); // unknown ref
        Assert.Empty(_factory.Applink.Requests);
    }

    private static object Sms(string from, string message, string requestId) => new
    {
        version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = from, message, requestId, encoding = "0",
    };

    private static object Ussd(string from, string sessionId, string op, string message, string requestId) => new
    {
        version = "1.0", applicationId = EkotaApiFactory.AppId, message, requestId, sessionId, ussdOperation = op,
        sourceAddress = from, encoding = "440",
    };

    private async Task PostAsync(string path, object body)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync(path, body);
        response.EnsureSuccessStatusCode();
    }
}
