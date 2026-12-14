# Ekota implementation plan

Dec 11, 2026 · @Mahir

Team Ouroboros (Inter-University) builds a working Ekota prototype by 14 Dec 2026, 11:59 PM BST: live Applink SMS on a whitelisted Banglalink number, the USSD flow on a web simulator, and a sealed escrow that opens only at k reports.

## Scope and key decisions

The build targets one thing the jury must see: a report that stays sealed, even to us, until the fifth matching report arrives, then opens live. Everything else supports that moment.

### Must ship by 14 Dec (MVP)

- [x] **Seal engine:** Shamir threshold escrow with a separate key custodian, plus property tests showing k shares open and k − 1 do not (done 12 Dec: `Ekota.Seal` + `Ekota.Custodian`, 37 seal tests)
- [ ] **SMS reporting, live on Applink:** a worker texts `ekota 4821 2 1` to 21213 (factory, issue, scope) and gets a sealed reference number by SMS (built and tested on the official mock; live test waits for the allow-listed IP and Live mode)
- [x] **USSD flow on a web phone simulator:** the same three-screen flow as the real USSD will use, through the same `/ussd/receive` handler (done 13 Dec, `#/phone`)
- [x] **Dashboard:** buckets showing "3 of 5, SEALED", a live unlock, a case view, and a database view that shows ciphertext only (done 13 Dec: `#/dashboard`, `#/db`)
- [x] **Unlock notifications:** each reporter gets an SMS through their masked ID when their bucket opens (done; `AcceptanceTests` checks all five reporters are texted)
- [ ] **Deployment:** public HTTPS callbacks on `https://ekota-api.onrender.com`, with outbound Applink calls from the allow-listed IP (13 Dec: not needed for Round 1. The deployed URL is optional on the form and is not submitted; set this up for live sessions and the finale with `deploy/render-forwarder/README.md`)
- [x] **Docs:** README with run steps, threat model, and disclosures (AI tools and open-source use) (done 13 Dec)

### Later (finalist enhancement sprint)

- Live USSD, once Applink assigns a keyword
- Monthly pulse with hard garbling (Subscription opt-in and the monthly reminder broadcast were built on 13 Dec:
  `ekota join` / `ekota stop`, see `docs/API.md`)
- Redis session store, Postgres, an OPRF-based custodian, resolution-confirmation loop, Bangla SMS text

### Key decisions

| Decision | Choice | Why |
| --- | --- | --- |
| Backend | .NET 8, ASP.NET Core minimal APIs | Team's strongest stack; official Applink C# templates |
| Frontend | React + Vite + TypeScript, built into the API's `wwwroot` | One deployable; a teammate can work on it in parallel |
| Live updates | SignalR hub | The unlock animation is the demo's key moment |
| Database | SQLite through EF Core | Zero setup; switch to Postgres later |
| USSD sessions | `IMemoryCache` with a 2-minute TTL, behind an interface | Fine for one instance; Redis later |
| Crypto | .NET built-ins (HMAC-SHA256, HKDF, AES-GCM) + `System.Numerics.BigInteger` | No custom ciphers, no extra packages |
| Applink in development | Official mock (`mock-applink.mjs` from Applink-as-a-Skill) | Build now without waiting for approval |
| AI or LLM features | None | Avoids "wrapper" criticism; nothing needs one |
| Primary live channel | SMS keyword | USSD keyword not yet assigned; SMS is provisioned in APP\_019309 |

## Architecture and repository layout

The system has three running processes: the Ekota API, the key custodian, and (in development) the Applink mock. The custodian is a separate process with its own key, so the API alone can never open a sealed bucket below the threshold.

### Components

| Component | Project | Responsibility |
| --- | --- | --- |
| Ekota API | `src/Ekota.Api` | Applink callbacks, intake, bucket counting, unlock, dashboard API, SignalR hub, serves the built frontend |
| Domain | `src/Ekota.Core` | Report and bucket models, issue and scope codes, SMS and USSD parsers, the USSD state machine, EF Core `DbContext` |
| Seal engine | `src/Ekota.Seal` | Prime field maths, Shamir share and reconstruct, Lagrange interpolation, AES-GCM helpers, HKDF |
| Key custodian | `src/Ekota.Custodian` | Holds key K. Issues bucket tag, share point and wrapped data key. Logs no payloads |
| Applink client | `src/Ekota.Applink` | Typed client for `/sms/send`, `/ussd/send`, `/subscription/*`; checks `statusCode`, never HTTP status. Adapted from the official C# template |
| Frontend | `web/` | React + Vite: `/dashboard`, `/phone` (USSD simulator), `/db` (ciphertext view) |
| Tests | `tests/Ekota.Seal.Tests`, `tests/Ekota.Api.Tests` | xUnit: threshold properties, leakage, parsers, callback contracts |
| Applink mock | `tools/applink-mock` | Official mock server from Applink-as-a-Skill |

