# Ekota prompt playbook (Claude Code)

Three people work in parallel from now to submission. Each person runs **their own prompts in order**, one
at a time, in Claude Code opened at the repo root (`claude`). Claude Code reads `CLAUDE.md` automatically.
Move to the next prompt only when the current one's **Done when** is true.

Nobody needs to message anybody to get unblocked: the git checkpoints below are the hand-offs. If a
checkpoint is late, keep working on your own mock or fake and use the **Sync** prompt when it lands.

| Person | Workstream | Branch | Prompts |
| --- | --- | --- | --- |
| Mahir (Team Lead) | API, Applink, hosting, integration | `feat/api` | M0–M9 |
| Teammate 1 | Seal engine + custodian | `feat/seal` | S0–S7 |
| Teammate 2 | Web + proposal and video | `feat/web` | W0–W8 |

## Checkpoints (BST)

| When | Checkpoint | Who does it |
| --- | --- | --- |
| Fri 11 Dec, ~11 PM | **C0**: repo on GitHub, branches pushed, both teammates invited | Mahir (M0) |
| Sat 12, ~2 PM | **C1**: Seal primitives + tests merged to `main` | Teammate 1 (S1) |
| Sat 12, ~6 PM | **C2**: API v1 (fake seal) and custodian merged to `main` | Mahir (M4), Teammate 1 (S3) |
| Sat 12, ~9 PM | **C3**: real seal wired; acceptance demo passes on Mahir's laptop | Mahir (M5) |
| Sat 12, ~10 PM | **C4**: web talking to the real API merged | Teammate 2 (W5) |
| Sun 13, ~1 PM | **C5**: hosting chain live (Render → tunnel → laptop) | Mahir (M6) |
| Sun 13, 7–10 PM | **C6**: demo video recorded (everyone together) | All |
| Mon 14, 1 PM | **C7**: code freeze; repo public | Mahir (M9) |
| Mon 14, by 6 PM | **C8**: submission form sent | Mahir |

## Prompts everyone can use at any time

**Sync** (run after any checkpoint, and every morning):
```
Fetch origin. Show me what changed on main since my branch last merged it, in plain words, and tell me whether
any of it affects my workstream (per CLAUDE.md ownership). Then merge origin/main into my branch, resolve any
conflicts without touching files I don't own, run dotnet build, dotnet test and (if web/ changed) npm run build,
and report the results.
```

**Status** (before you stop for the night):
```
Summarize what I finished today, what is half-done, and what the next prompt in docs/PROMPTS.md for my
workstream is. Commit and push everything that builds. List anything that blocks me and which checkpoint
would unblock it.
```

**Stuck** (when something fails twice):
```
Stop and diagnose. Show me the exact error, the likely cause, and two possible fixes with their trade-offs.
Don't change frozen contracts or files outside my workstream. Pick the safest fix, apply it, and prove it works
with a test.
```

---

## Mahir: API, Applink, hosting, integration (`feat/api`)

**M0. Setup and repo (tonight)**
```
Read CLAUDE.md and docs/IMPLEMENTATION_PLAN.md fully. Run .\scripts\setup.ps1. The .NET skeleton was written
without a compiler, so fix build errors until `dotnet build Ekota.sln` and `dotnet test Ekota.sln` pass. Don't
change the frozen contracts except to fix compile errors. Then git init, commit, and use the gh CLI to create a
PRIVATE GitHub repo "Ekota", push main, create and push branches feat/api, feat/seal and feat/web. Print the repo
URL and the exact gh command to invite my two teammates as collaborators (I'll give you their usernames).
Switch to feat/api.
```
Done when: build and tests are green, the repo URL is printed, and the teammates are invited (**C0**).

**M1. Data and parsers**
```
On feat/api, implement in Ekota.Core: the EF Core SQLite EkotaDbContext with the tables from the plan
(Factories, SealedReports with a unique index on (Tag, X), Buckets, Cases, RefCodes, Outbox), seeded with the demo
factories 4821, 5307 and 6150; the SMS parser for "ekota <factory> <issue 1-4> <scope 1-3>" and "ekota status
<ref>" (case-insensitive, tolerant of extra spaces, with SmsHelp on bad input); and a RefCode generator (4
chars, no ambiguous characters). Unit tests for every parser branch. Commit.
```

**M2. USSD state machine, outbox, SignalR**
```
Implement the USSD state machine for Flow B in the plan as a pure class (input: session state and the
mo-init/mo-cont message; output: next screen, final flag, and an optional ReportIntake). Support both
*213*NNN*4821# and *213*NNN# followed by a factory-code screen. Invalid input re-shows the screen with
Messages.InvalidPrefix. Use IMemoryCache sessions with a 2-minute TTL behind an interface. Implement
IOutboundMessenger: tel:sim-* goes to the SignalR "outbound" event, everything else to Applink. Write every send
to Outbox. Tests: every path ends final, screens are ASCII and under 160 characters, invalid input handling,
session expiry. Commit.
```

