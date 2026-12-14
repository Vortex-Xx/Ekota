# Ekota threat model

Owner: Teammate 1 (Seal workstream). Covers the seal engine (`src/Ekota.Seal`), the key custodian
(`src/Ekota.Custodian`) and how the API uses them. Spec: `docs/IMPLEMENTATION_PLAN.md`, "Seal engine specification".

## 1. What Ekota protects

A single worker's report, from the moment it is sealed until k different workers report the same
factory, issue, scope and month ("sealed until corroborated").

| Asset | Where it lives | Protection |
| --- | --- | --- |
| Report contents (factory, issue, scope, ref code, reply address) | `SealedReports.Ciphertext` | AES-256-GCM under a fresh 32-byte data key dk per report |
| Data key dk | `SealedReports.WrappedDk` | AES-256-GCM under `HKDF-SHA256(s, "ekota-wrap-v1")` |
| Bucket secret s | Nowhere at rest | Constant term of a degree k-1 polynomial only the custodian can derive; rebuilt by the API only from k shares |
| Key K | Custodian process memory, from env `CUSTODIAN_KEY` | Never sent, never logged, never stored by Ekota |
| Bucket identity | `Buckets.Tag`, `SealedReports.Tag` | `HMAC-SHA256(K, "tag|" + label)`: without K a tag cannot be linked to a factory or issue |
| Reporter identity | Inside the ciphertext only | x is `PRF(K, "x|" + label + "|" + reporter)`; the masked reply address sits inside the ciphertext |
| Custodian API | `POST /seal/issue`, `GET /audit` | Shared token in `X-Custodian-Token`, constant-time compare; mTLS in production |

## 2. Parties and trust boundaries

```
 worker phone --SMS/USSD--> Banglalink/Applink --HTTPS--> public front door --------> Ekota API --HTTP+token--> Custodian
                                                                                          |                       (holds K,
                                                                                          v                        writes nothing)
                                                                                    SQLite (ciphertext,
                                                                                    shares, counts)
```

| Boundary | What crosses it |
| --- | --- |
| Phone -> operator network | Plain keypresses (SMS text, USSD menu choices). No code runs on the phone. |
| Applink -> API | Plaintext report text and the masked subscriber ID |
| API -> custodian | Bucket label (factory, issue, scope, month), masked reporter ID, a fresh dk |
| Custodian -> API | Tag, share (x, y), wrapped dk. Never s, never K |
| API -> database | Only tag, x, y, wrapped dk, nonce, ciphertext, day, channel, counts |

The diagram is the planned deployment. Today everything runs on one laptop against Applink's official mock server:
there is no public front door and no static IPv4 for Applink's allow-list yet, so no live traffic reaches Ekota.

## 3. What each party can learn

| Party | Can read a sealed report? | What it learns | Why |
| --- | --- | --- | --- |
| Factory management | No | Opened cases only | Has no access to the API, the DB or the custodian |
| Someone with a stolen or seized Ekota database | No | Number of buckets, reports per bucket, report day and channel | Ciphertext under per-report keys; fewer than k shares of s reveal nothing (Shamir is information-theoretic) |
| Dashboard viewer | No | Tag prefix and "n of k" per sealed bucket | Factory, issue and scope appear only after opening |
| Ekota operator (API + DB + custodian token) alone | **Yes, early, but it shows** | Everything at intake time (L1); stored reports by minting shares (L9) | Without K it cannot derive s, but the token lets it ask the custodian for shares under invented reporter IDs. The custodian's ledger (`GET /audit`) records every share |
| Custodian alone, honest | No | The issuance ledger: tags and the distinct shares issued per tag, in memory | Writes nothing to disk, logs no bodies |
| Custodian alone, malicious | **Yes, going forward** | Each request's label and reporter ID | It receives the bucket label and reporter ID in every `/seal/issue` call (limit L2) |
| Operator and custodian together | Yes | Everything | K plus the DB opens any bucket, and the custodian can hide its ledger. Mitigation: an independent custodian operator |
| Anyone posting to the public callback URLs | Can force an early opening | That a bucket held real reports, once it opens | Applink does not sign callbacks: k forged senders open a bucket unless `APPLINK_CALLBACK_KEY` is set (L10) |
| Anyone tampering with stored rows | No undetected change | - | AES-GCM tags on both dk and payload; a wrong share rebuilds a wrong s and the unwrap fails |

