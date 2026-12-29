# Manual checks for Puddle Jumper

What only a real PC can show: a screen reader, a second monitor, a slow start, another language of Windows. Run 1 to 12 on the installed copy. A virtual machine is fine for all but 5.

Write down what you saw. When something is wrong, record the exact words on screen or spoken, the time, and a picture. "Record" means nobody knows yet what happens. Section 13 is the install and removal checks of a release.

## 1. Narrator: Settings

Start Narrator (Win+Ctrl+Enter), open Puddle Jumper, press Settings.

| Step | Expected |
|---|---|
| Open Settings | The keyboard is on the "Limit people at once" switch |
| Press Space, then Tab | It toggles, and the box beside it is on or off to match. Tab skips a box whose switch is off |
| Listen to a switch, a box and an (i) | The switch: "Limit people at once". The box: "Limit people at once, how many". The (i): "About limiting people at once". Record the role and state words |
| Press Space on an (i) | Its note opens, and it is said as expanded |
| Switch on "Limit data each month" and "Spread it across the month" | The line that appears under it is said once |
| Type 0 in people | "Type a number from 1 to 200." is said and shown under the box. Save is off |
| Change a number, then press Esc | "Close without saving?" opens. Go back returns with the change still there |

## 2. Narrator: the first start

On a Windows account that has never started or stopped sharing (`StartedSharing` in `HKCU\Software\SGC Labs\Puddle Jumper`).

| Step | Expected |
|---|---|
| Open the main window | "Ready to start" and who will connect are said. Record the order |
| Open Learn more | Its state is said, then the rest is read |
| Press Start sharing | Nothing asks first, unless Tor is found on this PC. With the shield on it, the button's hint is "Windows asks for your permission." |
| Press Stop sharing | Its hint is "Nobody can connect until it starts again." Then "Stopped" and its line are said once |

## 3. Narrator: About

| Step | Expected |
|---|---|
| Open About | The keyboard is on Close. Enter or Esc closes it |
| Tab round | Every button is named by its label |
| Open "Is it safe for me?" | Seven answers, each heard whole with its question first. "Open the legal FAQ" follows the one about the law. Close stays on the screen |
| The logo | Heard once |

## 4. Text size and colours

Windows Settings > Accessibility > Text size, at 225%, 150% and 100%, each in light, dark and one contrast theme. A 1366 x 768 screen is the tightest.

| Step | Expected |
|---|---|
| Change the size with a window open | The window and the tray menu grow without a restart |
| Main window | Today's figure is in view, and Settings and About in the bar at the bottom can be reached |
| Settings, with every note open and a wrong number typed | Nothing is cut off, and the choices still have room to scroll |
| About with both parts open; the main window with Learn more open; a question | The buttons stay on the screen |
| A very long figure | It shrinks, then is cut with an ellipsis. The tooltip shows it whole, by pointer and by keyboard |
| Switch light to dark, and a contrast theme on and off, with windows open | Every window follows without a restart, the title bar too. In a contrast theme the states differ by shape and word, and quiet buttons have an edge |
| Windows' own boxes (the permission question, the save box, a notification) | Not ours. Record whether they grow |

## 5. A second monitor

Two screens at different scaling, the second one shorter if you can.

| Step | Expected |
|---|---|
| Drag each window to the second screen | It is sharp there, and nothing resizes under the hand. Record any flicker |
| A window taller than the second screen | It is held to that screen with its footer in view, and grows again when dragged back |
| Minimise, change the display scale or move the taskbar, restore | It fits its screen |

## 6. Windows has just started

With sharing on and "Open Puddle Jumper when I sign in to Windows" on, restart, sign in, and note the times.

| Time after Puddle Jumper started | Tray | Window, if you open it |
|---|---|---|
| First seconds | "Checking" on the card and no badge. The menu has no Start sharing and no Settings. The icon's own name is "Puddle Jumper - Checking", on Windows 11 "Puddle Jumper" alone | "Checking…" |
| Until 3 minutes | Still "Checking" | "Starting soon", or "Sharing is not ready yet" after 15 seconds |
| Sharing answers | The state's headline within 30 seconds | Within 5 seconds |
| After 3 minutes with no answer | "Not running" and Start sharing | "Not running" |