**M3. Applink client and callbacks**
```
Use the applink skill. Build Ekota.Applink from .claude/skills/applink/templates/csharp, adapted to our
ApplinkSettings (env vars APPLINK_MODE, APPLINK_APP_ID, APPLINK_PASSWORD, APPLINK_BASE_URL). Implement SMS send
and USSD send; branch on statusCode; never log credentials or bodies. Wire /sms/receive, /ussd/receive and
/subscription/notify: acknowledge S1000 first, dedupe on requestId, and hand the work to a Channel-based
background queue. Redact the "password" field in subscription notify. Run against the mock
(node .claude/skills/applink/scripts/mock-applink.mjs --port 8089) and use the skill's test-callbacks script to
prove our callbacks accept the real payload shapes. Tests for the S1000 ack, including malformed bodies. Commit.
```

**M4. Intake pipeline with a fake seal, then merge (C2)**
```
Implement a temporary FakeSealService : ISealService (in-memory, threshold from SEAL_THRESHOLD) so the whole
flow runs: SMS or USSD intake -> seal -> reply "Sealed. Ref X" -> bucketUpdated over SignalR -> at k, caseOpened +
case-opened SMS to every reporter. Implement /api/buckets, /api/cases, /api/cases/{id}, /api/db/sealed,
/api/sim/sms, /api/sim/ussd and /api/demo/reset (dev only). Sealed buckets must expose only tag and count. Add a
WebApplicationFactory test that runs acceptance demo steps 1, 2, 4, 5, 6 and 7 against the fake. Then merge
origin/main into feat/api, push, open a PR to main titled "API v1 (fake seal)", and merge it if CI is green.
```
Done when: the PR is merged (**C2**, API side).

**M5. Wire the real seal (C3)**
```
Run the Sync prompt first; main should now contain Teammate 1's Seal primitives, custodian, CustodianHttpClient
and SealOpener. Replace FakeSealService with the real SealService per the Seal spec: for each report, make a
fresh data key, call the custodian, AES-GCM-encrypt the payload {issue, scope, refCode, maskedReplyTo, channel,
submittedDay}, store only {tag, x, y, wrappedDk, nonce, ciphertext, createdDay, channel}, dedupe on (tag, x),
and at count >= k open the bucket with SealOpener, write the Case, send the SMS, and push caseOpened. Reports that
arrive after opening are opened immediately. Prove that no factory code, issue or phone number appears in plain
text in the SQLite file below the threshold (add it to the acceptance test). Run the full 7-step acceptance demo
twice through .\scripts\dev.ps1 and the web simulator. Commit, PR, merge.
```
Done when: the acceptance demo passes twice (**C3**).

**M6. Hosting chain (C5)**
```
Help me set up the hosting chain in deploy/render-forwarder/README.md. Install and configure ngrok with my free
static domain (or cloudflared if ngrok fails), pointing at http://localhost:5080. Give me the exact Render
settings to change service ekota-api to the caddy:2 image with the reverse-proxy Docker command. Then verify with
curl that https://ekota-api.onrender.com/health and a POST to /sms/receive both reach my laptop and return S1000.
Add a scripts/live.ps1 that starts the tunnel and checks that my public IP still equals the allow-listed IP (warn
loudly if not).
```

**M7. Go live (when the Applink approval email arrives)**
```
Applink approved APP_019309. Using the applink skill's go-live checklist: put my API key in .env (never commit
it), set APPLINK_MODE=Live and APPLINK_BASE_URL=https://api.applink.com.bd, and run the skill's smoke test
(subscription query-base first). Send a test SMS to the whitelisted phone. Then I'll text "ekota 4821 1 1" to 21213
from that phone; watch the logs and confirm the full round trip (sealed reply received). Fix anything that fails
and add a regression test for it.
```
If approval hasn't come by Sun 1 PM: phone +880 1959 97 93 76, and keep demoing on the mock.

**M8. Numbers and docs for the proposal**
```
Measure p95 server time per callback over 100 simulated reports (Stopwatch logging; remove it afterwards or keep
it behind a flag) and count screens and taka per report. Write README sections: architecture, how to run, how to
demo, Applink integration (APIs, flows, IDs), and test results. Then draft proposal page 5 (Technical
implementation) and page 6 (Applink integration: APIs used and user flows, with a sequence of the SMS report and
unlock) as docs/proposal/P5.md and docs/proposal/P6.md, using only measured numbers.
```

**M9. Freeze and submit (C7, C8)**
```
Code freeze check: merge all open PRs that are green; run dotnet test, npm run build and the acceptance demo once
more; confirm .env and the applink skill folder are not tracked (git ls-files); update docs/DISCLOSURES.md with
the AI tool use; tag v1.0-submission; make the GitHub repo public with gh. Then give me a final checklist for the
submission form: PDF, repo URL, video link, deployed URL https://ekota-api.onrender.com.
```

