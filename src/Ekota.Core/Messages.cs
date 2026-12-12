namespace Ekota.Core;

/// <summary>
/// Every user-facing SMS and USSD text. Plain ASCII, under 160 characters (USSD is ASCII-only, encoding 440).
/// Tests assert both rules for every string here.
/// </summary>
public static class Messages
{
    public const string SmsHelp = "Ekota: send ekota <factory> <issue 1-4> <where 1-3>. Eg ekota 4821 1 1";
    public static string SmsSealed(string refCode) => $"Ekota: Sealed. It opens only if others report the same. Ref {refCode}";
    public static string SmsStatusSealed(string refCode) => $"Ref {refCode}: sealed, waiting for others";
    public static string SmsStatusOpen(string refCode) => $"Ref {refCode}: case open";
    public static string SmsCaseOpened(string refCode) => $"Ekota: Ref {refCode} was grouped with others. A case is open with the compliance team.";

    public const string UssdAskFactory = "Ekota. Enter your 4-digit factory code:";
    public static string UssdScreen1(string factory) => $"Ekota {factory}. Any problem this month?\n1 No\n2 Pay/OT\n3 Harassment\n4 Safety\n5 Leave/other";
    public const string UssdScreen2 = "Where?\n1 My line\n2 My floor\n3 Whole factory";
    public const string UssdThanks = "Thank you. Ekota never shows who answered.";
    public static string UssdSealed(string refCode) => $"Sealed. Opens only if others report the same. Ref {refCode}";
    public const string InvalidPrefix = "Invalid option.\n";

    /// <summary>SMS reply, or the final USSD screen, when a report could not be sealed (e.g. the custodian is down).</summary>
    public const string TryAgainLater = "Ekota: Sorry, your report could not be saved. Please try again later.";
}
