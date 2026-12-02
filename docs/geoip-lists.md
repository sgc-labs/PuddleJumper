# Country lists that ship with Puddle Jumper (#178)

Decided with the owner: the two lists (`geoip`, `geoip6`) **ship inside the install**. They are not downloaded at setup, and nothing in the elevated helper touches the network. **The pair is in the repository** (`assets\geoip`, from the Tor Expert Bundle 16.0.3, 2 Dec 2026; the record is below), so a build now carries it and the Settings window can say "Country counts are on" once a proxy has it. This page is how the pair got there, how to change it, and what the code does with it.

## How it fits together
- `assets\geoip\` holds exactly four files, written together by `tools\GeoIpExtract` (a small C# console project in `Midway.sln`, never shipped):
  - `geoip` and `geoip6`: `data/geoip` and `data/geoip6` out of a Tor Expert Bundle, byte for byte.
  - `SHA256SUMS`: the two lists' SHA-256 in `sha256sum` form (two lines, nothing else). It is the **pin**.
  - `NOTICE.txt`: what the files are, the entry for `THIRD-PARTY-NOTICES.md`, and where they came from (bundle name and hash).
- `Midway.Core.csproj` embeds `SHA256SUMS` as a resource (only when the file exists). `GeoIpManifest.Bundled` reads it, and `SnowflakeOperations.BundledGeoIpPin` is that. No manifest, no pin: `PinnedGeoIpSource` reads nothing and gives nothing.
- `src\PuddleJumper.Publish.targets` is the one place that copies `geoip`, `geoip6` and `NOTICE.txt` (from `PjGeoIpFolder`, `assets\geoip` by default) into the build output and the publish layout (and so the install) as `snowflake\geoip`, `snowflake\geoip6` and `snowflake\geoip-NOTICE.txt`, beside where the helper looks (`SnowflakeOperations.InstalledGeoIpPaths`). Only when the whole set is there, and a release publish made without the proxy program (`-p:PjRequireSnowflake=false`) carries none of it. The app's project does not copy them itself.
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

## Record of the pair now in the repository (2 Dec 2026)
| | |
|---|---|
| Bundle | `tor-expert-bundle-windows-x86_64-16.0.3.tar.gz`, 23,806,019 bytes, from `https://dist.torproject.org/torbrowser/16.0.3/` (the newest stable folder listed there that day; the only other folder was the alpha 16.0a14) |
| Bundle SHA-256 | `b70cabe2b93b5b1fd144466e42afaabe7a1a470228912657b3b5776e9cb7a9f1` (the line for exactly this file name in the release's signed `sha256sums-signed-build.txt`, which also holds the `i686` bundle's own different line) |
| Signed | bundle `.asc` and checksum list `.asc` both made 24 Nov 2026 (14:56 and 14:54 UTC), 8 days before the download, so inside the 90 days the PowerShell tool allows |
| Key | the Tor Browser Developers key, fetched from `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`; primary key fingerprint `EF6E 286D DA85 EA2A 4BA7  DE68 4E2C 6E87 9329 8290`; both signatures by its subkey `022DA248432D2A0E0F54E65E316C1FACD62D07D9` (valid until 28 Nov 2028) |
| Lists | `geoip` 9,895,356 bytes, SHA-256 `f4c082786dcf75f97c49c99a9dcb223f7db41ff625359fe3f2bfbd03e6ee0b3d`; `geoip6` 16,342,488 bytes, SHA-256 `609d6c039be905a1b9900df487235d600f62d08ca07612dacbd5c59cea648502`; both made 13 Nov 2026 04:47:08 GMT. Byte for byte the pair already found on the test PC (`docs/elevated-helper.md`), now with a known origin |
| Licence, from the verified bundle's own headers | converted by Tor's `geoip-db-tool` from the IPFire Location database; `Vendor: IPFire Project`; `License: CC BY-SA 4.0`; "This database has been obtained from https://location.ipfire.org/"; "Find the full license terms at https://creativecommons.org/licenses/by-sa/4.0/". The header is the first 20 lines of each file, identical in both, and the tool's word list for redistribution terms found nothing in it |

