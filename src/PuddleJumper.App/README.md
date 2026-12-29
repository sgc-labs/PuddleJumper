# The Puddle Jumper app

The main window, Connections, Settings, About and the tray icon. What the app does is in the [front page](../../README.md), and what it shares and keeps in [PRIVACY.md](../../PRIVACY.md).

## The parts

| Part | What it does |
|---|---|
| `src\PuddleJumper.App` | The window and the tray. It runs with your normal rights |
| `src\PuddleJumper.Core` | What the app says and decides, with no window |
| `src\PuddleJumper.Elevated` | The helper that makes changes, with administrator rights, after you say yes |
| `src\PuddleJumper.Setup` | The setup window's words and choices |
| `snowflake` | The sharing program: the Tor Project's Snowflake library, unchanged, run as a Windows service |
| `lib\sgc-shared` | The design, controls and helper code the family shares |

## Worth knowing

- Sharing is its own service, so it carries on when the app is closed. It stops while the PC sleeps.
- The sharing program keeps a stop on file, so it stays off through a restart.
- "Helping 3 people now" is the number of connections open at that moment. The app cannot tell one person from another.
- The app looks for Tor on this PC the first time you press **Start sharing** on your account. A bridge added later is not noticed.
- It does not look for a VPN, or for the Snowflake browser extension. Its limits cover only its own sharing.
- Installing a newer version replaces the sharing program too. Sharing stays on or stopped, with its settings and totals. If it could not be replaced, an administrator's next **Start sharing** does it.

## Read more

- [Sharing: what is known about it](../../docs/proxy-host-facts.md)
- [The elevated helper](https://github.com/sgc-labs/sgc-shared/blob/main/docs/elevated-helper.md)
- [The country lists](../../docs/geoip-lists.md)
- [For IT departments](../../docs/for-it-departments.md)
- [The design](../../docs/design/puddle-jumper-design.md)
