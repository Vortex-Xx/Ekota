# Ekota threat model

OWNER: Teammate 1. Draft from the plan; expand by Sunday 13 Dec.

## What Ekota protects
A single worker's report, from the moment it is sealed until k different workers report the same
factory, issue, scope and month.

| Party | Can read a sealed report? | Why |
| --- | --- | --- |
| Factory management | No | Sees only opened cases |
| Someone holding a stolen or seized Ekota database | No | Holds ciphertext and fewer than k shares |
| Ekota operator alone | No | Without key K it cannot derive bucket secrets |
| Custodian alone | No | Holds K but no ciphertexts |
| Operator and custodian together | Yes | Mitigation: independent custodian operator, open source, audits |
| Code changed to log keypresses at intake | Yes | SMS/USSD run no code on the phone; mitigation: published builds, audits |

## Known limits
- Several SIMs held by one person count as several reporters. An opened bucket starts an investigation, never a penalty.
- SMS messages stay in the phone's inbox; USSD sessions generally do not (verify on target handsets).
- The dashboard shows sealed buckets only by tag and count; factory and issue appear only after opening.

TODO(seal): add the custodian API surface, key handling, and test evidence (properties 1–6).
