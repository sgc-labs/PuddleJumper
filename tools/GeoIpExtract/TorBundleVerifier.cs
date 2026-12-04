// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GeoIpExtract;

/// <summary>What <see cref="TorBundleVerifier.Verify"/> came to.</summary>
/// <param name="Ok">True when every check passed.</param>
/// <param name="Message">One plain sentence: what was checked, or the first thing that failed.</param>
/// <param name="Sha256">When <see cref="Ok"/>: the bundle's SHA-256 as the release's signed checksum list gives it (lower case), else empty.</param>
public sealed record VerifyOutcome(bool Ok, string Message, string Sha256 = "");

/// <summary>
/// Checks a Tor Expert Bundle that was downloaded by hand, with no network and no other program (issue #185): the same checks as
/// <c>tools\ChappaaiTorDownload.ps1</c>, made with the same OpenPGP code (<c>tools\SgcPgp.cs</c>), not with GnuPG. In this order, stopping
/// at the first that fails:
/// the key file is the Tor Browser Developers key (pinned by fingerprint); the checksum list's signature is good, by that key; the bundle's
/// signature is good, by that key; the checksum list names exactly this bundle's file name, once, with this file's SHA-256 (so a validly
/// signed bundle of another release, or another architecture, is refused); both signatures are not over 90 days old; and the release is not
/// older than the one whose lists are already in the folder. The hash it returns is the one the signed list gives, which
/// <see cref="Extractor.Run"/> then holds the file to again, so the file cannot be swapped in between.
/// </summary>
public static partial class TorBundleVerifier
{
    /// <summary>The Tor Browser Developers (signing key) primary key's fingerprint: the only key whose signature is accepted.</summary>
    public const string PinnedFingerprint = "EF6E286DDA85EA2A4BA7DE684E2C6E8793298290";

    /// <summary>A signature older than this is refused (the same limit as <c>ChappaaiTorDownload.ps1</c>): a stale mirror or a replayed old release.</summary>
    public const int MostSignatureAgeDays = 90;

    /// <summary>The name Tor gives each release's signed list of file hashes (its <c>.asc</c> is the signature).</summary>
    public const string SumsName = "sha256sums-signed-build.txt";

    private const long MostKeyBytes = 1024 * 1024, MostSignatureBytes = 64 * 1024, MostSumsBytes = 1024 * 1024;

    /// <summary>Checks the four files against the key. Reads only the files it is given.</summary>
    /// <param name="bundlePath">The full path of <c>tor-expert-bundle-windows-&lt;arch&gt;-&lt;version&gt;.tar.gz</c>.</param>
    /// <param name="bundleSignaturePath">Its <c>.asc</c>.</param>
    /// <param name="sumsPath">The release's <c>sha256sums-signed-build.txt</c>.</param>
    /// <param name="sumsSignaturePath">Its <c>.asc</c>.</param>
    /// <param name="keyPath">The Tor Browser Developers key (armoured public key; <c>tools\tor-browser-developers.asc</c> is Midway's copy).</param>
    /// <param name="outFolder">Where the lists will go: the release is refused when the notice there names a newer one. Null skips that check.</param>
    /// <param name="now">The current time (a test passes a fixed one).</param>
    /// <param name="pinnedFingerprint">The fingerprint the key must have: always <see cref="PinnedFingerprint"/> except in a test, which signs with a made-up key.</param>
    public static VerifyOutcome Verify(string bundlePath, string bundleSignaturePath, string sumsPath, string sumsSignaturePath, string keyPath, string? outFolder, DateTimeOffset now, string pinnedFingerprint = PinnedFingerprint)
    {
        ArgumentException.ThrowIfNullOrEmpty(pinnedFingerprint);
        string name = Path.GetFileName(bundlePath);
        string? version = Extractor.BundleVersion(name);
        if (version is null) { return Fail($"The file is not named like a Tor Expert Bundle for Windows (tor-expert-bundle-windows-x86_64-<version>.tar.gz), so it is not used: {name}"); }

        string key, bundleSig, sumsSig;
        byte[] sums, bundle;
        try
        {
            key = Encoding.ASCII.GetString(Read(keyPath, "key file", MostKeyBytes));
            bundleSig = Encoding.ASCII.GetString(Read(bundleSignaturePath, "bundle's signature", MostSignatureBytes));
            sums = Read(sumsPath, "checksum list", MostSumsBytes);
            sumsSig = Encoding.ASCII.GetString(Read(sumsSignaturePath, "checksum list's signature", MostSignatureBytes));
            bundle = Read(bundlePath, "bundle", Extractor.MostPackedBytes);
        }
        catch (VerifyException e)
        {
            return Fail(e.Message);
        }

        try { _ = MidwayPgp.SigningKeyFingerprints(key, pinnedFingerprint); }
        catch (Exception e) when (e is InvalidDataException or FormatException or ArgumentException or IndexOutOfRangeException or InvalidOperationException)
        {
            return Fail($"The key file is not the Tor Browser Developers key ({pinnedFingerprint}) as a readable public key: {e.Message}");
        }

        long nowUnix = now.ToUnixTimeSeconds();
        if (MidwayPgp.VerifyDetached(key, pinnedFingerprint, sumsSig, sums, nowUnix) is { Length: > 0 } badSums) { return Fail($"The checksum list's signature is not good, so nothing in it can be trusted: {badSums}."); }
        if (MidwayPgp.VerifyDetached(key, pinnedFingerprint, bundleSig, bundle, nowUnix) is { Length: > 0 } badBundle) { return Fail($"The bundle's signature is not good: {badBundle}."); }

        if (SumsProblem(Encoding.ASCII.GetString(sums), name, Convert.ToHexStringLower(SHA256.HashData(bundle)), out string signed) is { } badList) { return Fail(badList); }

        long bundleSigned, sumsSigned;
        try
        {
            bundleSigned = MidwayPgp.SignatureTime(bundleSig);
            sumsSigned = MidwayPgp.SignatureTime(sumsSig);
        }
        catch (Exception e) when (e is InvalidDataException or FormatException)
        {
            return Fail($"A signature's time could not be read: {e.Message}.");
        }
        long oldest = Math.Min(bundleSigned, sumsSigned);
        if (nowUnix - oldest > MostSignatureAgeDays * 86400L)
        {
            return Fail($"The release was signed {Date(DateTimeOffset.FromUnixTimeSeconds(oldest))}, over {MostSignatureAgeDays} days ago, so it looks out of date or replayed. Download the newest release.");
        }
        if (outFolder is not null && NewerNamed(outFolder, version) is { } newer)
        {
            return Fail($"The lists already in the folder are from Tor Expert Bundle {newer}, newer than {version}, so this looks like an old release. Use --allow-older only to go back on purpose.");
        }
        return new VerifyOutcome(true, $"Verified: the checksum list and the bundle are both signed by the Tor Browser Developers key ({pinnedFingerprint}), the signed list names {name} with this file's SHA-256, and the release was signed {Date(DateTimeOffset.FromUnixTimeSeconds(oldest))}.", signed);
    }

