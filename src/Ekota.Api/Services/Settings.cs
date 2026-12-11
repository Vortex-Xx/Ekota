using System.Globalization;

namespace Ekota.Api.Services;

/// <summary>
/// Reads Ekota's own environment settings. Values come from .env through scripts/dev.ps1, where people write
/// "1" or leave a value empty, so these accept what <c>GetValue&lt;bool&gt;</c> would reject at startup.
/// </summary>
public static class Settings
{
    /// <summary>True for 1, true, yes or on (any case); false when unset or empty. Anything else stops startup.</summary>
    public static bool Flag(IConfiguration config, string key)
    {
        var value = config[key]?.Trim();
        if (string.IsNullOrEmpty(value)) return false;
        if (value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase) || value.Equals("on", StringComparison.OrdinalIgnoreCase)) return true;
        if (value is "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase)
            || value.Equals("no", StringComparison.OrdinalIgnoreCase) || value.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
        throw new InvalidOperationException($"{key} must be 1 or 0 (true/false), got '{value}'");
    }

    /// <summary>The integer value, or <paramref name="fallback"/> when unset or empty. Anything else stops startup.</summary>
    public static int Int(IConfiguration config, string key, int fallback)
    {
        var value = config[key]?.Trim();
        if (string.IsNullOrEmpty(value)) return fallback;
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n
            : throw new InvalidOperationException($"{key} must be a whole number, got '{value}'");
    }
}
