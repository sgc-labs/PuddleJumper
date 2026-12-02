# Country lists that ship with Puddle Jumper (#178)

Decided with the owner: the two lists (`geoip`, `geoip6`) **ship inside the install**. They are not downloaded at setup, and nothing in the elevated helper touches the network. The code is built and tested; **no lists are in the repository yet**, so today every build says "Country counts are off" and offers no button. This page is what the owner does to change that, and what the code does with the result.

## How it fits together
- `assets\geoip\` holds exactly four files, written together by `tools\GeoIpExtract` (a small C# console project in `Midway.sln`, never shipped):
  - `geoip` and `geoip6`: `data/geoip` and `data/geoip6` out of a Tor Expert Bundle, byte for byte.
  - `SHA256SUMS`: the two lists' SHA-256 in `sha256sum` form (two lines, nothing else). It is the **pin**.
  - `NOTICE.txt`: what the files are, the entry for `THIRD-PARTY-NOTICES.md`, and where they came from (bundle name and hash).
- `Midway.Core.csproj` embeds `SHA256SUMS` as a resource (only when the file exists). `GeoIpManifest.Bundled` reads it, and `SnowflakeOperations.BundledGeoIpPin` is that. No manifest, no pin: `PinnedGeoIpSource` reads nothing and gives nothing.
- `PuddleJumper.App.csproj` copies `geoip`, `geoip6` and `NOTICE.txt` into the output (and so the install) as `snowflake\geoip`, `snowflake\geoip6` and `snowflake\geoip-NOTICE.txt`, beside where the helper looks (`SnowflakeOperations.InstalledGeoIpPaths`). Only when the whole set is in the repository.
- Setup puts the pair in the proxy's folder and names it in the settings file. `snowflake-geoip` (the **Add / Update the list of countries** button) puts a pair into a proxy set up without one, or a newer pair into one that has older ones. Both only use the install's pair when both files are exactly the pinned hashes and the install's folder is administrators' alone (`AdminOnlyFileReader`). A relay on the same PC with its own lists is tried first (`FirstGeoIpSource`).
- The pin guards against a damaged, partial or mixed-up install, and against anything but the approved pair being installed by the helper. It does **not** guard against someone who can change the installed program: the pin and the lists are both in the install, and whoever can write there could change both. The install is administrators' alone, which is what the helper already relies on.

## What the person sees (Settings window)
A heading and a sentence, from `GeoIpReport`, and a button only when it helps:

| State | Heading | Sentence | Button |
|---|---|---|---|
| No lists, and none can be had (a build without them, or an install others could change) | Country counts are off | This proxy has no list of countries, so it cannot tell which countries the people it helps are in. It works the same without one. | none |
| No lists, a pair can be had | Country counts are off | same | Add the list of countries |
| Lists there, not old, nothing newer | Country counts are on | This proxy's list of countries is from 13 Nov 2026. | none |
| Lists there, a newer pair can be had | Country counts are on | A newer list of countries is ready (this proxy's is from 13 Nov 2026). | Update the list of countries |
| Lists there, over 180 days old, nothing newer | Country counts are on | This proxy's list of countries is from 13 Nov 2026, so it may be out of date. | none (it cannot be fixed from here) |
| The list cannot be read | Country counts are off | This proxy's list of countries could not be read, so it cannot tell which countries the people it helps are in. It works the same without one. | Add, when a pair can be had |
| The window could not look | Country counts could not be checked just now | Close this window and open it again to try once more. | none |

Pressing the button first says: "If the proxy is running, it stops for a moment and starts again, so anyone using it at that moment is disconnected." (`docs/elevated-helper.md`, "Country lists": a running proxy is stopped and started again; a stopped or paused one is not started.) Windows then asks for permission, as for every change.

Puddle Jumper does not show the counts by country anywhere yet: the proxy keeps them on its own status page on this PC. "Country counts are on" says only that the proxy has the lists it needs to keep them.

## What the owner does, once
Nothing here has been run. Nothing was downloaded to write this.

1. **Approve one download**: the Tor Expert Bundle for Windows x86_64 of the newest stable Tor Browser release, and its three small companions, from `https://dist.torproject.org/torbrowser/<version>/`:
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz`
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz.asc`
   - `sha256sums-signed-build.txt`
   - `sha256sums-signed-build.txt.asc`
2. **Verify it** the way `tools\MidwayTorDownload.ps1` does (it holds the bundle in memory, so it cannot hand you a file: the repository has no command that saves a verified bundle, and nothing was added for it). By hand, with GnuPG:
   1. The Tor Browser Developers key is `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`. `tools\tor-browser-developers.asc` is Midway's copy; `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290` is the live one (the script prefers it, so a key the Tor Project withdrew is noticed). Import one and check `gpg --fingerprint` shows exactly that fingerprint.
   2. `gpg --verify <bundle>.asc <bundle>` and `gpg --verify sha256sums-signed-build.txt.asc sha256sums-signed-build.txt` must both say "Good signature" from that key.
   3. The line in `sha256sums-signed-build.txt` for exactly `tor-expert-bundle-windows-x86_64-<version>.tar.gz` must have the same SHA-256 as the file (`Get-FileHash`). Keep that value: the next step uses it.
   4. The signature must be recent (the script refuses one over 90 days old) and the version must not be older than a release already used.
