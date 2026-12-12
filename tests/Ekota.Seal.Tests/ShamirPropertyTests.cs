using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Ekota.Seal;

namespace Ekota.Seal.Tests;

/// <summary>Properties 1-6 from the Seal spec, with randomized k (3..7) and n (k..3k).</summary>
public class ShamirPropertyTests
{
    private const int Rounds = 20;
    private static readonly Random Rng = new(20261212);

    [Fact]
    public void FieldPrimeIsMersenne521() =>
        Assert.Equal(BigInteger.Pow(2, 521) - 1, PrimeField.P);

    // Property 1: any k of n shares rebuild s.
    [Fact]
    public void AnyKSharesReconstruct()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var k = Rng.Next(3, 8);
            var n = Rng.Next(k, 3 * k + 1);
            var (custodian, label) = NewBucket(k);
            var dk = SealCrypto.NewDataKey();
            var shares = Enumerable.Range(0, n).Select(i => custodian.Issue(label, $"tel:sim-{i:00}", dk)).ToList();

            var subset = shares.OrderBy(_ => Rng.Next()).Take(k).ToList();
            var secret = Shamir.ReconstructAtZero(subset.Select(s => (s.X, s.Y)).ToList());
            var wrapKey = SealCrypto.DeriveWrapKey(secret);

