using Ekota.Core.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ekota.Core.Data;

/// <summary>
/// SQLite store. Before a bucket opens it holds no plaintext factory, issue, scope or phone number:
/// sealed rows carry only the custodian tag, the share point and ciphertext.
/// </summary>
public sealed class EkotaDbContext(DbContextOptions<EkotaDbContext> options) : DbContext(options)
{
    public DbSet<Factory> Factories => Set<Factory>();
    public DbSet<SealedReport> SealedReports => Set<SealedReport>();
    public DbSet<Bucket> Buckets => Set<Bucket>();
    public DbSet<CaseRecord> Cases => Set<CaseRecord>();
    public DbSet<RefCodeRecord> RefCodes => Set<RefCodeRecord>();
    public DbSet<ConsentRecord> Consents => Set<ConsentRecord>();
    public DbSet<ReminderRun> ReminderRuns => Set<ReminderRun>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // SQLite cannot compare or order DateTimeOffset stored as text; store it as a sortable long.
        builder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Factory>(e =>
        {
            e.HasKey(f => f.Code);
            // Synthetic demo data only (AppQuest rule).
            e.HasData(
                new Factory { Code = "4821", Name = "Meghna Demo Knit", District = "Gazipur" },
                new Factory { Code = "5307", Name = "Padma Demo Apparel", District = "Savar" },
                new Factory { Code = "6150", Name = "Jamuna Demo Wear", District = "Narayanganj" });
        });

        model.Entity<SealedReport>(e =>
        {
            e.HasKey(r => r.Id);
            e.HasIndex(r => new { r.Tag, r.X }).IsUnique(); // same SIM, same bucket -> same x -> no-op
            e.HasIndex(r => r.Tag);
        });

        model.Entity<Bucket>(e => e.HasKey(b => b.Tag));

        model.Entity<CaseRecord>(e =>
        {
            e.ToTable("Cases");
            e.HasKey(c => c.Id);
            e.HasIndex(c => c.Tag).IsUnique();
        });

        model.Entity<RefCodeRecord>(e =>
        {
            e.ToTable("RefCodes");
            e.HasKey(r => r.RefCode);
        });

        model.Entity<ConsentRecord>(e =>
        {
            e.ToTable("Consents");
            e.HasKey(c => c.Id);
        });

        model.Entity<ReminderRun>(e =>
        {
            e.ToTable("ReminderRuns");
            e.HasKey(r => r.Month);
        });
    }

    /// <summary>
    /// Tables added after the first release. <c>EnsureCreated</c> builds a new database whole but never changes an
    /// existing one, so a database made before 13 Dec 2026 gets these here. Safe to run on every start.
    /// </summary>
    public void UpgradeSchema()
    {
        Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "Consents" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_Consents" PRIMARY KEY AUTOINCREMENT,
                "SubscriberHash" TEXT NOT NULL,
                "Action" TEXT NOT NULL,
                "Channel" TEXT NOT NULL,
                "Wording" TEXT NOT NULL,
                "Outcome" TEXT NOT NULL,
                "Day" TEXT NOT NULL
            );
            """);
        Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS "ReminderRuns" (
                "Month" TEXT NOT NULL CONSTRAINT "PK_ReminderRuns" PRIMARY KEY,
                "StartedAt" INTEGER NOT NULL,
                "BaseSize" INTEGER NULL,
                "SimulatorRecipients" INTEGER NOT NULL,
                "Outcome" TEXT NOT NULL
            );
            """);
    }
}

public sealed class Factory
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string District { get; set; } = "";
}

public sealed class SealedReport
{
    public long Id { get; set; }
    public string Tag { get; set; } = "";
    public string X { get; set; } = "";               // base-10 field element
    public string Y { get; set; } = "";               // base-10 field element
    public byte[] WrappedDk { get; set; } = [];       // AES-GCM(HKDF(s), dk), nonce || ct || tag
    public byte[] Nonce { get; set; } = [];           // payload nonce (12 bytes)
    public byte[] Ciphertext { get; set; } = [];      // payload ct || tag
    public DateOnly CreatedDay { get; set; }
    public Channel Channel { get; set; }
    public DateTimeOffset? OpenedAt { get; set; }     // set when the bucket opened and this reporter was notified
}

public sealed class Bucket
{
    public string Tag { get; set; } = "";
    public int Threshold { get; set; }
    public int Count { get; set; }
    public BucketState State { get; set; }
    public DateTimeOffset? OpenedAt { get; set; }
}

/// <summary>Written only when a bucket opens.</summary>
public sealed class CaseRecord
{
    public Guid Id { get; set; }
    public string Tag { get; set; } = "";
    public string FactoryCode { get; set; } = "";
    public IssueCode Issue { get; set; }
    public ScopeCode Scope { get; set; }
    public string Period { get; set; } = "";          // yyyy-MM
    public int ReportCount { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public string Status { get; set; } = "Open";

    public CaseView ToView() => new(Id, Tag, FactoryCode, Issue, Scope, Period, ReportCount, OpenedAt, Status);
}

/// <summary>Lets a worker check status by ref. Reveals nothing by itself.</summary>
public sealed class RefCodeRecord
{
    public string RefCode { get; set; } = "";
    public string Tag { get; set; } = "";
    public long SealedReportId { get; set; }
}

/// <summary>
/// One opt-in or opt-out for the monthly reminder, kept as the consent record Applink's rules require: who (as a
/// keyed hash, never the number), when (the day), through which channel, and the exact wording the worker was sent.
/// Ekota keeps no list of subscribers: Applink holds it, so a stolen database cannot show who uses Ekota.
/// </summary>
public sealed class ConsentRecord
{
    public long Id { get; set; }
    public string SubscriberHash { get; set; } = "";  // hex HMAC-SHA256(CONSENT_KEY, masked address)
    public string Action { get; set; } = "";          // "join" | "stop"
    public string Channel { get; set; } = "";         // "sms" | "simulator"
    public string Wording { get; set; } = "";         // the reply text the worker received
    public string Outcome { get; set; } = "";         // Applink subscriptionStatus, or the failure code
    public DateOnly Day { get; set; }
}

/// <summary>One monthly reminder broadcast. The row is written before sending, so a month is never sent twice.</summary>
public sealed class ReminderRun
{
    public string Month { get; set; } = "";           // yyyy-MM, Dhaka time
    public DateTimeOffset StartedAt { get; set; }
    public int? BaseSize { get; set; }                 // Applink subscriber count at send time, if known
    public int SimulatorRecipients { get; set; }
    public string Outcome { get; set; } = "";
}
