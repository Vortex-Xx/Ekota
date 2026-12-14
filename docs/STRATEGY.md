# AppQuest 2.0 project strategy: Ekota

Dec 11, 2026 · @Mahir

## Verdict and the next 72 hours

**Build Ekota (একতা, "unity"): a sealed workplace-grievance escrow for garment workers that runs on any Banglalink phone through USSD and SMS.** A worker's report stays cryptographically sealed, with no early opening that would go unnoticed, until a set number of different workers at the same factory report the same issue. Only then does it open as a case for the factory's and the buyer's compliance teams. Tagline: *No one reports alone.*

It scored 80/100 in my evaluation against the official rubric. The runner-up, a cash-on-delivery fraud filter, scored 70. Ekota is a credible finalist and a real contender for champion, not a sure win.

Why it wins, in one line each:

- **Originality (25%).** Reporting escrows are being tested right now in Bangladesh's garment sector, but with a trusted human holding the reports. Ekota enforces the threshold with cryptography and runs it over USSD. No AppQuest 2.0 entry I could find does anything similar.
- **Applink (20%).** The telco channel is the product, not an add-on. USSD leaves no voice call and works without data. Masked numbers let Ekota reply to a worker it cannot identify.
- **Evidence.** Published randomized trials in Bangladeshi garment factories show that workers under-report harassment when reporting feels unsafe, and report far more when it is made safe.
- **Business.** Buyers already pay for worker helplines. The German and EU supply-chain laws require grievance channels for supplier workers.

### Deadline: 14 Dec 2026, 11:59 PM BST (about 3 days away)