### Request flow for one SMS report

1. A worker texts `ekota 4821 2 1` to 21213.
2. Applink posts to `https://ekota-api.onrender.com/sms/receive`. The Render forwarder passes it through the Cloudflare tunnel to the API on the laptop.
3. The API returns `{"statusCode":"S1000","statusDetail":"Success"}` immediately, then queues the work.
4. The worker parses factory, issue and scope, and builds the bucket label.
5. The API sends the custodian the bucket label, the masked sender ID and a fresh random data key. It gets back the tag, x, y and the wrapped data key.
6. The API encrypts the payload with the data key and stores only the sealed record. It discards the plaintext and the data key.
7. If the bucket now has k distinct shares, the API reconstructs the secret, unwraps, decrypts, creates a case, pushes it over SignalR and sends SMS to each reporter.
8. Otherwise it texts the worker "Sealed. Ref 7Q2K" and pushes the new count to the dashboard.

### Repository layout

```
Ekota/
  CLAUDE.md                 # rules for Claude Code in this repo
  README.md
  Ekota.sln
  docs/
    IMPLEMENTATION_PLAN.md  # copy of this plan
    THREAT_MODEL.md
    DISCLOSURES.md
  src/
    Ekota.Api/
    Ekota.Core/
    Ekota.Seal/
    Ekota.Custodian/
    Ekota.Applink/
  tests/
    Ekota.Seal.Tests/
    Ekota.Api.Tests/
  web/                      # React + Vite
  tools/
    applink-mock/
  deploy/
    render-forwarder/       # Caddy config for the Render front door
  .claude/skills/applink/   # Applink-as-a-Skill
  .env.example
```

## Seal engine specification

Each bucket's secret is the constant term of a degree k − 1 polynomial that only the custodian can derive. The API stores one point per distinct reporter, and k points rebuild the secret by Lagrange interpolation. Fewer than k points reveal nothing about it.

### Constants

| Name | Value |
| --- | --- |
| Field prime p | 2^521 − 1 (a Mersenne prime; holds 256-bit secrets) |
| PRF | HMAC-SHA256, output stretched to 66 bytes by counter mode, then reduced mod p |
| Threshold k | 5 by default, set per scope in config (`Seal:Threshold:Line`, `:Floor`, `:Factory`) |
| Payload cipher | AES-256-GCM, 12-byte random nonce |
| Key derivation | HKDF-SHA256(secret bytes, info = "ekota-wrap-v1") → 32-byte wrap key |

### Custodian operations (key K is 32 random bytes from an environment variable)

Bucket label: `b = "{factory}|{issue}|{scope}|{yyyy-MM}"`

