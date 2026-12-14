# Ekota API: what the web app and the custodian talk to

Base URL in development: `http://localhost:5080` (Vite proxies `/api` and `/hubs` from :5173).
DTO shapes are the frozen ones in `web/src/lib/contracts.ts`. JSON is camelCase; `state` is the string
`"Sealed"` or `"Open"`; `issue` and `scope` are numbers.

## Dashboard

| Call | Returns |
| --- | --- |
| `GET /api/buckets` | `BucketView[]`: sealed first, then by count. Tag and count only, never factory or issue |
| `GET /api/cases` | `CaseView[]`, newest first |
| `GET /api/cases/{id}` | `CaseView` or 404 |
| `GET /api/factories` | `[{code, name, district}]` (synthetic demo factories 4821, 5307, 6150) |
| `GET /api/db/sealed` | `[{id, tag, x, y, wrappedDk, nonce, ciphertext, createdDay, channel, opened}]`, byte fields as hex. `x` and `y` are cut to their first 12 digits plus `...`: once a bucket opens, its k full shares would let anyone rebuild the secret |
| `GET /api/outbox` | `OutboundView[]`, newest first (last 100, in memory only). Simulator messages in full; a message to a real subscriber shows only `to: "tel:***"`, `message: "(sent via Applink; text not shown)"`, and appears only once Applink accepted it |
| `GET /api/reminders` | `{enabled, simulatorSubscribers, lastRun}`, `lastRun` = `{month, baseSize, simulatorRecipients, outcome}` or null. Counts only, and no Applink call: a page load never reaches Applink |
| `POST /api/demo/reset` | 204. Also forgets the simulator's reminder sign-ups and their consent records (real ones stay). Development builds only (`scripts/dev.ps1` sets this), and only from the laptop itself |
| `POST /api/demo/reminder` | `{sent}`: this month's reminder to the simulator phones that texted `ekota join`, and to nobody else. Laptop only. The Applink broadcast never goes out from here |
| `GET /api/demo/ping` | 204 on the laptop, 403 through the tunnel. A harmless probe of the reset's guard (`scripts/golive-check.ps1`) |

