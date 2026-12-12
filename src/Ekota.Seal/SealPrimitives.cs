using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Ekota.Seal;

// OWNER: Teammate 1 (Seal workstream). Spec: docs/IMPLEMENTATION_PLAN.md, "Seal engine specification".
// Only .NET built-ins: HMAC-SHA256, HKDF, AES-GCM, BigInteger. No custom ciphers.

/// <summary>Arithmetic in the prime field GF(p), p = 2^521 - 1.</summary>
public static class PrimeField
{
    public static readonly BigInteger P = BigInteger.Pow(2, 521) - 1;

    /// <summary>Bytes needed to hold any field element (521 bits -> 66 bytes).</summary>
    public const int ElementBytes = 66;

    /// <summary>Reduces into [0, p), also for negative inputs.</summary>
    public static BigInteger Mod(BigInteger a)
    {
        var r = BigInteger.Remainder(a, P);
        return r.Sign < 0 ? r + P : r;
    }

    public static BigInteger Add(BigInteger a, BigInteger b) => Mod(a + b);
    public static BigInteger Sub(BigInteger a, BigInteger b) => Mod(a - b);
    public static BigInteger Mul(BigInteger a, BigInteger b) => Mod(a * b);

    /// <summary>Modular inverse via Fermat: a^(p-2) mod p. Throws for a == 0.</summary>
    public static BigInteger Inverse(BigInteger a)
    {
        var m = Mod(a);
        if (m.IsZero) throw new DivideByZeroException("Zero has no inverse in GF(p)");
        return BigInteger.ModPow(m, P - 2, P);
    }

    /// <summary>
    /// HMAC-SHA256 in counter mode to 66 bytes, then reduced mod p.
    /// Block i (i = 1, 2, 3) is HMAC(key, [i] || UTF8(message)); the 66 leading bytes are read big-endian.
    /// </summary>
    public static BigInteger Prf(byte[] key, string message)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(message);

        var msg = Encoding.UTF8.GetBytes(message);
        var input = new byte[msg.Length + 1];
        msg.CopyTo(input, 1);

        Span<byte> output = stackalloc byte[3 * 32]; // 96 >= 66
        for (byte counter = 1; counter <= 3; counter++)
        {
            input[0] = counter;
            HMACSHA256.HashData(key, input, output.Slice((counter - 1) * 32, 32));
        }
        var value = new BigInteger(output[..ElementBytes], isUnsigned: true, isBigEndian: true);
        CryptographicOperations.ZeroMemory(output);
        return Mod(value);
    }

    /// <summary>Fixed-length (66-byte) big-endian encoding of a field element.</summary>
    public static byte[] ToFixedBytes(BigInteger a)
    {
        var m = Mod(a);
        var bytes = new byte[ElementBytes];
        if (!m.TryWriteBytes(bytes.AsSpan(ElementBytes - m.GetByteCount(isUnsigned: true)), out _, isUnsigned: true, isBigEndian: true))
        {
            throw new InvalidOperationException("Field element does not fit in 66 bytes");
        }
        return bytes;
    }
}

/// <summary>Shamir secret sharing over GF(p).</summary>
public static class Shamir
{
    /// <summary>Evaluate f(x) = sum a_i x^i mod p with Horner's method. coefficients[0] is the secret.</summary>
    public static BigInteger Evaluate(IReadOnlyList<BigInteger> coefficients, BigInteger x)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Count == 0) throw new ArgumentException("At least one coefficient is required", nameof(coefficients));

        var xm = PrimeField.Mod(x);
        var y = BigInteger.Zero;
        for (var i = coefficients.Count - 1; i >= 0; i--)
        {
            y = PrimeField.Add(PrimeField.Mul(y, xm), coefficients[i]);
        }
        return y;
    }

    /// <summary>Lagrange interpolation at 0 from k points with distinct non-zero x.</summary>
    public static BigInteger ReconstructAtZero(IReadOnlyList<(BigInteger X, BigInteger Y)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0) throw new ArgumentException("At least one point is required", nameof(points));

        var xs = new BigInteger[points.Count];
        for (var j = 0; j < points.Count; j++)
        {
            xs[j] = PrimeField.Mod(points[j].X);
            if (xs[j].IsZero) throw new ArgumentException("Share x must be non-zero", nameof(points));
            for (var m = 0; m < j; m++)
            {
                if (xs[m] == xs[j]) throw new ArgumentException("Share x values must be distinct", nameof(points));
            }
        }

        // s = sum_j y_j * prod_{m != j} x_m / (x_m - x_j)
        var secret = BigInteger.Zero;
        for (var j = 0; j < points.Count; j++)
        {
            var num = BigInteger.One;
            var den = BigInteger.One;
            for (var m = 0; m < points.Count; m++)
            {
                if (m == j) continue;
                num = PrimeField.Mul(num, xs[m]);
                den = PrimeField.Mul(den, PrimeField.Sub(xs[m], xs[j]));
            }
            var basis = PrimeField.Mul(num, PrimeField.Inverse(den));
            secret = PrimeField.Add(secret, PrimeField.Mul(PrimeField.Mod(points[j].Y), basis));
        }
        return secret;
    }
}

/// <summary>AES-256-GCM and HKDF helpers. Output layout: nonce(12) || ciphertext || tag(16).</summary>
public static class SealCrypto
{
    public const string WrapInfo = "ekota-wrap-v1";
    public const int KeyLength = 32;
    public const int NonceLength = 12;
    public const int TagLength = 16;

    private static readonly byte[] WrapInfoBytes = Encoding.ASCII.GetBytes(WrapInfo);

    /// <summary>HKDF-SHA256 over the secret's fixed-length (66-byte) big-endian bytes, info "ekota-wrap-v1".</summary>
    public static byte[] DeriveWrapKey(BigInteger secret)
    {
        var ikm = PrimeField.ToFixedBytes(secret);
        try
        {
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, KeyLength, salt: [], info: WrapInfoBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(ikm);
        }
    }

    public static byte[] Encrypt(byte[] key, byte[] plaintext)
    {
        CheckKey(key);
        ArgumentNullException.ThrowIfNull(plaintext);

        var output = new byte[NonceLength + plaintext.Length + TagLength];
        var nonce = output.AsSpan(0, NonceLength);
        var ciphertext = output.AsSpan(NonceLength, plaintext.Length);
        var tag = output.AsSpan(NonceLength + plaintext.Length, TagLength);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagLength);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        return output;
    }

    /// <summary>Throws <see cref="AuthenticationTagMismatchException"/> on a wrong key or tampered bytes.</summary>
    public static byte[] Decrypt(byte[] key, byte[] sealedBytes)
    {
        CheckKey(key);
        ArgumentNullException.ThrowIfNull(sealedBytes);
        if (sealedBytes.Length < NonceLength + TagLength)
        {
            throw new CryptographicException("Sealed bytes are too short to hold a nonce and a tag");
        }

        var length = sealedBytes.Length - NonceLength - TagLength;
        var plaintext = new byte[length];
        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(
            sealedBytes.AsSpan(0, NonceLength),
            sealedBytes.AsSpan(NonceLength, length),
            sealedBytes.AsSpan(NonceLength + length, TagLength),
            plaintext);
        return plaintext;
    }

    public static byte[] NewDataKey() => RandomNumberGenerator.GetBytes(KeyLength);

    private static void CheckKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeyLength) throw new ArgumentException($"Key must be {KeyLength} bytes", nameof(key));
    }
}