1. **Today.** Confirm your team is registered (registration is still open, 2 to 4 members). If every member is at the same university, you are Track A.
2. **Today.** Create the Applink SP account and the application, and send both approval emails to support@applink.com.bd. The booklet says to send each at least 2 days before you integrate. This is the critical path.
3. **In the same emails, ask four things:** whether USSD and SMS can be free to the subscriber (sponsor-paid), whether number masking can be turned on, which USSD code you will get, and whether the full dial string (for example `*213*77*4821*2#`) arrives in the `mo-init` message.
4. **Build now against the mock server** in the official Applink-as-a-Skill repo (it has C# templates). Switch to live credentials when approval arrives.
5. **13 Dec.** Record the 2-minute demo video and finish the proposal PDF.
6. **14 Dec, morning.** Submit. You can resubmit until the deadline, and only the latest entry counts.

If approval has not arrived by 14 Dec, submit anyway with the mock integration and state its status honestly. Round 1 screens for a working Applink integration, so the approval emails are the biggest risk to this plan.

## Phase 1: Competition intelligence

AppQuest 2.0 rewards a real, approved app on Banglalink's network, not a concept, and nearly half the score comes from originality plus Applink use. Each finding below is labelled **\[Official\]** (stated in the materials), **\[Interpretation\]** (a reasonable reading) or **\[Deduction\]** (my strategic inference).

### Objectives and format

- **\[Official\]** A team hackathon run by Applink (hSenid Mobile) with Banglalink as core partner. Teams build remotely, then the top teams pitch at a one-day physical Grand Finale. Every solution must work with Applink APIs and be production-ready so it can go live after the finale (website, section 01; booklet p. 3).
- **\[Official\]** Two tracks with separate rankings and prizes: Track A Inter-University (all members undergraduates at the same Bangladeshi university) and Track B Community & Industry (website 03; booklet p. 5).
- **\[Official\]** Top 10 per track (20 teams) reach the finale. At least two members must attend in person, at their own expense (website 10; booklet p. 13).
- **\[Official\]** Prizes: Champion, 1st and 2nd runner-up per track, values not yet revealed. AppQuest 1.0 paid BDT 80,000 in total (website 02, 11).
- **\[Official\]** The jury has four people, two of them from Banglalink (Satellite Events Proposal p. 5).

### Themes and categories

**\[Official\]** Every entry declares one theme and one category. Neither affects the score, and there are no category awards (website 05; booklet p. 8). No problem statements or per-theme booklets are published.

| Theme | # | Category | SDGs |
| --- | --- | --- | --- |
| 1 Sustainable Planet & Vital Resources | 01 | Climate Tech, Clean Energy & Circular Economy | 7, 12, 13 |
|  | 02 | AgriTech & Food Systems | 2, 6, 15 |
|  | 03 | Smart Cities, Mobility & IoT | 9, 11 |
| 2 Human Potential, Health & Society | 04 | Healthcare, MedTech & Longevity | 3, 10 |
|  | 05 | EdTech & Future of Work | 4, 8 |
|  | 06 | Accessibility, Assistive Tech & Inclusion | 10, 11 |
|  | 07 | GovTech & Civic Innovation | 16, 17 |
| 3 Next-Gen Commerce & Industrial Automation | 08 | FinTech & Next-Gen Commerce | 1, 8, 10 |
|  | 09 | Industry 4.0 & Supply Chain Logistics | 9, 12 |
|  | 10 | Creator Economy & Interactive Media | 8, 9 |
| 4 Frontier Technologies & Resilient Systems | 11 | Agentic AI & Autonomous Systems | 8, 9 |
|  | 12 | Cybersecurity, Digital Identity & Privacy | 9, 16 |
|  | 13 | Spatial Computing & Extended Reality (XR) | 4, 9 |
|  | 14 | Open Innovation & Moonshots | 9, 17 |

### Scoring rubric

**\[Official\]** The same weights apply in Round 1 (proposal PDF, code and video) and Round 2 (live demo, pitch and Q&A). Winners are chosen on overall score within each track (website 09; booklet p. 12).

| Criterion | Weight | What it means for us |
| --- | --- | --- |
| Innovation & originality | 25% | The new mechanism must be obvious in the first 20 seconds of the video |
| Applink integration | 20% | Applink must be essential, with depth (sessions, callbacks, masking), not a bolted-on SMS |
| Technical implementation | 20% | Working, tested code the jury can open on GitHub |
| Business viability | 20% | Page 7 needs a revenue model, a 6-month plan and a marketing plan |
| Problem-solution fit & impact | 10% | Evidence the problem is real and the fix works |
| Presentation & Blank Page | 5% | Page 8 is free space for an edge (diagram, traction, demo link) |

### Required deliverables (by 14 Dec, 11:59 PM BST)

1. **Proposal PDF**, 8 core pages in English: P1 name, description and team; P2 executive summary; P3 problem; P4 solution; P5 technical implementation; P6 Applink APIs and user flows; P7 revenue model, 6-month plan and marketing; P8 Blank Page Challenge.
2. **GitHub repository** the jury can open.
3. **Demo video**, at most 2 minutes, in English, showing the Applink integration working.
4. **Submission form** on the portal (needs a Google sign-in).
5. **Deployed URL**, optional but encouraged.

### Technical and platform restrictions

- **\[Official\]** At least one Applink API (SMS, Subscription, CaaS, USSD or OTP) must work end to end, or the entry cannot win a prize.
- **\[Official\]** "Production-ready" means the app is submitted for approval, uses live APIs (not only the sandbox), and has the documentation and flows to go live.
- **\[Official\]** The SP account and the application must each be approved before integrating. Send each approval email at least 2 days ahead (booklet p. 7).
- **\[Official\]** Build during the hackathon and declare earlier code, ideas or assets. Disclose open-source and AI tool use. Use test data, not real subscriber data. No spam, unsolicited messages or collecting personal data without consent (booklet pp. 15 to 17).
- **\[Official, Applink docs\]** Applink reaches Banglalink subscribers only. Banglalink had 38.07M of 191.39M mobile subscriptions in September 2026, about 20%.
- **\[Official, Applink docs\]** USSD menus are plain ASCII only, so no Bangla script on USSD screens. The Applink skill advises about 160 characters a screen and 2 to 3 levels.
- **\[Official, Applink pricing\]** Subscribers pay ৳2 per SMS, ৳2 per USSD menu, ৳2 to ৳10 per CaaS charge, and ৳1 to ৳70 per subscription cycle. The pricing calculator shows a 50% revenue share.
- **\[Official, Applink docs\]** Applink returns HTTP 200 even for errors, so code must check `statusCode`. Requests must come from an allow-listed IP (error E1303). Before full approval only whitelisted numbers work (E1343). Numbers can be masked per application.
- **\[Official, Applink terms\]** No bulk SMS marketing. Marketing material needs Applink approval. No political, religious or adult content.

### Disqualification and elimination risks

1. No working Applink API by the deadline, most likely because approval came late.
2. A missing or incomplete part (PDF, repo, video, form), or a private repo the jury cannot open.
3. A video over 2 minutes, not in English, or not showing Applink working.
4. Undeclared earlier work. Several public 2.0 repos declare imported cores, so the jury is watching for this.
5. Using real subscriber data during the build.
6. For finalists: switching projects, or fewer than two members at the finale.

### Opportunities hidden in the documents

- **\[Deduction\]** USSD costs the subscriber ৳2 per menu. Many visible entries use 4 to 6 level USSD trees, which cost a low-income user ৳8 to ৳12 a session. A design that needs one or two paid screens is a concrete, defensible advantage.
- **\[Deduction\]** Number masking means "the platform gives you a hash instead" of the real number (Applink skill, security guide). Very few teams will use masking as a feature, but it is a privacy primitive no internet app has.
- **\[Official\]** The official Applink-as-a-Skill repo has templates in six languages including C#, a local mock server and smoke tests. It removes most integration risk for a .NET team.
- **\[Interpretation\]** Half the jury is Banglalink. Clean telco engineering (masking, session handling, consent, opt-out) and a story about Banglalink's role will land with them.
- **\[Official\]** Page 8 is open space. Use it for a one-picture explanation of the sealed threshold.

### Ambiguities and contradictions

| Topic | Older source says | Newer source says | How to treat it |
| --- | --- | --- | --- |
| Submission deadline | 30 Nov (booklet v0.0.3 pp. 9 and 16; submission form header; satellite proposal) | 14 Dec, 11:59 PM BST (website, "extended") | Website is newer: 14 Dec. Submit early anyway |
| Evaluation and finalists | 1 to 4 Dec, shortlist 5 Dec (booklet) | 15 to 20 Dec, finalists by 21 Dec (website) | Website |
| Production-ready date | 16 Dec (booklet pp. 6, 10, 15) | "Due date TBA" (website) | Treat as after the finalist announcement, but get approval now |
| Registration | Closed 18 Nov, grace to 20 Nov (booklet) | "Still open" (website) | Website. Register today if you have not |
| Registration link | forms.gle/tiqm9Uk1XJDcbBvq9 (booklet p. 20) | forms.gle/McTrcajxnSnjEij88 (website) | Use the website's link |
| Grand Finale | December 2026 (booklet); 18 to 21 Dec (satellite proposal) | TBA (website) | Unknown |
| Approval timing | Email at least 2 days before integrating (booklet) | Email to "fast-track approval" (website) | Plan for 2 days; ask support to expedite |

## Phase 2: Competitive landscape

The visible AppQuest 2.0 field has settled on one pattern: a USSD menu, SMS alerts and a subscription, wrapped around a familiar service. Using a different channel no longer sets an entry apart. Only a new mechanism will.

### AppQuest 1.0 (2025)

- 38 solutions were built and BDT 80,000 was awarded in total (website, section 02).
- More than 30 university teams took part. Fatema Tuz Zohra Moon and Hasibur Rahman Alif of IUT won Tk 50,000 ([Prothom Alo](https://en.prothomalo.com/corporate/e9tgkeq4vf), [TBS](https://www.tbsnews.net/economy/corporates/banglalink-appquest-hackathon-2025-crowns-iut-students-champions-1337321)). The coverage I found does not name the winning project.
- Applink's showcase lists QuizTime (daily SMS quiz), VoteStar (show voting) and KrishiAlert (farmer advisories over USSD and alerts) ([community page](https://dev.applink.com.bd/community)).

### Visible AppQuest 2.0 entries (public GitHub repos, read 11 Dec)

These are only the public repos. Many teams will have private ones.

| Entry | What it does | Applink APIs claimed | Cluster |
| --- | --- | --- | --- |
| [BipodMukti](https://github.com/Fahmid-Arman/bipodmukti) | Flood and cyclone safety check-ins from basic phones, with family SMS | USSD, SMS, Subscription, OTP | Feature-phone safety |
| [Nirapotta](https://github.com/sheikhirtiaj/Nirapotta) | Timed transit check-in with a duress PIN for night-shift women workers | USSD, SMS (mock) | Feature-phone safety |
| [OushodhSathi](https://github.com/Turjo101365/Oshudhsathi_Banglalink_AppQuest2.0) | Medicine-safety checks for elderly people, with a declared pre-built core | All five | Health |
| [SerialKoi](https://github.com/zariffromlatif/serialkoi) | A doctor's queue serial by USSD, paid with a ৳5 CaaS charge | USSD, SMS, CaaS | Health |
| [SkinAI](https://github.com/smasim825/skinAi-Bangladesh-app) | AI skin screening and triage | SMS | Health and AI |
| [GramSheba](https://github.com/Shihab119/GramSheba) | USSD super-app: labour directory, lost and found, crop prices | All five | Rural super-app |
| [Chain](https://github.com/Sajidddd11/Chain) | Farmer-to-consumer food platform | SMS, Subscription | Agri |
| [ScamShield BD](https://github.com/NoshinSyaraPromitee/ScamShield-Applink) | Text a suspicious message to get a scam verdict; family plan | SMS, Subscription, OTP | Security |
| [Firefly](https://github.com/Nafizur-Rahman-25/Firefly-AppQuest-2.0) | Five-agent AI situational intelligence with USSD | OTP, SMS, Subscription, CaaS | Agentic AI |
| [RentReady AI](https://github.com/sisayeedcse/RentReady-AI) | Agentic landlord and rental marketplace | Relay with static IP | Agentic AI |
| [OrderFit](https://github.com/httprity/orderfit_appquest) | Checks whether an SME order fits its cash flow | All five | SME |
| [VendorNest](https://github.com/ShahajadaSJ7/VendorNest) | Sealed-bid tendering; vendors bid over USSD | SMS, USSD (mock) | SME |
| [DealCraft](https://github.com/Rubai106/DealCraft) | Two-party confirmed records of informal jobs | SMS, USSD | Informal work |
| [PitchMirror](https://github.com/Prince02031/PitchMirror-by-App_ocalypse) | Interview and IELTS speaking coach | Prototype | EdTech |
| [Aether](https://github.com/Nafizur-Rahman-25/Aether-AppQuest-2.0) | Fashion hub with an AI stylist | OTP, Subscription, SMS | Commerce |

**\[Deduction\]** Three entries target vulnerable people through feature-phone check-ins with SMS to family. None of the entries I found addresses workplace grievances, and none uses cryptography to protect the person reporting.

### Existing solutions for workplace grievances in Bangladesh's garment sector

| Solution | What it does well | Limitation Ekota targets |
| --- | --- | --- |
| [Amader Kotha helpline](https://fashionunited.com/news/business/how-useful-are-grievance-mechanisms-for-garment-workers-insights-from-bangladeshs-amader-kotha-helpline/2026022670823) (since 2014) | Almost 520,000 calls to Jan 2026; covers 860 factories and 1.5M workers | Close to 60% of callers are men, though most garment workers are women. A voice call needs privacy to speak, and a human hears every report |
| [RSC Complaints Mechanism](https://internationalaccord.org/expansion-accord-rsc-worker-complaints-mechanism-bangladesh/) | 4,000+ safety complaints; widened beyond safety in Nov 2025; toll-free IVR | [BGMEA objected](https://www.yahoo.com/news/articles/bangladesh-garment-industry-divided-over-182322084.html) to the expansion. Each complaint is handled one at a time |
| [Ulula](https://ecovadis.com/?p=30720), [Laborlink](https://www.dol.gov/agencies/ilab/sourcingstrong/steps-to-a-social-compliance-system/step-2-assess-risks-and-impacts/example-in-action-technology-to-engage-migrant-workers), LaborVoices | Worker surveys and anonymous reporting at global scale (Ulula: 6.7M+ workers) | Anonymity rests on trusting the operator; there is no corroboration threshold |
| [Callisto](https://core.ac.uk/download/289166341.pdf) (US) | Cryptographic matching escrow (OPRF and Shamir secret sharing) for sexual-misconduct reports | Web-based, built for US campuses, with no feature-phone or telco channel |
| [Reporting-escrow RCT](https://g2lm-lic.iza.org/wp-content/uploads/2025/03/GLMLIC-Policy-Brief_073.pdf) (Boudreau, Chassang, González-Torres, with Amader Kotha) | Tests escrows in 167 garment factories: reports act only once enough workers report the same issue | A trusted intermediary holds the reports. The brief reports no escrow results yet |

### The innovation gap

- **The evidence.** In a randomized study at a large Bangladeshi garment firm, "hard garbling" (automatically recording a random subset of answers as complaints) raised reported sexual harassment by 271% and physical harassment by 290%, from baselines of 1.8% and 1.5% ([Boudreau et al., accepted at Review of Economic Studies](https://laura-boudreau.com/)). Under-reporting is a safety problem, not a lack of incidents.
- **What is unsolved.** The first person to report stands out and risks retaliation. Current escrows ask that person to trust whoever holds the report.
- **Why it is still unsolved.** Helplines are built around people listening on the phone. Cryptographic escrows like Callisto were built for smartphones and the web in the US.
- **The opening.** Applink combines a channel that leaves no voice call, masked numbers and SMS follow-up. Together they make a sealed, corroborated report possible from a basic phone. The threshold mechanism is well studied; using telco pseudonymity and a cryptographic seal to deliver it in Bangladesh is the new part.

## Phase 3 and 4: Candidates and scoring

Six concepts survived first screening, and only two scored above 65. Every idea was built around a feature unique to Applink: carrier billing with OTP consent, USSD on any handset, masked numbers or subscription lifecycles. Crowded clusters (flood check-ins, agri prices, scam texts, doctor queues) were dropped before scoring.

**How the scores work \[Deduction\].** The scores are my estimates, weighted by the official rubric. Originality and innovation feed the 25 points; feasibility, demonstrability and technical depth feed the 20 technical points; scalability feeds business viability; theme alignment feeds impact.

| Concept | Category | Innov. /25 | Applink /20 | Tech /20 | Business /20 | Impact /10 | Present. /5 | Total | Verdict |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Ekota**: sealed grievance escrow over USSD | 12 (or 07) | 22 | 15 | 17 | 13 | 9 | 4 | **80** | Selected |
| **OrderSure**: carrier-billed proof of intent for cash-on-delivery orders | 08 | 15 | 18 | 13 | 14 | 6 | 4 | **70** | Runner-up |
| Two-party-confirmed shop credit (*baki khata*) as alternative credit data | 08 | 15 | 14 | 13 | 10 | 7 | 3 | 62 | Eliminated |
| Verified-buyer reputation for Facebook sellers | 12 | 14 | 14 | 12 | 11 | 7 | 3 | 61 | Eliminated |
| Airtime pay-as-you-go for solar and other assets (OpenPAYGo tokens by SMS) | 01 | 14 | 17 | 14 | 6 | 7 | 3 | 61 | Eliminated |
| Carrier-billed micro-paywall for Bangla creators | 10 | 8 | 18 | 10 | 14 | 4 | 3 | 57 | Eliminated |

### 1. Ekota (selected, 80)

- **Strongest point:** a threshold escrow that no one can open early without leaving a trace. It rests on current randomized-trial evidence from Bangladeshi factories.
- **Biggest weakness:** business viability. Buyers buy slowly, and factory associations have resisted wider complaints mechanisms.
- **Why judges might reject it:** they could see it as politically sensitive for a Banglalink event, or doubt that the cryptography is real.
- **Competitors:** Amader Kotha, RSC, Ulula, Laborlink, Callisto, and the reporting-escrow RCT.
- **Differentiation:** a sealed threshold, garbled cover traffic, telco pseudonymity, and a design built for feature phones that costs as few paid screens as possible.
- **Complexity:** medium to high. The crypto core is about 300 lines with standard libraries.
- **What judges can see:** five phones report, a sealed bucket counts 1 of 5 up to 5 of 5, then opens live on the dashboard.

### 2. OrderSure (runner-up, 70)

- **Idea:** before a seller ships a cash-on-delivery order, the buyer approves a ৳10 "verified order" charge to their Banglalink balance with a CaaS OTP. This ties the order to a registered SIM and filters out fake orders.
- **Strongest point:** the deepest Applink fit (CaaS, OTP, SMS and app-initiated USSD), and merchants clearly pay.
- **Biggest weakness:** courier "fraud checkers" that rate buyers by phone number are already common, as [PyPI packages](https://pypi.org/project/courier-fraud-checker-bd/0.1.1/), [Laravel plugins](https://github.com/AbiruzzamanMolla/Fraud-Checker-BD-Courier-Laravel) and [Shopify apps](https://apps.shopify.com/smartparcel-bd). Only about 20% of buyers are on Banglalink.
- **Why judges might reject it:** using carrier billing toward physical goods may clash with operator or central-bank rules (unverified; ask Applink). The originality is incremental.
- **Demo:** strong and simple. Order, OTP, ৳10 charged, then the dashboard marks the order verified.

### 3. Two-party-confirmed shop credit (eliminated, 62)

- **Fatal flaw:** the customer pays ৳2 to confirm each debt over USSD or SMS. Both parties must also be on Banglalink, which is about 4% of pairs if networks are independent (0.2 × 0.2, a deduction). TallyKhata-style ledger apps already send reminders.

### 4. Verified-buyer seller reputation (eliminated, 61)

- **Fatal flaw:** publishing complaints about named sellers is a defamation risk under Applink's terms. It also overlaps ScamShield, and one person can hold several SIMs, which weakens the "one SIM, one reviewer" defence.

### 5. Airtime pay-as-you-go assets (eliminated, 61)

- **Fatal flaw:** a roughly 50% carrier revenue share (Applink pricing calculator) cannot fund asset repayments. Mobile money costs a small fraction of that and is widespread. SOLshare already runs solar and e-mobility payments in Bangladesh.

### 6. Creator micro-paywall (eliminated, 57)

- **Fatal flaw:** it is essentially Applink's own CaaS product with a new skin, so judges from the platform will see no innovation.

## Phase 5: Why Ekota is the pick

Ekota leads on the two criteria worth 45% together, and its weakest criterion, business viability, has a documented paying customer. Its risks are real but can be managed in three days. OrderSure's main weakness, a market already full of fraud checkers, cannot.

1. **Why it is the strongest choice.** It is the only candidate whose central idea is new and backed by evidence: a threshold escrow that no single party can open, delivered through telco channels with no voice call and with masked numbers.
2. **Why it beats the others.** OrderSure scores higher on Applink breadth but lower on originality. The other four each have a structural flaw (economics, defamation, the user paying for each confirmation, or no novelty).
3. **Why judges should care.** Bangladesh's largest export workforce under-reports abuse because reporting is unsafe. Randomized studies in Bangladeshi factories show that safer reporting brings out far more true reports.
4. **Why it is hard to copy convincingly.** A team cannot fake a working Shamir threshold, garbled cover traffic and masked-ID follow-up in a video. Other teams would also have to find the research this rests on.
5. **Strongest competitive advantage.** Its "sealed until corroborated" promise serves both sides. Workers get safety in numbers. Factories get fewer one-off accusations and more patterns that point to a real fix.
6. **What could make it fail.**
   - Applink approval arrives late, so live USSD does not work by 14 Dec.
   - Workers pay ৳2 per USSD screen unless the app can be made free to them.
   - Judges see it as politically sensitive.
   - The cryptography is oversold or not understood.
   - Several SIMs held by one person game the threshold.
7. **How to reduce each risk.**
   - Send the approval emails today. Build against the official mock, and keep a web phone simulator that drives the same callback.
   - Ask Applink about a free or sponsor-paid app. Meanwhile design for one or two paid screens and show the cost per report.
   - Frame Ekota as compliance infrastructure that factories and buyers adopt together, citing the LkSG and CSDDD grievance requirements. Avoid campaign language.
   - Describe the threat model honestly: two independent key holders, and the stated limits.
   - Count distinct masked IDs, add per-ID rate limits, and keep a human investigator after the escrow opens. An opened escrow starts an inquiry, never a penalty.

## Phase 6: Ekota blueprint

Ekota has two parts that share one USSD code. **Pulse** is a monthly one-screen check-in that every worker answers. **Escrow** seals each complaint until enough different workers corroborate it.

### A. Identity

| Item | Value |
| --- | --- |
| Name | Ekota (একতা, "unity") |
| Tagline | No one reports alone |
| One sentence | Garment workers report problems from any Banglalink phone, and each report stays sealed until enough co-workers report the same thing |
| Theme and category | Theme 4, Category 12 Cybersecurity, Digital Identity & Privacy. Alternative: Theme 2, Category 07 GovTech & Civic Innovation. Neither affects the score |
| Core problem | Workers under-report abuse because the first person to speak up can be identified and punished |
| Users | Garment workers, often on shared or basic phones; factory HR and compliance teams; brand due-diligence teams; helplines and grievance bodies as channel partners |

### B. Problem analysis

- **What is broken.** Reporting is one person at a time, through channels that expose the reporter. A voice call needs privacy to speak and leaves a call log. One complaint from one line points straight at a small group.
- **How big it is.** BGMEA counted 3.32M workers in its RMG factories in June 2024, 52% of them women ([Dhaka Tribune](https://www.dhakatribune.com/bangladesh/391787/female-workers-drive-income-yet-safety-remains)).
- **Evidence of under-reporting.** Making answers deniable raised reported sexual harassment from 1.8% to about 7%, and physical harassment from 1.5% to about 6% ([Boudreau et al.](https://laura-boudreau.com/); J-PAL figures put it at 7.7% and 5.7%).
- **Who gets left out.** Close to 60% of Amader Kotha callers are men, even though most garment workers are women ([FashionUnited, Feb 2026](https://fashionunited.com/news/business/how-useful-are-grievance-mechanisms-for-garment-workers-insights-from-bangladeshs-amader-kotha-helpline/2026022670823)).
- **Shared phones.** 89.6% of people in Bangladesh use a mobile phone, but only 65.6% own one ([BSS, Sept 2026](https://www.bssnews.net/special-stories/435476)). A report that leaves no trace on the handset matters.
- **Demand.** Training workers about a neutral helpline raised calls about non-urgent labour issues by 44% across 167 factories ([GLMLIC brief 73](https://g2lm-lic.iza.org/wp-content/uploads/2025/03/GLMLIC-Policy-Brief_073.pdf)).
- **Regulatory pull.** Germany's supply-chain law has required covered companies to run a complaints procedure that reaches supply-chain workers since 2023 ([BAFA guidance](https://www.business-humanrights.org/documents/39196/guidance_complaints_procedure.pdf)). The EU CSDDD follows the same direction.
- **Why current fixes fall short.** Helplines and IVR still process each report individually, with a human who can read it. The reporting escrows under study still rely on a trusted intermediary.

### C. The solution

**How a worker uses it** (at most three USSD screens):

1. A factory poster shows the Ekota code and a 4-digit factory code. The worker dials, for example, `*213*77*4821#`. If Applink does not pass the full dial string, one extra screen asks for the factory code.
2. Screen 1: "Ekota 4821. Any problem this month? 1 No 2 Pay/OT 3 Harassment 4 Safety 5 Leave/other". Answering "No" ends the session with a thank-you.
3. Screen 2 (problems only): "Where? 1 My line 2 My floor 3 Whole factory".
4. Final screen: "Sealed. It opens only if others report the same. Ref 7Q2K".
5. A monthly reminder SMS goes only to workers who opted in, through the Subscription API. Everyone has a reason to dial, so dialling reveals nothing.
6. When a bucket opens, each reporter gets an SMS through their masked number: "Ref 7Q2K: your report was grouped with others. A case is open." The status updates later, and the worker can confirm a fix through USSD.

**What happens inside:**

1. **Buckets.** Each complaint maps to a bucket: factory, issue, scope and month.
2. **Custodian.** A separate key-custodian service holds a master key K. For each report it returns three things: a bucket tag, the reporter's Shamir share of a bucket secret, and the bucket secret wrapped around a fresh per-report data key.
3. **Shares.** Each bucket secret is the constant term of a polynomial of degree k − 1, derived from K. A reporter's share point comes from their masked number, so a repeat report from the same SIM adds nothing.
4. **Ekota stores sealed data only:** the tag, the share, the payload encrypted with the data key, and the wrapped data key.
5. **Opening.** Once k distinct shares exist, Ekota rebuilds the bucket secret by Lagrange interpolation, unwraps the data keys and opens the case. Below k shares it holds k − 1 points of a degree k − 1 polynomial. That reveals nothing about the secret, in the information-theoretic sense.
6. **Pulse statistics use hard garbling.** A published share q of "No" answers is recorded as a random complaint in the factory heat map, and the estimator removes that bias. Factory-level prevalence becomes visible while every individual answer stays deniable. Garbled answers never enter the escrow.

**Threat model, stated plainly:**

| Party | Can read a sealed report? | Why |
| --- | --- | --- |
| Factory management | No | It sees only opened cases and garbled statistics |
| Someone holding a stolen or seized Ekota database | No | It holds ciphertext and fewer than k shares |
| Ekota operator alone | No | Without K it cannot derive bucket secrets |
| Custodian alone | No | It holds K but no ciphertexts |
| Operator and custodian together | Yes | Mitigation: an independent custodian (NGO, university lab or auditor), open-source code, audits |
| Code changed to log keypresses at intake | Yes | USSD runs no code on the phone. Mitigation: published builds and audits. Say this out loud; judges respect it |

**Real-world uses beyond garments:** university sexual-harassment committees (required in Bangladesh since a 2009 High Court guideline), hospital night shifts, and migrant-worker recruitment abuse.

### D. Innovation breakdown

| Innovation | What is new | Improves on | How we build it | How we prove it |
| --- | --- | --- | --- | --- |
| 1. Sealed threshold escrow | No single party can read a report until k co-workers corroborate it | The escrows under study, which need a trusted intermediary to hold reports | Shamir sharing over the prime field 2^521 − 1 (C# BigInteger), HMAC-SHA256 key derivation, AES-GCM | A live unlock at report k; a database dump below k shows only ciphertext; a property test that k − 1 shares fail |
| 2. Universal pulse with hard garbling | Everyone dials monthly, so dialling is cover traffic; garbled statistics make answers deniable | Helplines, where a call itself is the signal | Subscription opt-in, SMS reminder, garbling rate q and a de-biased estimator | A simulation chart: estimated against true prevalence across q values |
| 3. Telco pseudonymity | The worker can be reached by SMS but is never identified; USSD leaves no call and works without data | Phone hotlines and app sign-ups | Applink number masking; masked-ID updates | The database shows no phone numbers; a reporter still gets an SMS |
| 4. Low-cost, low-literacy USSD | At most three numeric ASCII screens, with factory code in the dial string | 4 to 6 screen menus that cost ৳8 to ৳12 | One-shot dial parsing; session TTL; mt-fin on every end state | Screens and taka per report, shown on screen |

### E. Technical architecture

| Layer | Choice | Why it is needed |
| --- | --- | --- |
| Backend | ASP.NET Core 8 minimal API | Fits the team's .NET skills; the official Applink skill ships C# client and callback templates |
| Callbacks | `/ussd/receive`, `/sms/receive` (MO keyword fallback), `/sms/report`, `/subscription/notify` | Acknowledge with S1000 first, then process |
| Key custodian | A separate small ASP.NET service with its own key and its own deploy | Two independent key holders. Production path: an RFC 9497 OPRF and an HSM |
| Database | PostgreSQL (SQLite acceptable for the MVP) | Buckets, shares, ciphertexts and case states |
| USSD sessions | Redis with a 2-minute TTL (an in-memory store with TTL is acceptable for the demo; say so) | The Applink skill warns that in-process maps break at scale |
| Cryptography | .NET System.Security.Cryptography (HMAC, HKDF, AES-GCM) and System.Numerics (Shamir) | Standard primitives; no custom ciphers |
| Dashboard | Blazor Server or Razor Pages | Buckets shown as "3 of 5, sealed", cases, the pulse heat map |
| Phone simulator | A web page that posts to the same USSD callback | Lets judges try it on any network; a fallback if live USSD fails |
| Hosting | One VM with a static IPv4 address, HTTPS through Caddy | Applink allow-lists the caller IP (E1303) and calls back over HTTPS |
| Development | The Applink-as-a-Skill mock server, smoke tests, GitHub Actions running the tests | Lets you build before approval arrives |
| AI and ML | None, on purpose | Nothing here needs an LLM, and adding one invites "wrapper" criticism |

**Applink APIs:** USSD (core), SMS outbound (case updates and monthly reminders), SMS inbound (keyword fallback, with a warning that SMS stays in the inbox), Subscription (opt-in and opt-out for the pulse), plus number masking. Leave out CaaS and OTP. Workers should never pay to report, and the skill warns against using OTP as a login.

**Data:** synthetic factories, workers and reports only (the rules forbid real subscriber data). Factory codes could later map to [Mapped in Bangladesh](https://thefinancialexpress.com.bd/trade/rmg-industry-lacks-full-database-of-workers) IDs.

### F. Demonstration strategy

**2-minute video script (English):**

| Time | On screen | Point made |
| --- | --- | --- |
| 0:00–0:15 | Statistic: 1.8% report harassment when asked directly; many more when answers are made safe | The problem is silence, not absence |
| 0:15–0:35 | A real Banglalink basic phone dials `*213*77*4821#`; two screens; "Sealed. Ref 7Q2K" | Applink USSD working, three taps |
| 0:35–1:05 | Split screen: dashboard "Line 7, Pay/OT, 1 of 5, SEALED"; database view shows ciphertext only; reports 2 to 4 arrive from the simulator and a second phone | A stolen database reveals nothing |
| 1:05–1:25 | Report 5 arrives and the bucket opens live: case created, five pseudonymous reporters, issue, scope | The core innovation |
| 1:25–1:40 | Each reporter's phone receives an SMS through its masked number | Pseudonymous follow-up over Applink SMS |
| 1:40–2:00 | Pulse heat map with the garbling rate shown; one line on the business model and the LkSG/CSDDD link | Impact and viability |

**What makes it memorable:** the moment the padlock turns over, plus the line "We built a system that keeps your report sealed until your co-workers agree."

**Live finale demo:** two or three team phones with whitelisted Banglalink SIMs, plus the simulator for the rest. Invite one judge to file report 5 from the simulator and unlock the case.

### G. Validation and measurable impact

Report only what you measure. Do not claim impact figures from a three-day prototype.

| Metric | Method | Baseline | Success criterion |
| --- | --- | --- | --- |
| Threshold correctness | Property tests over random k, every subset size | None | Every k-subset opens; every (k − 1)-subset fails |
| Leakage at rest | Dump the database below threshold and search it for seeded plaintext | A plain database | Zero matches |
| Server latency per USSD hop | Timed callback-to-send, p95 | USSD session timeouts of tens of seconds (Applink skill) | Measure and report; aim well under 1 second |
| Cost to the worker | Paid screens and taka per report | 4 to 6 screen menus | At most 3 screens |
| Pulse estimator error | Monte Carlo over synthetic factories for several values of q | Direct, ungarbled estimates | Unbiased, with error bars shown |
| Sybil resistance | Repeat reports from the same masked ID | Raw counts | Counted once |
| Usability (if time allows) | 5 people on a basic phone: completion time and errors | A helpline call | Completion rate reported honestly |

**Impact metrics for the 6-month pilot:** reports per 1,000 workers, the share of reporters who are women, time from opening to resolution, and resolutions confirmed by workers.

### H. Competitive positioning

|  | Ekota | Amader Kotha | RSC complaints | Ulula / Laborlink | Callisto | Research escrow |
| --- | --- | --- | --- | --- | --- | --- |
| Channel | USSD and SMS, any phone | Voice helpline | Voice, IVR | IVR, SMS, apps | Web | Helpline |
| Voice call needed | No | Yes | Often | Sometimes | No | Yes |
| Who can read a single report | No one until k | Helpline staff | RSC staff | Operator | No one until a match | Intermediary |
| Corroboration threshold | Yes, cryptographic | No | No | No | Yes, a match on the same perpetrator | Yes, a human holds reports |
| Deniability | Cover traffic and garbled statistics | Anonymous calls | Confidential | Anonymous | Encryption | Policy |
| Works on a basic phone with no data | Yes | Yes | Yes | Partly | No | Yes |

**Why the difference matters:** Ekota does not replace helplines. It is an intake layer a helpline or the RSC could adopt, and that partnership is the go-to-market route.

### I. Implementation feasibility

- **Difficulty:** medium to high. The crypto core is small, and most of the work is careful plumbing.
- **Datasets and resources:** synthetic data only; one VM with a static IP; Banglalink SIMs for whitelisting.
- **Main technical risks:** approval timing, whether the dial string passes through, session timeouts, and charging configuration.
- **Critical dependencies:** Applink approval, whitelisted numbers, number masking enabled.

**Minimum viable prototype (must have by 14 Dec):**

- [ ] USSD callback with the three-screen flow, mt-fin on every end, a session store with TTL
- [ ] Custodian service and Shamir seal and open, with property tests
- [ ] Dashboard: sealed buckets with counts, the live unlock, the case view
- [ ] SMS case update to reporters
- [ ] Web phone simulator
- [ ] README with the threat model, run steps, and disclosure of AI and open-source use

**Nice to have (finale enhancement sprint):** the pulse with garbling, Subscription opt-in and monthly reminders, the SMS keyword fallback, Redis, an OPRF-based custodian, a resolution-confirmation loop, a Bangla reminder SMS (SMS may support Unicode; USSD does not), and a usability test.

**A 3-day plan for a team of four (adjust to your team):**

| Person | 11–12 Dec | 13 Dec | 14 Dec |
| --- | --- | --- | --- |
| A: Applink and USSD | SP account, app, approval emails; USSD callback on the mock | Live or whitelisted test; SMS updates | Fixes; deploy freeze by noon |
| B: Crypto | Shamir, custodian, property tests | Seal and open wired into intake | Leakage test; threat-model write-up |
| C: Dashboard | Bucket and case views | Live unlock animation; simulator page | Polish only what the video shows |
| D: Story | Proposal pages 1–4 | Pages 5–8; video recording | Final cut; submit by 6 PM |

## Phase 7: Final competition strategy

Win on one unforgettable moment, the sealed bucket opening live, and back it with telco engineering that is honest about its limits.

1. **What would make me select it as a judge.** I could see working code for a new mechanism and USSD working on a real Banglalink phone. The threat model admits its own limits, and a cited study shows the problem is real.
2. **What would make me reject it.** Crypto claims that collapse under one question ("Can your server read it?"). Live USSD not working. Workers paying ৳8 per report. A pitch that sounds like campaigning against factories.
3. **The single most impressive feature to build.** The live threshold unlock: "1 of 5, sealed" through "5 of 5", then the case opens and SMS updates go out to masked numbers.
4. **What not to spend time on.** A mobile app, any LLM or chatbot, Bangla NLP, blockchain, a full OPRF, login systems, and dashboard polish the video never shows.
5. **How to stand out among 100 teams.** Most teams will show a USSD menu that leads to an SMS. Ekota shows a property that no one else can claim: a report that its own operator cannot open early without leaving a trace.
6. **The 60-second pitch.** See below.
7. **The strongest live demo.** One judge files report 5 from the simulator and watches the case open. Their "phone" then receives a pseudonymous update.
8. **What must be done for a credible submission.** Approval emails sent; one Applink API live or whitelisted; property tests passing; README with the threat model and disclosures; a video under 2 minutes; all 8 PDF pages, with page 6 showing the USSD flow and API sequence and page 8 the one-picture explanation.

### 60-second pitch

> Ask a garment worker in Bangladesh whether her supervisor harasses her, and 1.8% say yes. Make the answer safe, and the number roughly quadruples. That is from a randomized study in a Bangladeshi factory. The problem is not that abuse is rare. Speaking up first is dangerous.
>
> Ekota fixes the first-mover problem. Any worker dials one code on any Banglalink phone, with no voice call and no data, and files a report in three taps. That report is sealed with Shamir secret sharing. Not the factory, not a hacker, not even us can read it, until enough co-workers report the same problem. Then it opens as a corroborated case, and every reporter gets an update through Applink's masked numbers.
>
> Workers get safety in numbers. Factories get patterns, not accusations. Brands get the grievance channel that German and EU supply-chain laws require. No one reports alone.

Check the opening figures against the study before pitching: 1.8% direct, 7.7% with secure methods ([J-PAL](https://www.povertyactionlab.org/evaluation/safer-monitoring-tool-help-workers-report-harassment-bangladesh?lang=en)).

### Final verdict

**Ekota has realistic winning potential, conditional on execution.** It is the most original idea I could find in this field, and it rests on evidence and law the jury can check. The biggest threats are practical, not conceptual: Applink approval before 14 Dec, and a crypto story told with precision rather than hype. If the integration is live and the unlock works on camera, it should reach the finale. From there it has a strong case for champion in either track. If approval fails, Round 1 risk rises sharply whichever idea you choose. Sending those emails today is the highest-value action available.

## Research coverage and sources

Every official document linked from the site was opened and read. Two items were partly blocked: the submission form needs a Google sign-in, and the last pages of the satellite proposal were only skimmed.

### Official materials

| Material | Accessed | Coverage |
| --- | --- | --- |
| [AppQuest 2.0 website](https://dev.applink.com.bd/appquest2.0), sections 00–14, all four theme tabs, FAQ answers, checklist | Yes | Full |
| [Delegate Booklet v0.0.3](https://drive.google.com/drive/folders/17yCvhwTKX14AYXRvvolyS50eInbqsG6i) (21 pages) | Yes, through the Drive viewer's text layer | All 21 pages. Images and logos not reviewed |
| [Satellite Events Proposal v0.0.1](https://drive.google.com/drive/folders/1r__FV8WzYt5GSwM4FZIFuSW56q7N5-Xz) (13 pages) | Yes | Pages 1–11 in full; pages 12–13 (registration, contact) partly |
| [Submission form](https://forms.gle/SPNowzELv4i3qE1A6) | Partly | Intro page only; the remaining fields need a sign-in |
| Registration form | No | Not opened; it is a sign-up form |
| Applink docs: [index](https://dev.applink.com.bd/docs), [quickstart](https://dev.applink.com.bd/docs/quickstart), [provisioning](https://dev.applink.com.bd/docs/provisioning), [SMS](https://dev.applink.com.bd/docs/sms), [USSD](https://dev.applink.com.bd/docs/ussd), [Subscription](https://dev.applink.com.bd/docs/subscription), [CaaS](https://dev.applink.com.bd/docs/caas), [OTP](https://dev.applink.com.bd/docs/otp) | Yes | Full text |
| Applink [pricing](https://dev.applink.com.bd/pricing), [terms](https://dev.applink.com.bd/legal/terms), [AI skill](https://dev.applink.com.bd/ai-skill), [solutions](https://dev.applink.com.bd/solutions), [blog](https://dev.applink.com.bd/blog) (index only), [community](https://dev.applink.com.bd/community), [promotions](https://dev.applink.com.bd/promotions), [about](https://dev.applink.com.bd/about), [wizard](https://dev.applink.com.bd/wizard) | Yes | Full text; individual blog posts not opened |
| [Applink-as-a-Skill repo](https://github.com/hSenidMobileCPaaS/Applink-as-a-skill) | Yes, cloned | References 03, 06, 09 and 10 read in full; others skimmed |
| User Applink SP portal (user.applink.com.bd) | No | Needs your account |

### External research

- 20+ public AppQuest 2.0 repositories found through GitHub search; READMEs read for the 15 listed in Phase 2.
- News coverage of AppQuest 1.0, BTRC subscriber statistics, BGMEA and Mapped in Bangladesh workforce data.
- Grievance landscape: Amader Kotha, RSC and the International Accord, Ulula, Laborlink and LaborVoices, Callisto, BAFA LkSG guidance.
- Academic work: Boudreau, Chassang, González-Torres and Heath (hard garbling; the reporting-escrow RCT); Rajan et al. 2018 (Callisto); Secure Allegation Escrows (NDSS 2020).
- The COD-fraud landscape for the runner-up: courier fraud-checker packages and plugins.

### Installed skills inspected

- **built-in-browser:** used to read the website and extract both Drive PDFs.
- **docs:** used for this document.
- **deep-research:** inspected but not used. It works by spawning sub-agents, and doing the research directly kept each finding shaping the next search.
- **grill-me:** worth using next, to stress-test the Ekota pitch before you record.

### Open questions (ask Applink support or mentors)

- [ ] Can USSD and SMS be free to the subscriber (sponsor-paid), and how is that set up?
- [ ] Can masked numbers be enabled for the app, and is the masked ID stable over time? The skill describes it as a hash.
- [ ] Does the full USSD dial string arrive in `mo-init`?
- [ ] Which shortcode and USSD code will you get? Public repos show `21213` and `*213*...#`.
- [ ] Does USSD leave no record on the target handsets? Test on two or three basic phones.
- [ ] When is the Grand Finale, and what is the production-ready due date?
- [ ] Is your team registered, and on which track? This report assumes registration is still possible.
