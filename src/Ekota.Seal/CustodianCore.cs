using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Ekota.Seal;

/// <summary>One issued share: what the custodian returns for a report. The secret a_0 is never part of it.</summary>
public sealed record IssuedShare(string Tag, BigInteger X, BigInteger Y, byte[] WrappedDataKey)
{
    public string XText => X.ToString(CultureInfo.InvariantCulture);
    public string YText => Y.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The custodian's derivations (spec "Custodian operations"), stateless and keyed by K:
/// tag = hex(HMAC(K, "tag|" + b)); a_i = PRF(K, "coef|" + b + "|" + i); x = PRF(K, "x|" + b + "|" + r) (0 -> 1);
/// y = f(x); wrappedDk = AES-GCM(HKDF(a_0), dk). Used by the Ekota.Custodian process; the API never holds K.
/// </summary>
public sealed class CustodianCore
{
    public const int KeyLength = 32;

    private readonly byte[] _key;

    public CustodianCore(byte[] key, int threshold)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeyLength) throw new ArgumentException($"Custodian key K must be exactly {KeyLength} bytes", nameof(key));
        if (threshold < 1) throw new ArgumentOutOfRangeException(nameof(threshold), "Threshold must be at least 1");
        _key = (byte[])key.Clone();
        Threshold = threshold;
    }

    public int Threshold { get; }

    public string Tag(string bucketLabel) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes("tag|" + bucketLabel))).ToLowerInvariant();

    public BigInteger X(string bucketLabel, string reporterId)
    {
        var x = PrimeField.Prf(_key, $"x|{bucketLabel}|{reporterId}");
        return x.IsZero ? BigInteger.One : x;
    }

    public IssuedShare Issue(string bucketLabel, string reporterId, byte[] dataKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(bucketLabel);
        ArgumentException.ThrowIfNullOrEmpty(reporterId);
        ArgumentNullException.ThrowIfNull(dataKey);
        if (dataKey.Length != SealCrypto.KeyLength) throw new ArgumentException($"Data key must be {SealCrypto.KeyLength} bytes", nameof(dataKey));

        var coefficients = Coefficients(bucketLabel);
        var x = X(bucketLabel, reporterId);
        var y = Shamir.Evaluate(coefficients, x);
        var wrapKey = SealCrypto.DeriveWrapKey(coefficients[0]);
        try
        {
            return new IssuedShare(Tag(bucketLabel), x, y, SealCrypto.Encrypt(wrapKey, dataKey));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }
    }

    private BigInteger[] Coefficients(string bucketLabel)
    {
        var a = new BigInteger[Threshold];
        for (var i = 0; i < Threshold; i++) a[i] = PrimeField.Prf(_key, $"coef|{bucketLabel}|{i}");
        return a;
    }
}
