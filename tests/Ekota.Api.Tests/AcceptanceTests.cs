using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Ekota.Core;

namespace Ekota.Api.Tests;

/// <summary>
/// The 7-step acceptance demo from the plan, through the simulator endpoints, run twice in a row.
/// Uses the fake custodian; skipped until the Seal primitives land.
/// </summary>
public class AcceptanceTests : IDisposable
{
    private readonly EkotaApiFactory _factory = new();
    private readonly HttpClient _client;

    public AcceptanceTests() => _client = _factory.CreateClient();

    public void Dispose() => _factory.Dispose();

    [RequiresSealFact]
    public async Task AcceptanceDemoRunsTwiceInARow()
    {
        await RunDemoAsync();
        await RunDemoAsync();
    }

    private async Task RunDemoAsync()
    {
        // 1. Reset: no buckets.
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/demo/reset", null)).StatusCode);
        Assert.Empty(await GetArrayAsync("/api/buckets"));

        // 2. sim-01 reports 4821, Pay/OT, My line by USSD: "1 of 5, SEALED" and a Ref on the phone.
        var ref01 = await ReportByUssdAsync("sim-01");
        var bucket = Assert.Single(await GetArrayAsync("/api/buckets"));
        Assert.Equal(1, bucket.GetProperty("count").GetInt32());
        Assert.Equal(5, bucket.GetProperty("threshold").GetInt32());
        Assert.Equal("Sealed", bucket.GetProperty("state").GetString());
        var tag = bucket.GetProperty("tag").GetString()!;

        // 3. The DB view shows ciphertext only; no plaintext factory, payload or phone anywhere in the files.
        // A bare "4821" turns up by chance in hex or decimal columns about once per 100 rows (review finding R6), so
        // check what cannot match by chance: words with letters outside 0-9/a-f, the payload inside the decoded
        // ciphertext, and the bucket's exact fields.
        var sealedRows = await _client.GetStringAsync("/api/db/sealed");
        Assert.Contains(tag, sealedRows);
        foreach (var word in new[] { "Pay", "line", "sim-", "FactoryCode", "MaskedReplyTo" })
        {
            Assert.DoesNotContain(word, sealedRows, StringComparison.OrdinalIgnoreCase);
        }
        var ciphertext = Convert.FromHexString((await GetArrayAsync("/api/db/sealed")).Single().GetProperty("ciphertext").GetString()!);
        Assert.True(ciphertext.AsSpan().IndexOf("\"FactoryCode\":\"4821\""u8) < 0);
        Assert.Equal(new[] { "count", "state", "tag", "threshold" }, bucket.EnumerateObject().Select(p => p.Name).Order());
        AssertNotInDatabase("tel:sim-");
        AssertNotInDatabase("\"FactoryCode\":\"4821\""); // a payload fragment, never a column name
        AssertNotInDatabase("MaskedReplyTo");

        // 4. sim-01 reports again: count stays at 1 and they get their original ref.
        Assert.Equal(ref01, await ReportByUssdAsync("sim-01"));
        Assert.Equal(1, Assert.Single(await GetArrayAsync("/api/buckets")).GetProperty("count").GetInt32());

        // 5. sim-02..04 report the same (sim-03 by SMS): "4 of 5".
        var refs = new Dictionary<string, string> { ["sim-01"] = ref01 };
        refs["sim-02"] = await ReportByUssdAsync("sim-02");
        refs["sim-03"] = await ReportBySmsAsync("sim-03", "ekota 4821 1 1");
        refs["sim-04"] = await ReportByUssdAsync("sim-04");
        Assert.Equal(4, Assert.Single(await GetArrayAsync("/api/buckets")).GetProperty("count").GetInt32());
        Assert.Empty(await GetArrayAsync("/api/cases"));
        Assert.Equal(Messages.SmsStatusSealed(ref01), await SmsReplyAsync("sim-09", $"ekota status {ref01}"));

        // 6. sim-05 sends the fifth report: the bucket opens, the case shows, all five phones get the case-open SMS.
        var fifth = await PostSimAsync("/api/sim/sms", new { from = "sim-05", text = "ekota 4821 1 1" });
        var fifthMessages = fifth.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("message").GetString()!).ToList();
        refs["sim-05"] = ExtractRef(fifthMessages[0]);

