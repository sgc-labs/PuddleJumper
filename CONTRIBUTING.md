# Contributing

- Open an issue first, so we can agree on the change before you spend time on it.
- The app is for people who are not technical: use plain words, and give every fix a button.
- Every window has to work with a keyboard, a screen reader, high contrast and large text. The full list is in [the shared review checklist](https://github.com/sgc-labs/sgc-shared/blob/main/docs/review-checklist.md).
- Add a test that fails without your change. `tests\check.ps1` runs the checks, and the build treats warnings as errors.
- The check also runs four code checkers. Get them once with PowerShell 7: `pwsh lib\sgc-shared\tools\checkers\Get-CodeCheckers.ps1 -Repo .`. They go into `.sgc-labs` in your user folder.
- Keep names, addresses, IP addresses, keys and paths out of code, tests and issues. The check catches some of them, not all.
- `lib/sgc-shared` is changed in [its own repository](https://github.com/sgc-labs/sgc-shared).
- Security problems go through [SECURITY.md](SECURITY.md), not a public issue.

Your change comes in under GPL-3.0-or-later, like the rest. There is nothing to sign. Start each new code file with the two licence lines the others have.

## Building

You need Windows and the .NET SDK named in `global.json`. `tests\check.ps1` looks for the SDK in `%LOCALAPPDATA%\Microsoft\dotnet`, where an install for your account only puts it. The shared library is a git submodule: clone with `--recurse-submodules`, or run `git submodule update --init` in a clone you already have.

```powershell
dotnet build PuddleJumper.sln -c Release -warnaserror
```

**In a fork,** git looks for the library under your own account. If you have not forked sgc-shared too, point your clone at ours. This changes no file:

```powershell
git submodule init
```
```powershell
git config submodule.lib/sgc-shared.url https://github.com/sgc-labs/sgc-shared.git
```
```powershell
git submodule update
```

**The sharing program** is in `snowflake` and is built with Go. In a folder with a short path, from an ordinary window (not an administrator one), run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 -Check
```

It downloads the Go version it names, runs the tests, builds the program twice, and stops unless both match `snowflake\SHA256SUMS`. To check a release, check out its tag first: your `sgc-snowflake.exe` then has the hash in that release's `SHA256SUMS.txt`. `snowflake/host/UPSTREAM.txt` says what differs from the Tor Project's own command-line program.

**Package versions are locked.** The build on GitHub stops if a restore would take anything `packages.lock.json` does not list. After changing a package, or the SDK version in `global.json`, here or in the shared library, refresh the lock files and commit them with the change:

```powershell
dotnet restore PuddleJumper.sln --force-evaluate
dotnet restore installer\PuddleJumper.Package.wixproj --force-evaluate
```

Dependabot does not read the installer's `.wixproj` projects, so WiX and its extension are updated by hand.

## Commit messages

- Start with `fix:`, `feat:`, `docs:`, `test:`, `refactor:`, `chore:`, `ci:` or `build:`.
- Then say what the commit does: "add", not "added".
- Keep to 72 characters, with no issue number.
- Add a body only to say why.
