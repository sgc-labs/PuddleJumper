# Review brief for a Puddle Jumper or Sgc.Shell window change

This is the checklist a strict reviewer works through for a change to a window, the tray or the shared look. That covers `src\PuddleJumper.App`, `src\Sgc.Shell`, and `src\PuddleJumper.Core` where a window shows it. It is distilled from the review rounds of the window redesign, on `fix/pj-apply-*`, `fix/pj-wave2-*`, `fix/pj-wave3-*` and `fix/pj-wave4`. In those rounds the same ten kinds of finding came back round after round. [`docs\review-checklist.md`](../review-checklist.md) is the general list for any change. This is the part that is particular to the windows. What only a real PC can show is in [`manual-checks.md`](../dev/manual-checks.md). A review that says "fine" about any of that without having run it is wrong.

## How to review

- Read only. Never change the branch under review. To run or probe something, export it into an empty scratch folder. Build and test there, then delete the probe. In PowerShell, go through a file, because a pipe between two programs can damage the archive in Windows PowerShell 5.1. Run `git archive -o <scratch>\x.tar <branch>`. Make `<scratch>\probe` first (`New-Item -ItemType Directory <scratch>\probe`). Then run `tar -xf <scratch>\x.tar -C <scratch>\probe`.
- Tests: `powershell -NoProfile -ExecutionPolicy Bypass -File tests\check.ps1` runs the lot on a hidden desktop. Add `-Ps` when a PowerShell file changed. The SDK is the user-level one in `%LOCALAPPDATA%\Microsoft\dotnet`. The `dotnet` on PATH has none. A filtered run is fine for a probe. Run it from the folder that holds the solution: `& "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\PuddleJumper.App.Tests --filter "FullyQualifiedName~WordBudget"`. It opens its windows on the desktop you are on; `check.ps1` does not.
- A test that depends on how big a window can get passes on a big monitor. It can fail on GitHub's runner (1024 x 768, run 47275847789). `tests\check.ps1` runs the classes marked `[Trait("Screen", "Size")]` a second time with that screen emulated (`SGC_EMULATE_SMALL_SCREEN=1`). [`docs\review-checklist.md`](../review-checklist.md) says what it changes and what it does not. A new window test with a made-up screen or a size assertion needs that mark. A guard test fails for a file that shows a window and is neither marked nor listed as not size-dependent. Check that the test was run emulated. `check.ps1 -EmulateAll` runs every test that way.
- A test is only as good as the line whose removal fails it. For each new test, remove or invert that line in the scratch copy and watch it fail. A test you did not break is "read", not "checked": say which.
- Say what you did not verify. Every finding is a concrete state that leads to something wrong a person sees.

## What the general list leaves to this repository

- A sentence that states a fact about the proxy host is in [`docs\proxy-host-facts.md`](../proxy-host-facts.md).
- `tests\check.ps1 -Quick` leaves out some of this repository's own tests. They are the text-size and screen matrix (`TextScaleLayoutTests`) and the real publishes (`PublishLayoutTests`). They also include the word-budget button presses (`WordBudgetTests`) and the confirmation window's questions (`ConfirmWindowTests`).
- The tightest screen the manual checks name is 1366 x 768 ([`manual-checks.md`](../dev/manual-checks.md)). `TextScaleLayoutTests` makes it up.
- One class by hand on the emulated small screen: `$env:SGC_EMULATE_SMALL_SCREEN = '1'; & "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" test tests\PuddleJumper.App.Tests --filter "FullyQualifiedName~WindowAccess"; Remove-Item Env:\SGC_EMULATE_SMALL_SCREEN`.
- The programs `check.ps1 -Publish` builds when they are missing: `sgc-launcher.exe` (`lib\sgc-shared\src\Sgc.Launcher`) and `snowflake\sgc-snowflake.exe`.

## The ten kinds of finding

