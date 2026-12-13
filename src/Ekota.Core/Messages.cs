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

    /// <summary>SMS reply to <c>ekota join</c> once Applink reports the subscriber REGISTERED. States price and frequency.</summary>
    public const string RemindersOn = "Ekota: You will get 1 free reminder SMS each month. Reply ekota stop to end it.";

    /// <summary>SMS reply to <c>ekota join</c> when Applink accepted the request but has not registered it yet.</summary>
    public const string RemindersPending = "Ekota: Your request for a free monthly reminder was received. Applink will confirm it.";

    /// <summary>SMS reply to <c>ekota stop</c>.</summary>
    public const string RemindersOff = "Ekota: Reminders stopped. You can still report any time.";

    /// <summary>SMS reply when Applink could not be reached or refused the subscription change.</summary>
    public const string RemindersTryAgain = "Ekota: Sorry, your reminders could not be changed. Please try again later.";

    /// <summary>The monthly broadcast to every subscriber (Applink tel:all). Says how to report and how to leave.</summary>
    public const string MonthlyReminder = "Ekota: Any problem at work this month? Text ekota <factory> <issue 1-4> <where 1-3> to 21213. Free and sealed. Reply ekota stop to end.";
}
