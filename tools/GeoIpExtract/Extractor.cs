// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PuddleJumper.Core;

namespace GeoIpExtract;

/// <summary>What a run came to. When <see cref="Done"/> is false nothing was written.</summary>
/// <param name="Done">True when the four files were written.</param>
/// <param name="Message">One plain sentence saying what happened, or why not.</param>
/// <param name="Entry">The line for THIRD-PARTY-NOTICES.md when done, else empty.</param>
public sealed record ExtractOutcome(bool Done, string Message, string Entry = "");

/// <summary>
/// Takes <c>data/geoip</c> and <c>data/geoip6</c> out of a Tor Expert Bundle that was downloaded and verified by someone else, and
/// writes the four files the app ships: the two lists unchanged, SHA256SUMS (their pin) and NOTICE.txt. It checks, in this order, and
/// stops at the first that fails without writing anything: the bundle's name and size, that it is not a link, that its SHA-256 is the
/// one given (from the release's signed checksum list), that it is a tar.gz with each list once as a plain file, that each is a list
/// the proxy can read (<see cref="GeoIpLists.Problem(ReadOnlySpan{byte}, bool)"/>), that each header says what the IPFire data's licence
/// says and nothing that forbids redistribution (<see cref="GeoIpLicence"/>), that both were made at the same time, and that they are not
/// older than the pair already in the folder. It reads no network and starts no program.
/// </summary>
public static partial class Extractor
{
    /// <summary>The most of a bundle that is read, packed and unpacked (the real ones are about 30 MB and 100 MB).</summary>
    public const long MaxPackedBytes = 200L * 1024 * 1024, MaxUnpackedBytes = 512L * 1024 * 1024;

    /// <summary>The names the tool writes, in the folder.</summary>
    public const string NoticeName = "NOTICE.txt";