### What was checked, and how (the transcript, no secrets)
Done on 2 Dec 2026 with GnuPG 2.4.9 (MSYS), a throwaway `GNUPGHOME` that was deleted afterwards, `--no-autostart` (no agent or keyboxd was started; none was running before or after), and `curl` over HTTPS only (`--proto =https --tlsv1.2`, no redirects) into one new empty folder.

1. The listing `https://dist.torproject.org/torbrowser/` showed stable `16.0.3/` (24 Nov 2026), the alpha `16.0a14/` and `noscript/`. `16.0.3/` lists `tor-expert-bundle-windows-x86_64-16.0.3.tar.gz`, its `.asc`, `sha256sums-signed-build.txt` and its `.asc`.
2. Downloaded: the directory listing pages above, those four files and the public key; nothing else, and nothing downloaded was run.
3. `gpg --import` of the key from keys.openpgp.org: the user id "Tor Browser Developers (signing key)", `gpg --fingerprint` primary key `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`, exactly the pinned one (compared by fingerprint, not by key id).
4. `gpg --verify` of the bundle's `.asc`: "Good signature from "Tor Browser Developers (signing key)"", `VALIDSIG` with primary key fingerprint `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`, made 2026-11-24. The same for `sha256sums-signed-build.txt.asc` over `sha256sums-signed-build.txt`. GnuPG's "key is not certified with a trusted signature" warning appears, as it must: the trust is the pinned fingerprint, not a web of trust.
5. The signed list has one line for exactly `tor-expert-bundle-windows-x86_64-16.0.3.tar.gz`, with the SHA-256 above; `sha256sum` of the downloaded file gave the same.
6. The first 20 lines of `data/geoip` and `data/geoip6` read out of the verified bundle (`tar -xzO`, nothing else extracted): the header above, in both.
7. `dotnet run -c Release --project tools\GeoIpExtract -- <bundle> --sha256 b70cabe2...a9f1` (the hash from the signed list) exited 0 and wrote the four files. `sha256sum` of the two written files gave the hashes in the table.
8. The downloaded files, the key and the throwaway `GNUPGHOME` were deleted; only what the tool wrote is in `assets\geoip`.

## Refreshing the pair later
A monthly check (`.github/workflows/geoip-freshness.yml`, on the 3rd, or run by hand) compares the newest stable bundle's lists, after checking the bundle against its signed checksum list, with `assets/geoip/SHA256SUMS`. When they differ it opens one issue; it changes nothing in the repository. The steps below are what the owner then approves.

Done only when a newer bundle is wanted (each app version brings the pair it was built with; the Settings window offers the update). Needs an approved download.

1. **Download**: the Tor Expert Bundle for Windows x86_64 of the newest stable Tor Browser release, and its three small companions, from `https://dist.torproject.org/torbrowser/<version>/`:
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz`
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz.asc`
   - `sha256sums-signed-build.txt`
   - `sha256sums-signed-build.txt.asc`
