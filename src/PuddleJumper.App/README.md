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
- **Start sharing** and **Pause sharing** talk to the service directly. Sharing starts again when Windows does, paused or not.
- For anything that needs administrator rights the app starts the helper. It does one of five jobs and ends: the first start, settings, removal, country lists and updating the sharing program.
- A copy started with administrator rights tries to start itself again without them, unless UAC is off or it is the built-in Administrator.
- Sharing starts only from the installed copy in `Program Files`, not from a folder you can change.
- Installing a newer version does not change the sharing program in use. **Update Snowflake…** does, and shows only when there is something to update.
- Removing works only on sharing that Puddle Jumper started.

## Worth knowing

- "Helping 3 people" is the number of connections open at that moment. The app cannot tell one person from another.
- When sharing starts again, it waits at least 3 minutes from when it stopped.
- The app looks for Tor on this PC the first time you press **Start sharing**. A bridge added later is not noticed.
- It does not look for a VPN, or for the Snowflake browser extension. Its limits cover only its own sharing.
- **Keep logs** writes `KeepLogs=0` to `snowflake.conf` when it is off, and the helper is started with `--support-log off`.
- Settings shows no Countries card for now (#249). The code and its tests stay.

## Read more

- [Sharing: what is known about it](../../docs/proxy-host-facts.md)
- [The elevated helper](../../docs/elevated-helper.md)
- [The country lists](../../docs/geoip-lists.md)
- [For IT departments](../../docs/for-it-departments.md)
- [The design](../../docs/design/puddle-jumper-design.md)
