using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Ekota.Seal;
using Xunit.Abstractions;

namespace Ekota.Seal.Tests;

/// <summary>Runs only when the env var is set, so normal test runs stay fast.</summary>
public sealed class BenchmarkFactAttribute : FactAttribute
{
    public BenchmarkFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("EKOTA_BENCH") != "1") Skip = "Set EKOTA_BENCH=1 to run benchmarks";
    }
}

/// <summary>
/// S4 performance evidence (Stopwatch, 1,000 runs). Run:
/// <c>$env:EKOTA_BENCH=1; dotnet test tests/Ekota.Seal.Tests -c Release --filter Benchmarks --logger "console;verbosity=detailed"</c>
/// </summary>
public class Benchmarks(ITestOutputHelper output, CustodianFactory factory) : IClassFixture<CustodianFactory>
{
    private const int Runs = 1000;

    [BenchmarkFact]
    public void CustodianIssueInProcess()
    {
        foreach (var k in new[] { 5, 10 })
        {
            var core = new CustodianCore(RandomNumberGenerator.GetBytes(32), k);
            var dk = SealCrypto.NewDataKey();
            Report($"CustodianCore.Issue k={k}", i => core.Issue("4821|1|1|2026-12", $"tel:sim-{i}", dk));
        }
    }

    [BenchmarkFact]
    public async Task CustodianIssueOverHttp()
    {
        var client = factory.CreateClient();
        var body = new { bucketLabel = "4821|1|1|2026-12", reporterId = "tel:sim-01", dataKey = Convert.ToBase64String(SealCrypto.NewDataKey()) };
        async Task Call()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/seal/issue") { Content = JsonContent.Create(body) };
            request.Headers.Add("X-Custodian-Token", CustodianFactory.Token);
            (await client.SendAsync(request)).EnsureSuccessStatusCode();
        }

        for (var i = 0; i < 50; i++) await Call(); // warm-up
        var samples = new double[Runs];
        for (var i = 0; i < Runs; i++)
        {
            var sw = Stopwatch.StartNew();
            await Call();
            samples[i] = sw.Elapsed.TotalMilliseconds;
        }
        Print($"POST /seal/issue (in-memory host, k={CustodianFactory.Threshold})", samples);
    }

    [BenchmarkFact]
    public void SealOpenerOpen()
    {
        foreach (var k in new[] { 5, 10 })
        {
            var core = new CustodianCore(RandomNumberGenerator.GetBytes(32), k);
            var rows = Enumerable.Range(0, k).Select(i =>
            {
                var dk = SealCrypto.NewDataKey();
                var share = core.Issue("4821|1|1|2026-12", $"tel:sim-{i}", dk);
                var sealedBytes = SealCrypto.Encrypt(dk, Encoding.UTF8.GetBytes("{\"factoryCode\":\"4821\",\"issue\":1}"));
                return new SealedRow(share.XText, share.YText, share.WrappedDataKey, sealedBytes[..12], sealedBytes[12..]);
            }).ToList();
            Report($"SealOpener.Open k={k} ({k} rows)", _ => SealOpener.Open(rows, k));
        }
    }

    private void Report(string name, Action<int> action)
    {
        for (var i = 0; i < 50; i++) action(i); // warm-up
        var samples = new double[Runs];
        for (var i = 0; i < Runs; i++)
        {
            var sw = Stopwatch.StartNew();
            action(i);
            samples[i] = sw.Elapsed.TotalMilliseconds;
        }
        Print(name, samples);
    }

    private void Print(string name, double[] samples)
    {
        Array.Sort(samples);
        output.WriteLine($"| {name} | {samples.Average():F3} | {samples[Runs / 2]:F3} | {samples[(int)(Runs * 0.95)]:F3} |");
    }
}
