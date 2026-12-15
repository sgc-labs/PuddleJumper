# Country lists that ship with Puddle Jumper (sgc-labs/Chappaai#178)

The two lists (`geoip`, `geoip6`) **ship inside the install**. They are not downloaded at setup, and nothing in the elevated helper touches the network. **The pair is in the repository** (`assets\geoip`, from the Tor Expert Bundle 16.0.3, 2 Dec 2026; the record is below), so a build now carries it and the Settings window can say "Counting which countries people connect from." once a proxy has it. This page is how the pair got there, how to change it, and what the code does with it.

## How it fits together
- `assets\geoip\` holds exactly four files, written together by `tools\GeoIpExtract` (a small C# console project in `Chappaai.sln`, never shipped):
  - `geoip` and `geoip6`: `data/geoip` and `data/geoip6` out of a Tor Expert Bundle, byte for byte.
  - `SHA256SUMS`: the two lists' SHA-256 in `sha256sum` form (two lines, nothing else). It is the **pin**.
  - `NOTICE.txt`: what the files are, the entry for `THIRD-PARTY-NOTICES.md`, and where they came from (bundle name and hash).
- `PuddleJumper.Core.csproj` embeds `SHA256SUMS` as a resource (only when the file exists). `GeoIpManifest.Bundled` reads it, and `SnowflakeOperations.BundledGeoIpPin` is that. No manifest, no pin: `PinnedGeoIpSource` reads nothing and gives nothing.
- `src\PuddleJumper.Publish.targets` is the one place that copies `geoip`, `geoip6` and `NOTICE.txt` (from `PjGeoIpFolder`, `assets\geoip` by default) into the build output and the publish layout (and so the install) as `snowflake\geoip`, `snowflake\geoip6` and `snowflake\geoip-NOTICE.txt`, beside where the helper looks (`SnowflakeOperations.InstalledGeoIpPaths`). Only when the whole set is there, and a release publish made without the proxy program (`-p:PjRequireSnowflake=false`) carries none of it. The app's project does not copy them itself.
- Setup puts the pair in the proxy's folder and names it in the settings file. `snowflake-geoip` (the button that says **Add the list of countries**, or **Update the list of countries** when the proxy already has one) puts a pair into a proxy set up without one, or a newer pair into one that has older ones. Both only use the install's pair when both files are exactly the pinned hashes and the install's folder is administrators' alone (`AdminOnlyFileReader`). A relay on the same PC with its own lists is tried first (`FirstGeoIpSource`).
- The pin guards against a damaged, partial or mixed-up install, and against anything but the approved pair being installed by the helper. It does **not** guard against someone who can change the installed program: the pin and the lists are both in the install, and whoever can write there could change both. The install is administrators' alone, which is what the helper already relies on.

## What the person sees (Settings window)
A heading and a sentence, from `GeoIpReport`, and a button only when it helps:

| State | Heading | Sentence | Button |
|---|---|---|---|
| No lists, and none can be had (a build without them, or an install others could change) | Not counting which countries people connect from. | Puddle Jumper has no list of countries, so it cannot tell which countries the people it helps are in. It works the same without one. | none |
| No lists, a pair can be had | Not counting which countries people connect from. | same | Add the list of countries |
| Lists there, not old, nothing newer | Counting which countries people connect from. | Puddle Jumper's list of countries is from 13 Nov 2026. | none |
| Lists there, a newer pair can be had | Counting which countries people connect from. | A newer list of countries is ready (yours is from 13 Nov 2026). | Update the list of countries |
| Lists there, over 180 days old, nothing newer | Counting which countries people connect from. | Puddle Jumper's list of countries is from 13 Nov 2026, so it may be out of date. | none (it cannot be fixed from here) |
| The list cannot be read | Not counting which countries people connect from. | Puddle Jumper's list of countries could not be read, so it cannot tell which countries the people it helps are in. It works the same without one. | Add, when a pair can be had |
| The window could not look | Could not check the list of countries. | With a list of countries, Puddle Jumper can tell which countries the people it helps are in. It works the same without one. (under the row, on show: "Close and reopen Settings to try again.") | none |

Pressing the button first says: "Sharing stops for a moment, and anyone being helped moves to another volunteer.", and behind Learn more: "It adds or updates the list of countries used for counts. If paused, sharing runs up to 30 seconds, then pauses again. Windows asks for your permission first." (`ConfirmCopy.UpdateCountries`; `docs/elevated-helper.md`, "Country lists": a running or paused proxy is stopped and started again, and a paused one is paused again; a stopped one is not started.) Windows then asks for permission, as for every change.

The main window shows which countries people connected from, once there are some (the `ACountries` line in `MainWindow.xaml.cs`); Settings says so while counts are on. "Counting which countries people connect from." says that the proxy has the lists it needs to keep them. The row is a plain statement, with no On or Off: nothing in Settings switches counting on or off (#50).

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

## Licence and packaging: what is confirmed (3 Dec 2026)
- **Licence, from more than the headers.** The headers inside the signature-checked bundle say IPFire Project, CC BY-SA 4.0. IPFire's own
  page (https://www.ipfire.org/location/why, read 3 Dec 2026) states that the IPFire Location database is licensed under CC BY-SA 4.0.
  Creative Commons' compatibility page says CC BY-SA 4.0 is one way compatible with GPLv3: adaptations of BY-SA 4.0 material may be
  licensed under GPLv3. The files are not adapted: they are shipped unchanged, as separate data files, with their headers and the
  notice in `THIRD-PARTY-NOTICES.md`, which is what attribution needs.
- **Not confirmed:** the Tor Project's own statement about these files (its repository pages could not be read from here), and IPFire's
  attribution wording beyond naming the licence. A person with a legal question about redistribution should read the licence text itself.
- **Packaging, checked by running it.** `dotnet publish -p:ReleasePublish=true` on `main` (3 Dec 2026) wrote `snowflake\geoip`
  (9,895,356 bytes), `snowflake\geoip6` (16,342,488 bytes) and `snowflake\geoip-NOTICE.txt` beside the proxy program, and their SHA-256 equal
  `assets\geoip\SHA256SUMS`. Not yet checked: the same files inside the built MSI, and after a real install (the VM test, #31).

## Refreshing the pair later
A monthly check (`.github/workflows/geoip-freshness.yml`, on the 3rd, or run by hand) compares the newest stable bundle's lists, after checking the bundle against its signed checksum list, with `assets/geoip/SHA256SUMS`. When they differ it opens one issue; it changes nothing in the repository. That check runs on Ubuntu in GitHub and still uses GnuPG there (the tool in the steps below is built for Windows); it checks the checksum list's signature and the bundle's hash, but not the 90-day age or the order of releases, which matter only for what is saved. The steps below are what the owner then approves.

Done only when a newer bundle is wanted (each app version brings the pair it was built with; the Settings window offers the update). Needs an approved download.

1. **Download**: the Tor Expert Bundle for Windows x86_64 of the newest stable Tor Browser release, and its three small companions, from `https://dist.torproject.org/torbrowser/<version>/`:
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz`
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz.asc`
   - `sha256sums-signed-build.txt`
   - `sha256sums-signed-build.txt.asc`
   - the Tor Browser Developers key, saved as `key.asc`, from `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290` (step 2 says why)
