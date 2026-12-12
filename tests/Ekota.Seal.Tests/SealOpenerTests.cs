using System.Security.Cryptography;
using System.Text;
using Ekota.Seal;

namespace Ekota.Seal.Tests;

public class SealOpenerTests
{
    private const string Label = "6150|3|3|2026-12";

    [Fact]
    public void OpensEveryRowOnceKDistinctSharesExist()
    {
        var (rows, payloads) = Seal(k: 5, reporters: 7);
        var opened = SealOpener.Open(rows, threshold: 5);
        Assert.Equal(payloads, opened.Select(Encoding.UTF8.GetString));
    }

    [Fact]
    public void RefusesBelowThreshold()
    {
        var (rows, _) = Seal(k: 5, reporters: 4);
        var ex = Assert.Throws<SealOpenException>(() => SealOpener.Open(rows, threshold: 5));
        Assert.Contains("4 distinct shares", ex.Message);
    }

    [Fact]
    public void DuplicateSharesDoNotCountTowardsK()
    {
        var (rows, _) = Seal(k: 5, reporters: 4);
        var padded = rows.Concat([rows[0], rows[1]]).ToList(); // 6 rows, still 4 distinct x
        Assert.Throws<SealOpenException>(() => SealOpener.Open(padded, threshold: 5));
    }

    [Fact]
    public void LyingAboutThresholdStillFails()
    {
        // The real polynomial has degree 4 (k = 5); claiming k = 4 rebuilds a wrong secret.
        var (rows, _) = Seal(k: 5, reporters: 4);
        var ex = Assert.Throws<SealOpenException>(() => SealOpener.Open(rows, threshold: 4));
        Assert.IsAssignableFrom<CryptographicException>(ex.InnerException);
    }

    [Fact]
    public void TamperedCiphertextOrShareIsReported()
    {
        var (rows, _) = Seal(k: 3, reporters: 3);
        var tamperedCt = rows.ToList();
        var ct = (byte[])rows[2].Ciphertext.Clone();
        ct[0] ^= 1;
        tamperedCt[2] = rows[2] with { Ciphertext = ct };
        Assert.Contains("Row 2", Assert.Throws<SealOpenException>(() => SealOpener.Open(tamperedCt, 3)).Message);

        var tamperedY = rows.ToList();
        tamperedY[0] = rows[0] with { Y = (System.Numerics.BigInteger.Parse(rows[0].Y) + 1).ToString() };
        Assert.Throws<SealOpenException>(() => SealOpener.Open(tamperedY, 3));

        var garbage = rows.ToList();
        garbage[1] = rows[1] with { X = "-5" };
        Assert.Throws<SealOpenException>(() => SealOpener.Open(garbage, 3));
    }

    private static (List<SealedRow> Rows, List<string> Payloads) Seal(int k, int reporters)
    {
        var custodian = new CustodianCore(RandomNumberGenerator.GetBytes(32), k);
        var rows = new List<SealedRow>();
        var payloads = new List<string>();
        for (var i = 1; i <= reporters; i++)
        {
            var dk = SealCrypto.NewDataKey();
            var share = custodian.Issue(Label, $"tel:sim-{i:00}", dk);
            var payload = $"{{\"ref\":\"R{i}\"}}";
            var sealedBytes = SealCrypto.Encrypt(dk, Encoding.UTF8.GetBytes(payload));
            rows.Add(new SealedRow(share.XText, share.YText, share.WrappedDataKey, sealedBytes[..12], sealedBytes[12..]));
            payloads.Add(payload);
        }
        return (rows, payloads);
    }
}
