# Disclosures (AppQuest 2.0 rules: declare earlier work, open-source and AI tool use)

## Applink integration status (14 Dec 2026)

Applink approved APP_019309 for testing on 14 Dec, but Ekota is **not yet connected to the live platform**. Everything shown, tested and filmed runs against **Applink's official mock server**, which checks every request against Applink's published contract. Two things stand between us and live traffic: Applink accepts calls only from an allow-listed **static IPv4 address**, and we have none (our one machine is a laptop on a home connection whose IP changes); and Applink's callbacks need a **public HTTPS server**, which we have not deployed (the Render URL serves only a placeholder). Going live needs a small server with a static IPv4 (about $5 a month), its IP allow-listed by Applink, and our callback URLs pointed at it. USSD is paused by Applink for all new codes.

## Earlier work
None. All code in this repository was written during AppQuest 2.0 (from 11 Dec 2026).

## AI tools
- Claude (Anthropic) was used for research, planning, the project skeleton and coding assistance via Claude Code.
- Every team member records significant AI-assisted work here as it happens.
- 11 Dec (Mahir): Claude Code verified the skeleton builds and tests pass, made `scripts/setup.ps1` robust to
  native-tool stderr on Windows PowerShell 5.1, and set up the Git repository and branches.
- 12 Dec (Mahir): Claude Code wrote the API workstream on `feat/api` (SMS parser, USSD state machine, EF Core
  model, Applink client adapted from the official C# template, intake pipeline, seal orchestration, callbacks,
  simulator and dashboard endpoints) and its tests.
- 12 Dec (Mahir): Claude Code added public-URL hardening (local-only demo endpoints, callback key, reply limits),
  `Server-Timing` measurement with `scripts/measure.ps1`, `scripts/golive-check.ps1`, and the README run steps.
- 12 Dec (Mahir): Claude Code reviewed the API workstream code and fixed what it found (log redaction, settings
  parsing, public outbox and DB view, reply limiting, unlock robustness, Applink per-recipient checks), with
  regression tests in `tests/Ekota.Api.Tests/ReviewFixTests.cs`.
- 12 Dec (Teammate 1): Claude Code wrote the Seal workstream on `feat/seal`: the seal primitives (GF(2^521-1),
  Shamir, HKDF, AES-GCM), `CustodianCore` and the custodian service `/seal/issue`, `SealOpener`, the property,
  custodian, opener and SQLite leakage tests and benchmarks, `docs/THREAT_MODEL.md` (including a review of the
  API's seal usage) and the page 8 draft `docs/proposal/P8.md`. It also ran an end-to-end check of the real
  custodian with the API. Only .NET built-in cryptography is used; no crypto packages were added.
- 12 Dec (Mahir): Claude Code applied two findings from Teammate 1's review of the API's seal usage: a startup
  check that the custodian's k equals `SEAL_THRESHOLD` (R5), and unlocking buckets through `SealOpener` (R4),
  with tests in `tests/Ekota.Api.Tests/SealReviewTests.cs`.
- 13 Dec (Mahir): Claude Code made acceptance step 3 independent of chance digit matches (review finding R6) in
  the test and the plan, and ran `scripts/measure.ps1` for the server-time numbers in the README.
- 13 Dec (Mahir): with the team's agreement, Claude Code added `Messages.TryAgainLater` and the reply it sends
  (SMS, or the final USSD screen) when a report cannot be sealed, with tests in `TryAgainLaterTests.cs`.
- 13 Dec (Teammate 2): Claude Code wrote the Web workstream on `feat/web`: the dashboard (live bucket grid,
  unlock animation, opened cases, demo reset), the phone simulator (USSD dialer and screens, SMS thread, phones
  `sim-01` to `sim-05` with unread badges, a quick report that presses the keys screen by screen), the DB view
  (sealed rows as hex, with a search that shows the plaintext is absent), and the shared API client and SignalR
  hooks. It ran the 7-step acceptance demo through the UI in headless Chrome, twice in a row, against both the
  Vite dev server and the build served by the API.
- 13 Dec (Mahir): Claude Code ran the 7-step acceptance demo through the merged web app, drafted proposal pages
  P5 (technical design) and P6 (Applink and user flows) from the code and the measured numbers, and drew the P6
  sequence diagram (`P6-sequence.svg`, rendered to PNG with headless Edge). It also removed the unused CORS policy
  and quieted framework log lines, so a live session log shows only Ekota's own lines (`LogNoiseTests.cs`).
- 13 Dec (Mahir, asked to finish every open coding task across the workstreams): Claude Code built Applink
  Subscription (`ekota join` / `ekota stop`, a consent log keyed by `CONSENT_KEY`, and the monthly `tel:all`
  reminder behind `EKOTA_REMINDERS`), the phone page's Monthly reminder card in `web/`, a `-RotateKeys` switch in
  `scripts/setup.ps1`, and marked review findings R4 to R6 fixed in `THREAT_MODEL.md`, with tests in
  `SubscriptionTests.cs`. It used the Applink skill's contract and validator for every new request body.
- 14 Dec (Mahir): Claude Code read Applink's approval and support emails with Mahir's permission and, from them,
  added `scripts/set-live.ps1` (asks for the API key hidden: the key was in the email Claude read, but Claude did not copy it
  into any file, command or message), recorded Applink's
  subscriber notifications (`START ekota` / `STOP ekota`) in the consent log with an API-key check, updated page 6's
  statuses (approved for testing; USSD paused by Applink), and drafted the IP whitelisting reply for Mahir to send.
- 14 Dec (Mahir): Claude Code reviewed the whole codebase at Mahir's request. It found, and proved with throwaway
  tests, that the custodian token alone can mint shares and open a bucket early (threat model L9) and that forged
  Applink callbacks can open one without a callback key (L10). It added the custodian's issuance ledger
  (`GET /audit`), `set-live.ps1 -CallbackBase` and a Live-mode startup warning, checked factory codes against the
  registry, stopped case-folding addresses before the consent hash, reworded the "unreadable even to Ekota" claims
  in the README, pages 1, 2 and 8, the video script and the dashboard, and added the tests in `WholeReviewTests.cs`
  and `CustodianServiceTests.cs`.

## Open-source libraries and services
- .NET 8 / ASP.NET Core / EF Core / SignalR (MIT)
- React, Vite, TypeScript, @microsoft/signalr (MIT)
- xUnit (Apache-2.0)
- Applink-as-a-Skill by hSenid Mobile: used locally as a development aid under its licence; not redistributed in this repo.
- Render (hosting of the public front door), ngrok or Cloudflare Tunnel (tunnelling)

## Data
Only synthetic test data. No real subscriber data is used.