---

## Teammate 1: Seal engine and custodian (`feat/seal`)

**S0. Setup**
```
Clone <REPO URL> into D:\Ekota (or any folder), checkout feat/seal, run .\scripts\setup.ps1. Read CLAUDE.md and
docs/IMPLEMENTATION_PLAN.md, especially "Seal engine specification". Explain the scheme back to me in simple terms
(what is a share, why k-1 shares reveal nothing, what the custodian does), because I'll present it to the jury.
```

**S1. Primitives and property tests (C1)**
```
Implement src/Ekota.Seal/SealPrimitives.cs exactly to spec using only .NET built-ins: GF(p) with p = 2^521 - 1;
Prf = HMAC-SHA256 in counter mode to 66 bytes, then mod p; Horner evaluation; Lagrange interpolation at 0;
DeriveWrapKey = HKDF-SHA256 (info "ekota-wrap-v1") from the secret's fixed-length big-endian bytes; AES-256-GCM
with layout nonce(12)||ciphertext||tag(16); NewDataKey = 32 random bytes. Replace every skipped test in
ShamirPropertyTests.cs with real tests for properties 1-6, using randomized k (3..7) and n (k..3k). All tests
pass. Commit, push, open a PR "Seal primitives" and merge it to main once green (Mahir may merge).
```
Done when: merged (**C1**).

**S2. Custodian service**
```
Implement src/Ekota.Custodian: POST /seal/issue {bucketLabel, reporterId, dataKey(base64)} ->
{tag, x, y, wrappedDk(base64)}. Check the X-Custodian-Token header against env CUSTODIAN_TOKEN (constant-time
compare, 401 otherwise). Key K = base64 env CUSTODIAN_KEY (exactly 32 bytes; fail at startup otherwise). Derive the
coefficients, tag and x as in the spec (x = 1 if it comes out 0), compute y with Horner, and wrap the data key with
AES-GCM under DeriveWrapKey(a_0). Stateless; never log request bodies; never return a_0. Tests with
WebApplicationFactory: auth, deterministic tag and x for the same inputs, different x for different reporters,
and k issued shares rebuilding a secret that unwraps every wrappedDk.
```

**S3. Client and opener for the API (C2)**
```
Add a reference from Ekota.Seal to Ekota.Core. Implement CustodianHttpClient : ICustodianClient (typed
HttpClient, base URL from CUSTODIAN_URL, token header, 5s timeout) and SealOpener with
Open(IReadOnlyList<(string X, string Y, byte[] WrappedDk, byte[] Nonce, byte[] Ciphertext)> rows) -> the
decrypted payload bytes, which rebuilds the secret from any k rows and throws a clear exception if fewer than k or
decryption fails. Add an extension AddEkotaSeal(this IServiceCollection, IConfiguration) that registers both.
Tests for both. Merge origin/main, push, PR "Custodian + client + opener", merge when green.
```
Done when: merged (**C2**, seal side).

**S4. Leakage and performance evidence**
```
Write a test that seals 4 reports (k = 5) into a SQLite file through the real API pipeline (or a minimal harness
with the same storage shape if the API isn't merged yet) and asserts the file contains none of: the factory code,
the issue label, or the reporter IDs. Then benchmark (Stopwatch, 1,000 runs) the custodian issue call and
SealOpener.Open for k = 5 and k = 10, and write the results into docs/THREAT_MODEL.md under "Evidence".
```

**S5. Integration support (Sat evening, with Mahir)**
```
Run the Sync prompt. Pull feat/api's latest work and review how SealService uses the custodian and SealOpener
against the spec. List any deviation, especially anything that stores plaintext, logs secrets, or opens below
threshold. Fix issues in Seal-owned files; for API files, write the exact fix as a PR comment for Mahir.
```

**S6. Threat model and page 8**
```
Finish docs/THREAT_MODEL.md: assets, parties, trust boundaries, what each party can learn, known limits
(intake sees plaintext; custodian + operator collusion; several SIMs), mitigations, and test evidence. Then draft
proposal page 8 (Blank Page Challenge) as docs/proposal/P8.md: a one-picture explanation of "sealed until
corroborated" (describe the diagram precisely so Teammate 2 can draw it: 5 phones -> 5 shares -> padlock opens at
5/5), plus three numbers from our tests. Then review docs/proposal/P5.md for technical accuracy.
```

**S7. Final test pass (Mon morning)**
```
On main: run all tests, run the acceptance demo twice with .\scripts\dev.ps1, try to break the seal (duplicate
reporter, wrong token, tampered ciphertext, k-1 reports) and report results. Make sure docs/DISCLOSURES.md lists
the AI and open-source use from our workstream.
```

