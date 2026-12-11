namespace Ekota.Applink;

// OWNER: Mahir. Replace with a client adapted from the official C# templates in
// .claude/skills/applink/templates/csharp (installed by scripts/setup.ps1). Rules that must hold:
//  - branch on statusCode, never on HTTP status (Applink returns 200 for errors)
//  - destinationAddresses is always an array; addresses are "tel:880..." without "+"
//  - credentials only from environment variables; never logged, never sent to the browser

public sealed class ApplinkSettings
{
    public string Mode { get; set; } = "Mock";                 // APPLINK_MODE: Mock | Live
    public string ApplicationId { get; set; } = string.Empty;  // APPLINK_APP_ID
    public string Password { get; set; } = string.Empty;       // APPLINK_PASSWORD (never log)
    public string BaseUrl { get; set; } = "http://127.0.0.1:8089"; // APPLINK_BASE_URL (mock default port)
}