    /// <summary>Does the whole job.</summary>
    /// <param name="bundlePath">The full path of the bundle, named <c>tor-expert-bundle-windows-&lt;arch&gt;-&lt;version&gt;.tar.gz</c> as Tor names it.</param>
    /// <param name="expectedSha256">Its SHA-256 from the release's signed checksum list (64 hex digits).</param>
    /// <param name="outFolder">Where the four files go (assets\geoip).</param>
    /// <param name="allowOlder">Write even when the pair already in the folder is newer.</param>
    /// <param name="mostUnpackedBytes">The most the bundle may unpack to (only a test changes it).</param>
    public static ExtractOutcome Run(string bundlePath, string expectedSha256, string outFolder, bool allowOlder = false, long mostUnpackedBytes = MaxUnpackedBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(bundlePath);
        ArgumentException.ThrowIfNullOrEmpty(outFolder);
        string name = Path.GetFileName(bundlePath);
        Match named = BundleName().Match(name);
        if (!named.Success) { return Refused($"The file is not named like a Tor Expert Bundle for Windows (tor-expert-bundle-windows-x86_64-<version>.tar.gz), so it is not used: {name}"); }
        string version = named.Groups["version"].Value;
        if (!Path.IsPathFullyQualified(bundlePath) || !Path.IsPathFullyQualified(outFolder)) { return Refused("Both paths must be full paths."); }
        if (expectedSha256 is null || !Hex().IsMatch(expectedSha256)) { return Refused("The SHA-256 to check the bundle against must be 64 hex digits."); }
        string expected = expectedSha256.ToLowerInvariant();
        outFolder = Path.TrimEndingDirectorySeparator(outFolder);   // or the folder above "assets\geoip\" would be itself

        byte[] bundle;
        try
        {
            FileInfo info = new(bundlePath);
            if (!info.Exists) { return Refused($"There is no file at {bundlePath}."); }
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { return Refused("The bundle is a link, not the file itself, so it is not used."); }
            if (info.Length is 0 or > MaxPackedBytes) { return Refused("The bundle is empty or larger than any Tor Expert Bundle, so it is not used."); }
            bundle = File.ReadAllBytes(bundlePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Refused($"The bundle could not be read: {e.Message}");
        }
        string actual = Convert.ToHexStringLower(SHA256.HashData(bundle));
        if (actual != expected) { return Refused($"The bundle's SHA-256 is {actual}, not the {expected} it was to be checked against, so it is not used."); }

        byte[]? four, six;
        try
        {
            (four, six, string? why) = Unpack(bundle, mostUnpackedBytes);
            if (why is not null) { return Refused(why); }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or EndOfStreamException or FormatException)
        {
            return Refused($"The bundle is not a tar.gz that can be read ({e.Message}).");
        }

        if (GeoIpLists.Problem(four!, v6: false) is { } badFour) { return Refused($"data/geoip {badFour}."); }
        if (GeoIpLists.Problem(six!, v6: true) is { } badSix) { return Refused($"data/geoip6 {badSix}."); }
        if (GeoIpLicence.Problem(four!) is { } licenceFour) { return Refused($"data/geoip {licenceFour}."); }
        if (GeoIpLicence.Problem(six!) is { } licenceSix) { return Refused($"data/geoip6 {licenceSix}."); }
        DateTime? madeFour = GeoIpLists.GeneratedOn(four!), madeSix = GeoIpLists.GeneratedOn(six!);
        if (madeFour is null || madeSix is null) { return Refused("A list does not say when it was made (its \"# Generated:\" line), so its age cannot be told."); }
        if (madeFour != madeSix) { return Refused("The two lists were not made at the same time, so they are not one pair."); }
        DateTime made = madeFour.Value;

        if (!allowOlder && NewerAlreadyThere(outFolder, made) is { } newer)
        {
            return Refused($"The pair already in the folder was made {Date(newer)}, after this one ({Date(made)}). Use --allow-older only to go back on purpose.");
        }

        string v4Sha = Convert.ToHexStringLower(SHA256.HashData(four!)), v6Sha = Convert.ToHexStringLower(SHA256.HashData(six!));
        string entry = GeoIpNotice.Entry(version, made);
        Dictionary<string, byte[]> files = new(StringComparer.Ordinal)
        {
            [GeoIpLists.V4Name] = four!,
            [GeoIpLists.V6Name] = six!,
            [GeoIpManifest.FileName] = Encoding.ASCII.GetBytes(GeoIpManifest.Write(v4Sha, v6Sha)),
            [NoticeName] = Encoding.ASCII.GetBytes(GeoIpNotice.Notice(name, actual, version, made, v4Sha, v6Sha, four!.Length, six!.Length)),
        };
        if (WriteAll(outFolder, files) is { } failed) { return new ExtractOutcome(false, failed); }
        return new ExtractOutcome(true, $"Wrote geoip, geoip6, {GeoIpManifest.FileName} and {NoticeName} to {outFolder} (lists made {Date(made)}, from Tor Expert Bundle {version}).", entry);
    }

    /// <summary>The release number in a bundle's file name (<c>tor-expert-bundle-windows-x86_64-16.0.3.tar.gz</c> gives <c>16.0.3</c>), or null when it is not named like one.</summary>
    internal static string? BundleVersion(string fileName) => BundleName().Match(fileName) is { Success: true } m ? m.Groups["version"].Value : null;

    private static ExtractOutcome Refused(string why) => new(false, why + " Nothing was written.");

    private static string Date(DateTime when) => when.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The date of the pair already in the folder when it is newer than <paramref name="made"/>, else null.</summary>
    private static DateTime? NewerAlreadyThere(string folder, DateTime made)
    {
        try
        {
            string four = Path.Combine(folder, GeoIpLists.V4Name), six = Path.Combine(folder, GeoIpLists.V6Name);
            if (!File.Exists(four) || !File.Exists(six)) { return null; }
            DateTime? a = GeoIpLists.GeneratedOn(Head(four)), b = GeoIpLists.GeneratedOn(Head(six));
            DateTime? had = a is { } x && b is { } y ? (x < y ? x : y) : null;
            return had is { } d && d > made ? d : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static byte[] Head(string path)
    {
        using FileStream stream = File.OpenRead(path);
        byte[] head = new byte[GeoIpLists.HeaderBytes];
        int got = stream.Read(head, 0, head.Length);
        return head[..got];
    }

    /// <summary>The two lists of the bundle, or why they cannot be had (each exactly once, as a plain file, at most 64 MB, inside a bundle that unpacks to at most <see cref="MaxUnpackedBytes"/>).</summary>
    private static (byte[]? Four, byte[]? Six, string? Why) Unpack(byte[] bundle, long mostUnpackedBytes)
    {
        using MemoryStream packed = new(bundle, writable: false);
        using GZipStream gzip = new(packed, CompressionMode.Decompress);
        using BoundedStream unpacked = new(gzip, mostUnpackedBytes);
        using TarReader tar = new(unpacked);
        byte[]? four = null, six = null;
        string? why = null;
        for (TarEntry? entry = tar.GetNextEntry(); entry is not null; entry = tar.GetNextEntry())
        {
            string entryName = entry.Name.Replace('\\', '/');
            while (entryName.StartsWith("./", StringComparison.Ordinal)) { entryName = entryName[2..]; }
            string list = entryName switch { "data/geoip" => GeoIpLists.V4Name, "data/geoip6" => GeoIpLists.V6Name, _ => string.Empty };
            if (list.Length == 0) { continue; }
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null) { why ??= $"{entryName} is not a plain file in the bundle."; continue; }
            if (entry.Length > GeoIpLists.MaxBytes) { why ??= $"{entryName} is larger than a country list can be."; continue; }
            using MemoryStream data = new((int)entry.Length);
            entry.DataStream.CopyTo(data);
            byte[] bytes = data.ToArray();
            if (list == GeoIpLists.V4Name)
            {
                if (four is not null) { why ??= "The bundle has data/geoip more than once."; }
                four = bytes;
            }
            else
            {
                if (six is not null) { why ??= "The bundle has data/geoip6 more than once."; }
                six = bytes;
            }
        }
        if (why is null && four is null) { why = "The bundle has no data/geoip."; }
        if (why is null && six is null) { why = "The bundle has no data/geoip6."; }
        return (four, six, why);
    }

    /// <summary>Writes every file next to its final name first and moves them into place only when all were written; returns why not, or null.</summary>
    private static string? WriteAll(string folder, Dictionary<string, byte[]> files)
    {
        List<string> temps = [];
        bool moving = false;
        try
        {
            if (!Directory.Exists(folder))
            {
                string? parent = Path.GetDirectoryName(folder);
                if (parent is null || !Directory.Exists(parent)) { return $"The folder {folder} cannot be made, because the one above it is not there. Nothing was written."; }
                _ = Directory.CreateDirectory(folder);
            }
            foreach ((string name, byte[] bytes) in files)
            {
                string temp = Path.Combine(folder, name + ".tmp");
                File.WriteAllBytes(temp, bytes);
                temps.Add(temp);
            }
            moving = true;
            foreach (string name in files.Keys) { File.Move(Path.Combine(folder, name + ".tmp"), Path.Combine(folder, name), overwrite: true); }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return moving
                ? $"The files could not all be put in place ({e.Message}). Some may have been replaced: run the tool again."
                : $"The files could not be written ({e.Message}). Nothing was written.";
        }
        finally
        {
            foreach (string temp in temps)
            {
                try { File.Delete(temp); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a leftover .tmp is harmless and ignored by git */ }
            }
        }
    }

    [GeneratedRegex(@"^tor-expert-bundle-windows-(?:x86_64|i686|aarch64)-(?<version>\d+\.\d+(?:\.\d+)?)\.tar\.gz\z", RegexOptions.CultureInvariant)]
    private static partial Regex BundleName();

    [GeneratedRegex(@"^[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Hex();

    /// <summary>A stream that refuses to give more than a limit (a decompression bomb ends here, not in memory).</summary>
    private sealed class BoundedStream(Stream inner, long limit) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int got = inner.Read(buffer, offset, count);
            _read += got;
            return _read > limit ? throw new InvalidDataException("It unpacks to more than any Tor Expert Bundle does.") : got;
        }

        public override int Read(Span<byte> buffer)
        {
            int got = inner.Read(buffer);
            _read += got;
            return _read > limit ? throw new InvalidDataException("It unpacks to more than any Tor Expert Bundle does.") : got;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
