using System.Security.Cryptography;

namespace Ekota.Core.Intake;

/// <summary>
/// Reference numbers handed to workers, e.g. <c>7Q2K</c>. Random, so a ref reveals nothing by itself.
/// The alphabet drops 0/O, 1/I/L and U to avoid misreading on a feature-phone screen.
/// </summary>
public static class RefCodes
{
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int Length = 4;

    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    public static bool IsWellFormed(string? value) =>
        value is { Length: Length } && value.All(c => Alphabet.Contains(c));
}
