using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ekota.Core.Contracts;
using Ekota.Core.Data;
using Ekota.Seal;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ekota.Seal.Tests;

/// <summary>
/// S4 leakage evidence: seal 4 reports (k = 5) into a real SQLite file through the API's own
/// EkotaDbContext and storage shape, then scan the raw file bytes for any plaintext.
/// </summary>
public class LeakageTests
{
    // Not one of the seeded demo factories (4821, 5307, 6150), so its presence anywhere in the file
    // could only come from a leaked payload.
    private const string Factory = "7394";
    private static readonly string[] Reporters = ["tel:sim-41", "tel:sim-42", "tel:sim-43", "tel:sim-44"];

    [Fact]
    public async Task SqliteFileBelowThresholdHoldsNoPlaintext()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ekota-leak-{Guid.NewGuid():N}.db");
        var refCodes = new List<string>();
        var shareTexts = new List<string>(); // tag, x, y: random-looking digits that may contain "7394" by chance
        try
        {
            var options = new DbContextOptionsBuilder<EkotaDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
            await using (var db = new EkotaDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var custodian = new CustodianCore(RandomNumberGenerator.GetBytes(32), threshold: 5);
                var day = new DateOnly(2026, 12, 12);
                var label = BucketLabel.For(Factory, IssueCode.Harassment, ScopeCode.Floor, day);
                var tag = custodian.Tag(label);
                db.Buckets.Add(new Bucket { Tag = tag, Threshold = 5, State = BucketState.Sealed });

                for (var i = 0; i < Reporters.Length; i++)
                {
                    var dk = SealCrypto.NewDataKey();
                    var share = custodian.Issue(label, Reporters[i], dk);
                    var refCode = $"Z{i}Q{i}";
                    refCodes.Add(refCode);
                    // Same fields as the API's SealedPayload.
                    var payload = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        FactoryCode = Factory, Issue = "Harassment", Scope = "Floor", LineNo = (int?)null,
                        RefCode = refCode, MaskedReplyTo = Reporters[i], Channel = "Sms", SubmittedDay = "2026-12-12",
                    });
                    var sealedBytes = SealCrypto.Encrypt(dk, payload);
                    CryptographicOperations.ZeroMemory(dk);

                    var row = new SealedReport
                    {
                        Tag = share.Tag, X = share.XText, Y = share.YText, WrappedDk = share.WrappedDataKey,
                        Nonce = sealedBytes[..12], Ciphertext = sealedBytes[12..], CreatedDay = day, Channel = Channel.Sms,
                    };
                    db.SealedReports.Add(row);
                    shareTexts.AddRange([share.Tag, share.XText, share.YText]);
                    (await db.Buckets.FindAsync(tag))!.Count++;
                    await db.SaveChangesAsync();
                }
                Assert.Equal(4, await db.SealedReports.CountAsync());
                Assert.Equal(BucketState.Sealed, (await db.Buckets.SingleAsync()).State);
            }
            SqliteConnection.ClearAllPools();

            var file = await File.ReadAllBytesAsync(path);
            // X and Y are ~157-digit decimals and the tag is hex: a 4-digit factory code can appear inside one
            // purely by chance, without any leak. Blank those values out before scanning for digit strings.
            foreach (var text in shareTexts) Blank(file, Encoding.UTF8.GetBytes(text));

            var needles = new List<string> { Factory, LabelFor(Factory), "Harassment", "\"FactoryCode\":", "MaskedReplyTo" };
            needles.AddRange(Reporters);
            needles.AddRange(refCodes);
            needles.AddRange(Reporters.Select(r => r["tel:".Length..]));
            foreach (var needle in needles)
            {
                Assert.True(file.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) < 0, $"SQLite file leaked \"{needle}\"");
                Assert.True(file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(needle)) < 0, $"SQLite file leaked UTF-16 \"{needle}\"");
            }

            // Sanity check that the scan can see text: the seeded demo factory names are in the file.
            Assert.True(file.AsSpan().IndexOf("Meghna Demo Knit"u8) >= 0);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }

        static void Blank(byte[] haystack, byte[] needle)
        {
            int at;
            while ((at = haystack.AsSpan().IndexOf(needle)) >= 0) haystack.AsSpan(at, needle.Length).Clear();
        }

        static string LabelFor(string factory) => $"{factory}|{(int)IssueCode.Harassment}|{(int)ScopeCode.Floor}|2026-12";
    }
}
