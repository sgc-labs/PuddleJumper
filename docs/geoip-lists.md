# Country lists

Puddle Jumper counts the people it helps by country, using the Tor Project's two lists, `geoip` and `geoip6`. They ship inside the install, unchanged. Nothing downloads them later.

## How it works

- `assets\geoip` holds four files, written together by `tools\GeoIpExtract`: the two lists, `SHA256SUMS` (the pin) and `NOTICE.txt` (where they came from).
- The build puts the pin inside `PuddleJumper.Core`. `src\PuddleJumper.Publish.targets` is the only place that copies the lists into the install.
- Installing Puddle Jumper puts the lists in the sharing program's folder, and an update that replaces the sharing program puts newer ones in. The helper does it. It uses the install's pair only when both files match the pin and only administrators can change the folder. It uses no network.
- `snowflake-geoip` adds or updates the lists for sharing that is already set up. A person would press **Add the list of countries** or **Update the list of countries** in Settings, but Settings hides that part for now (#249). For that button, the lists of a Tor relay on the same PC are tried first, and only when administrators alone can change them, every folder above them and the relay's settings file.
- Every list is checked before it is written, whatever it came from (`GeoIpLists.Problem`): its size, its lines and the order of its ranges. A blank line is refused, because the sharing program's reader crashes on one.
- The sharing program reads the lists only when it starts. So a newer pair stops it for a moment, and the people connected at that moment move to another volunteer. The app says so before it asks.
- Without the lists sharing works the same, and every person counts as `??`.

The pin catches a damaged or mixed-up install. It does not guard against someone who can change the installed program, since the pin is in there too.

## Refresh the lists

A monthly check (`.github/workflows/geoip-freshness.yml`) opens an issue when Tor has newer lists. It changes nothing.

1. From the newest stable folder at `https://dist.torproject.org/torbrowser/`, download these into one folder:
   - `tor-expert-bundle-windows-x86_64-<version>.tar.gz` and its `.asc`
   - `sha256sums-signed-build.txt` and its `.asc`
   - the Tor Browser Developers key, saved as `key.asc`, from `https://keys.openpgp.org/vks/v1/by-fingerprint/EF6E286DDA85EA2A4BA7DE684E2C6E8793298290`
2. Check the bundle and take the lists out:

   ```
   dotnet run -c Release --project tools\GeoIpExtract -- C:\full\path\tor-expert-bundle-windows-x86_64-<version>.tar.gz --verify --key C:\full\path\key.asc
   ```

3. Read the header of each list again. The licence must still be CC BY-SA 4.0.
4. Put the new version and date in `THIRD-PARTY-NOTICES.md` (below), and commit it together with `assets\geoip`. `GeoIpShippingTests` fails if they do not match.

Always give `--key`. Without it, the tool uses the saved copy of the key, which could still trust a signing key the Tor Project has withdrawn.

### What the tool checks

Exit code 0 means the four files were written. 2 means the tool refused and wrote nothing. 1 means the command was wrong. It refuses:

- a key with any other fingerprint, or a signature that is not good, on the bundle or on the checksum list;
- a signed list that does not name this exact file once, with this hash;
- a signature over 90 days old, or a release or list older than the one here (`--allow-older` goes back on purpose);
- a list the sharing program could not read, or two lists made at different times;
- a header without the expected source and licence, or with words that limit sharing it. This is a word list, not legal advice.

`--sha256 <hash>` in place of `--verify` skips the signatures. Use it only when the bundle was checked another way.

## The lists here now

| | |
|---|---|
| Bundle | `tor-expert-bundle-windows-x86_64-16.0.3.tar.gz`, downloaded 2 Dec 2026 |
| Bundle SHA-256 | `b70cabe2b93b5b1fd144466e42afaabe7a1a470228912657b3b5776e9cb7a9f1` |
| Signatures | bundle and checksum list, both good and made 24 Nov 2026, checked with GnuPG 2.4.9 against the key above (signing subkey `022DA248432D2A0E0F54E65E316C1FACD62D07D9`) |
| Lists | made 13 Nov 2026; sizes and hashes are in `assets\geoip\NOTICE.txt` |

## Licence

The lists are made from the IPFire Location database, under CC BY-SA 4.0. Their own headers say so, and so does [IPFire](https://www.ipfire.org/location/why) (read 3 Dec 2026). We ship them unchanged, as separate files, with their headers and a notice. The Tor Project's own statement about these files was not read.

`THIRD-PARTY-NOTICES.md` holds the notice in two places. In **What Puddle Jumper ships**:

```markdown
| [Tor's country lists](#tors-country-lists) (`geoip`, `geoip6`) | CC BY-SA 4.0 | yes |
```

In **Go programs, and the data they use**, before `### Snowflake proxy and its Go modules`:

```markdown
### Tor's country lists

**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle {version}, converted by the Tor Project from the IPFire Location database, made {date}. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.

These are data files, not code. Puddle Jumper copies them, unchanged, into the proxy's folder (or, when a tor relay on this PC has a pair of its own, that relay's pair, also unchanged), where the proxy reads them to count the people it helps by country. They are not part of the program's own code and were not changed or added to.
```

## Not checked yet

- `--verify` has run only on made-up keys and bundles. At the first real refresh, compare its answer with GnuPG once.
- The tool does not look for a newer release or ask a second mirror. A person does.
- That a real run loads the lists and counts a country was not measured. The program's log has a line only when the lists are missing or could not be read.
