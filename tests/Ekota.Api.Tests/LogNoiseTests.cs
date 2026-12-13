using System.Net;
using System.Net.Http.Json;

namespace Ekota.Api.Tests;

/// <summary>
/// The dashboard is served by the API itself, and in development Vite proxies /api and /hubs, so the browser never
/// makes a cross-origin call: the API needs no CORS. During a live session the log must show Ekota's own lines, not
/// two framework lines per request.
/// </summary>
public class LogNoiseTests
{
    [Fact]
    public async Task DashboardRequestsLogNoFrameworkChatter()
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "http://localhost:5080"); // what a browser sends on the page's own POSTs

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/sim/sms", new { from = "sim-01", text = "ekota 4821 1 1" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/buckets")).StatusCode);

        Assert.DoesNotContain(factory.Logs.Lines, l => l.Contains("Microsoft.AspNetCore.Cors"));
        Assert.DoesNotContain(factory.Logs.Lines, l => l.StartsWith("Information Microsoft.AspNetCore.Http.Result"));
        Assert.DoesNotContain(factory.Logs.Lines, l => l.StartsWith("Information Microsoft.AspNetCore.StaticFiles"));
    }

    [Theory]
    [InlineData("http://localhost:5173")]
    [InlineData("https://evil.example")]
    public async Task NoOtherOriginIsAllowedToReadTheApi(string origin)
    {
        using var factory = new EkotaApiFactory();
        var client = factory.CreateClient();

        var get = new HttpRequestMessage(HttpMethod.Get, "/api/cases");
        get.Headers.Add("Origin", origin);
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/sim/sms");
        preflight.Headers.Add("Origin", origin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");

        Assert.False((await client.SendAsync(get)).Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False((await client.SendAsync(preflight)).Headers.Contains("Access-Control-Allow-Origin"));
    }
}