### 1. Prose that says what the code does not do
Words a person reads, and every "checked", "tested", "once" or "nothing was changed" in the README, the design, a comment or a commit.
- **Check:** compare each sentence with the code path that shows it, on every path that reaches it, exceptions included. Compare each button a sentence names with the button's real name.
- **How:** open the constant and its callers. Host facts are in `docs\proxy-host-facts.md`. `PjVocabularyTests` and `PjClaimsTests` tie README and design sentences to the code. `RealMainPicturesTests` compares the real window with the mock-up text.
- **Seen:** "Nothing was changed" said after the helper had been started (`5eeff32`). Advice to press a "support report" button About does not have (`84f1ece`). A README saying a reader says the consent once (`e27092a`).

### 2. Tests that pass only because of slack
- **Check:** name the product line whose removal fails the test. Look for `NotNull`-only asserts, an early `return`, `>= lower bound`, and two results of one formula compared with each other. Also look for a test that reads source text and not behaviour, a date, zone or culture the test does not fix, and a constant the test shares with the code.
- **How:** the mutation run above. `Sta.Until` waits for a result and is better than a sleep. `MainWindow.Clock`, `Read` and `Probe` are the seams for time and answers.
- **Seen:** a word-budget test on the real window whose readings had no period start. So "This period" cancelled the extra word it should have caught (`0bc910b`). A date-dependent clock test was only right in some zones and seasons. It is now built with the offset of the day it builds (`5eeff32`). A live-region test compared names and did not count announcements (`a3f4e5b`). Two tests "lose slack" in `39628f6`.

### 3. Shared state with a side effect on the other consumer (tray and window)
- **Check:** for anything the window and the tray both use (`ProxyStatus`, `SnowflakeSummary`, `TrayModel`): who writes it, who it surprises, and what the other one shows next. A patient or eager view of one must not leak to the other. A miss is counted by the clock, not by polls. The tray asks every 30 s, the window every 5 s.
- **How:** `ProxyStatusTests` call `Observe` with `forWindow` both ways. `TrayHostTests` check what the tray raises and shows. `PuddleJumperWindowTests` drive a window with `Clock`.
- **Seen:** one tolerated miss ran out at the tray's second poll while a delayed-start service was still starting (`0a35b55`). The three-minute "Checking" hid Start from a person who opened the window by hand (`0570371`). The tray's Switch sharing on did nothing, silently, while a press was working (`5eeff32`).

### 4. Polling and timer cost, and lifecycle when hidden, minimised or locked
- **Check:** every timer, storyboard, subscription (`SystemParameters`, `SystemEvents`, an application-level follower) and process start: what runs when the window is hidden to the tray, minimised, covered, locked or closed; what one tick costs; that everything is let go on close.
- **How:** `MainWindow.IsPolling` (the test in `PuddleJumperWindowTests` walks built, shown, minimised, hidden); `TrayHostTests.PollsEveryThirtySecondsWhileWindowIsClosed`; `BrandMotionTests`; `ProgressWindowTests` read the delegate list by reflection. Design section 7 says what the breath does.
- **Seen:** the halo kept drawing while minimised and at 60 frames (`de034cf`, `6d7ed4d`); asking Windows about a stopped service at every 5-second poll with no end, now only in the first three minutes and then every 30 seconds (`61434e7`).

### 5. Tab order and focus loss
- **Check:** where the keyboard lands on open. Tab and Shift+Tab order. Nothing the person is on disappears or is disabled without the keyboard moving. Enter and Esc. A message or button that appears out of sight. A person typing in a box is not pulled out of it.
- **How:** the `TabOrder` helper in `WindowAccessTests`, built on `Looks.Tab` and `Looks.Focused`. The real-key tests for the default button. `TextScaleLayoutTests` for a message inside the visible part.
- **Seen:** Enter on the setup notice agreed to the consent (`190d015`). A tile lost the keyboard when its figure stopped being cut (`f97db58`). Settings dropped the keyboard when a switch switched itself off (`976cd8b`). The notice of an updated program sat below the scrolling part, about fourteen Tab stops from the keyboard. See the comment on the `AOpenNew` focus check in `SettingsWindowTests.Update.cs`.

