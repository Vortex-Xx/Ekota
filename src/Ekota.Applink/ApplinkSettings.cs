using Microsoft.Extensions.Configuration;

namespace Ekota.Applink;

/// <summary>
/// Applink configuration, read once from the environment (see .env.example). SERVER-SIDE ONLY:
/// the credentials are never logged and never sent to the browser.
///
/// One URL per provisioned service, as the Applink skill requires: an unset URL means that service is
/// not enabled and the client refuses to call it (instead of getting E1309 from the platform).
/// In Mock mode an unset URL falls back to APPLINK_BASE_URL + the service path, so the local mock
/// covers every service.
/// </summary>
public sealed class ApplinkSettings
{
    public string Mode { get; set; } = "Mock";                 // APPLINK_MODE: Mock | Live
    public string ApplicationId { get; set; } = string.Empty;  // APPLINK_APP_ID
    public string Password { get; set; } = string.Empty;       // APPLINK_PASSWORD (never log)
    public string BaseUrl { get; set; } = "http://127.0.0.1:8089"; // APPLINK_BASE_URL (mock default port)
    public string? SmsSendUrl { get; set; }                    // APPLINK_SMS_SEND_URL
    public string? UssdSendUrl { get; set; }                   // APPLINK_USSD_SEND_URL (not provisioned yet)
    public string? SubscriptionSendUrl { get; set; }           // APPLINK_SUBSCRIPTION_SEND_URL (register / unregister)
    public string? SubscriptionQueryBaseUrl { get; set; }      // APPLINK_SUBSCRIPTION_QUERY_BASE_URL (base size)

    /// <summary>
    /// APPLINK_CALLBACK_KEY (optional, never log). Applink does not sign callbacks, so when this is set the
    /// receive URLs registered in the portal carry <c>?key=&lt;value&gt;</c> and callbacks without it are ignored.
    /// </summary>
    public string? CallbackKey { get; set; }

    public bool IsLive => Mode.Equals("Live", StringComparison.OrdinalIgnoreCase);

    /// <summary>Sent to the local mock when APPLINK_PASSWORD is empty. Not a credential.</summary>
    public const string MockPassword = "mock-only-placeholder";

    public static ApplinkSettings FromConfiguration(IConfiguration config)
    {
        var s = new ApplinkSettings
        {
            Mode = Value(config, "APPLINK_MODE") ?? "Mock",
            ApplicationId = Value(config, "APPLINK_APP_ID") ?? string.Empty,
            Password = Value(config, "APPLINK_PASSWORD") ?? string.Empty,
        };
        s.BaseUrl = (Value(config, "APPLINK_BASE_URL") ?? s.BaseUrl).TrimEnd('/');
        s.SmsSendUrl = Value(config, "APPLINK_SMS_SEND_URL")?.TrimEnd('/');
        s.UssdSendUrl = Value(config, "APPLINK_USSD_SEND_URL")?.TrimEnd('/');
        s.SubscriptionSendUrl = Value(config, "APPLINK_SUBSCRIPTION_SEND_URL")?.TrimEnd('/');
        s.SubscriptionQueryBaseUrl = Value(config, "APPLINK_SUBSCRIPTION_QUERY_BASE_URL")?.TrimEnd('/');
        s.CallbackKey = Value(config, "APPLINK_CALLBACK_KEY");
        // The local mock rejects a request without a password (E1312), and .env ships with it empty. In Mock mode
        // only, stand in a placeholder that is no credential anywhere. Live mode still requires the real one.
        if (!s.IsLive && string.IsNullOrEmpty(s.Password)) s.Password = MockPassword;
        return s;
    }

    /// <summary>Fails startup in Live mode when a credential is missing.</summary>
    public bool Validate(out string error)
    {
        error = string.Empty;
        if (!IsLive) return true;
        if (string.IsNullOrWhiteSpace(ApplicationId)) error = "APPLINK_APP_ID is required when APPLINK_MODE=Live";
        else if (string.IsNullOrWhiteSpace(Password)) error = "APPLINK_PASSWORD is required when APPLINK_MODE=Live";
        else if (string.IsNullOrWhiteSpace(SmsSendUrl)) error = "APPLINK_SMS_SEND_URL is required when APPLINK_MODE=Live";
        return error.Length == 0;
    }

    public string RequireEndpoint(string service) => service switch
    {
        "sms-send" => SmsSendUrl ?? MockFallback("/sms/send", "APPLINK_SMS_SEND_URL"),
        "ussd-send" => UssdSendUrl ?? MockFallback("/ussd/send", "APPLINK_USSD_SEND_URL"),
        "subscription-send" => SubscriptionSendUrl ?? MockFallback("/subscription/send", "APPLINK_SUBSCRIPTION_SEND_URL"),
        "subscription-query-base" => SubscriptionQueryBaseUrl ?? MockFallback("/subscription/query-base", "APPLINK_SUBSCRIPTION_QUERY_BASE_URL"),
        _ => throw new ArgumentException($"[applink] Unknown service '{service}'", nameof(service)),
    };

    /// <summary>Safe to log: no credentials.</summary>
    public string Describe() =>
        $"Applink{{mode={Mode}, applicationId={ApplicationId}, password=***, sms={(SmsSendUrl ?? (IsLive ? "off" : BaseUrl + "/sms/send"))}, " +
        $"ussd={(UssdSendUrl ?? (IsLive ? "off" : BaseUrl + "/ussd/send"))}, " +
        $"subscription={(SubscriptionSendUrl ?? (IsLive ? "off" : BaseUrl + "/subscription/send"))}, callbackKey={(CallbackKey is null ? "off" : "on")}}}";

    private string MockFallback(string path, string variable) => IsLive
        ? throw new InvalidOperationException(
            $"[applink] {variable} is not set, so this service is not enabled for the application.")
        : BaseUrl + path;

    private static string? Value(IConfiguration config, string key)
    {
        var v = config[key]?.Trim();
        return string.IsNullOrEmpty(v) ? null : v;
    }
}
