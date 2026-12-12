using System.Security.Cryptography;
using System.Text.Json;
using Ekota.Core;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Ekota.Core.Intake;
using Ekota.Seal;
using Microsoft.EntityFrameworkCore;

namespace Ekota.Api.Services;

/// <summary>
/// API side of the seal (plan: "Seal engine specification / API side"). Holds neither key K nor any
/// bucket secret below the threshold: the custodian issues the share and the wrapped data key, and the
/// secret exists only transiently inside <see cref="TryOpenAsync"/> once k distinct shares are stored.
/// </summary>
public sealed class SealService(
    EkotaDbContext db,
    ICustodianClient custodian,
    IOutboundMessenger messenger,
    LiveFeed live,
    SealSettings settings,
    TimeProvider clock,
    ILogger<SealService> log) : ISealService
{
    public async Task<SealOutcome> SealAsync(ReportIntake report, CancellationToken ct = default)
    {
        var label = BucketLabel.For(report.FactoryCode, report.Issue, report.Scope, report.SubmittedDay);
        var dataKey = SealCrypto.NewDataKey();
        try
        {
            var issued = await custodian.IssueAsync(label, report.ReporterId, dataKey, ct);
            var bucket = await db.Buckets.FindAsync([issued.Tag], ct);

            // Same SIM, same bucket -> same x: a no-op that returns the original reference number.
            var existingId = await db.SealedReports
                .Where(r => r.Tag == issued.Tag && r.X == issued.X)
                .Select(r => (long?)r.Id)
                .FirstOrDefaultAsync(ct);
            if (existingId is { } id && bucket is not null)
            {
                var originalRef = await db.RefCodes.Where(r => r.SealedReportId == id).Select(r => r.RefCode).FirstAsync(ct);
                return new SealOutcome(issued.Tag, originalRef, bucket.Count, bucket.Threshold, WasDuplicate: true,
                    Opened: bucket.State == BucketState.Open);
            }

            var refCode = await NewRefCodeAsync(ct);
            var payload = new SealedPayload(report.FactoryCode, report.Issue, report.Scope, null, refCode,
                report.ReporterId, report.Channel, report.SubmittedDay.ToString("yyyy-MM-dd"));
            var plaintext = JsonSerializer.SerializeToUtf8Bytes(payload);
            byte[] sealedBytes;
            try
            {
                sealedBytes = SealCrypto.Encrypt(dataKey, plaintext); // nonce(12) || ct || tag(16)
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (bucket is null)
            {
                bucket = new Bucket { Tag = issued.Tag, Threshold = settings.Threshold, State = BucketState.Sealed };
                db.Buckets.Add(bucket);
            }
            bucket.Count++;

            var row = new SealedReport
            {
                Tag = issued.Tag,
                X = issued.X,
                Y = issued.Y,
                WrappedDk = issued.WrappedDataKey,
                Nonce = sealedBytes[..SealedPayload.NonceLength],
                Ciphertext = sealedBytes[SealedPayload.NonceLength..],
                CreatedDay = report.SubmittedDay,
                Channel = report.Channel,
            };
            db.SealedReports.Add(row);
            await db.SaveChangesAsync(ct);
            db.RefCodes.Add(new RefCodeRecord { RefCode = refCode, Tag = issued.Tag, SealedReportId = row.Id });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new SealOutcome(issued.Tag, refCode, bucket.Count, bucket.Threshold, WasDuplicate: false,
                Opened: bucket.Count >= bucket.Threshold);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    /// <summary>
    /// Opens every not-yet-opened report in the bucket once it holds k distinct shares, writes or updates
    /// the case, texts each newly opened reporter, and pushes <c>caseOpened</c>. Reports arriving after the
    /// unlock are opened by calling this again: they get their case-open SMS and a <c>bucketUpdated</c> with the new
    /// count, while <c>caseOpened</c> fires once per case. Returns null, and leaves the bucket sealed, when the
    /// bucket cannot be opened (fewer than k distinct shares, or a share or payload that fails authentication).
    /// </summary>
    public async Task<CaseView?> TryOpenAsync(string tag, CancellationToken ct = default)
    {
        var bucket = await db.Buckets.FindAsync([tag], ct);
        if (bucket is null || bucket.Count < bucket.Threshold) return null;

        var rows = await db.SealedReports.Where(r => r.Tag == tag).OrderBy(r => r.Id).ToListAsync(ct);
        var now = clock.GetUtcNow();

        // SealOpener (Ekota.Seal, review finding R4) rebuilds the secret from the first k distinct shares, refuses
        // fewer, zeroes every key, and opens every row. Rows opened by an earlier unlock come back too; their
        // plaintext is dropped unread, and only the new rows are used.
        IReadOnlyList<byte[]> plaintexts;
        try
        {
            plaintexts = SealOpener.Open(
                rows.Select(r => new SealedRow(r.X, r.Y, r.WrappedDk, r.Nonce, r.Ciphertext)).ToList(), bucket.Threshold);
        }
        catch (SealOpenException ex)
        {
            log.LogError("Bucket {Tag} holds {Count} reports (k={K}) but did not open: {Reason}",
                tag[..Math.Min(8, tag.Length)], rows.Count, bucket.Threshold, ex.Message);
            return null;
        }

        var opened = new List<SealedPayload>();
        try
        {
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i].OpenedAt is not null) continue;
                opened.Add(JsonSerializer.Deserialize<SealedPayload>(plaintexts[i])!);
                rows[i].OpenedAt = now;
            }
        }
        finally
        {
            foreach (var plaintext in plaintexts) CryptographicOperations.ZeroMemory(plaintext);
        }

        var record = await db.Cases.FirstOrDefaultAsync(c => c.Tag == tag, ct);
        var created = record is null;
        if (record is null)
        {
            if (opened.Count == 0) return null; // nothing to open and no case: cannot happen with k >= 1
            var first = opened[0];
            record = new CaseRecord
            {
                Id = Guid.NewGuid(),
                Tag = tag,
                FactoryCode = first.FactoryCode,
                Issue = first.Issue,
                Scope = first.Scope,
                Period = first.SubmittedDay[..7],
                OpenedAt = now,
                Status = "Open",
            };
            db.Cases.Add(record);
        }
        record.ReportCount = rows.Count;
        bucket.State = BucketState.Open;
        bucket.OpenedAt ??= now;
        await db.SaveChangesAsync(ct);

        var view = record.ToView();
        await live.BucketUpdatedAsync(new BucketView(bucket.Tag, bucket.Count, bucket.Threshold, bucket.State));
        if (created) await live.CaseOpenedAsync(view);

        foreach (var payload in opened)
        {
            try
            {
                await messenger.SendSmsAsync(payload.MaskedReplyTo, Messages.SmsCaseOpened(payload.RefCode), ct);
            }
            catch (Exception ex)
            {
                log.LogWarning("Case-open SMS failed for one reporter: {Error}", ex.GetType().Name);
            }
        }

        return view;
    }

    private async Task<string> NewRefCodeAsync(CancellationToken ct)
    {
        for (var i = 0; i < 20; i++)
        {
            var code = RefCodes.New();
            if (!await db.RefCodes.AnyAsync(r => r.RefCode == code, ct)) return code;
        }
        throw new InvalidOperationException("Could not allocate a unique reference number");
    }
}

/// <summary>The sealed payload. The reply address sits inside the ciphertext, so no one can message a
/// reporter before their bucket opens.</summary>
public sealed record SealedPayload(
    string FactoryCode,
    IssueCode Issue,
    ScopeCode Scope,
    int? LineNo,
    string RefCode,
    string MaskedReplyTo,
    Channel Channel,
    string SubmittedDay)
{
    public const int NonceLength = 12;
}

public sealed class SealSettings
{
    /// <summary>k. Must equal the custodian's threshold (both read SEAL_THRESHOLD).</summary>
    public int Threshold { get; init; } = 5;

    public const int MinThreshold = 2;
    public const int MaxThreshold = 50;
}