### 6. Live regions and double announcements
- **Check:** one polite announcement per change of state. None for a repeat poll, for a count that changed, or while the window is off screen. An identical repeated failure is announced again. A name does not repeat another element's words. The end of a run is announced.
- **How:** `LiveRegion.Watch` with `Sta.Until`. It is internal to Sgc.Shell and seen by the tests. Also the live-region tests in `WindowAccessTests` and the Settings test files. `ConfirmWindowTests` and `PjSetupNoticeTests` count announcements. These show the event is raised, once. They cannot show what a reader says (see 10).
- **Seen:** "Checking…." with a doubled stop, and a status of "Not helping right now" for a ring (`e9cb704`, `5eeff32`). An expired note re-reading the whole hero (`5eeff32`). The consent announced four times at once (`0e38802`). A run that ended silently (`7c1a92e`).

### 7. 225% text and scrolling
- **Check:** at 225% on a small work area (1366x768, 720 px), and at 100, 150 and 200% screen scaling. Nothing is clipped. Footer and Close are in view. The scroll area is a keyboard stop exactly when more than one unit is out of view. The newest message is not below the fold. Indents are not fixed pixels beside controls that scale. A cut figure has its whole in a tooltip.
- **How:** `TextScaleLayoutTests` with `CheckNothingClipped`. Check that `ShownBusiestMain` lays out the busiest state and not a shorter one. Also `TextScaleTests`, `TextScaleGrowthTests` and `ScrollAccessTests`. `Looks.Picture` draws at a scale. Pictures are not the real screen: see manual check 4.
- **Seen:** the figures started out of view at 225% (emblem capped at 156 px, `e9cb704`). An error below the visible part of Settings' strip (`44588e0`). A person's own resize snapped back at big text (`0a51bc5`). Sub-row indents (`76caa1d`).

### 8. Work area, second monitor, mixed DPI
- **Check:** size and place come from the screen the window is on, from the first draw, not `SystemParameters.WorkArea`. They follow a move, a DPI change and a taskbar change. Nothing is resized or moved while the person drags or while minimised. A bigger screen raises the limits again.
- **How:** `Get-ChildItem src -Recurse -Filter *.cs | Select-String -SimpleMatch 'SystemParameters.WorkArea'` (or the Grep tool). Three lines in two files are right. One is `src\Sgc.Shell\ScreenFollower.cs` line 231 (the check of the changed property's name). The others are `src\Sgc.Shell\ScrollAccess.cs` lines 74 and 75 (the fallback when no screen is found). Any other hit is a finding. Then run `ScreenFollowerTests` with `ScrollAccess.UseWorkArea`. That seam injects the area. Only `TheWindowsUsableAreaComesFromTheScreenItsHandleIsOnNotFromAMadeUpOne` calls the real lookup, on the main screen. A second screen and mixed DPI are checked only in manual check 5.
- **Seen:** `MaxHeight` taken from the main screen only. A window resized under the hand that drags it. Chappa'ai's About left out. All are in `b540f30` and `0a51bc5`.

### 9. Words over budget
- **Check:** words on show in every state that changes the screen, including a button-press note and the worst combination (not just the default state); headline 5, line 8, note 8; a budget raised to fit is said in the design, not hidden; a fact a person needs is never only behind a glyph.
- **How:** `WordBudgetTests.Words` counts the real window; the source-scan test for `Note(...)` literals; `EachQuestionKeepsItsShownAndBehindWordBudgets`; compare with the table in design section 10.
- **Seen:** the footer's time with seconds ("10:42:37 AM") and button-press notes longer than the eight-word line (`a3f4e5b`); Settings word budgets that no test counted by state (`d9af0a8`); three budgets raised by one word (design section 10 says so).

### 10. Unverified screen-reader and on-device claims
- **Check:** find every sentence that says what a reader says or hears, or what Windows draws. Do the same for claims about Windows 10, non-English Windows, another DPI or a second screen. Each such sentence must say whether it was run. A visible label is inside the control's accessible name (voice control).
- **How:** `ScreenReaderTreeTests` and `WindowAccessTests` read names, roles, help text, order and events from the UI Automation tree, not speech. The model wording is design section 10, rule 7. The name is set and tested; what is spoken "has not been run in a reader". What was not run goes into `manual-checks.md`.
- **Seen:** the README and the design said a screen reader says the consent once, but only the names and the single announcement are tested (`e27092a`). For the questions, "one announcement" was overstated (design section 10, rule 7). Boxes were named without their visible label (`d9af0a8`).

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
