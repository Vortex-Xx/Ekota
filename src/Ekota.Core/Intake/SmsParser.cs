using System.Text.RegularExpressions;
using Ekota.Core.Contracts;

namespace Ekota.Core.Intake;

public abstract record SmsCommand;

/// <summary><c>ekota 4821 2 1</c>: factory, issue 1-4, scope 1-3.</summary>
public sealed record SmsReport(string FactoryCode, IssueCode Issue, ScopeCode Scope) : SmsCommand;

/// <summary><c>ekota status 7Q2K</c>.</summary>
public sealed record SmsStatus(string RefCode) : SmsCommand;

/// <summary><c>ekota join</c>: opt in to the free monthly reminder (Applink Subscription).</summary>
public sealed record SmsJoin : SmsCommand;

/// <summary><c>ekota stop</c>: opt out of the monthly reminder.</summary>
public sealed record SmsStop : SmsCommand;

/// <summary>Anything else: reply with the help text.</summary>
public sealed record SmsInvalid : SmsCommand;

/// <summary>
/// Parses inbound SMS text. Applink delivers the message with the keyword included; the simulator may
/// omit it. Case-insensitive, tolerant of extra whitespace. Never logs or echoes the text.
/// </summary>
public static partial class SmsParser
{
    public const string Keyword = "ekota";

    public static SmsCommand Parse(string? text)
    {
        var parts = (text ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (parts.Count > 0 && parts[0].Equals(Keyword, StringComparison.OrdinalIgnoreCase))
        {
            parts.RemoveAt(0);
        }

        if (parts.Count == 1 && parts[0].Equals("join", StringComparison.OrdinalIgnoreCase)) return new SmsJoin();
        if (parts.Count == 1 && parts[0].Equals("stop", StringComparison.OrdinalIgnoreCase)) return new SmsStop();

        if (parts.Count == 2 && parts[0].Equals("status", StringComparison.OrdinalIgnoreCase))
        {
            var refCode = parts[1].ToUpperInvariant();
            return RefCodes.IsWellFormed(refCode) ? new SmsStatus(refCode) : new SmsInvalid();
        }

        if (parts.Count == 3
            && Codes.IsFactoryCode(parts[0])
            && Codes.TryParseIssue(parts[1], out var issue)
            && Codes.TryParseScope(parts[2], out var scope))
        {
            return new SmsReport(parts[0], issue, scope);
        }

        return new SmsInvalid();
    }
}

/// <summary>The issue / scope / factory code rules, shared by SMS and USSD.</summary>
public static partial class Codes
{
    [GeneratedRegex(@"^[0-9]{4}$")]
    private static partial Regex FactoryCodeRegex();

    public static bool IsFactoryCode(string? value) => value is not null && FactoryCodeRegex().IsMatch(value);

    public static bool TryParseIssue(string? value, out IssueCode issue)
    {
        issue = default;
        if (value is not { Length: 1 } || value[0] < '1' || value[0] > '4') return false;
        issue = (IssueCode)(value[0] - '0');
        return true;
    }

    public static bool TryParseScope(string? value, out ScopeCode scope)
    {
        scope = default;
        if (value is not { Length: 1 } || value[0] < '1' || value[0] > '3') return false;
        scope = (ScopeCode)(value[0] - '0');
        return true;
    }
}