            foreach (var share in shares)
            {
                Assert.Equal(dk, SealCrypto.Decrypt(wrapKey, share.WrappedDataKey));
            }
        }
    }

    // Property 2: k - 1 shares give the wrong s, so unwrapping fails with an authentication-tag error.
    [Fact]
    public void KMinusOneSharesFail()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var k = Rng.Next(3, 8);
            var n = Rng.Next(k, 3 * k + 1);
            var (custodian, label) = NewBucket(k);
            var shares = Enumerable.Range(0, n).Select(i => custodian.Issue(label, $"r{i}", SealCrypto.NewDataKey())).ToList();

            var subset = shares.OrderBy(_ => Rng.Next()).Take(k - 1).ToList();
            var wrongKey = SealCrypto.DeriveWrapKey(Shamir.ReconstructAtZero(subset.Select(s => (s.X, s.Y)).ToList()));

            Assert.ThrowsAny<CryptographicException>(() => SealCrypto.Decrypt(wrongKey, shares[0].WrappedDataKey));
        }
    }

    // Property 3: a second report from the same reporter in the same bucket gets the same (tag, x),
    // so the unique index on (Tag, X) keeps the count unchanged.
    [Fact]
    public void DuplicateReporterIsIgnored()
    {
        var (custodian, label) = NewBucket(5);
        var stored = new HashSet<(string Tag, BigInteger X)>();

        foreach (var reporter in new[] { "tel:sim-01", "tel:sim-02", "tel:sim-01", "tel:sim-01", "tel:sim-03" })
        {
            var share = custodian.Issue(label, reporter, SealCrypto.NewDataKey());
            stored.Add((share.Tag, share.X));
        }

        Assert.Equal(3, stored.Count);
        var first = custodian.Issue(label, "tel:sim-01", SealCrypto.NewDataKey());
        var again = custodian.Issue(label, "tel:sim-01", SealCrypto.NewDataKey());
        Assert.Equal(first.Y, again.Y);
    }

    // Property 4: the same reporter in two buckets gets unrelated x values and different tags.
    [Fact]
    public void ReporterXIsBucketSpecific()
    {
        var custodian = new CustodianCore(RandomNumberGenerator.GetBytes(32), 5);
        var payOt = custodian.Issue("4821|1|1|2026-12", "tel:sim-01", SealCrypto.NewDataKey());
        var safety = custodian.Issue("4821|3|1|2026-12", "tel:sim-01", SealCrypto.NewDataKey());
        var nextMonth = custodian.Issue("4821|1|1|2027-01", "tel:sim-01", SealCrypto.NewDataKey());

        Assert.NotEqual(payOt.X, safety.X);
        Assert.NotEqual(payOt.X, nextMonth.X);
        Assert.NotEqual(payOt.Tag, safety.Tag);
        Assert.NotEqual(payOt.Tag, nextMonth.Tag);

        // A different key K gives unrelated tags and x for the same inputs.
        var other = new CustodianCore(RandomNumberGenerator.GetBytes(32), 5);
        Assert.NotEqual(payOt.Tag, other.Tag("4821|1|1|2026-12"));
        Assert.NotEqual(payOt.X, other.X("4821|1|1|2026-12", "tel:sim-01"));
    }

    // Property 5: a dump of the stored shape below threshold holds no seeded plaintext marker.
    [Fact]
    public void NoPlaintextBelowThreshold()
    {
        const string marker = "EKOTA-MARKER-7Q2K";
        const string factory = "4821";
        var label = $"{factory}|1|1|2026-12";
        var custodian = new CustodianCore(RandomNumberGenerator.GetBytes(32), 5);

        var dump = new MemoryStream();
        for (var i = 1; i <= 4; i++)
        {
            var reporter = $"tel:sim-0{i}";
            var dk = SealCrypto.NewDataKey();
            var share = custodian.Issue(label, reporter, dk);
            var payload = Encoding.UTF8.GetBytes($"{{\"factory\":\"{factory}\",\"issue\":\"Pay/OT\",\"reply\":\"{reporter}\",\"note\":\"{marker}\"}}");
            var sealedBytes = SealCrypto.Encrypt(dk, payload);

            // Same columns as SealedReports: Tag, X, Y, WrappedDk, Nonce, Ciphertext, plus a hex view as /api/db/sealed shows.
            foreach (var column in new[]
            {
                Encoding.UTF8.GetBytes(share.Tag), Encoding.UTF8.GetBytes(share.XText), Encoding.UTF8.GetBytes(share.YText),
                share.WrappedDataKey, sealedBytes, Encoding.UTF8.GetBytes(Convert.ToHexString(sealedBytes)),
            })
            {
                dump.Write(column);
            }
        }

        var bytes = dump.ToArray();
        foreach (var needle in new[] { marker, $"\"factory\":\"{factory}\"", "Pay/OT", "sim-01", "sim-04", label })
        {
            Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(needle)), $"Dump leaked \"{needle}\"");
        }
        // The factory code is searched as a payload fragment, not bare: X and Y are ~157-digit random
        // decimals (and the tag and ciphertext hex) that can contain "4821" by chance without leaking anything.
    }

    // Property 6: changing any single byte of a sealed payload makes decryption fail.
    [Fact]
    public void TamperedCiphertextFails()
    {
        var key = SealCrypto.NewDataKey();
        var plaintext = Encoding.UTF8.GetBytes("{\"factory\":\"4821\",\"issue\":1,\"scope\":1}");
        var sealedBytes = SealCrypto.Encrypt(key, plaintext);
        Assert.Equal(plaintext, SealCrypto.Decrypt(key, sealedBytes));

        for (var i = 0; i < sealedBytes.Length; i++) // nonce, ciphertext and tag bytes alike
        {
            var tampered = (byte[])sealedBytes.Clone();
            tampered[i] ^= (byte)(1 << Rng.Next(8));
            Assert.ThrowsAny<CryptographicException>(() => SealCrypto.Decrypt(key, tampered));
        }
    }

    private static (CustodianCore Custodian, string Label) NewBucket(int k) =>
        (new CustodianCore(RandomNumberGenerator.GetBytes(32), k), $"{Rng.Next(1000, 9999)}|{Rng.Next(1, 5)}|{Rng.Next(1, 4)}|2026-12");

    private static bool Contains(byte[] haystack, byte[] needle) =>
        haystack.AsSpan().IndexOf(needle) >= 0;
}
