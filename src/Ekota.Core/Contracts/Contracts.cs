// FROZEN CONTRACTS — shared by all three workstreams (API, Seal, Web).
// Change only by team agreement; see docs/IMPLEMENTATION_PLAN.md, "Contracts frozen tonight".

namespace Ekota.Core.Contracts;

/// <summary>Issue codes, used identically in SMS, USSD and the dashboard.</summary>
public enum IssueCode
{
    PayOvertime = 1,
    Harassment = 2,
    Safety = 3,
    LeaveOther = 4,
}

/// <summary>Scope codes: where the problem is.</summary>
public enum ScopeCode
{
    Line = 1,
    Floor = 2,
    Factory = 3,
}

public enum Channel
{
    Sms,
    Ussd,
}

/// <summary>A complaint as parsed from SMS or USSD, before sealing. Never persisted in this form.</summary>
public sealed record ReportIntake(
    string FactoryCode,
    IssueCode Issue,
    ScopeCode Scope,
    string ReporterId,      // masked subscriber id from Applink, or "tel:sim-NN" from the simulator. Opaque.
    Channel Channel,
    DateOnly SubmittedDay);

/// <summary>What the custodian returns for one report. See Seal spec.</summary>
public sealed record SealIssueResult(
    string Tag,             // hex HMAC of the bucket label
    string X,               // base-10 field element
    string Y,               // base-10 field element
    byte[] WrappedDataKey); // nonce || ciphertext || tag (AES-GCM under HKDF(secret))

/// <summary>Outcome of sealing one report.</summary>
public sealed record SealOutcome(
    string Tag,
    string RefCode,
    int Count,
    int Threshold,
    bool WasDuplicate,
    bool Opened);

/// <summary>The custodian, a separate process that holds key K. The API never holds K.</summary>
public interface ICustodianClient
{
    Task<SealIssueResult> IssueAsync(string bucketLabel, string reporterId, byte[] dataKey, CancellationToken ct = default);
}

/// <summary>Seals reports and opens buckets that reach the threshold.</summary>
public interface ISealService
{
    Task<SealOutcome> SealAsync(ReportIntake report, CancellationToken ct = default);

    /// <summary>Opens the bucket if it has at least k distinct shares. Returns null while still sealed.</summary>
    Task<CaseView?> TryOpenAsync(string tag, CancellationToken ct = default);
}

/// <summary>Sends SMS / USSD screens. Routes "tel:sim-*" to the simulator, everything else to Applink.</summary>
public interface IOutboundMessenger
{
    Task SendSmsAsync(string to, string message, CancellationToken ct = default);

    Task SendUssdAsync(string to, string sessionId, string message, bool final, CancellationToken ct = default);
}

// ---------- DTOs for the dashboard API and SignalR (camelCase JSON) ----------

public enum BucketState
{
    Sealed,
    Open,
}

public sealed record BucketView(string Tag, int Count, int Threshold, BucketState State);

public sealed record CaseView(
    Guid Id,
    string Tag,
    string FactoryCode,
    IssueCode Issue,
    ScopeCode Scope,
    string Period,          // yyyy-MM
    int ReportCount,
    DateTimeOffset OpenedAt,
    string Status);

public sealed record OutboundView(
    Guid Id,
    string To,
    string Message,
    string Transport,       // "Applink" | "Simulator"
    string Kind,            // "sms" | "ussd"
    bool Final,             // USSD only: mt-fin
    DateTimeOffset CreatedAt);

/// <summary>SignalR hub contract. Hub path: /hubs/live.</summary>
public static class LiveEvents
{
    public const string HubPath = "/hubs/live";
    public const string BucketUpdated = "bucketUpdated"; // payload: BucketView
    public const string CaseOpened = "caseOpened";       // payload: CaseView
    public const string Outbound = "outbound";           // payload: OutboundView
}

/// <summary>Bucket label format, shared by API and custodian. b = "{factory}|{issue}|{scope}|{yyyy-MM}".</summary>
public static class BucketLabel
{
    public static string For(string factoryCode, IssueCode issue, ScopeCode scope, DateOnly day) =>
        $"{factoryCode}|{(int)issue}|{(int)scope}|{day:yyyy-MM}";
}