---

## Teammate 2: Web, proposal and video (`feat/web`)

**W0. Setup**
```
Clone <REPO URL>, checkout feat/web, cd web, npm install, npm run dev. Read CLAUDE.md and
docs/IMPLEMENTATION_PLAN.md, especially "Data model, API contracts and user flows" and "Acceptance demo". Never
change web/src/lib/contracts.ts. Summarize the three pages I'm building and the SignalR events they use.
```

**W1. Mock data layer and dashboard**
```
Create web/src/lib/api.ts with the same functions the real API will offer (getBuckets, getCases, getSealedRows,
simSms, simUssd, reset) and a live-events subscription, backed by web/src/lib/mockApi.ts that simulates reports
arriving and a bucket opening at 5/5. Choose real or mock with VITE_USE_MOCK. Build #/dashboard: a grid of sealed
buckets shown ONLY by short tag with a progress ring "3 of 5" and a SEALED badge (never factory or issue while
sealed), and a case list below. Clean CSS, readable on a projector (large type, high contrast). npm run build
passes. Commit.
```

**W2. The unlock moment**
```
When caseOpened arrives, play a clear 1.5-second padlock-opening animation on that bucket, then reveal
"Factory 4821 · Pay/OT · My line · 5 reports" and move it into the case list with a highlight. Respect
prefers-reduced-motion. This is the demo's key shot, so make it look excellent. Commit.
```

**W3. Phone simulator**
```
Build #/phone: five feature phones side by side (sim-01..sim-05). Each has a small monochrome screen, a numeric
keypad with call and end buttons, and a tab for its SMS inbox with a compose box. USSD: dialing a code such as
*213*356*4821# sends mo-init via simUssd; the screen shows the text from "outbound" events for that phone; typing
a digit and pressing call sends mo-cont; when final is true, the session ends. SMS: compose "ekota 4821 1 1" ->
simSms; inbox shows outbound SMS for that phone. Monospace and ASCII. Also add a "fill demo" button that files
the same report from sim-01..sim-04, so a fifth phone can trigger the unlock live. Commit.
```

**W4. Database view**
```
Build #/db: a table of getSealedRows() showing tag, x, y and ciphertext as truncated hex with a copy button, and
the caption "This is everything Ekota stores. Nobody can read it below the threshold." Add a search box: typing
"4821" shows "0 matches", which is the proof shot for the video. Commit, merge origin/main, push, PR "Web v1
(mock)", merge when green.
```

**W5. Switch to the real API (C4, after Mahir's C2 merge)**
```
Run the Sync prompt. Switch api.ts to the real endpoints (/api/*) and the SignalR hub /hubs/live with
@microsoft/signalr (automatic reconnect), with VITE_USE_MOCK=false by default. Run .\scripts\dev.ps1 at the repo
root and walk through acceptance demo steps 1-7 using the phone simulator. Fix any shape mismatches on the web
side only, and list API-side mismatches for Mahir in the PR description. PR "Web v2 (real API)", merge when green.
```

**W6. Polish**
```
Polish for the video and projector: a header with the Ekota name and tagline "No one reports alone", a demo reset
button (calls reset, dev only), empty states, a loading state, and a 1280x720 layout check for all three pages.
npm run build passes and outputs to src/Ekota.Api/wwwroot. Commit and PR.
```

**W7. Proposal pages and video script (Sunday)**
```
Read docs/STRATEGY.md (research, evidence and sources) and docs/IMPLEMENTATION_PLAN.md. Draft proposal pages as
docs/proposal/P1.md (project name, brief description, team: Team Ouroboros, Inter-University, AUST), P2.md
(executive summary), P3.md (problem), P4.md (solution) and P7.md (revenue model, 6-month plan, promotion and
marketing plan). Each must fit one A4 page, in plain English, citing sources by name. No invented statistics:
mark anything unverified with [CHECK]. Then write docs/proposal/VIDEO_SCRIPT.md: a 2:00 shot list with timestamps,
on-screen action, and narration that fits the time when read aloud.
```

**W8. Assemble (Monday morning)**
```
Assemble docs/proposal/P1-P8 into one 8-page A4 PDF in English (consistent headings, page numbers, page 8 the seal
diagram described in P8.md, drawn as clean SVG). Give me the exact export steps you used. Then help me cut the
recorded video to at most 2:00 following VIDEO_SCRIPT.md, with burned-in English captions, and tell me the final
duration.
```

---

## Rules for everyone
- One prompt at a time; check its **Done when** before moving on.
- Commit small and often; never commit `.env`, keys, or `.claude/skills/applink/`.
- Stay in your own folders. Need something from another workstream? Write it in your PR description.
- Note significant AI-assisted work in `docs/DISCLOSURES.md`.
