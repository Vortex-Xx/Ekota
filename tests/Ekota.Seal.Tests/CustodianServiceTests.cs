using System.Net;
using System.Net.Http.Json;
using System.Numerics;
using System.Security.Cryptography;
using Ekota.Seal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Ekota.Seal.Tests;

/// <summary>Spins up the real custodian process in memory with a test key and token.</summary>
public sealed class CustodianFactory : WebApplicationFactory<Program>
{
    public const string Token = "test-token-0f3a9c";
    public const int Threshold = 5;
    public static readonly string Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("CUSTODIAN_KEY", Key);
        builder.UseSetting("CUSTODIAN_TOKEN", Token);
        builder.UseSetting("SEAL_THRESHOLD", Threshold.ToString());
    }
}

public class CustodianServiceTests(CustodianFactory factory) : IClassFixture<CustodianFactory>
{
    private const string Label = "4821|1|1|2026-12";

    [Fact]
    public async Task HealthIsOpen()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal(CustodianFactory.Threshold, body.GetProperty("threshold").GetInt32());
        Assert.DoesNotContain(CustodianFactory.Key, body.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-token")]
    [InlineData("test-token-0f3a9")]
    public async Task IssueRejectsMissingOrWrongToken(string? token)
    {
        var response = await Post(token, Label, "tel:sim-01", SealCrypto.NewDataKey());
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task IssueRejectsBadBodies()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(CustodianFactory.Token, "", "r", SealCrypto.NewDataKey())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(CustodianFactory.Token, Label, "", SealCrypto.NewDataKey())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(CustodianFactory.Token, Label, "r", new byte[16])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(CustodianFactory.Token, Label, "r", new byte[33])).StatusCode);

        var client = factory.CreateClient();
        using var notBase64 = new HttpRequestMessage(HttpMethod.Post, "/seal/issue")
        {
            Content = JsonContent.Create(new { bucketLabel = Label, reporterId = "r", dataKey = "%%%" }),
        };
        notBase64.Headers.Add("X-Custodian-Token", CustodianFactory.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(notBase64)).StatusCode);
    }

    [Fact]
    public async Task TagAndXAreDeterministicPerBucketAndReporter()
    {
        var a = await Issue(Label, "tel:sim-01", SealCrypto.NewDataKey());
        var b = await Issue(Label, "tel:sim-01", SealCrypto.NewDataKey());
        var c = await Issue(Label, "tel:sim-02", SealCrypto.NewDataKey());
        var d = await Issue("4821|3|1|2026-12", "tel:sim-01", SealCrypto.NewDataKey());

        Assert.Equal(a.Tag, b.Tag);
        Assert.Equal(a.X, b.X);
        Assert.Equal(a.Y, b.Y);
        Assert.Equal(64, a.Tag.Length); // hex HMAC-SHA256
        Assert.NotEqual(a.X, c.X);
        Assert.Equal(a.Tag, c.Tag);
        Assert.NotEqual(a.Tag, d.Tag);
        Assert.NotEqual(a.X, d.X);
        Assert.NotEqual(a.WrappedDk, b.WrappedDk); // fresh data key and nonce each time
    }

    [Fact]
    public async Task KIssuedSharesRebuildASecretThatUnwrapsEveryDataKey()
    {
        var label = "5307|2|2|2026-12";
        var keys = new List<byte[]>();
        var shares = new List<IssueResponse>();
        for (var i = 1; i <= CustodianFactory.Threshold + 2; i++)
        {
            var dk = SealCrypto.NewDataKey();
            keys.Add(dk);
            shares.Add(await Issue(label, $"tel:sim-{i:00}", dk));
        }

        var points = shares.Skip(2).Take(CustodianFactory.Threshold).Select(s => (BigInteger.Parse(s.X), BigInteger.Parse(s.Y))).ToList();
        var wrapKey = SealCrypto.DeriveWrapKey(Shamir.ReconstructAtZero(points));
        for (var i = 0; i < shares.Count; i++)
        {
            Assert.Equal(keys[i], SealCrypto.Decrypt(wrapKey, Convert.FromBase64String(shares[i].WrappedDk)));
        }

        // k - 1 shares do not.
        var tooFew = SealCrypto.DeriveWrapKey(Shamir.ReconstructAtZero(points.Take(CustodianFactory.Threshold - 1).ToList()));
        Assert.ThrowsAny<CryptographicException>(() => SealCrypto.Decrypt(tooFew, Convert.FromBase64String(shares[0].WrappedDk)));
    }

    [Fact]
    public async Task ResponseNeverContainsTheSecret()
    {
        var core = new CustodianCore(Convert.FromBase64String(CustodianFactory.Key), CustodianFactory.Threshold);
        var secret = PrimeField.Prf(Convert.FromBase64String(CustodianFactory.Key), $"coef|{Label}|0");
        var raw = await (await Post(CustodianFactory.Token, Label, "tel:sim-09", SealCrypto.NewDataKey())).Content.ReadAsStringAsync();

        Assert.DoesNotContain(secret.ToString(), raw);
        Assert.DoesNotContain(CustodianFactory.Key, raw);
        Assert.Contains(core.Tag(Label), raw); // same derivation as the shared CustodianCore
    }

    [Theory]
    [InlineData(null, CustodianFactory.Token)]
    [InlineData("AAAA", CustodianFactory.Token)]
    [InlineData("valid", null)]
    [InlineData("valid", "change-me-random")]
    public void StartupFailsOnBadKeyOrToken(string? key, string? token)
    {
        var settings = new Dictionary<string, string?>
        {
            ["CUSTODIAN_KEY"] = key == "valid" ? CustodianFactory.Key : key,
            ["CUSTODIAN_TOKEN"] = token,
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        Assert.Throws<InvalidOperationException>(() => CustodianSettings.Load(config));
    }

    private async Task<IssueResponse> Issue(string label, string reporter, byte[] dk)
    {
        var response = await Post(CustodianFactory.Token, label, reporter, dk);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<IssueResponse>())!;
    }

    private async Task<HttpResponseMessage> Post(string? token, string label, string reporter, byte[] dk)
    {
        var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/seal/issue")
        {
            Content = JsonContent.Create(new { bucketLabel = label, reporterId = reporter, dataKey = Convert.ToBase64String(dk) }),
        };
        if (token is not null) request.Headers.Add("X-Custodian-Token", token);
        return await client.SendAsync(request);
    }
}
