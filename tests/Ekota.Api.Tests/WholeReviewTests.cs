using System.Net.Http.Json;
using System.Text.Json;
using Ekota.Api.Services;
using Ekota.Core;
using Ekota.Core.Intake;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Ekota.Api.Tests;

/// <summary>Regression tests for the issues found in the 14 Dec whole-codebase review.</summary>
public class WholeReviewTests
{
    private static readonly Func<string, bool> DemoFactories = code => code is "4821" or "5307" or "6150";

    [Fact]
    public void UssdAsksAgainForAFactoryCodeNotInTheRegistry()
    {
        var dialled = Assert.IsType<UssdContinue>(UssdFlow.Start("*213*123*9999#", DemoFactories));
        Assert.Equal(Messages.InvalidPrefix + Messages.UssdAskFactory, dialled.Screen);
        Assert.Equal(UssdStage.AskFactory, dialled.Session.Stage);

        var typed = Assert.IsType<UssdContinue>(UssdFlow.Next(dialled.Session, "9999", DemoFactories));
        Assert.Equal(Messages.InvalidPrefix + Messages.UssdAskFactory, typed.Screen);

        var corrected = Assert.IsType<UssdContinue>(UssdFlow.Next(typed.Session, "4821", DemoFactories));
        Assert.Equal(Messages.UssdScreen1("4821"), corrected.Screen);
    }

    [Fact]
    public async Task AnUnknownFactoryGetsHelpAndSealsNothing()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();

        var sms = await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "ekota 9999 1 1" });
        Assert.Equal(Messages.SmsHelp, LastMessage(await sms.Content.ReadFromJsonAsync<JsonElement>()));

        var ussd = await client.PostAsJsonAsync("/api/sim/ussd", new { phone = "sim-02", sessionId = "s-unknown", input = "*213*123*9999#", op = "mo-init" });
        Assert.Equal(Messages.InvalidPrefix + Messages.UssdAskFactory, LastMessage(await ussd.Content.ReadFromJsonAsync<JsonElement>()));

        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/buckets")).EnumerateArray());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/api/db/sealed")).EnumerateArray());

        // A registered factory still seals.
        var ok = await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "ekota 5307 1 1" });
        Assert.StartsWith("Ekota: Sealed.", LastMessage(await ok.Content.ReadFromJsonAsync<JsonElement>()));
    }

    [Fact]
    public void ConsentHashTreatsTheAddressAsOpaque()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["CONSENT_KEY"] = Convert.ToBase64String(new byte[32]) })
            .Build();
        var hasher = new ConsentHasher(config, NullLogger<ConsentHasher>.Instance);

        Assert.NotEqual(hasher.Hash("tel:AbC123"), hasher.Hash("tel:abc123")); // masked IDs may differ only in case
        Assert.Equal(hasher.Hash("tel:AbC123"), hasher.Hash(" tel:AbC123 "));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("a-callback-key", false)]
    public async Task LiveModeWarnsWithoutACallbackKey(string? callbackKey, bool warns)
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["APPLINK_MODE"] = "Live";
        factory.Overrides["APPLINK_SMS_SEND_URL"] = "http://applink.test/sms/send";
        if (callbackKey is not null) factory.Overrides["APPLINK_CALLBACK_KEY"] = callbackKey;
        await factory.CreateClient().GetAsync("/health");

        Assert.Equal(warns, factory.Logs.Lines.Any(l => l.Contains("APPLINK_CALLBACK_KEY is not set")));
        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("a-callback-key"));
    }

    private static string LastMessage(JsonElement response) =>
        response.GetProperty("messages").EnumerateArray().Last().GetProperty("message").GetString()!;
}
