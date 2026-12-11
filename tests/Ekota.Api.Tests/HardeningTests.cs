using System.Net;
using System.Net.Http.Json;
using Ekota.Api.Services;

namespace Ekota.Api.Tests;

/// <summary>What the public URL (Render -> tunnel -> laptop) must and must not allow.</summary>
public class HardeningTests
{
    [Theory]
    [InlineData("X-Forwarded-For", "203.0.113.7")]   // Caddy, ngrok, cloudflared
    [InlineData("CF-Connecting-IP", "203.0.113.7")]  // cloudflared
    [InlineData("X-Forwarded-Host", "ekota-api.onrender.com")]
    public async Task SimulatorAndResetRefuseTunnelledRequests(string header, string value)
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(header, value);

        var sim = await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "hello" });
        var reset = await client.PostAsync("/api/demo/reset", null);

        Assert.Equal(HttpStatusCode.Forbidden, sim.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reset.StatusCode);
    }

    [Fact]
    public async Task PublicSimulatorCanBeOptedIntoButResetStaysLocal()
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["EKOTA_PUBLIC_SIM"] = "true";
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "203.0.113.7");

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "hello" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/demo/reset", null)).StatusCode);
    }

    [Fact]
    public async Task LocalRequestsStillWork()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "hello" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/demo/reset", null)).StatusCode);
    }

    [Fact]
    public async Task CallbacksWithoutTheKeyAreAcknowledgedButIgnored()
    {
        using var factory = new EkotaApiFactory();
        factory.Overrides["APPLINK_CALLBACK_KEY"] = "s3cret-key";
        var client = factory.CreateClient();
        object Body(string requestId) => new
        {
            version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = "tel:abc", message = "hello", requestId, encoding = "0",
        };

        foreach (var url in new[] { "/sms/receive", "/sms/receive?key=wrong", "/sms/receive?key=s3cret-ke" })
        {
            var response = await client.PostAsJsonAsync(url, Body(url));
            Assert.Equal("S1000", (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("statusCode").GetString());
        }
        await Task.Delay(300);
        Assert.Empty(factory.Applink.Requests);

        await client.PostAsJsonAsync("/sms/receive?key=s3cret-key", Body("ok"));
        Assert.Single(await factory.Applink.WaitForAsync(1));
    }

    [Fact]
    public async Task ForgedFloodFromOneSenderGetsAtMostFiveReplies()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        for (var i = 0; i < 8; i++)
        {
            await client.PostAsJsonAsync("/sms/receive", new
            {
                version = "1.0", applicationId = EkotaApiFactory.AppId, sourceAddress = "tel:victim", message = "x", requestId = $"f{i}", encoding = "0",
            });
        }
        await factory.Applink.WaitForAsync(ReplyLimiter.PerSender);
        await Task.Delay(400);
        Assert.Equal(ReplyLimiter.PerSender, factory.Applink.Requests.Count);
    }

    [Fact]
    public void ReplyLimiterWindowSlides()
    {
        var clock = new ManualClock();
        var limiter = new ReplyLimiter(clock);
        for (var i = 0; i < ReplyLimiter.PerSender; i++) Assert.True(limiter.Allow("tel:a"));
        Assert.False(limiter.Allow("tel:a"));
        Assert.True(limiter.Allow("tel:b")); // per sender

        clock.Advance(ReplyLimiter.Window + TimeSpan.FromSeconds(1));
        Assert.True(limiter.Allow("tel:a"));
    }

    [Fact]
    public void ReplyLimiterHasAGlobalCap()
    {
        var limiter = new ReplyLimiter(new ManualClock());
        var allowed = Enumerable.Range(0, ReplyLimiter.GlobalPerMinute + 10).Count(i => limiter.Allow($"tel:{i}"));
        Assert.Equal(ReplyLimiter.GlobalPerMinute, allowed);
    }

    [Fact]
    public async Task EveryResponseCarriesServerTiming()
    {
        using var factory = new EkotaApiFactory();
        var response = await factory.CreateClient().GetAsync("/health");
        var timing = Assert.Single(response.Headers.GetValues("Server-Timing"));
        Assert.Matches(@"^app;dur=\d+\.\d$", timing);
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