        var opened = Assert.Single(await GetArrayAsync("/api/buckets"));
        Assert.Equal("Open", opened.GetProperty("state").GetString());
        var @case = Assert.Single(await GetArrayAsync("/api/cases"));
        Assert.Equal("4821", @case.GetProperty("factoryCode").GetString());
        Assert.Equal(1, @case.GetProperty("issue").GetInt32());       // Pay/OT
        Assert.Equal(1, @case.GetProperty("scope").GetInt32());       // My line
        Assert.Equal(5, @case.GetProperty("reportCount").GetInt32());
        Assert.Equal(tag, @case.GetProperty("tag").GetString());
        var caseId = @case.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/cases/{caseId}")).StatusCode);

        var outbox = await GetArrayAsync("/api/outbox");
        foreach (var (phone, refCode) in refs)
        {
            Assert.Contains(outbox, m => m.GetProperty("to").GetString() == "tel:" + phone
                && m.GetProperty("message").GetString() == Messages.SmsCaseOpened(refCode));
        }
        Assert.Equal(Messages.SmsStatusOpen(ref01), await SmsReplyAsync("sim-09", $"ekota status {ref01}"));

        // 7. A report in another bucket (4821, Safety) stays sealed at 1 of 5.
        await ReportBySmsAsync("sim-06", "ekota 4821 3 1");
        var buckets = await GetArrayAsync("/api/buckets");
        Assert.Equal(2, buckets.Length);
        var other = Assert.Single(buckets, b => b.GetProperty("tag").GetString() != tag);
        Assert.Equal(1, other.GetProperty("count").GetInt32());
        Assert.Equal("Sealed", other.GetProperty("state").GetString());

        // A late report into the open bucket is opened straight away.
        var lateRef = await ReportByUssdAsync("sim-07");
        Assert.Equal(6, Assert.Single(await GetArrayAsync("/api/cases")).GetProperty("reportCount").GetInt32());
        Assert.Contains(await GetArrayAsync("/api/outbox"), m => m.GetProperty("message").GetString() == Messages.SmsCaseOpened(lateRef));
        Assert.Empty(_factory.Applink.Requests); // simulator traffic never reaches Applink
    }

    private async Task<string> ReportByUssdAsync(string phone)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var s1 = await PostSimAsync("/api/sim/ussd", new { phone, sessionId, input = "*213*123*4821#", op = "mo-init" });
        Assert.Equal(Messages.UssdScreen1("4821"), LastMessage(s1));
        var s2 = await PostSimAsync("/api/sim/ussd", new { phone, sessionId, input = "2", op = "mo-cont" });
        Assert.Equal(Messages.UssdScreen2, LastMessage(s2));
        var fin = await PostSimAsync("/api/sim/ussd", new { phone, sessionId, input = "1", op = "mo-cont" });
        var final = fin.GetProperty("messages").EnumerateArray().First();
        Assert.True(final.GetProperty("final").GetBoolean());
        Assert.Equal("ussd", final.GetProperty("kind").GetString());
        return ExtractRef(final.GetProperty("message").GetString()!);
    }

    private async Task<string> ReportBySmsAsync(string phone, string text) => ExtractRef(await SmsReplyAsync(phone, text));

    private async Task<string> SmsReplyAsync(string phone, string text) =>
        (await PostSimAsync("/api/sim/sms", new { from = phone, text })).GetProperty("messages").EnumerateArray().First()
            .GetProperty("message").GetString()!;

    private static string ExtractRef(string message)
    {
        Assert.Contains("Ref ", message);
        return message[(message.LastIndexOf("Ref ", StringComparison.Ordinal) + 4)..].Trim();
    }

    private static string LastMessage(JsonElement response) =>
        response.GetProperty("messages").EnumerateArray().Last().GetProperty("message").GetString()!;

    private async Task<JsonElement> PostSimAsync(string path, object body)
    {
        var response = await _client.PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<JsonElement[]> GetArrayAsync(string path) =>
        (await _client.GetFromJsonAsync<JsonElement>(path)).EnumerateArray().ToArray();

    private void AssertNotInDatabase(string marker)
    {
        var haystack = _factory.ReadDatabaseFiles();
        var needle = Encoding.UTF8.GetBytes(marker);
        Assert.True(haystack.AsSpan().IndexOf(needle) < 0, $"'{marker}' found in the database files below threshold");
    }
}
