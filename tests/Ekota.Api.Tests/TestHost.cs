using System.Collections.Concurrent;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ekota.Applink;
using Ekota.Core.Contracts;
using Ekota.Seal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ekota.Api.Tests;

/// <summary>The API in-process, with its own SQLite file, a fake custodian and a recording Applink stub.</summary>
public sealed class EkotaApiFactory : WebApplicationFactory<Program>
{
    public const string AppId = "APP_TEST01";

    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"ekota-test-{Guid.NewGuid():N}.db");
    public StubApplinkHandler Applink { get; } = new();
    public FakeCustodian Custodian { get; } = new(threshold: 5);

    /// <summary>Extra settings, applied before the host starts (set them before the first CreateClient).</summary>
    public Dictionary<string, string> Overrides { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("EKOTA_DB", $"Data Source={DbPath};Pooling=False");
        builder.UseSetting("APPLINK_MODE", "Mock");
        builder.UseSetting("APPLINK_APP_ID", AppId);
        builder.UseSetting("APPLINK_PASSWORD", "test-password");
        builder.UseSetting("APPLINK_BASE_URL", "http://applink.test");
        builder.UseSetting("SEAL_THRESHOLD", "5");
        foreach (var (key, value) in Overrides) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<ApplinkClient>().ConfigurePrimaryHttpMessageHandler(() => Applink);
            services.RemoveAll<ICustodianClient>();
            services.AddSingleton<ICustodianClient>(Custodian);
        });
    }

    /// <summary>Every byte SQLite has written for this test's database (main file, WAL, journal).</summary>
    public byte[] ReadDatabaseFiles()
    {
        var all = new List<byte>();
        foreach (var path in new[] { DbPath, DbPath + "-wal", DbPath + "-journal" }.Where(File.Exists))
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var ms = new MemoryStream();
            fs.CopyTo(ms);
            all.AddRange(ms.ToArray());
        }
        return all.ToArray();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        foreach (var path in new[] { DbPath, DbPath + "-wal", DbPath + "-shm", DbPath + "-journal" })
        {
            try { File.Delete(path); } catch (IOException) { }
        }
    }
}

/// <summary>Answers every Applink call with S1000 and records the request bodies.</summary>
public sealed class StubApplinkHandler : HttpMessageHandler
{
    public ConcurrentQueue<(string Path, JsonElement Body)> Requests { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var json = await request.Content!.ReadAsStringAsync(ct);
        Requests.Enqueue((request.RequestUri!.AbsolutePath, JsonDocument.Parse(json).RootElement.Clone()));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"statusCode":"S1000","statusDetail":"Success.","requestId":"101"}""", Encoding.UTF8, "application/json"),
        };
    }

    protected override void Dispose(bool disposing) { } // shared across handler rotations

    public async Task<(string Path, JsonElement Body)[]> WaitForAsync(int count, int timeoutMs = 5000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (Requests.Count < count && DateTime.UtcNow < until) await Task.Delay(20);
        return Requests.ToArray();
    }
}

/// <summary>
/// Test double for the key custodian, following the seal spec: tag = HMAC(K, "tag|" + b),
/// a_i = PRF(K, "coef|" + b + "|" + i), x = PRF(K, "x|" + b + "|" + r), y = f(x), wrappedDk = AES-GCM(HKDF(a_0), dk).
/// Uses SealCrypto for the wrap, so it needs the Seal primitives (feat/seal).
/// </summary>
public sealed class FakeCustodian(int threshold) : ICustodianClient
{
    private static readonly BigInteger P = BigInteger.Pow(2, 521) - 1;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    public Task<SealIssueResult> IssueAsync(string bucketLabel, string reporterId, byte[] dataKey, CancellationToken ct = default)
    {
        var tag = Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes("tag|" + bucketLabel))).ToLowerInvariant();
        var coefficients = Enumerable.Range(0, threshold).Select(i => Prf($"coef|{bucketLabel}|{i}")).ToArray();
        var x = Prf($"x|{bucketLabel}|{reporterId}");
        if (x.IsZero) x = BigInteger.One;
        var y = BigInteger.Zero;
        for (var i = coefficients.Length - 1; i >= 0; i--) y = (y * x + coefficients[i]) % P;
        var wrapped = SealCrypto.Encrypt(SealCrypto.DeriveWrapKey(coefficients[0]), dataKey);
        return Task.FromResult(new SealIssueResult(tag, x.ToString(), y.ToString(), wrapped));
    }

    private BigInteger Prf(string message)
    {
        var output = new List<byte>();
        for (byte counter = 1; output.Count < 66; counter++)
        {
            output.AddRange(HMACSHA256.HashData(_key, (byte[])[counter, .. Encoding.UTF8.GetBytes(message)]));
        }
        return new BigInteger(output.Take(66).ToArray(), isUnsigned: true, isBigEndian: true) % P;
    }
}

/// <summary>Skips until the Seal workstream's primitives exist, then runs automatically.</summary>
public sealed class RequiresSealFactAttribute : FactAttribute
{
    public RequiresSealFactAttribute()
    {
        if (!SealAvailable()) Skip = "Needs the Ekota.Seal primitives (feat/seal); runs automatically once they exist";
    }

    private static bool SealAvailable()
    {
        try
        {
            var key = SealCrypto.NewDataKey();
            SealCrypto.Decrypt(key, SealCrypto.Encrypt(key, [1, 2, 3]));
            SealCrypto.DeriveWrapKey(BigInteger.One);
            Shamir.ReconstructAtZero([(BigInteger.One, BigInteger.One)]);
            return true;
        }
        catch (NotImplementedException)
        {
            return false;
        }
    }
}
