# Ekota (একতা) — No one reports alone

Garment workers report workplace problems from any Banglalink phone, by SMS or USSD. Each report is sealed
with Shamir secret sharing and stays unreadable, even to the Ekota team, until enough different workers at the
same factory report the same issue. Then it opens as a corroborated case for the compliance team, and every
reporter gets an SMS update through their masked number.

Built for **AppQuest 2.0** (Applink × hSenid Mobile × Banglalink) by **Team Ouroboros** (Inter-University track).
Theme 4 · Category 12: Cybersecurity, Digital Identity & Privacy.

> Status: in active development for the 14 Dec 2026 submission. See `docs/IMPLEMENTATION_PLAN.md`.

## Applink integration
| API | Use |
| --- | --- |
| SMS (MO + MT), short code 21213, keyword `ekota` | Report by text: `ekota <factory> <issue 1-4> <where 1-3>`; sealed reference and case updates by SMS |
| Subscription | Opt-in to free monthly check-in reminders |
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

## Going live
`deploy/render-forwarder/README.md` covers the public front door (Render + Caddy → tunnel → laptop) and the
callback key. Run `.\scripts\golive-check.ps1` before every live session. The API's endpoints and payloads are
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
