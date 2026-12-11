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
