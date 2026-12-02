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
  its own Windows service and carries on by itself.
- Runs one copy at a time. Starting a second shows the first one's window.

## How it works

The proxy is the Tor Project's Snowflake proxy library, run as a Windows service with its own low-privilege identity by
the host program in `snowflake\host`. Puddle Jumper does not change the proxy's settings and is never run as an
administrator. It only:

- reads the proxy's status page, which listens on `127.0.0.1` (this PC only), and
- asks Windows to start, pause or continue the service, using the rights the setup gives the person.

## Good to know

- People you help can see this PC's network address, as with any Snowflake proxy. A Tor bridge on the same PC would make
  that more of a concern, so the setup refuses to put the two together.
- Settings (how many people at once, a data limit, a speed limit, pausing on battery) are changed by the setup tools
  today and will get a window of their own.

## Licence

GPL-3.0-or-later, as the rest of this repository. It uses H.NotifyIcon.Wpf (MIT) for the tray icon and the Tor Project's
Snowflake proxy library (BSD-3-Clause) inside the host; their notices are in `THIRD-PARTY-NOTICES.md`.
