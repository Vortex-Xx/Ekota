using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace Ekota.Seal;

/// <summary>One stored report in the shape of the <c>SealedReports</c> table.</summary>
public sealed record SealedRow(string X, string Y, byte[] WrappedDk, byte[] Nonce, byte[] Ciphertext);

/// <summary>Thrown when a bucket cannot be opened: too few shares, or a share or payload fails authentication.</summary>
public sealed class SealOpenException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// API-side unlock (spec "API side / Unlock"): rebuilds the bucket secret from k distinct shares,
/// derives the wrap key, unwraps each data key and decrypts each payload. Every key is zeroed after use.
/// Never call it below threshold: it refuses fewer than k distinct shares.
/// </summary>
public static class SealOpener
{
    /// <summary>Opens every row. Returns the decrypted payloads in the order of <paramref name="rows"/>.</summary>
    public static IReadOnlyList<byte[]> Open(IReadOnlyList<SealedRow> rows, int threshold)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (threshold < 1) throw new ArgumentOutOfRangeException(nameof(threshold));

        var points = DistinctPoints(rows);
        if (points.Count < threshold)
        {
            throw new SealOpenException($"Bucket holds {points.Count} distinct shares; {threshold} are needed to open it");
        }

        var wrapKey = SealCrypto.DeriveWrapKey(Shamir.ReconstructAtZero(points.Take(threshold).ToList()));
        try
        {
            var opened = new List<byte[]>(rows.Count);
            for (var i = 0; i < rows.Count; i++) opened.Add(OpenOne(wrapKey, rows[i], i));
            return opened;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }
    }

    private static byte[] OpenOne(byte[] wrapKey, SealedRow row, int index)
    {
        byte[] dataKey;
        try
        {
            dataKey = SealCrypto.Decrypt(wrapKey, row.WrappedDk);
        }
        catch (CryptographicException ex)
        {
            throw new SealOpenException($"Row {index}: the data key did not unwrap (wrong shares or tampered wrappedDk)", ex);
        }

        try
        {
            if (row.Nonce.Length != SealCrypto.NonceLength) throw new SealOpenException($"Row {index}: nonce must be {SealCrypto.NonceLength} bytes");
            return SealCrypto.Decrypt(dataKey, [.. row.Nonce, .. row.Ciphertext]);
        }
        catch (CryptographicException ex)
        {
            throw new SealOpenException($"Row {index}: the payload failed authentication (tampered ciphertext)", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    private static List<(BigInteger X, BigInteger Y)> DistinctPoints(IReadOnlyList<SealedRow> rows)
    {
        var seen = new HashSet<BigInteger>();
        var points = new List<(BigInteger X, BigInteger Y)>();
        foreach (var row in rows)
        {
            if (!BigInteger.TryParse(row.X, NumberStyles.None, CultureInfo.InvariantCulture, out var x)
                || !BigInteger.TryParse(row.Y, NumberStyles.None, CultureInfo.InvariantCulture, out var y)
                || x.IsZero || x >= PrimeField.P || y >= PrimeField.P)
            {
                throw new SealOpenException("A stored share is not a valid field element");
            }
            if (seen.Add(x)) points.Add((x, y));
        }
        return points;
    }
}