Record when `Get-Service SgcSnowflake` first says Running. It was about two minutes in a virtual machine. The finding is a tray that says "Not running" before sharing has had its chance to start.

## 7. Start sharing, and what can go wrong

Use a test machine.

| Step | Expected |
|---|---|
| Press Start sharing while Windows is still starting sharing | "Starting up" for up to 3 minutes, and never "Did not stay on" while it is starting |
| Stop the service after the press | "Did not stay on" within 30 seconds, with Start sharing |
| Stop sharing, rename `sgc-snowflake.exe` away, open the window | "Snowflake is missing". Start sharing, with the shield, puts it back and starts it |
| Rename Puddle Jumper's own copy away too | "Install Puddle Jumper again." and Open the download page |
| Have an antivirus block the program, then press Start sharing | "Blocked by your antivirus", with Open Windows Security and Check again. After allowing the file, Check again brings Start sharing back. Record how it was blocked |
| End the program as an administrator, and let Windows restart it | Record what the window says |

## 8. An update while the app is open

Open Puddle Jumper and Settings, then replace the installed copy with a newer build while they stay open. Setup closes the app, so record how you kept it open.

| Step | Expected |
|---|---|
| Press Save in the open Settings | Nothing is saved. The window says that a newer Puddle Jumper is installed, with one button |
| Press Open the new version | The installed copy opens and this one ends |
| Press Start sharing when it has the shield | Nothing is changed, and the new version is offered |
| Press Stop sharing, or Start sharing without the shield | It works as always |

Then the note after an update. `VersionSeen` is in `HKCU\Software\SGC Labs\Puddle Jumper`.

| Step | Expected |
|---|---|
| Set `VersionSeen` to 0.9.1, install a version that added something, and open the window | "Updated to 0.9.x." with What's new and Hide, in the strip under the title bar. Nothing new scrolls. A screen reader says it once |
| Press What's new | The strip is gone. About opens with its What's new open and in view, the keyboard on its header. All changes opens the changelog |
| Close and open the app again | No note. `VersionSeen` names the running version |
| The same with a version that added nothing | The note has Hide only |
| Install on a clean account, and open the window | No note. `VersionSeen` is written |
| Remove it and install the same version again, also with `/quiet` | No note |

## 9. Sharing through an update

Note the settings, the totals and the SHA-256 of `ProgramData\SGC Labs\Snowflake\sgc-snowflake.exe`, then install a build whose sharing program differs. Not run yet.

| Step | Expected |
|---|---|
| With sharing on, by hand and once with `/quiet` | The program is the installed copy's, sharing is on, settings and totals are the same |
| With sharing paused in 0.9.1 | "Stopped", and still after a restart |
| With the service's folder made unusable during the install | The install succeeds. Start sharing, with the shield, puts sharing right |
| Repair the new build | Sharing is not touched |
| With `snowflake.conf` damaged, and the PC switched off while the update repairs it; then start the PC | Sharing waits. Settings asks for the data limit |

An old build must be from after the move to the SGC Labs names. One from before it used another service name, which newer builds do not see: uninstall it first.

## 10. Windows in another language

