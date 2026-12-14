# Ekota (একতা) — No one reports alone

Garment workers report workplace problems from any Banglalink phone, by SMS or USSD. Each report is sealed
with Shamir secret sharing and stays sealed until enough different workers at the same factory report the same
issue. A stolen database reveals nothing, and an early opening would show in the key custodian's ledger
(`docs/THREAT_MODEL.md`, L9). Then it opens as a corroborated case for the compliance team, and every
reporter gets an SMS update through their masked number.

Built for **AppQuest 2.0** (Applink × hSenid Mobile × Banglalink) by **Team Ouroboros** (Inter-University track).
Theme 4 · Category 12: Cybersecurity, Digital Identity & Privacy.

> Status: in active development for the 14 Dec 2026 submission. See `docs/IMPLEMENTATION_PLAN.md`.

## Applink integration

**Status: not yet live.** Applink approved APP_019309 for testing on 14 Dec, but Ekota is **not yet connected to the live platform**. Everything shown, tested and filmed runs against **Applink's official mock server**, which checks every request against Applink's published contract. Two things stand between us and live traffic: Applink accepts calls only from an allow-listed **static IPv4 address**, and we have none (our one machine is a laptop on a home connection whose IP changes); and Applink's callbacks need a **public HTTPS server**, which we have not deployed (the Render URL serves only a placeholder). Going live needs a small server with a static IPv4 (about $5 a month), its IP allow-listed by Applink, and our callback URLs pointed at it. USSD is paused by Applink for all new codes.
| API | Use |
| --- | --- |
| SMS (MO + MT), short code 21213, keyword `ekota` | Report by text: `ekota <factory> <issue 1-4> <where 1-3>`; sealed reference and case updates by SMS |
| Subscription | `ekota join` / `ekota stop` for one free reminder SMS a month (a single `tel:all` broadcast; Ekota keeps no subscriber list) |
| USSD | Three-screen reporting flow (keyword requested from Applink; shown on the simulator meanwhile) |
| Number masking | Ekota never sees a reporter's real number |

## Run locally (Windows)
Needs a .NET SDK (8 or later) with the x64 ASP.NET Core 8 runtime, Node 20+ and Git.
```powershell
.\scripts\setup.ps1   # once: restores, installs the Applink skill + mock locally, creates .env with dev keys
.\scripts\dev.ps1     # starts the Applink mock :8089, custodian :5090, API :5080 and web :5173
```
- Dashboard: http://localhost:5173/#/dashboard
- Phone simulator (USSD screens and SMS inbox): http://localhost:5173/#/phone
- Database view (ciphertext only): http://localhost:5173/#/db

Try it without the web app (PowerShell, API running):
```powershell
$sms = @{ from = "sim-01"; text = "ekota 4821 1 1" } | ConvertTo-Json
Invoke-RestMethod -Method Post http://localhost:5080/api/sim/sms -ContentType application/json -Body $sms
Invoke-RestMethod http://localhost:5080/api/buckets      # one bucket: 1 of 5, Sealed
```
Five different `sim-NN` phones reporting the same factory, issue and place open the bucket. Reset with
`Invoke-RestMethod -Method Post http://localhost:5080/api/demo/reset`.

## Test
```powershell
dotnet test Ekota.sln            # seal properties, parsers, USSD paths, callback contract, 7-step acceptance demo
cd web; npm run build            # type-checks and builds the web app into the API's wwwroot
.\scripts\measure.ps1 -Reset     # p50/p95 server time over 100 simulated reports (full stack running)
```

### Measured (13 Dec 2026)
`dotnet test`: 197 API tests and 40 seal tests pass (3 seal benchmarks are opt-in). Server time from
`scripts/measure.ps1` (the API's `Server-Timing` header), two runs of 100 each on the full local stack as the
demo runs it (Debug build through `dotnet run`, k = 5, SQLite, Intel Core i5-12400, Windows 11):

| Measure | p50 ms | p95 ms | max ms |
| --- | --- | --- | --- |
| Report sealed end to end (custodian call, AES-GCM, SQLite write; every 5th report also opens its bucket) | 2.7 – 3.6 | 10.7 – 19.2 | 23.8 |
| Applink callback acknowledged (`S1000` before any work) | 0.1 | 0.1 | 4.9 |

The p95 lands on the bucket openings (20 of the 100 reports rebuild the secret and open 5 reports). Seal-only
timings are in `docs/THREAT_MODEL.md`, section 6.

## Going live
Not done yet: it needs a server with a static IPv4 that Applink allow-lists (see the status above).
`deploy/render-forwarder/README.md` sketches a public front door (Render + Caddy → tunnel → laptop), and
`scripts/set-live.ps1` switches from the mock and sets the callback key. Run `.\scripts\golive-check.ps1` before every live session. The API's endpoints and payloads are
in `docs/API.md`.

## Repository
- `src/Ekota.Api` – callbacks, intake, unlock, dashboard API, SignalR
- `src/Ekota.Core` – contracts, messages, parsers, USSD state machine, data
- `src/Ekota.Seal` – prime field, Shamir, AES-GCM/HKDF
- `src/Ekota.Custodian` – separate key-holding service
- `src/Ekota.Applink` – Applink client
- `web/` – dashboard, phone simulator, database view
- `docs/` – implementation plan, threat model, disclosures

## Disclosures
See `docs/DISCLOSURES.md`.
