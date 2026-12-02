# Puddle Jumper

> **Early development. Not released, and not yet installable.** "Puddle Jumper" is a working name (see issue #173).

Puddle Jumper is a small Windows app for people who want to help others get past internet censorship without running a
Tor relay, opening router ports or keeping a browser tab open. It looks after a **Snowflake proxy**: a small program that
lets a person in a country that blocks Tor connect through your PC for a while, then move on.

## What it does today

- Says in one sentence what the proxy is doing, and when something is wrong, what to press.
- Shows how many connections have finished and how much traffic they carried, today and since the current period began.
- Has one button that fixes or changes something: **Start** when the proxy is not running, **Pause** while it runs,
  **Continue** after you paused it. Nothing asks you to open Windows' service list.
- Lives in the tray: a small dot on the icon shows whether it is working, paused, or has a problem, and the tooltip says
  the same in words. Closing the window hides it; **Close Puddle Jumper** in the tray menu ends the app. The proxy runs as
  its own Windows service and carries on by itself. The tray menu also has **Settings** (once the proxy is set up),
  **About Puddle Jumper** and **Start when I sign in to Windows**, which is off until you tick it; it then starts quietly
  in the tray, with no window (it writes one value in your own Run key, nothing for the whole PC).
- Draws its tray icon by hand for each size Windows asks for (16, 20, 24 and 32 pixels, which is 100%, 125%, 150% and
  200% display scaling), so the edges stay sharp. It has its own versions for a light taskbar and for high contrast, and
  changes to them while it runs when you switch the theme or high contrast.
- Sets the proxy up for you with one **Set up** button, and removes it again from **Settings**. Windows asks for your
  permission first; the app itself never runs as an administrator.
- Has a **Settings** window: how many people can use it at once, a monthly data limit, a speed limit, and pausing while
  the PC runs on battery.
- Says in **Settings**, under **Countries**, whether **country counts** are on. The proxy can count the people it helps by
  country, but only when it has Tor's list of countries. The window says "Country counts are on" or "Country counts are
  off" and why, and shows one button only when a button can help: **Add the list of countries**, or **Update the list of
  countries** when a newer one is ready. A copy of Puddle Jumper that was built without the lists (as a development build
  is) leaves counts off and says so; that is not shown as a problem. If the proxy is running, pressing the button stops it
  for a moment and starts it again, so anyone using it at that moment is disconnected (the window says so first, and Windows
  asks for your permission). Puddle Jumper does not show the counts itself yet: the proxy keeps them on its own status page
  on this PC.
- Has an **About** window with the version, what sharing means, the licence, the source and the notices for other
  software. Its picture moves slowly (a few stars drifting behind the mark). It stops when the window is hidden or
  minimised, and stays still when Windows' animation effects are off, over Remote Desktop, or without hardware drawing.
- Follows Windows' light and dark colours, using Windows' own theme.
- Works from the keyboard alone: Tab goes top to bottom, Enter does the main button and Esc closes a window that has a
  Cancel or Close button. Every control has a name and a short help sentence for screen readers, a problem with a
  number in Settings is announced and the box it is about gets the keyboard, and the state of the proxy is also shown
  by the shape of its dot, never by colour alone. In Windows' high contrast the text is not dimmed and the dot uses the
  text colour. Settings and About scroll, with their buttons kept in view, when the screen is too small for them.
  Checked by automated tests (names, tab order, key handling, pictures of each window at 100% to 200% scaling in light
  and dark, and the shapes and colours of the dot). Not checked: a real screen reader, a real switch to high contrast,
  a real display at 150% or 200%, and Windows' "Text size" setting, which is not followed yet.
- Runs one copy at a time. Starting a second shows the first one's window.

## How it works

The proxy is the Tor Project's Snowflake proxy library, run as a Windows service with its own low-privilege identity by
the host program in `snowflake\host`. Puddle Jumper itself is never run as an
administrator. It:

- reads the proxy's status page, which listens on `127.0.0.1` (this PC only),
- asks Windows to start, pause or continue the service, using the rights the setup gives the person, and
- for setting up, changing settings and removing, starts a small helper program that Windows asks your permission for. It
  does only those three things, and nothing else can ask it to do more.

### The list of countries

The two lists the proxy uses to tell which country an address is in (Tor's `geoip` and `geoip6`) are not downloaded. A build
that carries them has them inside its install, in the `snowflake` folder beside the proxy's program, and uses them only when
they are exactly the pair that build was made with (a checksum of each is compiled in). Setup puts them in the proxy's
folder and names them in its settings. If a Tor relay on the same PC already has its own, those are tried first, and only
when only administrators can change them. The data is the IPFire Project's Location database, converted by the Tor Project,
under CC BY-SA 4.0, shipped unchanged; a copy that carries it also carries its credit in `THIRD-PARTY-NOTICES.md`
(a test fails otherwise). How a pair is put in the repository is in `docs\geoip-lists.md`.

## Good to know

- People you help can see this PC's network address, as with any Snowflake proxy. A Tor bridge on the same PC would make
  that more of a concern (a bridge works best when its address stays hidden), so the setup warns you and recommends
  not to; you can still go ahead, for example to try the app.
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
