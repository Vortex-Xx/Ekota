using System.Collections.Concurrent;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ekota.Api.Services;
using Ekota.Applink;
using Ekota.Core.Contracts;
using Ekota.Seal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Ekota.Api.Tests;

/// <summary>The API in-process, with its own SQLite file, a fake custodian and a recording Applink stub.</summary>
public sealed class EkotaApiFactory : WebApplicationFactory<Program>
{
    public const string AppId = "APP_TEST01";

    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"ekota-test-{Guid.NewGuid():N}.db");
    public StubApplinkHandler Applink { get; } = new();

    /// <summary>The custodian behind ICustodianClient (set before the first CreateClient to change its k).</summary>
    public FakeCustodian Custodian { get; set; } = new(threshold: 5);

    /// <summary>Answers the custodian's <c>GET /health</c> for <see cref="CustodianThresholdCheck"/>; reports k = 5.</summary>
    public StubCustodianHealth CustodianHealth { get; } = new();

    /// <summary>Extra settings, applied before the host starts (set them before the first CreateClient).</summary>
    public Dictionary<string, string> Overrides { get; } = new();

    /// <summary>Every log line the API writes, formatted, with its structured values.</summary>
    public LogCapture Logs { get; } = new();

    /// <summary>Every SignalR event the API pushes (method name, payload).</summary>
    public LiveRecorder Live { get; } = new();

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
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IHubContext<LiveHub>>(Live);
            services.AddHttpClient<ApplinkClient>().ConfigurePrimaryHttpMessageHandler(() => Applink);
            services.RemoveAll<ICustodianClient>();
            services.AddSingleton<ICustodianClient>(Custodian);
            services.AddHttpClient(CustodianThresholdCheck.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => CustodianHealth);
            services.AddSingleton(new CustodianCheckOptions(RetryInterval: TimeSpan.FromMilliseconds(20)));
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

/// <summary>Answers every Applink call with S1000 (or the next <see cref="Scripted"/> body) and records the requests.</summary>
public sealed class StubApplinkHandler : HttpMessageHandler
{
    public const string Success = """{"statusCode":"S1000","statusDetail":"Success.","requestId":"101"}""";

    public ConcurrentQueue<(string Path, JsonElement Body)> Requests { get; } = new();

    /// <summary>Response bodies to answer with, in order; S1000 once empty.</summary>
    public ConcurrentQueue<string> Scripted { get; } = new();

    /// <summary>When set, the body for every call (after <see cref="Scripted"/> runs out).</summary>
    public string? Always { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var json = await request.Content!.ReadAsStringAsync(ct);
        Requests.Enqueue((request.RequestUri!.AbsolutePath, JsonDocument.Parse(json).RootElement.Clone()));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Scripted.TryDequeue(out var next) ? next : Always ?? Success, Encoding.UTF8, "application/json"),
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

/// <summary>Stands in for the custodian's <c>GET /health</c>: <c>{status, service, threshold}</c>.</summary>
public sealed class StubCustodianHealth : HttpMessageHandler
{
    private int _calls;

    /// <summary>The k to report; null leaves <c>threshold</c> out of the answer.</summary>
    public int? Threshold { get; set; } = 5;

    /// <summary>How many calls to answer with HTTP 503 first, as a custodian that is still starting.</summary>
    public int FailuresBeforeAnswer { get; set; }

    public int Calls => Volatile.Read(ref _calls);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var call = Interlocked.Increment(ref _calls);
        if (call <= FailuresBeforeAnswer) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var body = Threshold is { } k
            ? $$"""{"status":"ok","service":"ekota-custodian","threshold":{{k}}}"""
            : """{"status":"ok","service":"ekota-api"}""";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
    }

    protected override void Dispose(bool disposing) { } // shared across handler rotations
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

    /// <summary>While true, every call fails the way an unreachable custodian does.</summary>
    public bool Down { get; set; }

    public Task<SealIssueResult> IssueAsync(string bucketLabel, string reporterId, byte[] dataKey, CancellationToken ct = default)
    {
        if (Down) throw new HttpRequestException("No connection could be made (fake custodian is down)");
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

/// <summary>Collects every log entry: the formatted line plus each structured value, so a test can search both.</summary>
public sealed class LogCapture : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Lines);

    public void Dispose() { }

    private sealed class Logger(string category, ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var values = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}")) : "";
            lines.Enqueue($"{logLevel} {category}: {formatter(state, exception)} | {values} | {exception}");
        }
    }
}

/// <summary>Stands in for the SignalR hub context and records what the API pushes to every client.</summary>
public sealed class LiveRecorder : IHubContext<LiveHub>, IHubClients, IClientProxy
{
    public ConcurrentQueue<(string Method, object? Payload)> Events { get; } = new();

    IHubClients IHubContext<LiveHub>.Clients => this;
    IGroupManager IHubContext<LiveHub>.Groups => throw new NotSupportedException();

    public string[] Named(string method) => Events.Where(e => e.Method == method).Select(e => e.Method).ToArray();

    public IClientProxy All => this;
    public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => this;
    public IClientProxy Client(string connectionId) => this;
    public IClientProxy Clients(IReadOnlyList<string> connectionIds) => this;
    public IClientProxy Group(string groupName) => this;
    public IClientProxy Groups(IReadOnlyList<string> groupNames) => this;
    public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => this;
    public IClientProxy User(string userId) => this;
    public IClientProxy Users(IReadOnlyList<string> userIds) => this;

    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        Events.Enqueue((method, args.Length > 0 ? args[0] : null));
        return Task.CompletedTask;
    }
}