2. **Verify and extract, in one command** (issue #29; no GnuPG and nothing else to install: it uses the same OpenPGP check as `tools\ChappaaiTorDownload.ps1`, `tools\SgcPgp.cs`). From the checkout, with the bundle and its three companions in one folder under their download names:
   ```
   dotnet run -c Release --project tools\GeoIpExtract -- C:\full\path\tor-expert-bundle-windows-x86_64-<version>.tar.gz --verify --key C:\full\path\key.asc
   ```
   It checks, in this order, and stops at the first that fails:
   1. The key file is the Tor Browser Developers key, `EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`, compared by fingerprint (a key with any other fingerprint is refused). `--key` is the copy fetched live from `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290` (the PowerShell tool prefers it too, so a signing key the Tor Project has withdrawn is noticed). Without `--key` the tool uses Chappa'ai's own copy, `tools\tor-browser-developers.asc`, which was saved earlier and could still trust a signing key withdrawn since: say `--key` for a real refresh.
   2. The signature on `sha256sums-signed-build.txt` is good, made by that key (or one of its signing subkeys); then the same for the bundle's own `.asc`.
   3. `sha256sums-signed-build.txt` names exactly `tor-expert-bundle-windows-x86_64-<version>.tar.gz`, once, with the same SHA-256 as the file (so a validly signed bundle of another release or another architecture is refused).
   4. Both signatures are no more than 90 days old, and the release is not older than the one named in `assets\geoip\NOTICE.txt` (`--allow-older` goes back on purpose).
   5. Only then does it take the lists out, with the hash from the signed list, exactly as before (what is checked there is listed below).

   Exit code 0: the four files are in `assets\geoip` and the tool prints the entry line. Exit code 2: it refused, said why in a sentence and wrote nothing. Exit code 1: the command was wrong. `--out <folder>` writes elsewhere. The tool reads only the files named and downloads nothing. It does not look at whether a newer release exists, or ask a second mirror: use the newest stable release listed at `https://dist.torproject.org/torbrowser/`, and download the four files from there (or the same files from a mirror and compare, if wanted).

   If the bundle was checked some other way (GnuPG by hand, as in the record above), `--sha256 <hash from the signed list>` in place of `--verify` skips the signature steps and holds the file to that hash alone:
   ```
   dotnet run -c Release --project tools\GeoIpExtract -- C:\full\path\tor-expert-bundle-windows-x86_64-<version>.tar.gz --sha256 <hash from the signed list>
   ```
3. **Change the notice** in `THIRD-PARTY-NOTICES.md` (below: the version and the date in the entry), then run `tests\check.ps1`, then commit `assets\geoip` and the notice **in one commit**. `GeoIpShippingTests` fails if the lists are there without the entry, with a half set, or with a manifest that does not match.
4. Reinstall the app on the test PC (the install is what reads the files). Settings then shows "Not counting which countries people connect from." with **Add the list of countries**, for a proxy that was set up without them, or "A newer list of countries is ready" with **Update the list of countries**, for one that has the older pair.

### What the tool refuses (nothing is written, exit code 2)
With `--verify`, first (`TorBundleVerifier`, tested with made-up keys and bundles in `GeoIpVerifyTests`, no network):
- A key file that is not a readable public key with the pinned fingerprint.
- A checksum list or a bundle whose signature is not good: changed after signing, signed by another key or by a key that is not a current signing key of the pinned one, a weak or SHA-1 signature, an expired or future-dated one, a revoked or expired key.
- A signed list that does not name exactly this file once, or names it with another hash.
- A signature over 90 days old (either one), or a release older than the one named in `assets\geoip\NOTICE.txt`.
- A missing, empty, oversized or linked companion file.

Then, with `--verify` or `--sha256`:
- A file not named `tor-expert-bundle-windows-<arch>-<version>.tar.gz`, a link, an empty file or one over 200 MB, or a hash that is not the one given.
- Not a readable tar.gz, one that unpacks to over 512 MB, or one without `data/geoip` and `data/geoip6` each once as a plain file.
- A list the proxy could not read (`GeoIpLists.Problem`: size, plain text, every line a comment or `low,high,CC`, in order, no blank line, at least 1000 ranges).
- A header that does not say all of: converted from the IPFire Location database; `Vendor: IPFire Project`; `License: CC BY-SA 4.0`; obtained from `https://location.ipfire.org/`; the licence terms at `https://creativecommons.org/licenses/by-sa/4.0/`. The expected header is the one on the pair found on the test PC (13 Nov 2026), which is also what the tests use, and which the real 16.0.3 bundle carries.
- Any header line that mentions redistribution, "all rights reserved", non-commercial or no-derivatives terms, proprietary or confidential, "do not copy", internal use, or another data vendor (MaxMind, db-ip, IP2Location). That is a word list, not a legal reading: a header it passes can still need a person's eyes if Tor changes it.
- Lists that do not both say when they were made, or were made at different times; a pair older than the one already in the folder (unless `--allow-older`).

## The notice in `THIRD-PARTY-NOTICES.md`
CC BY-SA 4.0 asks for attribution, a link to the licence and a note of changes (there are none). The files are shipped unchanged and separate from the program, which is distributing the data under its own licence, not adapting it into the GPL program. That is a reading, not legal advice, for the owner to confirm.

Two places hold it, and `GeoIpShippingTests` checks both against `assets\geoip\NOTICE.txt`:

1. In **What Puddle Jumper ships**, a row:

```markdown
| [Tor's country lists](#tors-country-lists) (`geoip`, `geoip6`) | CC BY-SA 4.0 | yes |
```

2. In **Go programs, and the data they use**, before `### Snowflake proxy and its Go modules`, this section. The line after the heading is `NOTICE.txt`'s entry with its two blanks filled in; the template is:

```markdown
### Tor's country lists

**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.

These are data files, not code. Puddle Jumper copies them, unchanged, into the proxy's folder (or, when a tor relay on this PC has a pair of its own, that relay's pair, also unchanged), where the proxy reads them to count the people it helps by country. They are not part of the program's own code and were not changed or added to.
```

   The template line on its own, which the test keeps equal to what the tool writes (`{version}` is the bundle's release number, `{date}` the lists' own date, such as `13 Nov 2026`):

```markdown
**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.
```

## Not done, or not verified
- `GeoIpExtract --verify` (#29) has been run only on made-up keys and bundles, never on a real Tor release (the tests do not download). The first real refresh should be run with it and the result compared with GnuPG once. It does not download, ask a second mirror or look for a newer release, so "newest stable" and "the mirrors agree" stay a person's check.
- The 2 Dec 2026 record's signature check used GnuPG, not `tools\ChappaaiTorDownload.ps1` itself: that script holds the bundle in memory and cannot save it, so it was not run. It checks the same things (the same key by fingerprint, both signatures, the file named once in the signed list, age under 90 days); GnuPG does not apply the script's rule "not older than a release this PC already had", which has no record to compare with here, and the tool's own "not older than the pair already in the folder" had no pair to compare with.
- The licence reading is the headers' own words (CC BY-SA 4.0, IPFire Project) plus the share-alike reasoning above. Tor's source tree, which carries Tor's own statement, was not read. Not legal advice; the owner confirms.
- The pair was taken from one mirror (`dist.torproject.org`), as the script would: the signature and the signed checksum list are what make it trustworthy, and both were checked.
- Chappa'ai's own app (the PowerShell version) does not ship the lists: this change is Puddle Jumper's. A Chappa'ai .exe would copy them the same way and be listed in the table above.
- That the real proxy loads the pair and counts a country was not measured (`docs/elevated-helper.md`, "Country lists", "Not verified"). The country-counts row in the Settings window (it shows "Counting which countries people connect from.", and a screen reader is told the same) was checked on the real shipped files by a test that builds the report from them (`GeoIpBuildOutputTests`), not by pressing the button on a real install.
- The install is not packaged yet (sgc-labs/sgc-shared#6), so nothing yet puts `PuddleJumper.Elevated.exe` and `snowflake\` beside the app: the lists follow the app's output folder, which is what the packaging will copy.
- The build is about 26 MB larger in the output folder (the pair), and the download about 4.7 MB larger (the two files together compress from 26 MB to 4.7 MB with `gzip -9`, measured; the installer's own compression was not measured).
