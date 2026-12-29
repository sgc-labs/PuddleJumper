# Puddle Jumper for security reviewers

A map of version 0.9.3 (commit `c0e51ae6`): what runs with which rights, what it writes, what it connects to, and where to read more. Found something? [SECURITY.md](../SECURITY.md) says how to report it in private.

## What runs

| Program | Runs as | What it does |
|---|---|---|
| `PuddleJumper.App.exe` | the signed-in user, normally without administrator rights | the window and the tray icon. It starts the helper for changes |
| `sgc-snowflake.exe` | the service `SgcSnowflake`, as LocalService with one privilege, `SeChangeNotifyPrivilege` | the sharing: the Tor Project's Snowflake library, unchanged, with our own program around it |
| `PuddleJumper.Elevated.exe` | administrator after Windows' prompt, or the system when Windows Installer starts it | a small Go program. It checks the install folder and starts the helper with a fixed set of environment variables |
| `PuddleJumper.Elevated.Helper.exe` | the same | sets up or repairs sharing, changes its settings, updates its country lists or removes sharing, then ends |
| the setup program | the signed-in user, then administrator after Windows' prompt | installs, repairs, updates and removes. Built with WiX |

Everyone signed in at the PC can start and stop sharing without a prompt. Only administrators can change or delete the service.

## How the app and the helper talk

Over a pipe that is closed to the network. The helper takes a job from a fixed list and its settings, never a file name or a command line. It refuses to run from a folder that others can change. The app can't ask it to remove sharing.

Windows Installer starts it without the pipe, to get sharing ready or to remove it. An administrator can start the removal that way too.

Read [the elevated helper](https://github.com/sgc-labs/sgc-shared/blob/main/docs/elevated-helper.md) first, then [each job it does](elevated-operations.md). The code is in `src/PuddleJumper.Core`, and in `src/Sgc.Core` and `src/Sgc.Launcher` of the [shared library](https://github.com/sgc-labs/sgc-shared).

## The main places it writes

| Where | Who can change it, besides Windows itself |
|---|---|
| `C:\Program Files\PuddleJumper` | administrators |
| `C:\ProgramData\SGC Labs\Snowflake`: the sharing program, its settings, totals and logs | administrators, and the service in `data` |
| The service's registry key, `Parameters`: today's and this month's numbers, whether the Tor Project's servers answered, and why sharing waits | administrators, and the service |
| The user's own registry, and `AppData\Local\SGC Labs\Puddle Jumper` | the user |

[The page for IT departments](for-it-departments.md#what-setup-installs) has the details, and [PRIVACY.md](../PRIVACY.md) says what is kept.

## What touches the network

- **In:** a status page on `127.0.0.1` that asks for a key, and the UDP ports Windows picks for sharing.
- **Out, sharing:** the Tor Project's servers, two STUN servers (Google's and BlackBerry's), and the people being helped. Those people's traffic goes only to the Tor Project's Snowflake servers, with TLS.
- **Out, the app:** GitHub, for new versions.
- A Windows Firewall rule keeps the sharing program off the home network, IPv4 and IPv6, [with exceptions](for-it-departments.md#the-local-network).

[Every host and port](for-it-departments.md#network), and [how our program differs from the Tor Project's](../snowflake/host/UPSTREAM.txt).

## Updating and removing

- No setup file is downloaded until someone presses **Update**. The app starts it only when its size and SHA-256 are the ones GitHub gives and the release's `SHA256SUMS.txt` has the same hash.
- The app holds the checked file open until setup closes the app or ends, so it can't be changed, deleted or renamed. If the app closes while setup is still opening, that is 3 seconds at most. Setup then runs from a temporary copy, which this doesn't cover.
- None of it protects against someone who has taken over our GitHub account.
- Removing stops and deletes the service first, then the files. [What can stay](../PRIVACY.md#what-removing-it-leaves-behind).

## How a release is made

- It is built on our own PC, not on GitHub, and not signed. The setup program has not been shown to be reproducible.
- The sharing program is built twice with a pinned Go and must match `snowflake/SHA256SUMS`. The launcher, `PuddleJumper.Elevated.exe`, is built the same way and must match its own list in the shared library, `src/Sgc.Launcher/SHA256SUMS`. Publishing then adds our icon and file details to it, so the installed file has another hash.
- A published release's files and tag can't be changed.

## What was checked

- **Tests:** on our PC before we push to `main`, and on GitHub after. 67 tests that need an administrator also ran on this version in Windows 10 and Windows 11 virtual machines, and passed.
- **The setup program:** the published file was installed, repaired, updated and removed in both.
- **An audit by an AI model,** Google's Gemini, on 28 and 29 December 2026. Most of the code is written by another company's, Claude ([how the apps are built](https://github.com/sgc-labs/sgc-shared/blob/main/docs/how-apps-are-built.md)). The audit's verdict was "fail", with no blocker and two larger points accepted for this version. The [release page](https://github.com/sgc-labs/PuddleJumper/releases/tag/puddle-jumper-v0.9.3) names them.
- **No person outside the project has audited it.**
- **Published advisories:** [two](https://github.com/sgc-labs/PuddleJumper/security/advisories), one fixed in 0.9.1 and one in 0.9.2.

## Some things it doesn't protect you from

- The people you help, and the servers above, see your internet address. The Tor Project's server that matches people with volunteers also gets your PC's addresses inside your home.
- Another program running as you can start the helper with code of its own, if you approve the prompt ([issue 13](https://github.com/sgc-labs/PuddleJumper/issues/13)). More gaps like this are [on the helper's page](https://github.com/sgc-labs/sgc-shared/blob/main/docs/elevated-helper.md#gaps-that-remain).
- An administrator of the PC can do anything to it.
