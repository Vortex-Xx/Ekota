using System.Numerics;

namespace Ekota.Seal;

// OWNER: Teammate 1 (Seal workstream). Spec: docs/IMPLEMENTATION_PLAN.md, "Seal engine specification".
// Implement every NotImplementedException below and cover it with tests in tests/Ekota.Seal.Tests.

/// <summary>Arithmetic in the prime field GF(p), p = 2^521 - 1.</summary>
public static class PrimeField
{
    public static readonly BigInteger P = BigInteger.Pow(2, 521) - 1;

    public static BigInteger Mod(BigInteger a) => throw new NotImplementedException();
    public static BigInteger Add(BigInteger a, BigInteger b) => throw new NotImplementedException();
    public static BigInteger Sub(BigInteger a, BigInteger b) => throw new NotImplementedException();
    public static BigInteger Mul(BigInteger a, BigInteger b) => throw new NotImplementedException();

    /// <summary>Modular inverse via Fermat: a^(p-2) mod p. Throws for a == 0.</summary>
    public static BigInteger Inverse(BigInteger a) => throw new NotImplementedException();

    /// <summary>HMAC-SHA256 in counter mode to 66 bytes, then reduced mod p.</summary>
    public static BigInteger Prf(byte[] key, string message) => throw new NotImplementedException();
}

/// <summary>Shamir secret sharing over GF(p).</summary>
public static class Shamir
{
    /// <summary>Evaluate f(x) = sum a_i x^i mod p with Horner's method. coefficients[0] is the secret.</summary>
    public static BigInteger Evaluate(IReadOnlyList<BigInteger> coefficients, BigInteger x) => throw new NotImplementedException();

    /// <summary>Lagrange interpolation at 0 from k points with distinct non-zero x.</summary>
    public static BigInteger ReconstructAtZero(IReadOnlyList<(BigInteger X, BigInteger Y)> points) => throw new NotImplementedException();
}

/// <summary>AES-256-GCM and HKDF helpers. Output layout: nonce(12) || ciphertext || tag(16).</summary>
public static class SealCrypto
{
    public const string WrapInfo = "ekota-wrap-v1";

    public static byte[] DeriveWrapKey(BigInteger secret) => throw new NotImplementedException();
    public static byte[] Encrypt(byte[] key, byte[] plaintext) => throw new NotImplementedException();
    public static byte[] Decrypt(byte[] key, byte[] sealedBytes) => throw new NotImplementedException();
    public static byte[] NewDataKey() => throw new NotImplementedException();
}