    /// <summary>
    /// Null when the signed list (lines as <c>sha256sum</c> writes them: 64 hex digits, a space, a space or <c>*</c>, the file name) names exactly
    /// <paramref name="name"/> once with <paramref name="fileSha"/>; else why not. <paramref name="signed"/> is that hash.
    /// </summary>
    internal static string? SumsProblem(string sums, string name, string fileSha, out string signed)
    {
        signed = string.Empty;
        List<string> hits = [];
        foreach (string line in sums.Split('\n'))
        {
            Match m = SumsLine().Match(line.TrimEnd('\r'));
            if (m.Success && string.Equals(m.Groups["name"].Value, name, StringComparison.Ordinal)) { hits.Add(m.Groups["sha"].Value.ToLowerInvariant()); }
        }
        if (hits.Count == 0) { return $"The release's signed checksum list does not name {name}, so the file is from another release than the one listed."; }
        if (hits.Count > 1) { return $"The release's signed checksum list names {name} more than once, so it is not used."; }
        if (hits[0] != fileSha) { return $"{name} is not the file the release's signed checksum list names (the list says {hits[0]}, the file is {fileSha})."; }
        signed = hits[0];
        return null;
    }

    /// <summary>The release number the folder's NOTICE.txt names when it is newer than <paramref name="version"/>, else null.</summary>
    private static string? NewerNamed(string folder, string version)
    {
        try
        {
            string path = Path.Combine(folder, Extractor.NoticeName);
            FileInfo info = new(path);
            if (!info.Exists || info.Length > 64 * 1024) { return null; }
            Match m = NoticeVersion().Match(File.ReadAllText(path));
            if (!m.Success) { return null; }
            string had = m.Groups["version"].Value;
            return Version.TryParse(had, out Version? old) && Version.TryParse(version, out Version? now) && old > now ? had : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Date(DateTimeOffset when) => when.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static VerifyOutcome Fail(string why) => new(false, why + " Nothing was written.");

    /// <summary>The whole file, which must be there, a plain file (not a link), not empty and not over the limit.</summary>
    private static byte[] Read(string path, string what, long most)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) { throw new VerifyException($"The path of the {what} must be a full path."); }
            FileInfo info = new(path);
            if (!info.Exists) { throw new VerifyException($"There is no {what} at {path}."); }
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { throw new VerifyException($"The {what} is a link, not the file itself, so it is not used."); }
            if (info.Length is 0 || info.Length > most) { throw new VerifyException($"The {what} is empty or larger than any real one, so it is not used."); }
            return File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new VerifyException($"The {what} could not be read: {e.Message}");
        }
    }

    [GeneratedRegex(@"^(?<sha>[0-9a-fA-F]{64}) [ *](?<name>\S+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SumsLine();

    [GeneratedRegex(@"from the Tor Expert Bundle (?<version>\d+\.\d+(?:\.\d+)?),", RegexOptions.CultureInvariant)]
    private static partial Regex NoticeVersion();

    private sealed class VerifyException(string message) : Exception(message);
}
