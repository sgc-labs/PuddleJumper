# Manual checks for Puddle Jumper

What only a real PC can show. The tests read the UI Automation tree and draw pictures, but they cannot run a screen reader, a second monitor, a slow boot or another language of Windows. Run them on the installed copy (a VM is fine for every check but 5), and write what you saw in the last column. Where the code and the design do not say what should happen, the expected column says "not known" and the result column records what happened.

Sources are short: `design` is [`docs\design\puddle-jumper-design.md`](../design/puddle-jumper-design.md) (section number), `README` is `src\PuddleJumper.App\README.md`, and a file name is under `src\`. The release-time install checks (installer, uninstall, silent removal) are in `docs\packaging-puddle-jumper.md`, "Still to run in the virtual machines", and are not repeated here. Each check says what to record when it goes wrong: the exact words on screen or spoken, the time, and a picture.

## 1. Narrator: the switches in Settings

Start Narrator (Win+Ctrl+Enter), open Puddle Jumper, press Settings.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Open Settings | Keyboard is on the "Limit people at once" switch | design 11.2; `WindowAccessTests` (first choice) | |
| Press Space on it, then Tab | It toggles; the number box beside it is on or off to match; Tab skips boxes whose switch is off | `SettingsWindow.xaml` (the switches are check boxes with the Toggle pattern); `WindowAccessTests.TabVisitsTheSettings...` | |
| Listen to the switch's role and state | Name "Limit people at once", help "When on, you can set the most people at once." Role and on/off words Narrator uses: not known, record them | `SettingsWindow.xaml` line 41 | |
| Tab to a number box, then to its (i) | Box: "Limit people at once, how many", help "A whole number from 1 to 200." (i): "About limiting people at once", help "Shows or hides a note about this setting."; Space opens the note and the state changes to expanded (it is a toggle button, and the tests press it with Space only; the code does not make Enter press it, as it does for the setup notice's two buttons, so whether Enter opens it: not known, record what you see); what Narrator says for that: not known | `SettingsWindow.xaml` lines 43-47, `.cs` line 54; design 11.2; `SettingsWindowTests` (the glyph's keys) | |
| Switch on "Limit data each month" and "Spread it across the month" | A line appears under "Spread it across the month": "That is {the share}. When that much is used, it stops until midnight.", or with no amount typed yet "After 1/30 of the monthly amount is used, it stops until midnight."; it is announced when the switch is ticked (`LiveRegion.Announce`); whether it is said once: not known | design 11.2 table; `SettingsWindow.xaml.cs` line 84 | |
| With "Limit people at once" on, type 0 in people and press Save | The hint "Type a number from 1 to 200, or turn the limit off." is said in the note style (a ring, the text colour, not the diamond), Save does nothing, the keyboard is on the people box with the 0 selected; the message is the first line of the strip and in view | design 11.2; `WindowAccessTests.AnErrorInSettingsIsAnnounced...` | |
| Change a number, then press Esc | The question "Close without saving?" opens, with "What you changed in Settings is not saved." and the buttons "Close without saving" and "Go back"; Go back returns to Settings with the change still there; what Narrator says for the question: not known, record it | design 11.2; `SettingsCloseTests` | |

## 2. Narrator: the setup notice

On a PC or VM where sharing has never started (main window says "Not sharing yet"), press Start sharing with Narrator running.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Window opens | The window is named "Before you start sharing in Puddle Jumper". Keyboard is on the heading, not a button; the heading's name is the question and the lines on show ("Windows will ask for your permission next." last, as it stands last above the buttons), so Narrator should read them as the keyboard lands. Whether it reads all of it, part, or only "Start sharing?": not known. Reading on through the window (scan mode, or Caps Lock+Down) should not meet those lines a second time (#15): record whether it does | design 11.3 and section 10, rule 7 ("has not been run in a reader"); `SetupNoticeWindow.xaml` `AHeading` | |
| Press Enter at once | Nothing happens (neither button is the default) | design 11.3; `PjSetupNoticeTests.TheKeyboardStartsOnTheQuestion...` | |
| Tab three times | "Exactly what is shared" (expand/collapse), then Cancel ("Does not start sharing. Nothing is changed."), then Start sharing ("Starts sharing. Windows asks for your permission next."). On a screen so small that the text scrolls, the scrolling text is also a stop ("What starting sharing means, scrolling text"); where it falls in the order here is not tested: record | design 11.3; `PjSetupNoticeTests` (Tab reaches Set up); `SetupNoticeWindow.xaml.cs` line 48 | |
| Enter or Space on "Exactly what is shared" | It opens; it does not press Start sharing | `PjSetupNoticeTests.EnterAndSpaceOnTheDisclosure...` | |
| Count what Narrator says on open | One announcement, not several cutting each other off: tested as one event; what is heard: not known | design section 10, rule 7 | |
| Point at one of the lines on show, and at "Windows will ask for your permission next.", with the mouse (Narrator's mouse reading on), and touch it on a touch screen | Narrator reads the heading's name, the question and the lines, not nothing or "group" (#15): pointing at the lines finds the heading, tested on the automation peers only; what is heard: not known, record it | design 11.3; `PjSetupNoticeTests.PointingAtTheLinesFindsTheHeadingWhoseNameSaysThem`; the family's `SaidByStatement` | |

## 3. Narrator: About

| Step | Expected | Where from | Result |
|---|---|---|---|
| Open About | Keyboard is on Close; Enter or Esc closes | `WindowAccessTests.TabVisitsTheAboutWindowTopToBottomAndEndsOnClose`, `EnterAndEscBothCloseTheAboutWindow` | |
| Tab round | Check for a newer version (under the version), Licence, Source code, Other software, Save a log file, Is it safe for me (named without its question mark), Legal, and what is shared, then Close (a scrolling area comes first only when About scrolls on this screen) | same test | |
| Listen to Licence and Save a record... | Names are the labels ("Licence", "Source code", "Other software"), with the detail as help text (Licence: opens the GNU General Public License, version 3 or later); the save button's help says nothing is sent and the file has no folders, account or computer names or addresses. (commit `842fc2b` made the names the labels; design 11.5 says the same.) | `AboutWindow.xaml` lines 39-50 | |
| Open "Is it safe for me?" | Expand state is said; seven lines, each heard whole, question first; "Open the legal FAQ" comes straight after the question about the law and opens the Tor Project's legal FAQ in the browser; Close stays on the screen | design 11.5, `PjSafetyAnswersTests` | |
| Open "Legal, and what is shared" | Expand state is said; the small print includes what Snowflake is; Close stays on the screen | design 11.5 | |
| Logo | Named "Puddle Jumper's logo: a ring seen at an angle, with a small spaceship that has just come out of it", heard once | `AboutWindow.xaml` line 27 | |

## 4. Text size 100, 150 and 225%, in light, dark and high contrast

Windows Settings > Accessibility > Text size (the slider goes 100 to 225). Colours: Personalization > Colors > Choose your mode; Accessibility > Contrast themes. Use a 1366x768 screen at 100% display scaling if you have one: it is the tightest. Do the steps at 225% first, then 150% and 100%, each in light, dark and one high contrast theme.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Change the size with a window open | Text and windows grow without a restart; the tray menu too | README text-size bullet; `TextScale` | |
| Main window | Emblem no bigger than 156 px; the figures start in view; the window scrolls only for what is below them; the scroller is a Tab stop only when it scrolls; the one footer button is reachable | design 11.1, 11.9; `ScrollAccess` | |
| Settings, all six (i) notes open, then cause a message | Newest message first in the strip and in view; the choices keep at least 200 units; nothing cut off; sub-rows start under their switch's words | design 11.2 | |
| About with the small print open; setup notice with "Exactly what is shared" open; a question (Remove sharing..., then Keep it) | Close or the buttons stay in view; opening never pushes them off the screen | design 11.5, 11.6, 11.9 | |
| A long figure (a big total) | Shrinks to half its size, then is cut with an ellipsis; the tooltip shows the whole figure, by pointer and by keyboard | design 9 (Stat tile row); commits `c493f1c`, `51b8599` | |
| Dark: switch Windows to dark with a window open | The window follows without a restart; the band is the same dark in both | design 3, 15; commit `97b988d` | |
| High contrast: switch on and off with windows open | Colours are Windows'; the four states differ by shape and word only; quiet buttons (Licence, Delete logs, the removals, Settings, About) have an edge; text not dimmed; the title bar follows | design 3 (High contrast), 12 | |
| Windows' own boxes (the permission question, the box for saving a record, the tray notification) | Not ours: whether Windows grows them: not known, record | README text-size bullet and release notes 0.9.0 (they say Windows' own permission question, save box and tray notification are not covered) | |

## 5. A second monitor and mixed DPI

Two screens at different scaling (for example 100% and 150%), the second smaller in usable height if you can.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Open each window on the first screen, drag it to the second | Drawn at the second screen's scale, not stretched | README (per-monitor aware, manifest) | |
| A window taller than the second screen's usable area | Held to that screen (92% of its area at big text), moved up so its footer is in view; raised again when dragged back to the bigger one | design 11.9; `ScreenFollowerTests` (the area is injected; the real lookup is tested on the main screen, `TheWindowsUsableAreaComesFromTheScreenItsHandleIsOnNotFromAMadeUpOne`, and on a second screen by `OnASecondScreenTheUsableAreaIsThatScreensNotTheMainOnes`, which is skipped on a PC with one screen; a real drag across screens at mixed DPI is untested) | |
| Drag, then let go | Nothing resizes under the hand while dragging; the size you chose is not taken back on letting go | design 11.9 | |
| Minimise, move the taskbar or change the display scale, restore | Fits the screen it is on when shown again | design 11.9 | |
| Open About with the small print open on the second screen | Close stays in view | design 11.5 and 11.9; `ScreenFollower` (the Place) | |
| Look while dragging across the boundary | Not known (flicker, jumps): record | none | |

## 6. A delayed-start boot

Sharing is set up, and its service starts automatically after a delay (start type 2 with the delayed flag, set at setup: `SnowflakeSetup.cs`). On an English Windows `sc qc SgcSnowflake` says `AUTO_START (DELAYED)`; the label is translated on a Windows in another language. Settings shows "Open Puddle Jumper when I sign in to Windows" on (the first Start sharing turned it on, #158); restart, sign in, and note the time.

| Time after Puddle Jumper started | Expected (tray) | Expected (window opened by hand, if you do) | Where from | Result |
|---|---|---|---|---|
| First seconds | Tooltip "Puddle Jumper - Checking" (no full stop or ellipsis, as for every state), no health badge on the icon, menu has no Start and no Settings | "Checking…", "It will be a moment.", no button | design 11.7, 11.1; `TrayModel` | |
| Until 3 min, no answer yet | Tooltip still "Puddle Jumper - Checking" (it asks every 30 s) | Service stopped, within 5 min of the PC starting: "Starting soon", "Windows will start sharing soon.", with Start sharing (#159). Service stopped later than that: "Not running" with Start sharing at once, and Learn more says it may start by itself in a minute or two. Service starting: "Checking…", then "Sharing is not ready yet" with Start sharing once 15 s have passed since Puddle Jumper started (at its first look if it has run that long) | design 11.1 rows, 11.7; `ProxyStatus` | |
| The service answers | Tooltip becomes the state's headline at the next ask (up to 30 s) | Within 5 s | design 11.1 | |
| 3 min, still no answer | "Not running" and Start sharing in the menu at the next ask (up to about 3:30) | "Not running" | design 11.7; `SignInGrace` | |
| After a window saw "stopped" in the first 3 min | Tray also says what the window says ("Starting soon" or "Not running") at its next ask: the two share what is known | n/a | design 11.7 | |

Record when `Get-Service SgcSnowflake` first says Running. The VM run saw sharing start about two minutes after a restart (`docs\packaging-puddle-jumper.md`). Whether "Not running" appears in the tray before the service has finished starting on a slow PC is the finding.

## 7. Start sharing while the service is still starting

Do it during the boot of check 6: when the window offers Start sharing and `Get-Service SgcSnowflake` says StartPending (or Stopped, still waiting for its delay), press it.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Press Start sharing | Accepted (a "service already running" answer counts as done); "Starting up", "This can take a few minutes.", no button, for 30 s | design 11.1 (Did not stay on row); `SnowflakeServiceControl.ResultOf` (1056) | |
| Service still starting after 30 s | Still "Starting up" for up to 3 minutes while Windows says it is starting or running; never "Did not stay on" | `ProxyStatus.StartPatience` | |
| Service stopped after the press | "Did not stay on", "Start it again.", Start sharing, once Windows is asked again (every 30 s) | same | |
| In a test VM only: stop sharing, rename `sgc-snowflake.exe` away, open the window | "Snowflake is missing", "Put it back to share again.", Put back Snowflake; pressing it asks, Windows asks permission, and sharing starts if it was switched on (#81) | design 11.1 (Snowflake is missing row) | |
| In a test VM only: as above, and rename the copy of `sgc-snowflake.exe` in Puddle Jumper's own folder away too | "Snowflake is missing", "Its spare copy is gone too. Install again.", the install-again button and no Start; it opens the download page; after installing again, Put back Snowflake is offered | |
| In a test VM only: have the antivirus block the program (the EICAR test file is not the program, so record how it was blocked), press Start sharing | "Blocked by your antivirus", "Allow sgc-snowflake.exe, Puddle Jumper's sharing program, in your antivirus.", Open Windows Security, which opens it, and Check again beside it: after allowing the file, Check again brings back Start sharing (#82, #243); if this cannot be made to happen, record not known | design 11.1 (Blocked row) | |
| What the window says if you then end the service yourself (`sc stop`, administrator prompt) and Windows restarts it by its own recovery setting | Not known: record | none | |

## 8. Upgrade with the app open

Install one build, open Puddle Jumper and Settings, then install a newer build over it without closing them (a test build; `docs\packaging-puddle-jumper.md`, "What the virtual machine run showed", says only that an upgrade to a test 0.9.1 was done silently and by hand with the app open, and gives no steps).

| Step | Expected | Where from | Result |
|---|---|---|---|
| Look at the open Settings | Nothing yet: the look is made when the window opens and before each change | design 11.2; `SettingsWindow.xaml.cs` | |
| Press Save, or a Remove button | Nothing is changed; "Puddle Jumper was updated while it was open. Open the new version to make changes." is said, with one button "Open the new version"; the keyboard is on it unless you were typing in a box | design 11.2 | |
| Press it | The installed copy opens (from Program Files) and this one ends; if it cannot: "Puddle Jumper could not open the installed copy. Open it from the Start menu instead." | `ThisProgram.cs`, `RefusalFixes.cs` | |
| In the open main window press Start sharing | "Nothing was changed." and an offer to open the new version | `MainWindow.xaml.cs` `StopIfReplacedAsync` | |
| Press Start, Pause or Continue | Not stopped by the notice (they do not use this copy's helper) | design 11.2 | |

## 9. Sharing update, old to new

An old build with sharing set up, then a new build whose sharing program differs (a test build). The old build's program must be one listed in the new build's `SnowflakeOperations.EarlierExeSha256` (a build of an earlier commit of `main`) for the strip to say "newer"; any other program is "a different version" (#97). The "old build" must be one made after the move to the SGC Labs names: a build from before it set up the service, program and folder under an earlier name of the app, which newer builds do not see. If the VM has such a build, first remove sharing in it (Settings, "Remove sharing...") or uninstall it, and check that `Get-CimInstance Win32_Service | Where-Object { $_.PathName -match 'snowflake' -and $_.Name -ne 'SgcSnowflake' }` lists nothing (`SgcSnowflake` is the proxy of a build after #318); an in-place upgrade from it does not run the removal. Note the settings, the totals and the SHA-256 of `ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe` before the upgrade. Open the new Settings.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Install the new build over the old one, by hand and once with `/qn`; look at the hash and the service's process before opening the app | Both unchanged: an upgrade never updates the sharing program | `docs\packaging-puddle-jumper.md`, "An upgrade and the sharing program" | |
| Open Settings | Strip: "A newer version of Snowflake, the program that does the sharing, is ready. Anyone Puddle Jumper is helping moves to another volunteer's computer after a short pause." and one button "Update Snowflake…" | `SettingsWindow.xaml.cs` `SharingUpdateText` | |
| Main window | A card in the scrolling part, under the headline: "A newer Snowflake, the sharing program, is ready." and the buttons "Later" (only for an update that is ready) and "Update Snowflake…"; it is said as it appears, and the keyboard stays where it was | `MainWindow.xaml.cs` `ShowSharingUpdate`, `SharingUpdateLine` | |
| Press Update Snowflake | "Update Snowflake?", and on its line "Anyone being helped moves to another volunteer's computer after a short pause. If sharing was paused, it runs for up to 30 seconds first, then pauses again."; behind Learn more, that settings and totals are kept, that afterwards only this Windows account can see how sharing is going, and that Windows asks next; buttons "Update Snowflake" and "Not now" | `ConfirmWords.UpdateSharing` | |
| Allow it | Progress window; sharing stops and starts; the strip goes and "Sharing is up to date." shows above the footer; totals and settings the same; the hash is the installed copy's (`C:\Program Files\PuddleJumper\current\snowflake\sgc-snowflake.exe`) | design 11.2 | |
| An older build installed over the new one, after Update Snowflake (#97) | Strip: "Snowflake is a different version. Anyone Puddle Jumper is helping moves to another volunteer's computer after a short pause." and one button "Replace Snowflake…", never "newer"; its question is "Replace Snowflake?" and says the version that comes back may be older; allowing it ends with "Snowflake is the version Puddle Jumper came with." | `SharingDifferentText`, `ConfirmWords.ReplaceSharing`, `SharingPutBack` | |
| If an update was cut short (hard to do by hand: only if the VM run left one) | Strip says "Sharing cannot start: Snowflake's update was cut short. Update Snowflake finishes it." with the same button | `SharingRepairText`; design 11.2 | |

## 10. Windows in another language

The app no longer reads any label `sc` prints (#58), because Windows translates them. A service's state, process, start type and command line come from Windows' service functions as numbers (`WindowsServiceQuery` in `ServiceQuery.cs`), and the service's own SID is worked out from its name (`ServiceIdentity`), as Windows does it: checked against `sc showsid` for Spooler, EventLog, TrustedInstaller and SgcSnowflake on an English Windows, and pinned in `ServiceQueryTests`. What the app still takes from `sc` is its exit code, the failure number on its `[SC]` lines (`ScResult`, #291) and the permissions `sc sdshow` prints as SDDL. None of this has been run on a Windows in another language: the steps below are what is left to see.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Set the display language to a non-English one, sign out and in; set up | Set up finishes as it does in English; the folder `ProgramData\SGC Labs\Snowflake` gives the service's own SID read and execute (in a prompt: `icacls "C:\ProgramData\SGC Labs\Snowflake"` shows `NT SERVICE\SgcSnowflake` with read and execute; the part before the backslash may be translated) | `SnowflakeSetup.cs`; `ServiceIdentity` | |
| Stop the service (`sc stop SgcSnowflake` as administrator), open the window in the first 3 minutes after Puddle Jumper starts | "Not running" with Start sharing at once, as in English | `SnowflakeServiceControl.ProbeAsync`; `ProxyStatus` | |
| Pause, Continue, a settings change that switches sharing off and on, Update Snowflake, Remove sharing | Each does what it does in English; record any message that differs. No `sc` command is judged by its words: changes are judged by the exit code and the failure number (`ScResult.Ok`, `Said`), start and stop by the state Windows reports afterwards, and the app's Start, Pause and Continue by the exit code alone | `SnowflakeServiceControl.cs`; `SnowflakeService.cs`; `SnowflakeSettingsChange.cs`; `SnowflakeUpdate.cs`; `SnowflakeRemove.cs` | |
| With a non-English language set, in a prompt run `sc qc NoSuchService` | Record whether `[SC]` and the failure number (`1060:`) still appear as they do in English; `ScResult` relies on both | `lib\sgc-shared\src\Sgc.Core\ScExe.cs` | |

## 11. Tray menu and tooltip at 225%, dark

| Step | Expected | Where from | Result |
|---|---|---|---|
| Right-click the tray icon | Our own menu in the card surface, 12 px radius, dark; text grows with the size; entries: "Open Puddle Jumper", the state's one action (Start sharing or Pause sharing), "Settings" (not while Checking, nor before sharing first starts), "About Puddle Jumper", a line, "Close Puddle Jumper"; while sharing is on or starting, "Close Puddle Jumper (sharing stays on)" and "Pause sharing and close Puddle Jumper" (pauses sharing first, and stays open if the pause is refused) | design 11.7; `TrayModel`; commit `2d9f56a` | |
| With the tray menu already opened once, switch Windows from light to dark (Settings, Personalization, Colors, Choose your mode) and back, then right-click the tray icon | The menu is dark in dark and light in light, as the main window is, with no restart; in high contrast it wears Windows' colours | `ShellTrayIcon.RefreshLook` | |
| Right-click the tray icon about half a second after Puddle Jumper starts, then again after 5 seconds | The menu opens each time with the entries of the state (not only the tooltip); the first one, if still open when the first reading arrives, is not swapped under you and the next right-click has the state's entries | `ShellTrayIcon.SetMenu` (waits while open, applies at close or at the next right-click) | |
| With the tray menu open, switch Windows from light to dark (or the reverse) | The open menu stays open and takes the new colours without flicker or closing | `ShellTrayIcon.RefreshLook` | |
| Menu on a small or second screen | Fits and stays usable: not known, record | none | |
| Hover the icon | "Puddle Jumper - " and the headline, at most 127 characters; drawn by Windows, so whether it grows: not known | `TrayModel.Fit`; design 11.7 | |
| Narrator on the icon | Named by the current tooltip only, not two joined: seen in a VM's accessibility tree, Narrator not run | design 11.7 | |
| Close the window | Windows notification "Still here, by the clock or under the arrow beside it: right-click it to close, and sharing carries on."; how Windows draws it at 225%: not known | `PjShell.cs` | |

## 12. A newer version on GitHub

On a PC or VM with internet, an installed build whose version is lower than the newest release on the Releases page (pre-releases count). The tests give the feed to the code; only this shows GitHub's real feed being read.

| Step | Expected | Where from | Result |
|---|---|---|---|
| Open About and press Check for a newer version | "Checking…" under the button, then the button becomes "Get newer version 0.9.x" (the newest version), right under this copy's version; the keyboard stays on it and Narrator says its name | `AboutWindow.xaml.cs`; design 11.5 | |
| Press Get newer version 0.9.x | The browser opens https://github.com/sgc-labs/PuddleJumper/releases | `RefusalFixes.DownloadPage` | |
| Main window, after the press above | A card: the same line and the same button | `MainWindow.xaml.cs` `ShowRelease`; design 11.1 | |
| The same on a build of the newest version | "This is the newest version." | design 11.5 | |
| Install a version that added something over 0.9.1, then open the main window | The footer says "Updated to 0.9.x." with What's new and Hide, on one row with its button; nothing scrolls that did not before; a screen reader says the line once | `VersionSeen`; design 11.1 | |
| Press What's new | The note goes and the time is back; About opens with its What's new open, scrolled into view, the keyboard on its header; All changes opens the changelog in the browser | `MainWindow.OnChangedOpen`; design 11.5 | |
| Close and open the app again | No note; `VersionSeen` in `HKCU\Software\SGC Labs\Puddle Jumper` names the running version | `VersionSeen` | |
| A first install on a clean account, then open the window | No note; `VersionSeen` is written | decisions 22 Dec 2026 | |
| With the network off, press the button | "Could not check. Try again later."; nothing else is said | design 11.5 | |
| Settings: switch Check for new versions off and press Save, then look at `HKCU\Software\SGC Labs\Puddle Jumper` | `CheckForNewVersions` = 0; switched on and saved again, the value is gone | `ReleaseChoice`; design 11.2 | |
| Setup, a first install: look at the page, then open **Options** | Nothing about choices on the page until then; **Check for new versions** and **Open Puddle Jumper when I sign in to Windows** ticked, **Add a desktop shortcut** not; **Privacy policy** opens `PRIVACY.md` in the browser | design 11.10 | |
| Same install, with the first two unticked and the shortcut ticked | `CheckForNewVersions` = 0 and `StartAtSignIn` = 0 in the signed-in person's registry, no Run value, one shortcut on the desktop; Settings shows both off, and sign-in start stays off after the first Start sharing | sgc-shared `SetupChoice`; `SignInStart.cs`; `Package.wxs` | |
| A first install with everything left as it is | `StartAtSignIn` = 1 and a Run value naming the installed app; no desktop shortcut | `SignInStart.cs` | |
| Setup over an install with both choices off and a desktop shortcut: update, then repair | No **Options** either time; the values and the shortcut stay | design 11.10; `Package.wxs` | |
| Remove the app while the desktop shortcut is there | The shortcut is gone | `Package.wxs` | |
| Remove the app with both choices off, signed in as the person who chose | `HKCU\Software\SGC Labs\Puddle Jumper` is gone, and `HKCU\Software\SGC Labs` when nothing else is in it | `SnowflakeOperations.UninstallRemoval`; sgc-shared `PersonalValues` | |
| The setup file with `/quiet`, over an install with the choices off and on a clean PC | The values are as they were (absent on a clean PC); no Run value and no desktop shortcut are added | design 11.10 | |
| A standard user's setup, approved with an administrator's password, both choices unticked | The values are in the standard user's registry, none in the administrator's | design 11.10 | |
| Leave the app running with the window closed until the first timed check (5 minutes to 6 hours after it starts) | One tray notification: "Puddle Jumper 0.9.x is out: open Puddle Jumper to get it." | `App.xaml.cs` `TrayNewer`; `ReleaseWatch` | |