## 4. Known limits

- **L1. Intake sees plaintext.** SMS and USSD run no code on the phone, so the API receives the factory and issue
  in clear before sealing. Mitigations: bodies are never logged, plaintext buffers are zeroed after sealing,
  the code is open source, builds can be audited.
- **L2. The custodian sees the label and reporter ID in transit.** The spec sends `bucketLabel` and `reporterId`
  to the custodian in clear. An honest custodian keeps nothing, but a malicious one could log reports from that
  point on. Mitigations now: independent operator, no logging, token auth. Later: the OPRF-based custodian on the
  roadmap, which derives tag and x from a blinded label so the custodian never sees it.
- **L3. Operator and custodian collusion opens everything, without a trace.** Production must run the custodian
  under a separate organisation (an NGO or an auditor). The operator alone can open early too, but visibly (L9).
- **L4. Several SIMs count as several reporters.** One person with k SIMs can open a bucket alone. An opened
  bucket starts an investigation, never a penalty, so the payoff for faking is low.
- **L5. Metadata.** Counts per tag, report days and channel are visible below threshold. Tags are unlinkable to
  factories without K, but a bucket's growth over time is observable.
- **L6. SMS stays on the handset.** The sent SMS remains in the phone's outbox; USSD sessions usually do not
  (verify on target handsets). Workers should be told this.
- **L7. Same threshold in two places.** The API and the custodian each read `SEAL_THRESHOLD`. If the API's k is
  lower than the custodian's, unlock rebuilds a wrong secret and fails closed (no early opening is possible: the
  polynomial degree is fixed by the custodian). The custodian's `/health` reports its k so this can be checked.