The app reads numbers from Windows and none of its translated words (#58). It has not been run on a Windows in another language.

| Step | Expected |
|---|---|
| Change the display language, sign out and in, install | Sharing is ready and stopped, as in English |
| `icacls "C:\ProgramData\SGC Labs\Snowflake"` | The service's own account has read and execute |
| Start, stop, change a setting, update, remove | Each does what it does in English. Record any message that differs |
| `sc qc NoSuchService` in a prompt | Record whether `[SC]` and `1060:` are still there: `ScResult` relies on both |

## 11. The tray menu, at 225% and in dark

| Step | Expected |
|---|---|
| Right-click the icon | Our own menu, dark, grown with the text. Record how it fits a small or second screen |
| Switch Windows between light and dark, with the menu open and with it closed | The menu follows, and an open one stays open |
| Right-click half a second after Puddle Jumper starts, and again after 5 seconds | It opens each time. An open menu does not change under you |
| Hover the icon | The card: Puddle Jumper, the headline and, where they are known, today's figures. The icon's own name is "Puddle Jumper - " and the headline, on Windows 11 "Puddle Jumper" alone. With Narrator, the current words only and not two joined |
| Close the window | One notification says that Puddle Jumper is still there and where its icon is. A click on it opens the window |

## 12. A newer version on GitHub

On an installed build older than the newest release, with internet. Only this shows GitHub's real list being read.

| Step | Expected |
|---|---|
| About, Check for a newer version | The button becomes "Update to 0.9.x", and the keyboard stays on it. A press starts the download, whose progress is under the button with Cancel. About stays open, and the keyboard goes to Close |
| Main window, after that | A line with the same version and its size |
| Update, with the window in front | The download shows its progress, then Windows asks for permission. After Yes the new version opens and says it was updated |
| Update, then No to Windows | The line offers Update again, and `AppData\Local\SGC Labs\Puddle Jumper\Updates` has no setup file |
| Update, then another window in front | The line says it is ready to install. Nothing asks for permission before Install is pressed |
| Update, then close the window before the download ends | One notification that it is ready. The window has Install |
| The same on the newest build | "This is the newest version." |
| The same with the network off | "Could not check. Try again later.", with Open the download page |
| Leave the app running with its window closed, for up to 6 hours | One notification about the newer version |
| Settings: Check for new versions off, then Save | `CheckForNewVersions` = 0 in the registry. On again: the value is gone |

**Setup's options**, in the signed-in person's registry (`HKCU\Software\SGC Labs\Puddle Jumper`):

| Step | Expected |
|---|---|
| A first install, Options opened | Two boxes ticked, the desktop shortcut not. Privacy policy opens in the browser |
| Untick the first two, tick the shortcut | `CheckForNewVersions` = 0, `StartAtSignIn` = 0, no Run value, one shortcut. The first Start sharing does not turn sign-in start on |
| Leave everything as it is | `StartAtSignIn` = 1 and a Run value naming the installed app |
| Update, then repair | No Options, and every choice is kept |
| A standard account's setup, approved with an administrator's password | The choices are in the standard account's registry |
| `/quiet`, on a clean PC and over an install | No choice is added or changed |
| Remove the app, signed in as the person who chose | The shortcut and the registry values are gone |

## 13. The setup program, before each release

In the virtual machines, on Windows 10 and Windows 11, recorded as the lifecycle record.

**Install**
- By the window, and with `/quiet /norestart` as the system. Look at the Start menu entry, the entry in Windows' list of apps, and `icacls` on the install folder and each folder above it.
- As an administrator, and as a standard account: who is asked what.
- An older setup program over a newer one: refused.
- Windows 10 without its updates: refused. With them: the app starts.
- Without .NET Framework 4.8: Windows' own message, with No as the default, and Yes opening Microsoft's page. Quietly: exit code 1654 and nothing changed. Seen on Windows 10 1607 on 13 Dec 2026. The install after the 4.8 update is still to run.
- winget's silent install and removal.

**Getting sharing ready (#278)**
- After a first install by the window, and one quietly as the system: the service, its rules, the folder, the home network rule and the event log source are there. Sharing is stopped, and still is after a restart. Nothing connects to the internet before someone presses **Start sharing**.
- Who is named to see the numbers after each, and after a standard account typed an administrator's password.
- When the helper cannot do it, and with rollback turned off by policy: the install succeeds, and the **Start sharing** button puts it right.
- Start and stop from a second account and a standard one, with no permission question.

**Update and repair**
- From 0.9.1, and between two builds, with the app open, once with sharing on and once stopped: the sharing program is the new one, sharing is as it was, settings and totals are kept.
- The same with sharing that another app set up: left as it is.
- Over the 0.8.0 beta, with it open: replaced, sharing kept, one entry in Windows' list, no restart asked.
- A repair, by the window and quietly: sharing is not touched.
- Cancel in the middle: what the window says, and whether the app opens again.
- With a second copy open in another person's session. In every run the old process is gone, the exit code is 0 and not 3010, and the MSI's log has no files-in-use or restart lines.

**Remove**
- From Windows' list of apps, from Settings in the app, and quietly. Nothing of Puddle Jumper's is left but `windows.json` after a quiet removal.
- A "no" to Windows' permission question.
- While sharing is really helping people.
