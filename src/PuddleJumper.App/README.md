# The Puddle Jumper app

The window, the tray icon, Settings and About. What the app does is in the [front page](../../README.md), and what it shares and keeps in [PRIVACY.md](../../PRIVACY.md).

## The parts

| Part | What it does |
|---|---|
| `src\PuddleJumper.App` | The window and the tray. It runs with your normal rights |
| `src\PuddleJumper.Core` | What the app says and decides, with no window |
| `src\PuddleJumper.Elevated` | The helper that makes changes, with administrator rights, after you say yes |
| `src\PuddleJumper.Setup` | The setup window's words and choices |
| `snowflake` | The sharing program: the Tor Project's Snowflake library, unchanged, run as a Windows service |
| `lib\sgc-shared` | The design, controls and helper code the family shares |

## How they work together

- Sharing is its own service, so it carries on when the app is closed. It stops while the PC sleeps.
- The app reads the service's status page, which listens on `127.0.0.1` (this PC only). It sees counts, never who the people are.
- **Start sharing** and **Stop sharing** talk to the service directly, for everyone signed in at the PC. The sharing program keeps a stop on file, so it stays off through a restart.
- At most one account sees all the numbers, and the settings. The others see whether it is sharing, the button, and, while it is on, the connections and data of today and this month, updated once an hour.
- For anything that needs administrator rights the app starts the helper. It does one of three jobs and ends: putting sharing in place or right, settings and country lists. Windows Installer starts the same helper to get sharing ready at an install or update, and to remove it.
- A copy started with administrator rights tries to start itself again without them, unless UAC is off or it is the built-in Administrator.
- Sharing starts only from the installed copy in `Program Files`, not from a folder you can change.
- Installing a newer version replaces the sharing program too. Sharing stays on or stopped, with its settings and totals. If it could not be replaced, an administrator's next **Start sharing** does it.
- Removing works only on sharing that Puddle Jumper set up.

## Worth knowing

- "Helping 3 people now" is the number of connections open at that moment. The app cannot tell one person from another.
- When sharing starts again, it waits at least 3 minutes from when it stopped.
- The app looks for Tor on this PC the first time you press **Start sharing** on your account. A bridge added later is not noticed.
- It does not look for a VPN, or for the Snowflake browser extension. Its limits cover only its own sharing.
- **Keep logs** writes `KeepLogs=0` to `snowflake.conf` when it is off, and the helper is started with `--support-log off`.
- Settings shows no Countries card for now (#249). The code and its tests stay.

## Read more

- [Sharing: what is known about it](../../docs/proxy-host-facts.md)
- [The elevated helper](https://github.com/sgc-labs/sgc-shared/blob/main/docs/elevated-helper.md)
- [The country lists](../../docs/geoip-lists.md)
- [For IT departments](../../docs/for-it-departments.md)
- [The design](../../docs/design/puddle-jumper-design.md)
