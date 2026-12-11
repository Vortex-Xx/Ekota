# Ekota — instructions for Claude Code

Ekota is Team Ouroboros's AppQuest 2.0 entry (Inter-University track). Garment workers report workplace
problems from any Banglalink phone via SMS or USSD; each report is sealed with Shamir secret sharing and
opens only when k different workers report the same issue in the same bucket.

**Read `docs/IMPLEMENTATION_PLAN.md` before any task.** It is the source of truth for scope, contracts,
the seal spec, endpoints, flows, owners and the schedule. Deadline: **14 Dec 2026, 11:59 PM BST**
(team target: submit by 6 PM).

## Stack
- .NET 8, ASP.NET Core minimal APIs, EF Core + SQLite, SignalR, xUnit — solution `Ekota.sln`
- React + Vite + TypeScript in `web/` (builds into `src/Ekota.Api/wwwroot`)
- Applink (Banglalink) APIs: SMS + Subscription provisioned in APP_019309; USSD keyword pending
- Applink contract, C# templates and the local mock server: `.claude/skills/applink/` (run `scripts/setup.ps1` once).
  Use the `applink` skill for anything touching Applink.

## Workstreams and file ownership
| Owner | Paths |
| --- | --- |
| Mahir (Team Lead) | `src/Ekota.Api`, `src/Ekota.Core`, `src/Ekota.Applink`, `deploy/`, `tests/Ekota.Api.Tests` |
| Teammate 1 (Seal) | `src/Ekota.Seal`, `src/Ekota.Custodian`, `tests/Ekota.Seal.Tests`, `docs/THREAT_MODEL.md` |
| Teammate 2 (Web) | `web/` |

Stay inside your workstream's paths unless the person you are working with explicitly asks otherwise.

## Frozen contracts — do not change without team agreement
- `src/Ekota.Core/Contracts/Contracts.cs` and its mirror `web/src/lib/contracts.ts`
- `src/Ekota.Core/Messages.cs` (every SMS/USSD text: plain ASCII, < 160 chars)
- Issue codes 1–4, scope codes 1–3, bucket label `"{factory}|{issue}|{scope}|{yyyy-MM}"`

## Non-negotiable rules
- Applink: branch on `statusCode`, never HTTP status; `destinationAddresses` is an array; acknowledge every
  callback with `{"statusCode":"S1000","statusDetail":"Success"}` before doing work; dedupe on `requestId`.
- Treat subscriber addresses as opaque (they are masked hashes). Never parse them.
- Never log message bodies, OTPs, the subscription-notify `password`, API keys or the custodian key.
- Never commit `.env`, keys, or anything under `.claude/skills/applink/` (proprietary licence).
- The API must never hold custodian key K or a bucket secret below threshold. No plaintext factory/issue/phone
  in the database before a bucket opens.
- Crypto: only .NET built-ins (HMAC-SHA256, HKDF, AES-GCM, BigInteger). No custom ciphers, no extra crypto packages.
- No LLM/AI features in the product.
- Use synthetic test data only (AppQuest rule). Demo factories: 4821, 5307, 6150.

## Commands (Windows PowerShell, repo root)
- First time: `.\scripts\setup.ps1`
- Run everything: `.\scripts\dev.ps1` (mock :8089, custodian :5090, API :5080, web :5173)
- Build / test: `dotnet build Ekota.sln` · `dotnet test Ekota.sln`
- Web: `cd web; npm run dev` · `npm run build`

## Definition of done
`dotnet test` passes, `npm run build` passes, and the 7-step acceptance demo in the plan runs twice in a row.

## Git
Branches `feat/api`, `feat/seal`, `feat/web`; small PRs into `main`; `main` must build and pass tests.
Record AI-tool use in `docs/DISCLOSURES.md`.
