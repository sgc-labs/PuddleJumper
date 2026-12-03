# Puddle Jumper

> **Early development. Not released.**

Puddle Jumper lets you help people in countries that block the open internet: while it is running, they can connect to
the Tor network through your PC. It uses Tor's Snowflake technology, and is not made by the Tor Project. It is a small
Windows app for people who want to help without running a Tor relay, opening router ports or keeping a browser tab open.

## What it does today

- Says in one sentence what Puddle Jumper is doing ("Puddle Jumper is helping 3 people right now."), and when something is
  wrong, what to press.
- Shows how many connections have finished, and separately how much traffic Puddle Jumper has passed through, today and
  since the current period began. The traffic is everything it passed on, connections that are still open
  included, so it is not the traffic of the finished ones. "People helped right now" is the number of connections open
  at that moment, which is all it can see: it cannot tell one person from another.
- Has one button that fixes or changes something: **Start sharing** when it is not running, **Pause sharing** while it
  runs, **Continue sharing** after you paused it, **Switch sharing on** when its settings say it is off (Windows asks for
  your permission first). Pausing disconnects anyone being helped now; continuing can take a few minutes to start (it
  waits at least 3 minutes after it stopped); and a pause does not last through a restart of Windows, which starts
  sharing again (read from the host's code; not tried on a real restart). Nothing asks you to open Windows' service list.
- Lives in the tray: a small dot on the icon shows whether it is working, paused, or has a problem, and the tooltip says
  the same in words. Closing the window hides it; **Close Puddle Jumper** in the tray menu ends the app. Sharing runs as
  its own Windows service and carries on by itself. The tray menu also has **Settings** (once Puddle Jumper is set up),
  **About Puddle Jumper** and **Start when I sign in to Windows**, which is off until you tick it; it then starts quietly
  in the tray, with no window (it writes one value in your own Run key, nothing for the whole PC).
- Draws its tray icon by hand for each size Windows asks for (16, 20, 24 and 32 pixels, which is 100%, 125%, 150% and
  200% display scaling), so the edges stay sharp. It has its own versions for a light taskbar and for high contrast, and
  changes to them while it runs when you switch the theme or high contrast.
- Sets itself up with one **Set up** button, and removes itself again from **Settings**: **Remove Puddle Jumper...** (in the
  installed copy: it stops sharing, removes its files and settings, then removes the app) or **Remove sharing but keep the
  app...**. Before it sets up, a window says what Puddle Jumper is and shares and with whom (the next section), the choices it
  starts with (10 people at once, no monthly limit, no speed limit, paused while on battery), that it starts by itself a
  short while after Windows starts and how to stop it; you choose **Set up** or **Cancel**, and Windows then asks for your
  permission. The app itself never runs as an administrator. Removing asks first too, and says that its files and totals are
  deleted, that anyone being helped is disconnected, and that sharing the Midway app set up is the same one and goes with it
  (they share one name, folder and marker).
- Has a **Settings** window: how many people can use it at once, a monthly data limit (sent and received together; 1 GB
  is 1,000,000,000 bytes) with the day the month starts and, if you tick it, **Spread it across the month** (it then also
  stops for the rest of the day once it has used a thirtieth of the monthly amount, shows what that comes to, and starts
  again at midnight; the monthly limit still holds, and it is off unless you tick it, #204), a speed limit (a Windows rule for the proxy's own program; a
  megabit a second is a million bits a second; whether the rule holds everything the proxy sends has not been
  measured, #125), pausing while the PC runs on battery, and **Keep logs to help fix problems** (below, and in "What is
  kept on this PC"). The day the month starts is checked only while the monthly limit is on.
- Has one switch for the logs, **Keep logs to help fix problems** in **Settings**, on by default (#202). It turns off
  three things together: the proxy's log, the proxy's crash log and the helper's support log. With it off, the proxy
  still helps people, its totals still add up and your limits still work; what you lose is a record to look at if
  something goes wrong, and **Save a support report** in About has nothing new to say (it says that logs are turned off
  when there is nothing to report). Turning it off is saved the way every other setting is, so Windows asks for your
  permission once, and turning it off offers to delete what is kept (**Delete them** or **Keep what is there**).
  **Delete the logs kept so far** is also a button of its own, which is on only while the box is unticked (logs that
  are still being written are not deleted from under the proxy); it saves any other change in the window with it, and
  Windows asks for your permission, once. What it deletes is the proxy's log files (`snowflake.log`, `snowflake.log.1`,
  `crash.log`, `crash.log.1` and a leftover temporary file of the crash log's cleaning) and the helper's `support.log`,
  and nothing else: not the totals, not the settings. If a log cannot be deleted (it is open somewhere), the run says
  it could not finish and puts the settings back as they were; press the same button again. Not checked: a proxy
  installed by an earlier build of the host does not know the switch and refuses the file that holds it, so the change
  is put back (the proxy has to be removed and set up again with this version); this has not been tried on a real
  PC with an installed proxy.
- Says in **Settings**, under **Countries**, whether **country counts** are on. The proxy can count the people it helps by
  country, but only when it has Tor's list of countries. The window says "Country counts are on" or "Country counts are
  off" and why, and shows one button only when a button can help: **Add the list of countries**, or **Update the list of
  countries** when a newer one is ready. A copy of Puddle Jumper that was built without the lists (as a development build
  is) leaves counts off and says so; that is not shown as a problem. If the proxy is running, pressing the button stops it
  for a moment and starts it again, so anyone using it at that moment is disconnected (the window says so first, and Windows
  asks for your permission). Puddle Jumper does not show the counts itself yet (Settings says so while counts are on): the
  proxy keeps them on its own status page on this PC. Its dates are written in your PC's language, as the totals are.
- Has an **About** window with the version, what sharing means, the licence, the source and the notices for other
  software. Its picture moves slowly (snow falls behind the gate, and every 12 seconds the craft glides off and the next
  one comes through). It stops when the window is hidden or
  minimised, and stays still when Windows' animation effects are off, over Remote Desktop, or without hardware drawing.
- Follows Windows' light and dark colours, using Windows' own theme.
- Works from the keyboard alone: Tab goes top to bottom, Enter does the main button and Esc closes a window that has a
  Cancel or Close button. Every control has a name and a short help sentence for screen readers, a problem with a
  number in Settings is announced and the box it is about gets the keyboard, and the state of the proxy is also shown
  by the shape of its dot, never by colour alone. In Windows' high contrast the text is not dimmed and the dot uses the
  text colour. Settings and About scroll, with their buttons kept in view, when the screen is too small for them.
  Checked by automated tests (names, tab order, key handling, pictures of each window at 100% to 200% scaling in light
  and dark, and the shapes and colours of the dot).
- Follows Windows' **Settings > Accessibility > Text size** (100% to 225%; it only reads the setting, never changes it).
  Every window's text, the number boxes in Settings, the state mark and the tray menu grow with it, and the windows grow
  too, by half as much, never past the screen (what does not fit scrolls, with the buttons kept in view). It follows a
  change while the app runs. The main window's **Settings** and action buttons go on a line below **Updated** and **About**
  when a longer label or bigger text leaves no room, and a button's words wrap instead of running off the window.
  Not covered: Windows' own confirmation boxes (Remove, and the settings warnings) and the notification Windows shows
  from the tray; they are Windows' to draw, this app does not change their text size, and whether Windows does was not
  checked.
- Declares per-monitor DPI awareness (version 2) in the program's manifest, so a window moved to a screen at another
  scaling is drawn at that screen's scale, not stretched.
- **Checked on this PC, 2 December 2026** (a 150% display, no screen reader running): the built program is per-monitor
  aware at 144 dpi; each window was drawn at 150% and at Windows' real high contrast (switched on for a few seconds and
  switched off again), and the tray icons and menu with it; each window's UI Automation tree was read the way a screen
  reader reads it (names, roles, help, live regions, order). In high contrast the paused ring in the tray icon was a thin
  grey line at 16 and 20 pixels, and is now a solid line of the text colour.
  **Not checked:** a real screen reader (Narrator, NVDA and JAWS were not run), the Text size setting changed with
  Windows' own slider while the app runs (the following is tested with a stand-in for the setting and with a scratch
  registry key), a display at 200%, and moving a window between two screens of different scaling.
- Runs one copy at a time. Starting a second shows the first one's window.

## How it works

For developers: from here on, "the proxy" means the Snowflake program Puddle Jumper runs. The app's own windows, tray and
installer text never call it that.

The proxy is the Tor Project's Snowflake proxy library, run as a Windows service with its own low-privilege identity by
the host program in `snowflake\host`. Puddle Jumper itself is never run as an
administrator. It:

- reads the proxy's status page, which listens on `127.0.0.1` (this PC only),
- asks Windows to start, pause or continue the service, using the rights the setup gives the person, and
- for setting up, changing settings and removing, starts a small helper program that Windows asks your permission for. It
  does only four jobs, one at a time: the proxy's own set-up, settings (switching it on is one), removal and country
  lists (Settings has a button for each), and nothing else can ask it to do more.

### The list of countries

The two lists the proxy uses to tell which country an address is in (Tor's `geoip` and `geoip6`) are not downloaded. A build
that carries them has them inside its install, in the `snowflake` folder beside the proxy's program, and uses them only when
they are exactly the pair that build was made with (a checksum of each is compiled in). Setup puts them in the proxy's
folder and names them in its settings. If a Tor relay on the same PC already has its own, those are tried first, and only
when only administrators can change them. The data is the IPFire Project's Location database, converted by the Tor Project,
under CC BY-SA 4.0, shipped unchanged; a copy that carries it also carries its credit in `THIRD-PARTY-NOTICES.md`
(a test fails otherwise). How a pair is put in the repository is in `docs\geoip-lists.md`.

## Good to know

- **What is kept on this PC.** Puddle Jumper itself keeps nothing: the only thing it writes is one value in your own Run key,
  and only if you tick Start when I sign in, plus the file you choose to save with Save a support report. The proxy keeps
  its totals (`data\state.json`), its log (`data\snowflake.log` and `snowflake.log.1`, at most 1 MB each, with addresses
  replaced by `[scrubbed]`) and a crash log (`data\crash.log` and `crash.log.1`, scrubbed each time the proxy starts), all in
  `%ProgramData%\Midway\Snowflake`. The helper that does the things Windows asks your permission for keeps a short support
  log, `support\support.log` in its own folder (at most 32 KB): fixed words and numbers only (which step, how it went, and when
  to the minute, UTC), never a path, a name or an address. Removing the proxy in Settings deletes the proxy's folder, those
  files with it.
  **To turn the logs off,** untick **Keep logs to help fix problems** in Settings (#202; the Midway widget has its own
  "Keep history and logs" switch, #163). One switch covers the proxy's log, its crash log and the helper's support log; the
  proxy's totals are not a log and are kept either way, because they are what the monthly limit counts from. How it works,
  so the claims can be checked: the app writes `KeepLogs=0` in the proxy's settings file (`snowflake.conf`, which only
  administrators can change, so Windows asks once), asks the running proxy to read it again, and the proxy closes its log file
  and stops its crash output at once, with no restart; it writes nothing to either until the switch is turned on again. It
  also does not clean the crash log's old addresses any more while off (a crash log left from before is yours to delete,
  with the button). The app then starts the helper with the two extra words `--support-log off` (it reads the switch from
  that same settings file each time, or from the run that is changing it), and a helper told so opens no support log: it
  does not make, read or write the file, not even for a refusal. A copy of the app that is not set up yet has no settings
  file and keeps the support log: nothing has been chosen. A settings file that is there but cannot be read counts as off
  for the support log, so nothing is written on a guess. A proxy that is stopped when the switch is saved takes it when it
  starts. When the proxy is running with logs off and you look at its status page, nothing about it changes: the status page
  does not come from the log files. The Midway widget's view of the proxy's log reads `snowflake.log`, so with logs off
  it shows only what was in the file before (nothing, once it is deleted).
- **If Puddle Jumper itself hits an unexpected error** (a bug in one of its timers, say), it carries on rather than ending and
  taking the tray icon with it, and says so once an hour at most in a tray notification ("Puddle Jumper hit a problem and
  carried on..."). It keeps only a count while it runs and writes nothing about the error to any file or message: the
  support log is written only by the elevated helper, in a folder only administrators can change, so the app has no place of
  its own to write one. An error that ends the whole .NET process (one on a background thread that is not a task) is not
  caught: .NET does not allow a program to carry on after one (issue #207).
- People you help can see this PC's network address. So can the Tor Project's servers Puddle Jumper talks to (the one that
  gives it work and checks your network, and the Snowflake server), and two servers, one run
  by Google and one by BlackBerry, that help it find that address. What the people send passes through this PC to the Tor
  Project's Snowflake server and nowhere else; it is other people's data, and Puddle Jumper does not show it to you. (The
  address facts are from the proxy library's own help and its built-in server list; the Tor Project's own web pages were
  not read.) The same words are in About and in the window shown before Set up.
- A Tor bridge on the same PC would make that more of a concern (a bridge works best when its address stays hidden), so
  the setup warns you if one is set up on this PC, running or not, and recommends not to; you can still go ahead. The check
  is made when you press Set up: a bridge added later is not noticed.
- **The Snowflake browser extension** (the Tor Project's add-on for Firefox and Chrome) is another way to run a Snowflake
  proxy, from inside a browser. Puddle Jumper does not check whether you have it. We have not found anything from the
  Tor Project that says the two clash, or that says they are fine together, and we have not tried them side by side,
  so we cannot promise either. What we can say: the Tor Project's own description says a Snowflake proxy needs no manual
  port forwarding, and this proxy picks the ports it uses for the people it helps by itself. Its only fixed port is its
  status page, which listens on `127.0.0.1` (this PC only). Each one offers your internet connection on its own, so the
  limits in Puddle Jumper (people at once, data, speed) cover only this proxy, not the extension. If you use the
  extension and want to try this app, you may want to turn the extension off first.

## Licence

GPL-3.0-or-later, as the rest of this repository. It uses H.NotifyIcon.Wpf (MIT) for the tray icon and the Tor Project's
Snowflake proxy library (BSD-3-Clause) inside the host; their notices are in `THIRD-PARTY-NOTICES.md`.
