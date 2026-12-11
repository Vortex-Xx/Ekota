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
```powershell
.\scripts\setup.ps1   # once: restores, installs the Applink skill + mock locally, creates .env
.\scripts\dev.ps1     # starts mock, custodian, API and web
```
Open http://localhost:5173/#/dashboard and http://localhost:5173/#/phone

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
