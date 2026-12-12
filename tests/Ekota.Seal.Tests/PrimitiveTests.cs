using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Ekota.Seal;

namespace Ekota.Seal.Tests;

/// <summary>Unit tests for the field, Horner, Lagrange, HKDF and AES-GCM helpers.</summary>
public class PrimitiveTests
{
    private static readonly BigInteger P = PrimeField.P;

    [Fact]
    public void ModIsAlwaysInRange()
    {
        Assert.Equal(BigInteger.Zero, PrimeField.Mod(P));
        Assert.Equal(P - 1, PrimeField.Mod(-1));
        Assert.Equal(BigInteger.One, PrimeField.Mod(P + 1));
        Assert.Equal(P - 5, PrimeField.Sub(3, 8));
        Assert.Equal(BigInteger.One, PrimeField.Add(P - 1, 2));
    }

    [Fact]
    public void InverseTimesValueIsOne()
    {
        foreach (var a in new[] { BigInteger.One, new BigInteger(2), P - 1, BigInteger.Pow(3, 300), PrimeField.Prf(new byte[32], "inv") })
        {
            Assert.Equal(BigInteger.One, PrimeField.Mul(a, PrimeField.Inverse(a)));
        }
        Assert.Throws<DivideByZeroException>(() => PrimeField.Inverse(P));
    }

    [Fact]
    public void PrfIsDeterministicKeyedAndMatchesCounterModeSpec()
    {
        var key = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var a = PrimeField.Prf(key, "coef|4821|1|1|2026-12|0");
        Assert.Equal(a, PrimeField.Prf(key, "coef|4821|1|1|2026-12|0"));
        Assert.NotEqual(a, PrimeField.Prf(key, "coef|4821|1|1|2026-12|1"));
        Assert.NotEqual(a, PrimeField.Prf(new byte[32], "coef|4821|1|1|2026-12|0"));
        Assert.InRange(a, BigInteger.Zero, P - 1);

        // Reference: HMAC(K, [i] || msg) for i = 1..3, first 66 bytes big-endian, mod p.
        var msg = Encoding.UTF8.GetBytes("x|b|r");
        var stream = new List<byte>();
        for (byte i = 1; i <= 3; i++) stream.AddRange(HMACSHA256.HashData(key, (byte[])[i, .. msg]));
        var expected = new BigInteger(stream.Take(66).ToArray(), isUnsigned: true, isBigEndian: true) % P;
        Assert.Equal(expected, PrimeField.Prf(key, "x|b|r"));
    }

    [Fact]
    public void HornerMatchesNaiveEvaluation()
    {
        var coefficients = new BigInteger[] { 7, 3, P - 2, BigInteger.Pow(2, 400) };
        var x = new BigInteger(123456789);
        var naive = BigInteger.Zero;
        for (var i = 0; i < coefficients.Length; i++) naive += coefficients[i] * BigInteger.Pow(x, i);
        Assert.Equal(PrimeField.Mod(naive), Shamir.Evaluate(coefficients, x));
        Assert.Equal(new BigInteger(7), Shamir.Evaluate(coefficients, 0));
    }

    [Fact]
    public void LagrangeRejectsDuplicateOrZeroX()
    {
        Assert.Throws<ArgumentException>(() => Shamir.ReconstructAtZero([(1, 2), (1, 3)]));
        Assert.Throws<ArgumentException>(() => Shamir.ReconstructAtZero([(0, 2), (1, 3)]));
        Assert.Throws<ArgumentException>(() => Shamir.ReconstructAtZero([(P, 2), (1, 3)]));
    }

    [Fact]
    public void LagrangeRecoversSmallPolynomial()
    {
        // f(x) = 42 + 5x + 9x^2
        BigInteger[] f = [42, 5, 9];
        var points = new BigInteger[] { 2, 11, 1000 }.Select(x => (x, Shamir.Evaluate(f, x))).ToList();
        Assert.Equal(new BigInteger(42), Shamir.ReconstructAtZero(points));
    }

    [Fact]
    public void FixedBytesAre66BytesBigEndian()
    {
        Assert.Equal(66, PrimeField.ToFixedBytes(BigInteger.One).Length);
        Assert.Equal(1, PrimeField.ToFixedBytes(BigInteger.One)[65]);
        Assert.Equal(66, PrimeField.ToFixedBytes(P - 1).Length);
        Assert.Equal(0x01, PrimeField.ToFixedBytes(P - 1)[0]); // top byte of a 521-bit value
    }

    [Fact]
    public void WrapKeyIsDeterministic32BytesAndSecretSpecific()
    {
        var k1 = SealCrypto.DeriveWrapKey(12345);
        Assert.Equal(32, k1.Length);
        Assert.Equal(k1, SealCrypto.DeriveWrapKey(12345));
        Assert.NotEqual(k1, SealCrypto.DeriveWrapKey(12346));

        // Reference: HKDF-SHA256 over the fixed-length big-endian bytes with info "ekota-wrap-v1".
        var expected = HKDF.DeriveKey(HashAlgorithmName.SHA256, PrimeField.ToFixedBytes(12345), 32, [], Encoding.ASCII.GetBytes("ekota-wrap-v1"));
        Assert.Equal(expected, k1);
    }

    [Fact]
    public void AesGcmLayoutAndRoundTrip()
    {
        var key = SealCrypto.NewDataKey();
        Assert.Equal(32, key.Length);
        var plaintext = Encoding.UTF8.GetBytes("hello ekota");
        var a = SealCrypto.Encrypt(key, plaintext);
        var b = SealCrypto.Encrypt(key, plaintext);

        Assert.Equal(12 + plaintext.Length + 16, a.Length);
        Assert.NotEqual(a, b); // fresh random nonce each time
        Assert.Equal(plaintext, SealCrypto.Decrypt(key, a));
        Assert.Equal(plaintext, SealCrypto.Decrypt(key, b));
        Assert.Equal([], SealCrypto.Decrypt(key, SealCrypto.Encrypt(key, [])));
    }

    [Fact]
    public void WrongKeyOrShortInputFails()
    {
        var sealedBytes = SealCrypto.Encrypt(SealCrypto.NewDataKey(), [1, 2, 3]);
        Assert.ThrowsAny<CryptographicException>(() => SealCrypto.Decrypt(SealCrypto.NewDataKey(), sealedBytes));
        Assert.ThrowsAny<CryptographicException>(() => SealCrypto.Decrypt(SealCrypto.NewDataKey(), new byte[10]));
        Assert.Throws<ArgumentException>(() => SealCrypto.Encrypt(new byte[16], [1]));
    }

    [Fact]
    public void CustodianCoreRejectsBadKey()
    {
        Assert.Throws<ArgumentException>(() => new CustodianCore(new byte[31], 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CustodianCore(new byte[32], 0));
    }
}
