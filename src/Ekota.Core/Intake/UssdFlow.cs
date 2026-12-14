using Ekota.Core.Contracts;

namespace Ekota.Core.Intake;

public enum UssdStage
{
    AskFactory,
    AskIssue,
    AskScope,
}

/// <summary>Per-session state, keyed on the platform's sessionId. Lives in memory only (2-minute TTL).</summary>
public sealed record UssdSession(UssdStage Stage, string? FactoryCode = null, IssueCode? Issue = null);

public abstract record UssdStep;

/// <summary>Show <paramref name="Screen"/> with mt-cont and keep <paramref name="Session"/>.</summary>
public sealed record UssdContinue(UssdSession Session, string Screen) : UssdStep;

/// <summary>Show <paramref name="Screen"/> with mt-fin and drop the session.</summary>
public sealed record UssdEnd(string Screen) : UssdStep;

/// <summary>The caller seals the report, then ends the session with <see cref="Messages.UssdSealed"/>.</summary>
public sealed record UssdSubmit(string FactoryCode, IssueCode Issue, ScopeCode Scope) : UssdStep;

/// <summary>
/// The USSD flow from the plan (Flow B) as a pure state machine, so every path can be tested without HTTP.
/// Every path ends in mt-fin: "1 No" ends with thanks, a scope choice ends with the sealed screen.
/// </summary>
public static class UssdFlow
{
    /// <summary>
    /// mo-init. <paramref name="dialled"/> is e.g. <c>*213*123*4821#</c> or <c>*213*123#</c>. A factory code that
    /// <paramref name="isKnownFactory"/> rejects (a typo, most likely) is asked for again instead of being sealed into
    /// a bucket of its own that would never open. Without the check, any 4-digit code is accepted.
    /// </summary>
    public static UssdStep Start(string? dialled, Func<string, bool>? isKnownFactory = null)
    {
        var factory = FactoryFromDialString(dialled);
        if (factory is null) return new UssdContinue(new UssdSession(UssdStage.AskFactory), Messages.UssdAskFactory);
        return IsKnown(factory, isKnownFactory)
            ? new UssdContinue(new UssdSession(UssdStage.AskIssue, factory), Messages.UssdScreen1(factory))
            : new UssdContinue(new UssdSession(UssdStage.AskFactory), Messages.InvalidPrefix + Messages.UssdAskFactory);
    }

    /// <summary>mo-cont. A missing (expired) session starts over at the factory prompt.</summary>
    public static UssdStep Next(UssdSession? session, string? input, Func<string, bool>? isKnownFactory = null)
    {
        var key = (input ?? string.Empty).Trim();

        switch (session)
        {
            case null:
                return new UssdContinue(new UssdSession(UssdStage.AskFactory), Messages.UssdAskFactory);

            case { Stage: UssdStage.AskFactory }:
                return IsKnown(key, isKnownFactory)
                    ? new UssdContinue(new UssdSession(UssdStage.AskIssue, key), Messages.UssdScreen1(key))
                    : new UssdContinue(session, Messages.InvalidPrefix + Messages.UssdAskFactory);

            case { Stage: UssdStage.AskIssue, FactoryCode: { } factory }:
                if (key == "1") return new UssdEnd(Messages.UssdThanks);
                if (key is "2" or "3" or "4" or "5")
                {
                    var issue = (IssueCode)(key[0] - '0' - 1);
                    return new UssdContinue(session with { Stage = UssdStage.AskScope, Issue = issue }, Messages.UssdScreen2);
                }
                return new UssdContinue(session, Messages.InvalidPrefix + Messages.UssdScreen1(factory));

            case { Stage: UssdStage.AskScope, FactoryCode: { } f, Issue: { } i }:
                return Codes.TryParseScope(key, out var scope)
                    ? new UssdSubmit(f, i, scope)
                    : new UssdContinue(session, Messages.InvalidPrefix + Messages.UssdScreen2);

            default:
                return new UssdContinue(new UssdSession(UssdStage.AskFactory), Messages.UssdAskFactory);
        }
    }

    private static bool IsKnown(string code, Func<string, bool>? isKnownFactory) =>
        Codes.IsFactoryCode(code) && (isKnownFactory?.Invoke(code) ?? true);

    /// <summary><c>*213*NNN*4821#</c> gives 4821; <c>*213*NNN#</c> gives null (ask for it).</summary>
    public static string? FactoryFromDialString(string? dialled)
    {
        var body = (dialled ?? string.Empty).Trim().TrimStart('*').TrimEnd('#');
        var segments = body.Split('*', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return segments.Length >= 3 && Codes.IsFactoryCode(segments[^1]) ? segments[^1] : null;
    }
}