1. `tag(b) = hex(HMAC(K, "tag|" + b))`: the bucket identifier the API stores.
2. `a_i(b) = PRF(K, "coef|" + b + "|" + i) mod p` for i = 0..k−1. The secret is `s = a_0`.
3. `x(b, r) = PRF(K, "x|" + b + "|" + r) mod p`, where r is the masked sender ID. If it comes out as 0, use 1. The same SIM in the same bucket always gives the same x, so a repeat is a duplicate.
4. `y = f(x) = Σ a_i · x^i mod p` (Horner's method).
5. `wrappedDk = AES-GCM(HKDF(s), dk)`, where the API sends dk, a fresh 32-byte data key.

`POST /seal/issue` takes `{bucketLabel, reporterId, dataKey}` and returns `{tag, x, y, wrappedDk}`. Callers authenticate with a shared token header. In production, use mTLS.

The custodian never writes anything to disk, never logs request bodies, and never exposes `s`. In memory it keeps
an issuance ledger, the distinct shares issued per tag, served at `GET /audit` with the same token, so that shares
minted under invented reporter IDs show up (threat model L9, added 14 Dec).

### API side

- **Seal:** `ciphertext = AES-GCM(dk, JSON(payload))`, then store `{tag, x, y, wrappedDk, nonce, ciphertext, createdDay}`. Zero `dk` and the plaintext after use.
- **Dedupe:** a unique index on `(tag, x)` makes a repeat from the same SIM a no-op. The sender still gets their original reference number.
- **Count:** `SELECT COUNT(*) WHERE tag = @tag`.
- **Unlock (count ≥ k):** take any k rows, compute `s = Σ y_j · ∏_{m≠j} x_m / (x_m − x_j) mod p`, derive the wrap key with HKDF, unwrap each dk, decrypt each payload, then create a `Case`. Reports that arrive after the unlock are opened straight away.
- **Payload:** `{issue, scope, lineNo?, refCode, maskedReplyTo, channel, submittedDay}`. The reply address sits inside the ciphertext, so no one can message a reporter before their bucket opens.

### Properties to test

1. Any k of n shares rebuild s, for n from k to 3k, with random subsets.
2. Any k − 1 shares give the wrong s, so decryption fails with an authentication-tag error.
3. A second report from the same reporter in the same bucket does not raise the count.
4. The same reporter in two different buckets gets two unrelated x values.
5. A database dump below threshold contains no seeded plaintext marker string.
6. Changing a single byte of a ciphertext makes decryption fail.

### Honest limits (go in THREAT\_MODEL.md)

- The API sees plaintext keypresses at intake, because SMS and USSD run no code on the phone. Mitigations: open source, no logging of bodies, audits.
- The custodian and the API together could open a bucket. Mitigation: an independent custodian operator (an NGO or an auditor) in production.
- One person holding several SIMs counts as several reporters. Mitigation: an opened bucket starts an investigation, never a penalty.

## Data model, API contracts and user flows

The dashboard shows a sealed bucket only by its tag and count ("Bucket a3f9, 3 of 5, contents unknown"). Factory, issue and scope appear only after the bucket opens. That way the dashboard itself leaks nothing below the threshold.

### Codes (one mapping, used everywhere)

| Issue code | Meaning | Scope code | Meaning |
| --- | --- | --- | --- |
| 1 | Pay or overtime | 1 | My line |
| 2 | Harassment | 2 | My floor |
| 3 | Safety | 3 | Whole factory |
| 4 | Leave or other |  |  |

Factory codes are 4 digits. Seed three demo factories: 4821, 5307 and 6150.

### Tables (EF Core, SQLite)

| Table | Columns | Notes |
| --- | --- | --- |
| `Factories` | Code (PK), Name, District | Synthetic demo data only |
| `SealedReports` | Id, Tag, X (string, base-10), Y (string), WrappedDk, Nonce, Ciphertext, CreatedDay, Channel | Unique index on (Tag, X). No factory, issue or phone number in plain text |
| `Buckets` | Tag (PK), Threshold, Count, State (Sealed or Open), OpenedAt | Counts only |
| `Cases` | Id, Tag, FactoryCode, Issue, Scope, Period, ReportCount, OpenedAt, Status | Written only at unlock |
| `RefCodes` | RefCode (PK), Tag | Lets a worker check status. Reveals nothing by itself |
| `Outbox` | Id, To, Message, Transport (Applink or Simulator), Status, CreatedAt | Every outgoing SMS and USSD screen, for the demo view |

### HTTP endpoints (Ekota API)

| Method and path | Caller | Purpose |
| --- | --- | --- |
| `POST /sms/receive` | Applink | Inbound SMS. Acknowledge with S1000 first, then process |
| `POST /sms/report` | Applink | Delivery reports (optional) |
| `POST /ussd/receive` | Applink or simulator | USSD session events (`mo-init`, `mo-cont`) |
| `POST /subscription/notify` | Applink | Opt-in and opt-out events. Redact the `password` field before logging |
| `GET /api/buckets` | Dashboard | `[{tag, count, threshold, state}]` |
| `GET /api/cases`, `GET /api/cases/{id}` | Dashboard | Opened cases |
| `GET /api/db/sealed` | DB view | Raw sealed rows (ciphertext as hex) for the "even we can't read it" shot |
| `POST /api/sim/sms` | Simulator | `{from, text}`: simulate an inbound SMS through the same handler |
| `POST /api/sim/ussd` | Simulator | `{phone, sessionId, input, op}`: simulate a USSD event |
| `POST /api/demo/reset` | Demo | Clear reports, buckets and cases; keep factories. Development builds only |
| `GET /health` | Render forwarder | Liveness |
| Hub `/hubs/live` | Frontend | Events `bucketUpdated`, `caseOpened`, `outbound` |

### Transports

- Phone addresses that start with `tel:sim-` go to the **SimulatorTransport**, which pushes `outbound` over SignalR to the `/phone` page.
- Every other address goes to the **ApplinkTransport**, which calls the real `/sms/send` or `/ussd/send`, or the mock in development.
- Both share one `IOutboundMessenger` interface, so the business logic never knows which one it uses.

### Flow A: report by SMS (live)

1. The worker sends `ekota 4821 1 1` to 21213.
2. Parse the text as keyword, factory, issue and scope. A bad format gets the help reply: `Ekota: send ekota <factory> <issue 1-4> <where 1-3>. Eg ekota 4821 1 1`.
3. Seal and store the report, then reply `Ekota: Sealed. It opens only if others report the same. Ref 7Q2K`.
4. `ekota status 7Q2K` replies `Ref 7Q2K: sealed, waiting for others` or `Ref 7Q2K: case open`. It never reveals the count.

### Flow B: report by USSD (simulator now, live later)

1. `mo-init` with `*213*NNN*4821#`, or plain `*213*NNN#` followed by a screen asking for the factory code.
2. Screen 1 (`mt-cont`): `Ekota 4821. Any problem this month? 1 No 2 Pay/OT 3 Harassment 4 Safety 5 Leave/other`.
3. Input 1 ends with `mt-fin`: `Thank you. Ekota never shows who answered.` Inputs 2 to 5 give issue = input − 1.
4. Screen 2 (`mt-cont`): `Where? 1 My line 2 My floor 3 Whole factory`.
5. Final screen (`mt-fin`): `Sealed. Opens only if others report the same. Ref 7Q2K`.
6. Keep every screen plain ASCII and under 160 characters. Invalid input re-shows the screen prefixed with `Invalid option.` Sessions expire after 2 minutes.

### Flow C: unlock

1. Report k arrives. The API rebuilds the secret, opens every report in the bucket and writes a `Case`.
2. The API pushes `caseOpened` to the dashboard, where the padlock animation plays.
3. Each reporter gets `Ekota: Ref 7Q2K was grouped with others. A case is open with the compliance team.` at their masked address.

## Applink integration and hosting

Applink needs to call us at fixed HTTPS URLs, and we must call Applink from the allow-listed IP (our home IP; kept out of the repo, set as `APPLINK_ALLOWED_IP` in `.env`). The laptop does both: it runs the API and makes the outbound calls. Render acts only as the stable public front door.

### What is already provisioned (APP\_019309, pending approval)

| Setting | Value |
| --- | --- |
| SMS short code and keyword | 21213, `ekota` |
| SMS receiving URL | `https://ekota-api.onrender.com/sms/receive` |
| Subscription notification URL | `https://ekota-api.onrender.com/subscription/notify` |
| Charging | Off for SMS in both directions and for Subscription |
| Number masking | On |
| Allowed host IP | Home IP (private; `APPLINK_ALLOWED_IP` in `.env`) |
| Whitelisted number | One team phone (number kept private) |
| USSD | Not provisioned. Keyword requested from support on 11 Dec |

### Hosting chain

1. **Laptop:** `dotnet run` for the API on `http://localhost:5080` and the custodian on `http://localhost:5090`.
2. **Tunnel:** ngrok with the free static domain (preferred, because its URL never changes), or `cloudflared tunnel --url http://localhost:5080` (its URL changes on every restart).
3. **Render front door (`ekota-api`):** replace the echo placeholder with the `caddy:2` image and the Docker command `caddy reverse-proxy --from :10000 --to https://<tunnel-host> --change-host-header`. When the tunnel URL changes, update only this command.
4. **Before any live test:** check the home IP still matches `APPLINK_ALLOWED_IP` (`golive-check.ps1` does it). If it has changed, email support with the new IP.
5. **Free-tier sleep:** Render sleeps after 15 minutes idle and takes about a minute to wake. Open the URL 2 minutes before recording or the live demo.

### Configuration (`.env`, never committed)

```
APPLINK_MODE=Mock            # Mock | Live
APPLINK_APP_ID=APP_019309
APPLINK_PASSWORD=            # API key emailed on approval
APPLINK_BASE_URL=http://localhost:7070   # the mock; https://api.applink.com.bd when live
CUSTODIAN_URL=http://localhost:5090
CUSTODIAN_TOKEN=             # random, shared by the API and the custodian
CUSTODIAN_KEY=               # 32 random bytes, base64, custodian only
SEAL_THRESHOLD=5
```

### Applink rules we must follow (from the official skill)

- Branch on `statusCode`, never on the HTTP status. Applink returns HTTP 200 for errors.
- `destinationAddresses` is always an array. Send addresses as `tel:880…` with no `+`.
- Treat `sourceAddress` as opaque, because it is a masked hash. Never parse it.
- Acknowledge every callback with `{"statusCode":"S1000","statusDetail":"Success"}` before doing any work.
- Make handlers idempotent: deduplicate on `requestId`.
- Never log the subscription-notify `password`, OTPs or message bodies.
- For USSD: echo `sessionId`, end every path with `mt-fin`, keep screens plain ASCII under 160 characters.

### Go-live checklist (when the approval email arrives)

- [ ] Put the API key in `.env` and set `APPLINK_MODE=Live`
- [ ] Run the skill's `smoke-test` against the live API (subscription `query-base` is the cheapest check)
- [ ] Send a test SMS to the whitelisted phone and confirm it arrives
- [ ] Text `ekota 4821 1 1` from that phone and see it reach `/sms/receive` through Render and the tunnel
- [ ] Record this working on camera for the video

## Team split and schedule

Three parallel workstreams meet at shared contracts that are fixed in the skeleton tonight. Integration starts Saturday evening, and submission is due Monday by 6 PM, leaving six hours of buffer.

### Who owns what

| Person | Workstream | Owns | Proposal pages |
| --- | --- | --- | --- |
| Mahir (Team Lead) | API and Applink | `Ekota.Api`, `Ekota.Core`, `Ekota.Applink`, hosting chain, go-live, integration, final submission | P5 Technical, P6 Applink and flows |
| Teammate 1 | Seal engine | `Ekota.Seal`, `Ekota.Custodian`, both test projects, `THREAT_MODEL.md` | P8 Blank Page (seal diagram), technical review of P5 |
| Teammate 2 | Frontend and story | `web/` (dashboard, phone simulator, DB view), demo video edit | P1–P4, P7 business plan |

### Contracts frozen tonight (change only by agreement)

- `Ekota.Core/Contracts`: `ISealService` (`SealAsync`, `TryOpenAsync`), `ICustodianClient`, `IOutboundMessenger`, and the DTOs `BucketView`, `CaseView` and `OutboundView`
- The SignalR event names and payloads from the endpoints table
- The issue and scope codes, and the SMS and USSD texts, from the flows section

### Git workflow

- GitHub repo `Ekota`, public before submission. Branches `feat/api`, `feat/seal`, `feat/web`.
- Small pull requests into `main`, which must build and pass tests. The Team Lead merges.
- Never commit `.env`, API keys or the custodian key.
- Every commit is new work for this hackathon. Note AI-tool use in `docs/DISCLOSURES.md`.

### Schedule (BST)

| When | Mahir | Teammate 1 | Teammate 2 |
| --- | --- | --- | --- |
| Fri 11 Dec, 10 PM–1 AM | Scaffold the repo, contracts and CLAUDE.md; push to GitHub | Read the plan; set up .NET 8 | Read the plan; set up Node 20 |
| Sat 12, 9 AM–1 PM | SMS and USSD parsers, intake pipeline, Applink client against the mock | Prime field, Shamir, Lagrange, AES-GCM, HKDF + property tests | Dashboard bucket grid and case view against mocked data |
| Sat 12, 2–6 PM | Buckets, unlock, SignalR, outbox, sim endpoints | Custodian service, `/seal/issue`, token auth, leakage test | Phone simulator (USSD screens, SMS inbox), DB view |
| Sat 12, 7–11 PM | **Integration 1:** simulator → seal → unlock → dashboard, end to end on one laptop (all three) |  |  |
| Sun 13, 9 AM–1 PM | Hosting chain: tunnel + Render Caddy; go live if approved | THREAT\_MODEL.md; review the API's seal usage | Unlock animation and polish; proposal pages P1–P4 |
| Sun 13, 2–6 PM | Live SMS test on the whitelisted phone; fix bugs | P8 seal diagram; review P5 | P7 business plan; video storyboard |
| Sun 13, 7–10 PM | **Record the demo video** (all three); Mahir writes P5–P6 |  |  |
| Mon 14, 9 AM–1 PM | README, final merge, make the repo public | Final test run; disclosures | Edit the video (under 2 minutes) and assemble the PDF |
| Mon 14, by 6 PM | **Submit the form:** PDF, GitHub link, video (deployed URL is optional: not submitted) |  |  |

If Applink approval hasn't arrived by Sunday 1 PM, the Team Lead phones +880 1959 97 93 76. The video then shows live SMS if approved, or the mock plus simulator, stated honestly.

## Testing, acceptance and submission

The build is done when the 7-step demo below runs twice in a row without a manual fix, and `dotnet test` passes.

### Acceptance demo (must pass before recording)

1. `POST /api/demo/reset`; the dashboard shows no buckets.
2. From the simulator, phone `sim-01` reports factory 4821, Pay/OT, My line through USSD. The dashboard shows one bucket "1 of 5, SEALED" and the phone shows a Ref code.
3. The DB view shows that bucket's row with ciphertext only. A search on the DB view for "Pay", "line" or "sim-01" finds nothing. Search for words, not the bare code: the hex and decimal columns hold only 0–9 and A–F, so a word with other letters can never match by chance, while "4821" turns up in about 1 row in 100 at random. The `Factories` table lists factory codes in plain text by design, so search the sealed rows, not the whole database file.
4. `sim-01` reports again in the same bucket, and the count stays at 1.
5. Phones `sim-02` to `sim-04` report the same, giving "4 of 5". One of them uses SMS text instead of USSD.
6. `sim-05`, or the real whitelisted phone when live, sends the fifth report. The bucket opens, the case shows "Factory 4821, Pay/OT, My line, 5 reports", and all five phones get the case-open SMS.
7. A report in another bucket (4821, Safety) stays sealed at "1 of 5".

### Automated tests

| Test | Project | Owner |
| --- | --- | --- |
| Threshold properties 1–6 (Seal spec) | `Ekota.Seal.Tests` | Teammate 1 |
| SMS parser: valid, invalid and extra-space inputs | `Ekota.Api.Tests` | Mahir |
| USSD state machine: every path ends in `mt-fin`; screens are ASCII and under 160 characters | `Ekota.Api.Tests` | Mahir |
| Callback contract: each endpoint returns S1000 JSON even for malformed bodies | `Ekota.Api.Tests` | Mahir |
| End-to-end acceptance steps 1–7 through `WebApplicationFactory` with a fake custodian and messenger | `Ekota.Api.Tests` | Mahir + Teammate 1 |

### Measured numbers for the proposal (report only what we measure)

- p95 server time per callback (log the Stopwatch, run 100 simulated reports)
- Screens and taka per report: USSD 3 screens, SMS 1 message, both free to the worker as configured
- Test counts and pass rate

### Submission checklist (14 Dec)

- [ ] Proposal PDF, 8 pages in English, with page 6 showing the API sequence and user flows
- [ ] Public GitHub repo with README, run steps, THREAT\_MODEL.md and DISCLOSURES.md
- [ ] Demo video under 2:00, in English, showing Applink working (live SMS, or the mock stated honestly)
- [x] Deployed URL: optional on the form (checked 13 Dec), not submitted. Ekota runs on the laptop, so a public link would be down whenever the laptop is off
- [ ] Form submitted by the Team Lead before 6 PM; screenshot of the confirmation saved

### Risks and fallbacks

| Risk | Fallback |
| --- | --- |
| Applink approval late | Demo against the official mock; say so in the video and PDF; keep phoning support |
| USSD keyword never assigned | USSD shown on the simulator; SMS keyword is the live channel |
| Home IP changes | Check api.ipify.org before each live session; email support the new IP |
| Render cold start during the live demo | Open the URL 2 minutes before; keep the laptop and tunnel running |
| Seal bugs late on Sunday | Property tests run on every commit from Saturday morning |
| Frontend not finished | The dashboard is the priority; the DB view can be a plain table |
