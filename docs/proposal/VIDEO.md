# Demo video: storyboard, voice-over and recording checklist

Draft by Teammate 2 (Story). Hard limits: **under 2:00, English, shows Applink working.** Record Sun 13 Dec,
7–10 PM (all three); edit Mon 14 Dec morning.

## The one moment that must land

The sealed bucket opening live at the fifth report. Everything before it builds to it; everything after explains it.

## Storyboard

| Time | On screen (exact clicks) | Voice-over |
| --- | --- | --- |
| 0:00–0:12 | Title card on dark: "1.8%" large, then "7.7%" beside it. Small source line: J-PAL, Boudreau et al. | "Ask garment workers in Bangladesh if they face harassment, and 1.8% say yes. Make the answer safe, and 7.7% do. The abuse isn't rare. Reporting it first is dangerous." |
| 0:12–0:20 | Logo card: **Ekota — No one reports alone.** | "Ekota fixes the first-mover problem." |
| 0:20–0:38 | **Applink live:** the whitelisted Banglalink phone texts `ekota 4821 1 1` to 21213 and receives "Ekota: Sealed. It opens only if others report the same. Ref …". Film the phone screen. *If Applink is not live, show the simulator instead and say "on Applink's official mock" (see fallback below).* | "A worker texts one line from any Banglalink phone. No app, no data, no voice call. Applink delivers it, and she gets back a sealed reference." |
| 0:38–0:50 | **Phone simulator** (`#/phone`), phone `sim-02`: press the green call button on `*213*123*4821#`, tap **2**, tap **1**, final screen shows the Ref. | "Or she dials a USSD code. Three numeric screens: the problem, and where it happens." |
| 0:50–1:02 | **Dashboard** (`#/dashboard`): one card, "Sealed bucket · 2 of 5 · SEALED". Point at "Factory, issue and place unreadable". | "Her report is sealed with Shamir secret sharing. The dashboard shows a count, not a factory, not a problem." |
| 1:02–1:14 | **Database view** (`#/db`): rows of hex. Click the **Pay** chip, then **sim-01**: the green bar reads "No sealed row contains …". | "This is everything we store. Search it for the problem, or for a phone. Nothing. A hacker with this database learns nothing, and we cannot open it early without leaving a trace." |
| 1:14–1:26 | **Split screen**, phone left, dashboard right. Quick report from `sim-03`, then `sim-04` (By: SMS). The count ticks "3 of 5", "4 of 5" with a pulse. | "It stays that way until other workers report the same problem, at the same factory, in the same month." |
| 1:26–1:42 | Fifth report: Quick report from `sim-05` (or the real phone's second SIM, if whitelisted). On the dashboard, the padlock shakes, opens, the card turns green and the banner reads **"Case opened · Factory 4821, Pay/OT, My line, 5 reports"**. Hold 2 seconds on it. | "At the fifth worker, the pieces come together. The bucket opens by itself, and a corroborated case reaches the compliance team." |
| 1:42–1:50 | Phone page: the unread badges on `sim-01`…`sim-04`; open `sim-05` SMS: "Ref … was grouped with others. A case is open." The real phone buzzes with the same SMS. | "Every reporter is told, through Applink's masked numbers. Ekota never learns who they are." |
| 1:50–2:00 | End card: "Brands need this channel by law (LkSG, CSDDD) · Built on Applink SMS, USSD and Subscription · github.com/… " then **No one reports alone.** | "Workers get safety in numbers. Factories get patterns, not accusations. Ekota. No one reports alone." |

The voice-over is about 190 words, about 1:30 at a calm pace, which leaves room for the title cards and the hold on
the unlock. If the edit runs long, cut the 0:12 logo line first.

## Fallback if Applink is not live by recording time

Replace the 0:20 shot with the phone simulator sending `ekota 4821 1 1` by SMS, and change the line to: "Applink
approval is pending, so this runs on Applink's official mock server, through the same callbacks the live service
uses." Say it plainly: the rules require honesty, and Round 1 checks for a working integration.

## Recording checklist

**Before (10 minutes):**
- [ ] Run `.\scripts\dev.ps1` on the demo laptop. The simulator and reset work only on the laptop itself.
- [ ] Set Windows to light mode (the pages follow the system theme); hide the bookmarks bar; close other tabs;
      turn on Do Not Disturb.
- [ ] Open `http://localhost:5173/#/dashboard` and press **Reset demo** twice. Every open Ekota tab clears.
- [ ] Open a second window on `#/phone` and a third on `#/db`. For the split screen, snap phone left and
      dashboard right, and set both to 75% browser zoom (Ctrl + minus) so each page keeps its full layout.
- [ ] Whitelisted phone charged, screen brightness up, notification sound on; run `.\scripts\golive-check.ps1`.
- [ ] Screen recorder at 1920×1080, 30 fps; microphone checked in a quiet room.

**Takes:**
- Record each row as its own clip, so a fumble costs one shot, not the whole video.
- Do the whole 5-report run at least twice. Press **Reset demo** before each run.
- On the unlock, keep the mouse still and wait 3 seconds after the banner appears.
- Record the voice-over separately, after the clips, and lay it on in the edit.

**Edit (Mon 14 Dec, morning):**
- [ ] Total under 2:00, including cards. Check the exported file's length, not the timeline's.
- [ ] Captions burned in for the voice-over (judges may watch muted).
- [ ] No phone numbers visible on the real phone's screen (crop or blur the sender line).
- [ ] Upload unlisted; test the link in a private window; put it in P1 and the submission form.