- **L8. Managed memory.** .NET strings (the parsed report, the reporter ID) cannot be zeroed; byte buffers are.
- **L9. The custodian token can mint shares** (found in the 14 Dec review). The custodian issues a share to any
  caller with `CUSTODIAN_TOKEN`, for any reporter ID, and cannot tell a real worker from an invented one. Labels are
  guessable (factory, issue, scope, month), so whoever holds the token (Ekota's operator, or someone who takes the
  API's `.env` together with `ekota.db`) can ask for k shares under invented reporter IDs, rebuild a bucket's secret
  and open its stored reports early. `CustodianServiceTests.MintedSharesOpenABucketButShowInTheLedger` shows it.
  Mitigation now: the custodian's issuance ledger records the distinct shares it issued per tag and serves them at
  `GET /audit`; an auditor compares `sharesIssued` with the bucket's count on the dashboard, and more shares than
  reports means someone minted shares. It detects, it does not prevent, and it starts empty after a custodian
  restart (and a demo reset clears the API's buckets but not the ledger). Roadmap: a durable ledger signed by the
  custodian's operator, and share requests that must carry proof of a genuine Applink message.
- **L10. Applink does not sign callbacks.** Anyone who finds the public callback URLs can post forged SMS; k forged
  sender addresses open a bucket early, create a false case and text its real reporters. The application ID is no
  secret. Mitigation: `APPLINK_CALLBACK_KEY`, a random value the receive URLs must carry as `?key=` (compared in
  constant time). `scripts/set-live.ps1 -CallbackBase <public URL>` makes the key and copies the URLs to send to
  Applink support; the API logs a warning at startup in Live mode without it, and `golive-check.ps1` warns too.

## 5. Custodian API surface and key handling

- `GET /health` -> `{status, service, threshold}`.
- `POST /seal/issue` with header `X-Custodian-Token`, body `{bucketLabel, reporterId, dataKey (base64, 32 bytes)}`
  -> `{tag, x, y, wrappedDk (base64)}`. 401 on a missing or wrong token (SHA-256 then constant-time compare, so
  neither content nor length leaks), 400 on a malformed body.
- Startup fails unless `CUSTODIAN_KEY` is exactly 32 bytes of base64, `CUSTODIAN_TOKEN` is set and is not the
  `.env.example` placeholder, and `SEAL_THRESHOLD` is 2..50.
- Derivations: `tag = hex(HMAC(K, "tag|"+b))`, `a_i = PRF(K, "coef|"+b+"|"+i)`, `x = PRF(K, "x|"+b+"|"+r)` (0 -> 1),
  `y = f(x)` by Horner, `wrappedDk = AES-GCM(HKDF(a_0), dk)`. PRF = HMAC-SHA256 in counter mode (`[i] || msg`,
  i = 1..3) to 66 bytes, big-endian, mod p = 2^521 - 1.
- Only .NET built-ins: `HMACSHA256`, `HKDF`, `AesGcm`, `BigInteger`, `RandomNumberGenerator`.
- `GET /audit` with the same token -> `{since, buckets: [{tag, sharesIssued}]}`: the issuance ledger (L9), the
  distinct x values issued per tag since the process started. It holds no label and no reporter ID; tags and
  counts are already visible on the dashboard. 401 without the token.
- K is generated by `scripts/setup.ps1` with a CSPRNG into `.env`, which is git-ignored. Rotating K orphans every
  sealed bucket: plan rotation at a month boundary.

## 6. Evidence

### Tests (`tests/Ekota.Seal.Tests`, 40 passing, 3 opt-in benchmarks)

| Property (spec) | Test | Result |
| --- | --- | --- |
| 1. Any k of n shares rebuild s (k 3..7, n k..3k, random subsets, 20 rounds) | `ShamirPropertyTests.AnyKSharesReconstruct` | Pass |
| 2. k-1 shares give the wrong s; unwrap fails with an auth-tag error | `ShamirPropertyTests.KMinusOneSharesFail` | Pass |
| 3. Same reporter, same bucket -> same (tag, x): count does not rise | `ShamirPropertyTests.DuplicateReporterIsIgnored` | Pass |
| 4. Same reporter in two buckets -> unrelated x and tag | `ShamirPropertyTests.ReporterXIsBucketSpecific` | Pass |
| 5. Below-threshold dump holds no plaintext marker | `ShamirPropertyTests.NoPlaintextBelowThreshold`, `LeakageTests.SqliteFileBelowThresholdHoldsNoPlaintext` | Pass |
| 6. One flipped byte anywhere fails decryption | `ShamirPropertyTests.TamperedCiphertextFails` (every byte position) | Pass |
| Custodian: auth, validation, determinism, k shares unwrap every dk, k-1 do not, no secret in responses | `CustodianServiceTests` | Pass |
| Opener: refuses < k distinct shares, duplicates do not count, a lie about k fails, tampering is reported per row | `SealOpenerTests` | Pass |
| Ledger: k minted shares open a real report (L9) and show in `/audit`; a repeat reporter counts once; no label or reporter ID; token required | `CustodianServiceTests` | Pass |

The SQLite leakage test seals 4 reports (k = 5) for synthetic factory 7394 through the API's own
`EkotaDbContext`, then scans the raw `.db` file (UTF-8 and UTF-16) for the factory code, bucket label, issue
label, reporter IDs and ref codes: none are present. The seeded demo factory names are found, which shows the
scan can see text.

With the seal primitives in place, the API's own suite (`tests/Ekota.Api.Tests`, 137 tests, including the
7-step acceptance demo) also runs instead of skipping, and passes.

### Performance (Stopwatch, 1,000 runs after 50 warm-up, Release, .NET 8, AMD Ryzen 5 5600G, Windows 10)

| Operation | Mean ms | Median ms | p95 ms |
| --- | --- | --- | --- |
| `CustodianCore.Issue` k = 5 | 0.017 | 0.016 | 0.017 |
| `CustodianCore.Issue` k = 10 | 0.029 | 0.027 | 0.034 |
| `POST /seal/issue` through the in-memory host, k = 5 | 0.268 | 0.254 | 0.318 |
| `SealOpener.Open` k = 5 (rebuild s, open 5 reports) | 3.458 | 3.176 | 4.692 |
| `SealOpener.Open` k = 10 (rebuild s, open 10 reports) | 6.862 | 6.425 | 9.061 |

Opening is dominated by the k modular inverses (Fermat, 521-bit exponent) and happens once per bucket.
Reproduce: `$env:EKOTA_BENCH=1; dotnet test tests/Ekota.Seal.Tests -c Release --filter Benchmarks --logger "console;verbosity=detailed"`.

## 7. Review of the API's seal usage (S5, 12 Dec)

`src/Ekota.Api/Services/SealService.cs` and `HttpCustodianClient.cs` checked against the spec:

| # | Finding | Severity | Suggested fix (API owner) | Status (13 Dec) |
| --- | --- | --- | --- | --- |
| R1 | Stores only tag, x, y, wrappedDk, nonce, ciphertext, day, channel; dk and payload bytes are zeroed; the reply address is inside the ciphertext | OK | - | - |
| R2 | Never holds K; rebuilds s only in `TryOpenAsync` once `Count >= Threshold`, and zeroes the wrap key | OK | - | - |
| R3 | Dedupe on unique `(Tag, X)` returns the original ref code | OK | - | - |
| R4 | `TryOpenAsync` reimplements the Lagrange/unwrap/decrypt loop | Low | Optionally call `SealOpener.Open`, which also refuses < k distinct shares and names the failing row | Fixed: `SealService` opens through `SealOpener.Open`; a bad row keeps the bucket sealed and is logged (`SealReviewTests`) |
| R5 | API k and custodian k are configured separately (L7) | Low | At startup, `GET {CUSTODIAN_URL}/health` and fail if `threshold` differs from `SEAL_THRESHOLD` | Fixed: `CustodianThresholdCheck` stops the API when the custodian's k differs (`SealReviewTests`) |
| R6 | X and Y are ~157-digit decimals and the DB view shows hex: a 4-digit code such as `4821` can appear in them by chance (about 1% per row in the hex columns) | Demo risk | In acceptance step 3, search for a payload fragment or the factory name rather than the bare code, or say on camera that a stray digit match is random | Fixed: acceptance step 3 searches for words ("Pay", "line", "sim-01"), never the bare code (`AcceptanceTests`) |
| R7 | The custodian receives label and reporter ID in clear (L2) | By spec | Roadmap: OPRF custodian | Open: roadmap |

No deviation was found that stores plaintext, logs secrets, or opens below threshold.

### Monthly reminder (Applink Subscription, added 13 Dec)

`ekota join` and `ekota stop` register and unregister the sender with Applink. Ekota keeps **no list of
subscribers**: Applink holds it, and the reminder goes out as one broadcast to `tel:all`, so a stolen database cannot
show which workers use Ekota. Each opt-in and opt-out is kept as a consent record (Applink's rule) with
HMAC-SHA256(`CONSENT_KEY`, masked address) instead of the address, plus the day, the channel and the exact reply
text. With `CONSENT_KEY`, Ekota can show that a given number consented; without it, the hashes identify no one. The
broadcast runs only with `EKOTA_REMINDERS=on`, at most once a month, after checking the base size
(`SubscriptionTests`). Applink's own `START ekota` / `STOP ekota` reach Ekota only as a subscriber notification;
those are recorded the same way. Since Applink does not sign callbacks, a notification counts in Live mode only if it
carries our API key, so a forger cannot fill the consent log.
