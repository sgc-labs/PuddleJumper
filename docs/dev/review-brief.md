# Review brief for a Puddle Jumper or Sgc.Shell window change

The checklist a strict reviewer works through for a change to a window, the tray or the shared look (`src\PuddleJumper.App`, `src\Sgc.Shell`, `src\PuddleJumper.Core` where a window shows it). It is distilled from the review rounds of the window redesign (#230: `fix/pj-apply-*`, `fix/pj-wave2-*`, `fix/pj-wave3-*`, `fix/pj-wave4`), where the same ten kinds of finding came back round after round. [`docs\review-checklist.md`](../review-checklist.md) is the general list for any change; this is the part that is particular to the windows. What only a real PC can show is in [`manual-checks.md`](manual-checks.md): a review that says "fine" about any of that without having run it is wrong.

## How to review

- Read only. Never change the branch under review. To run or probe something, export it (`git archive <branch> | tar -x -C <scratch folder>`), build and test there, and delete the probe.
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1` runs the lot on a hidden desktop (add `-Ps` when a PowerShell file changed). The SDK is the user-level one in `%LOCALAPPDATA%\Microsoft\dotnet`, and the `dotnet` on PATH has none. A filtered run is fine for a probe: `dotnet test --filter FullyQualifiedName~WordBudget`.
- A test is only as good as the line whose removal fails it. For each new test, remove or invert that line in the scratch copy and watch it fail (the rounds did this for the live-region, scroll-area, title-bar and disclosure tests). A test you did not break is "read", not "checked": say which.
- Say what you did not verify. Every finding is a concrete state that leads to something wrong a person sees.

## The ten kinds of finding

### 1. Prose that says what the code does not do
Words a person reads, and every "checked", "tested", "once" or "nothing was changed" in the README, the design, a comment or a commit.
- **Check:** each sentence against the code path that shows it, on every path that reaches it, exceptions included; each button a sentence names against the button's real name.
- **How:** open the constant and its callers; host facts are in `docs\proxy-host-facts.md`; `PjVocabularyTests` and `PjClaimsTests` tie README and design sentences to the code; `RealMainPicturesTests` compares the real window with the mock-up text.
- **Seen:** "Nothing was changed" said after the helper had been started (`5eeff32`); advice to press a "support report" button About does not have (`84f1ece`); a README saying a reader says the consent once (`e27092a`).

### 2. Tests that pass only because of slack
- **Check:** name the product line whose removal fails the test. Look for `NotNull`-only asserts, an early `return`, `>= lower bound`, two results of one formula compared with each other, a test that reads source text and not behaviour, a date, zone or culture the test does not fix, and a constant the test shares with the code.
- **How:** the mutation run above; `Sta.Until` waits for a result and is better than a sleep; `MainWindow.Clock`, `Read` and `Probe` are the seams for time and answers.
- **Seen:** a word-budget test on the real window whose readings had no period start, so "This period" cancelled the extra word it should have caught (`0bc910b`); a clock test built with today's offset and a December date, wrong in a daylight-saving zone in June (`5eeff32`); a live-region test that only compared names (`e9cb704`); two tests "lose slack" in `39628f6`.

### 3. Shared state with a side effect on the other consumer (tray and window)
- **Check:** for anything the window and the tray both use (`ProxyStatus`, `SnowflakeSummary`, `TrayModel`): who writes it, who it surprises, what the other one shows next. A patient or eager view of one must not leak to the other; a miss is counted by the clock, not by polls (the tray asks every 30 s, the window every 5 s).
- **How:** `ProxyStatusTests` call `Observe` with `forWindow` both ways; `TrayHostTests` check what the tray raises and shows; `PuddleJumperWindowTests` drive a window with `Clock`.
- **Seen:** one tolerated miss ran out at the tray's second poll while a delayed-start service was still starting (`0a35b55`); the three-minute "Checking" hid Start from a person who opened the window by hand (`0570371`, #274); the tray's Switch sharing on did nothing, silently, while a press was working (`5eeff32`).

### 4. Polling and timer cost, and lifecycle when hidden, minimised or locked
- **Check:** every timer, storyboard, subscription (`SystemParameters`, `SystemEvents`, an application-level follower) and process start: what runs when the window is hidden to the tray, minimised, covered, locked or closed; what one tick costs; that everything is let go on close.
- **How:** `MainWindow.IsPolling` (the test in `PuddleJumperWindowTests` walks built, shown, minimised, hidden); `TrayHostTests.ItAsksTheProxyEveryThirtySecondsOnlyWhileTheWindowIsClosed`; `BrandMotionTests`; `ProgressWindowTests` read the delegate list by reflection. Design section 7 says what the breath does.
- **Seen:** the halo kept drawing while minimised and at 60 frames (`de034cf`, `6d7ed4d`); asking Windows about a stopped service every 4 s for ever, now only for the first three minutes (`61434e7`).

### 5. Tab order and focus loss
- **Check:** where the keyboard lands on open; Tab and Shift+Tab order; nothing the person is on disappears or is disabled without the keyboard moving; Enter and Esc; a message or button that appears out of sight; a person typing in a box is not pulled out of it.
- **How:** `WindowAccessTests.TabOrder` with `Looks.Tab`, `Looks.Focused` and `Looks.Walk`; the real-key tests for the default button; `TextScaleLayoutTests` for a message inside the visible part.
- **Seen:** Enter on the setup notice agreed to the consent (`190d015`); a tile lost the keyboard when its figure stopped being cut (`f97db58`); Settings dropped the keyboard when a switch switched itself off (`976cd8b`); a notice below the scroll area took about 14 Tab stops to reach.

### 6. Live regions and double announcements
- **Check:** one polite announcement per change of state; none for a repeat poll, for a count that changed, or while the window is off screen; an identical repeated failure is announced again; a name does not repeat another element's words; the end of a run is announced.
- **How:** `LiveRegion.Watch` (internal to Sgc.Shell, seen by the tests) with `Sta.Until`; the live-region tests in `WindowAccessTests`; `ConfirmWindowTests` and `PjSetupNoticeTests` count announcements. These show the event is raised, once. They cannot show what a reader says (see 10).
- **Seen:** "Checking…." with a doubled stop and a status of "Not helping right now" for a ring (`e9cb704`, `5eeff32`); an expired note re-reading the whole hero (`5eeff32`); the consent announced four times at once (`0e38802`); a run that ended silently (`7c1a92e`).

### 7. 225% text and scrolling
- **Check:** at 225% on a small work area (1366x768, 720 px) and at 100, 150 and 200% screen scaling: nothing clipped; footer and Close in view; the scroll area is a keyboard stop exactly when more than one unit is out of view; the newest message is not below the fold; indents are not fixed pixels beside controls that scale; a cut figure has its whole in a tooltip.
- **How:** `TextScaleLayoutTests` (`CheckNothingClipped`; check that `ShownBusiestMain` lays out the busiest state and not a shorter one), `TextScaleTests`, `TextScaleGrowthTests`, `ScrollAccessTests`; `Looks.Picture` draws at a scale. Pictures are not the real screen: see manual check 4.
- **Seen:** the figures started out of view at 225% (emblem capped at 156 px, `e9cb704`); an error below the visible part of Settings' strip (`44588e0`); a person's own resize snapped back at big text (`0a51bc5`); sub-row indents (`76caa1d`).

### 8. Work area, second monitor, mixed DPI
- **Check:** size and place come from the screen the window is on, from the first draw, not `SystemParameters.WorkArea`; they follow a move, a DPI change and a taskbar change; nothing is resized or moved while the person drags or while minimised; a bigger screen raises the limits again.
- **How:** `grep SystemParameters.WorkArea src`; `ScreenFollowerTests` with `ScrollAccess.UseWorkArea`. That seam injects the area, so the real monitor lookup runs only in manual check 5.
- **Seen:** `MaxHeight` taken from the main screen only; a window resized under the hand that drags it; Midway's About left out (all `b540f30`, `0a51bc5`).

### 9. Words over budget
- **Check:** words on show in every state that changes the screen, including a button-press note and the worst combination (not just the default state); headline 5, line 8, note 8; a budget raised to fit is said in the design, not hidden; a fact a person needs is never only behind a glyph.
- **How:** `WordBudgetTests.Words` counts the real window; the source-scan test for `Note(...)` literals; `EveryRealQuestionIsHeldToItsOwnTrueBudgetInTheRealWindow`; compare with the table in design section 10.
- **Seen:** the time with seconds and notes of 10 to 12 words (`a3f4e5b`); Settings states over 60 that no test laid out (`d9af0a8`); three budgets raised by one word (design section 10 says so).

### 10. Unverified screen-reader and on-device claims
- **Check:** any sentence saying what a reader says or hears, what Windows draws, or what happens on Windows 10, non-English Windows, another DPI or a second screen says whether it was run. A visible label is inside the control's accessible name (voice control).
- **How:** `ScreenReaderTreeTests` and `WindowAccessTests` read names, roles, help text, order and events from the UI Automation tree, not speech. The model wording is design rule 7: the name is set and tested; what is spoken "has not been run in a reader". What was not run goes into `manual-checks.md`.
- **Seen:** README stricter than the design on the consent (`e27092a`); "one announcement" overstated for questions; boxes named without their visible label (`d9af0a8`).

## What a reviewer returns

```
REVIEW of <branch> vs <base>. How it was read: <static diff | exported copy, built there>. What was run: <filters, counts>.
VERDICT: <one paragraph: blockers? security or leak findings? are earlier findings really fixed?>
FINDINGS, most severe first
1. <HIGH | MEDIUM | LOW, "-HIGH"/"-LOW" between; "verified by running it" or "code reading"> <title>
   - Where: <path:line>
   - Failure scenario: <the state or input, and what the person sees that is wrong>
   - Fix: <one line>
CONFIRMED FIXED: <each earlier finding, the test that fails if it is reverted, and that you broke it to see>
NOT VERIFIED: <what you did not run: installed app, Narrator or NVDA, high contrast or dark on screen, 150% and 225% on screen, second monitor, Windows 10, the full suite, ...>
```