3. **Run the tool** from the checkout (the hash is the one from the signed list, not one computed from the file: that is the point):
   ```
   dotnet run -c Release --project tools\GeoIpExtract -- C:\full\path\tor-expert-bundle-windows-x86_64-<version>.tar.gz --sha256 <hash from the signed list>
   ```
   Exit code 0: the four files are in `assets\geoip` and the tool prints the entry line. Exit code 2: it refused, said why and wrote nothing. The refusals are listed below. `--out <folder>` writes elsewhere; `--allow-older` goes back to an older pair on purpose.
4. **Add the notice** to `THIRD-PARTY-NOTICES.md` (below), then run `tests\check.ps1`, then commit `assets\geoip` and the notice **in one commit**. `GeoIpShippingTests` fails if the lists are there without the entry, with a half set, or with a manifest that does not match.
5. Reinstall the app on the test PC (the install is what reads the files). Settings then shows "Country counts are off" with **Add the list of countries**, for a proxy that was set up without them.

### What the tool refuses (nothing is written, exit code 2)
- A file not named `tor-expert-bundle-windows-<arch>-<version>.tar.gz`, a link, an empty file or one over 200 MB, or a hash that is not the one given.
- Not a readable tar.gz, one that unpacks to over 512 MB, or one without `data/geoip` and `data/geoip6` each once as a plain file.
- A list the proxy could not read (`GeoIpLists.Problem`: size, plain text, every line a comment or `low,high,CC`, in order, no blank line, at least 1000 ranges).
- A header that does not say all of: converted from the IPFire Location database; `Vendor: IPFire Project`; `License: CC BY-SA 4.0`; obtained from `https://location.ipfire.org/`; the licence terms at `https://creativecommons.org/licenses/by-sa/4.0/`. The expected header is the one on the pair found on the test PC (13 Nov 2026), which is also what the tests use.
- Any header line that mentions redistribution, "all rights reserved", non-commercial or no-derivatives terms, proprietary or confidential, "do not copy", internal use, or another data vendor (MaxMind, db-ip, IP2Location). That is a word list, not a legal reading: a header it passes can still need a person's eyes if Tor changes it.
- Lists that do not both say when they were made, or were made at different times; a pair older than the one already in the folder (unless `--allow-older`).

## The notice to add to `THIRD-PARTY-NOTICES.md`
CC BY-SA 4.0 asks for attribution, a link to the licence and a note of changes (there are none). The files are shipped unchanged and separate from the program, which is distributing the data under its own licence, not adapting it into the GPL program. That is a reading, not legal advice, for the owner to confirm.

Two places change, and `GeoIpShippingTests` checks both against `assets\geoip\NOTICE.txt`:

1. In **Which app ships what**, a row (the table's other rows say yes or no per app):

```markdown
| [Tor's country lists](#tors-country-lists) (`geoip`, `geoip6`) | CC BY-SA 4.0 | no | no | yes |
```

2. In **In Midway and Puddle Jumper**, before `### Snowflake proxy and its Go modules`, this section. The line after the heading is `NOTICE.txt`'s entry with its two blanks filled in; the template is:

```markdown
### Tor's country lists

**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.

These are data files, not code. Puddle Jumper copies them, unchanged, into the proxy's folder, where the proxy reads them to count the people it helps by country. They are not part of the program's own code and were not changed or added to.
```

   The template line on its own, which the test keeps equal to what the tool writes (`{version}` is the bundle's release number, `{date}` the lists' own date, such as `13 Nov 2026`):

```markdown
**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.
```

## Not done, or not verified
- The real pair has not been put through the tool: the owner's steps above are untried. The tool and every check were tested against made-up bundles that carry the real header (`GeoIpExtractTests`, `GeoIpShippingTests`); the real bundle's layout (`data/geoip` and `data/geoip6` at the top) is taken from `tools\Tor-UpgradeTor.ps1`, which reads those two entries.
- The route "verify by hand with GnuPG" was written from what `tools\MidwayTorDownload.ps1` checks; the `gpg` commands were not run.
- Midway's own app (the PowerShell version) does not ship the lists: this change is Puddle Jumper's. A Midway .exe would copy them the same way and be listed in the table above.
- That the real proxy loads the pair and counts a country was not measured (`docs/elevated-helper.md`, "Country lists", "Not verified").
- The install is not packaged yet (#177), so nothing yet puts `PuddleJumper.Elevated.exe` and `snowflake\` beside the app: the lists follow the app's output folder, which is what the packaging will copy.
