// OWNER: Teammate 1 (Seal workstream). The key custodian: a SEPARATE process that holds key K.
// It writes nothing to disk and must never log request bodies. Spec: docs/IMPLEMENTATION_PLAN.md, "Custodian operations".
// In memory it keeps only the issuance ledger (threat model L9): which shares it handed out per tag.

using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Ekota.Seal;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(); // request bodies are never logged; keep it that way

builder.Services.AddSingleton(sp => CustodianSettings.Load(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton(sp =>
{
    var s = sp.GetRequiredService<CustodianSettings>();
    return new CustodianCore(s.Key, s.Threshold);
});
builder.Services.AddSingleton<IssuanceLedger>();

var app = builder.Build();
app.Services.GetRequiredService<CustodianCore>(); // fail fast at startup on a missing or malformed key/token

// k is public configuration; the API can compare it with its own SEAL_THRESHOLD at startup.
app.MapGet("/health", (CustodianSettings cfg) => Results.Ok(new { status = "ok", service = "ekota-custodian", threshold = cfg.Threshold }));

// POST /seal/issue  {bucketLabel, reporterId, dataKey(base64)} -> {tag, x, y, wrappedDk(base64)}
// Header: X-Custodian-Token must equal CUSTODIAN_TOKEN. Key K = base64 CUSTODIAN_KEY (32 bytes).
app.MapPost("/seal/issue", (HttpContext http, IssueRequest? body, CustodianSettings cfg, CustodianCore core, IssuanceLedger ledger) =>
{
    if (!cfg.TokenMatches(http.Request.Headers[CustodianSettings.TokenHeader].ToString()))
    {
        return Results.Unauthorized();
    }

    if (body is null
        || string.IsNullOrEmpty(body.BucketLabel) || body.BucketLabel.Length > CustodianSettings.MaxFieldLength
        || string.IsNullOrEmpty(body.ReporterId) || body.ReporterId.Length > CustodianSettings.MaxFieldLength
        || string.IsNullOrEmpty(body.DataKey))
    {
        return Results.BadRequest(new { error = "bucketLabel, reporterId and dataKey are required" });
    }

    var dataKey = new byte[SealCrypto.KeyLength];
    try
    {
        if (!Convert.TryFromBase64String(body.DataKey, dataKey, out var written) || written != SealCrypto.KeyLength)
        {
            return Results.BadRequest(new { error = "dataKey must be 32 bytes, base64" });
        }

        var share = core.Issue(body.BucketLabel, body.ReporterId, dataKey);
        ledger.Record(share.Tag, share.X);
        return Results.Ok(new IssueResponse(share.Tag, share.XText, share.YText, Convert.ToBase64String(share.WrappedDataKey)));
    }
    finally
    {
        CryptographicOperations.ZeroMemory(dataKey);
    }
});

// GET /audit -> {since, buckets: [{tag, sharesIssued}]}: distinct shares issued per tag since this process started.
// Same token as /seal/issue. An auditor compares sharesIssued with the bucket's report count on the dashboard.
app.MapGet("/audit", (HttpContext http, CustodianSettings cfg, IssuanceLedger ledger) =>
    cfg.TokenMatches(http.Request.Headers[CustodianSettings.TokenHeader].ToString())
        ? Results.Ok(ledger.Snapshot())
        : Results.Unauthorized());

app.Run();

public sealed record IssueRequest(string? BucketLabel, string? ReporterId, string? DataKey);

public sealed record IssueResponse(string Tag, string X, string Y, string WrappedDk);

/// <summary>
/// The issuance ledger (threat model L9). The custodian cannot tell a real reporter from an invented one, so whoever
/// holds the token could ask for k shares under made-up reporter IDs and open a bucket early. Every share it issues is
/// recorded here, so that shows: a tag with more distinct shares issued than reports stored means someone minted
/// shares. It holds tags and share x values, which the API's database stores anyway; never a label or a reporter ID.
/// In memory only: it detects, it does not prevent, and it starts empty after a restart.
/// </summary>
public sealed class IssuanceLedger
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<BigInteger, byte>> _issued = new(StringComparer.Ordinal);

    public DateTimeOffset Since { get; } = DateTimeOffset.UtcNow;

    /// <summary>Records one issued share. The same reporter in the same bucket gets the same x, so it counts once.</summary>
    public void Record(string tag, BigInteger x) => _issued.GetOrAdd(tag, _ => new ConcurrentDictionary<BigInteger, byte>()).TryAdd(x, 0);

    public AuditView Snapshot() => new(
        Since,
        _issued.Select(kv => new AuditEntry(kv.Key, kv.Value.Count)).OrderBy(e => e.Tag, StringComparer.Ordinal).ToList());
}

public sealed record AuditView(DateTimeOffset Since, IReadOnlyList<AuditEntry> Buckets);

public sealed record AuditEntry(string Tag, int SharesIssued);

/// <summary>Custodian configuration from the environment. Never logged.</summary>
public sealed class CustodianSettings
{
    public const string TokenHeader = "X-Custodian-Token";
    public const int MaxFieldLength = 512;
    public const int MinThreshold = 2;
    public const int MaxThreshold = 50;

    private readonly byte[] _tokenHash;

    private CustodianSettings(byte[] key, string token, int threshold)
    {
        Key = key;
        Threshold = threshold;
        _tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }

    public byte[] Key { get; }

    public int Threshold { get; }

    public static CustodianSettings Load(IConfiguration config)
    {
        var keyText = config["CUSTODIAN_KEY"];
        if (string.IsNullOrWhiteSpace(keyText))
        {
            throw new InvalidOperationException("CUSTODIAN_KEY is not set (32 random bytes, base64). Run scripts/setup.ps1.");
        }
        var key = new byte[CustodianCore.KeyLength];
        if (!Convert.TryFromBase64String(keyText.Trim(), key, out var written) || written != CustodianCore.KeyLength)
        {
            throw new InvalidOperationException("CUSTODIAN_KEY must be exactly 32 bytes, base64-encoded.");
        }

        var token = config["CUSTODIAN_TOKEN"];
        if (string.IsNullOrWhiteSpace(token) || token == "change-me-random")
        {
            throw new InvalidOperationException("CUSTODIAN_TOKEN is not set to a random value. Run scripts/setup.ps1.");
        }

        var thresholdText = config["SEAL_THRESHOLD"];
        var threshold = 5;
        if (!string.IsNullOrWhiteSpace(thresholdText)
            && (!int.TryParse(thresholdText, out threshold) || threshold is < MinThreshold or > MaxThreshold))
        {
            throw new InvalidOperationException($"SEAL_THRESHOLD must be {MinThreshold} to {MaxThreshold}.");
        }

        return new CustodianSettings(key, token, threshold);
    }

    /// <summary>Constant-time compare (hashing first so the length is not leaked either).</summary>
    public bool TokenMatches(string? presented)
    {
        if (string.IsNullOrEmpty(presented)) return false;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(presented));
        return CryptographicOperations.FixedTimeEquals(hash, _tokenHash);
    }
}

/// <summary>Entry point marker for WebApplicationFactory in tests.</summary>
public partial class Program;