2. **Verify it** the way `tools\MidwayTorDownload.ps1` does (it holds the bundle in memory, so it cannot hand you a file: the repository has no command that saves a verified bundle, and nothing was added for it). By hand, with GnuPG (the steps in the record above were run exactly like this):
   1. The Tor Browser Developers key is `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`. `tools\tor-browser-developers.asc` is Midway's copy; `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290` is the live one (the script prefers it, so a key the Tor Project withdrew is noticed). Import one into a throwaway `GNUPGHOME` and check `gpg --fingerprint` shows exactly that fingerprint. On Windows a `GNUPGHOME` path with a drive letter can confuse MSYS GnuPG: use the `/c/...` form.
   2. `gpg --verify <bundle>.asc <bundle>` and `gpg --verify sha256sums-signed-build.txt.asc sha256sums-signed-build.txt` must both say "Good signature" from that key (the `VALIDSIG` line's last field is the primary fingerprint).
   3. The line in `sha256sums-signed-build.txt` for exactly `tor-expert-bundle-windows-x86_64-<version>.tar.gz` must have the same SHA-256 as the file (`Get-FileHash`). Keep that value: the next step uses it.
   4. The signature must be recent (the script refuses one over 90 days old) and the version must not be older than a release already used (the tool also refuses a pair older than the one in `assets\geoip`).
3. **Run the tool** from the checkout (the hash is the one from the signed list, not one computed from the file: that is the point):
   ```
   dotnet run -c Release --project tools\GeoIpExtract -- C:\full\path\tor-expert-bundle-windows-x86_64-<version>.tar.gz --sha256 <hash from the signed list>
   ```
   Exit code 0: the four files are in `assets\geoip` and the tool prints the entry line. Exit code 2: it refused, said why and wrote nothing. The refusals are listed below. `--out <folder>` writes elsewhere; `--allow-older` goes back to an older pair on purpose.
4. **Change the notice** in `THIRD-PARTY-NOTICES.md` (below: the version and the date in the entry), then run `tests\check.ps1`, then commit `assets\geoip` and the notice **in one commit**. `GeoIpShippingTests` fails if the lists are there without the entry, with a half set, or with a manifest that does not match.
5. Reinstall the app on the test PC (the install is what reads the files). Settings then shows "Country counts are off" with **Add the list of countries**, for a proxy that was set up without them, or "A newer list of countries is ready" with **Update the list of countries**, for one that has the older pair.

### What the tool refuses (nothing is written, exit code 2)
- A file not named `tor-expert-bundle-windows-<arch>-<version>.tar.gz`, a link, an empty file or one over 200 MB, or a hash that is not the one given.
- Not a readable tar.gz, one that unpacks to over 512 MB, or one without `data/geoip` and `data/geoip6` each once as a plain file.
- A list the proxy could not read (`GeoIpLists.Problem`: size, plain text, every line a comment or `low,high,CC`, in order, no blank line, at least 1000 ranges).
- A header that does not say all of: converted from the IPFire Location database; `Vendor: IPFire Project`; `License: CC BY-SA 4.0`; obtained from `https://location.ipfire.org/`; the licence terms at `https://creativecommons.org/licenses/by-sa/4.0/`. The expected header is the one on the pair found on the test PC (13 Nov 2026), which is also what the tests use, and which the real 16.0.3 bundle carries.
- Any header line that mentions redistribution, "all rights reserved", non-commercial or no-derivatives terms, proprietary or confidential, "do not copy", internal use, or another data vendor (MaxMind, db-ip, IP2Location). That is a word list, not a legal reading: a header it passes can still need a person's eyes if Tor changes it.
- Lists that do not both say when they were made, or were made at different times; a pair older than the one already in the folder (unless `--allow-older`).

## The notice in `THIRD-PARTY-NOTICES.md`
CC BY-SA 4.0 asks for attribution, a link to the licence and a note of changes (there are none). The files are shipped unchanged and separate from the program, which is distributing the data under its own licence, not adapting it into the GPL program. That is a reading, not legal advice, for the owner to confirm.

Two places hold it, and `GeoIpShippingTests` checks both against `assets\geoip\NOTICE.txt`:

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
- The signature check used GnuPG, not `tools\MidwayTorDownload.ps1` itself: that script holds the bundle in memory and cannot save it, so it was not run. It checks the same things (the same key by fingerprint, both signatures, the file named once in the signed list, age under 90 days); GnuPG does not apply the script's rule "not older than a release this PC already had", which has no record to compare with here, and the tool's own "not older than the pair already in the folder" had no pair to compare with.
- The licence reading is the headers' own words (CC BY-SA 4.0, IPFire Project) plus the share-alike reasoning above. Tor's source tree, which carries Tor's own statement, was not read. Not legal advice; the owner confirms.
- The pair was taken from one mirror (`dist.torproject.org`), as the script would: the signature and the signed checksum list are what make it trustworthy, and both were checked.
- Midway's own app (the PowerShell version) does not ship the lists: this change is Puddle Jumper's. A Midway .exe would copy them the same way and be listed in the table above.
- That the real proxy loads the pair and counts a country was not measured (`docs/elevated-helper.md`, "Country lists", "Not verified"). "Country counts are on" in the Settings window was checked on the real shipped files by a test that builds the report from them (`GeoIpBuildOutputTests`), not by pressing the button on a real install.
- The install is not packaged yet (#177), so nothing yet puts `PuddleJumper.Elevated.exe` and `snowflake\` beside the app: the lists follow the app's output folder, which is what the packaging will copy.
- The build is about 26 MB larger in the output folder (the pair), and the download about 4.7 MB larger (the two files together compress from 26 MB to 4.7 MB with `gzip -9`, measured; the installer's own compression was not measured).