Any other `/api/...` path is a 404 (not the web app's `index.html`).

## Phone simulator

Simulator addresses must look like `sim-01` (or `tel:sim-01`); anything else is a 400, so the simulator can
never make the API text a real phone. The simulator answers only on the laptop (through Vite or localhost), not
through the public URL, unless `EKOTA_PUBLIC_SIM=1` (`true` and `yes` work too); otherwise it returns 403. Both calls wait until the report is processed and return the messages
that phone received during the call. The same messages also arrive live as `outbound` events.

```
POST /api/sim/sms   {"from": "sim-01", "text": "ekota 4821 1 1"}
  -> {"from": "tel:sim-01", "messages": [OutboundView]}

POST /api/sim/ussd  {"phone": "sim-01", "sessionId": "<any id, keep it for the session>", "input": "*213*123*4821#", "op": "mo-init"}
POST /api/sim/ussd  {"phone": "sim-01", "sessionId": "<same id>", "input": "2", "op": "mo-cont"}
  -> {"sessionId": "...", "messages": [OutboundView]}   // final screen has "final": true (mt-fin)
```

SMS commands, for the simulator and for Applink alike: `ekota <factory> <issue 1-4> <where 1-3>` (report),
`ekota status <ref>`, `ekota join` (free monthly reminder: Applink Subscription register) and `ekota stop`
(unregister). A simulator phone's join is kept in memory and never reaches Applink. A report must name a factory
in the `Factories` table (the demo registry: 4821, 5307, 6150): an unknown code gets the help text by SMS, or the
factory prompt again by USSD, and nothing is sealed.

## Monthly reminder (Applink Subscription)

- `ekota join` calls `POST /subscription/send` with `action "1"` and the sender's masked address exactly as received;
  `ekota stop` sends `action "0"`. The reply follows `subscriptionStatus` (compared by prefix, so `"REGISTERED."`
  counts): REGISTERED gives `Messages.RemindersOn`, anything else on join `RemindersPending`; UNREGISTERED gives
  `RemindersOff`; a failure gives `RemindersTryAgain`.
- Every join and stop writes a consent record: HMAC-SHA256(`CONSENT_KEY`, address), never the address, plus the day,
  channel, outcome and the exact reply text. Ekota keeps no subscriber list.
- With `EKOTA_REMINDERS=on`, the API checks every 30 minutes and, from the 1st to the 3rd of the month after 10:00
  Dhaka time, sends `Messages.MonthlyReminder` once: `POST /subscription/query-base` first, then, if the base is not
  empty, one `POST /sms/send` to `["tel:all"]`. The month is recorded before sending, so it never goes out twice.
  Ordinary sends refuse `tel:all`.
- Workers can also text `START ekota` / `STOP ekota` to 21213: Applink handles those itself and sends its own
  confirmation. Its notification to `/subscription/notify` (also sent after `ekota join` / `stop`) is queued after
  the S1000 and recorded as a consent record with channel `applink` and Applink's status as the outcome; Ekota does
  not reply. Duplicates (same subscriber, status and `timeStamp`) are dropped. In Live mode a notification must carry
  our API key in `password` (compared in constant time, never logged), or it is ignored.
- Live mode needs `APPLINK_SUBSCRIPTION_SEND_URL` and `APPLINK_SUBSCRIPTION_QUERY_BASE_URL`
  (`scripts/set-live.ps1` sets them and asks for the API key without showing it).
- Applink does not sign callbacks, so in Live mode set `APPLINK_CALLBACK_KEY` and have the receive URLs end in
  `?key=<it>`: `scripts/set-live.ps1 -CallbackBase https://<public host>` makes the key and copies the URLs to send
  to Applink support, without printing the key. Without it the API logs a warning at startup (threat model L10).

Dial `*213*123*4821#` to skip the factory prompt, or `*213*123#` to be asked for it. A blank `sessionId` on
`mo-init` gets a generated one in the response. Sessions expire after 2 minutes of inactivity.

## Live hub `/hubs/live`

Events `bucketUpdated` (BucketView), `caseOpened` (CaseView), `outbound` (OutboundView). The phone page should
filter `outbound` by `to === "tel:sim-NN"`. An opening bucket sends `bucketUpdated` with `state: "Open"`
followed by `caseOpened`. `caseOpened` fires once per case: a report arriving after the unlock sends only
`bucketUpdated` with the new count (refetch `GET /api/cases` for the case's `reportCount`).

## Custodian contract (implemented in `src/Ekota.Custodian`)

```
POST {CUSTODIAN_URL}/seal/issue
X-Custodian-Token: <CUSTODIAN_TOKEN>
{"bucketLabel": "4821|1|1|2026-12", "reporterId": "tel:sim-01", "dataKey": "<base64, 32 bytes>"}
  -> 200 {"tag": "<hex>", "x": "<base-10>", "y": "<base-10>", "wrappedDk": "<base64: nonce||ct||tag>"}
```

The API reads `SEAL_THRESHOLD` (default 5, allowed 2 to 50; anything else stops startup) for k; the custodian
must build its polynomial with the same k. Once started, the API calls `GET {CUSTODIAN_URL}/health` (retrying
every 2 s until the custodian answers) and stops itself with a critical log line if the custodian's `threshold`
differs; an answer without `threshold` only logs a warning. A non-2xx answer to `/seal/issue`, or a 200 missing
any of the four fields, fails the report.
The API opens a bucket with `SealOpener.Open` (Ekota.Seal), which unwraps each data key with
`SealCrypto.DeriveWrapKey(s)`, so the custodian must wrap with `SealCrypto.Encrypt(SealCrypto.DeriveWrapKey(a_0), dataKey)`.
A bucket that reaches k but does not open (a share or payload fails authentication) stays sealed and is logged
as an error naming the bucket and the failing row.
`tests/Ekota.Api.Tests/TestHost.cs` (`FakeCustodian`) is a reference for the expected behaviour.

```
GET {CUSTODIAN_URL}/audit
X-Custodian-Token: <CUSTODIAN_TOKEN>
  -> 200 {"since": "<ISO time>", "buckets": [{"tag": "<hex>", "sharesIssued": 3}]}
```

The issuance ledger (threat model L9): distinct shares the custodian issued per tag since it started. For an
honest API, `sharesIssued` equals the bucket's `count` on the dashboard; more means someone minted shares.

## Notes

- Every response carries `Server-Timing: app;dur=<ms>`; `scripts/measure.ps1` uses it for the proposal's p95.
- Applink callbacks from a simulator address (`tel:sim-*`) are ignored unless they come from the laptop itself.
- Replies to inbound SMS are capped (5 per sender per 10 minutes, 120 a minute overall). Over the cap only the
  reply is skipped; the report is still sealed. A reply that Applink refuses is logged, and never stops a bucket
  from opening.
- The plan's `Outbox` table is kept in memory instead: a stored (phone, "Ref 7Q2K") log would link phones to
  buckets before they open.
- The acceptance check "search for 4821 finds nothing" applies to the sealed tables and API views; the
  `Factories` table and opened `Cases` contain factory codes by design.
- `AcceptanceTests` (the 7-step demo, run twice) skips until the Seal primitives exist, then runs by itself.
