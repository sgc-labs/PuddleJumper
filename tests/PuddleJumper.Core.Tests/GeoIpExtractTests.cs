// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GeoIpExtract;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The tool that writes assets\geoip from a Tor Expert Bundle that was verified by someone else (tools\GeoIpExtract): it refuses, and
/// writes nothing, unless the file is the one it was told, holds each list once as a plain file, the lists are ones the proxy can read, and
/// the headers say what the IPFire data's licence says. Every bundle here is made up (a real one is 30 MB); none is downloaded.
/// </summary>
public sealed class GeoIpExtractTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private const string BundleName = "tor-expert-bundle-windows-x86_64-15.0.3.tar.gz";

    internal static byte[] Tgz(params (string Name, byte[] Data, TarEntryType Type)[] entries)
    {
        using MemoryStream packed = new();
        using (GZipStream gzip = new(packed, CompressionLevel.Fastest, leaveOpen: true))
        using (TarWriter tar = new(gzip, TarEntryFormat.Pax, leaveOpen: false))
        {
            foreach ((string name, byte[] data, TarEntryType type) in entries)
            {
                PaxTarEntry entry = new(type, name);
                if (type == TarEntryType.SymbolicLink) { entry.LinkName = "elsewhere"; }
                else { entry.DataStream = new MemoryStream(data); }
                tar.WriteEntry(entry);
            }
        }
        return packed.ToArray();
    }

    internal static (string, byte[], TarEntryType) File_(string name, byte[] data) => (name, data, TarEntryType.RegularFile);

    internal static byte[] Real(GeoIpFiles? pair = null)
    {
        pair ??= GeoIpTestLists.IpFirePair(Made);
        return Tgz(File_("tor/tor.exe", [1, 2, 3]), File_("data/torrc-defaults", Encoding.ASCII.GetBytes("x")), File_("data/geoip", pair.V4), File_("data/geoip6", pair.V6));
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The bundle in a folder of its own, run through the tool into <c>out</c> beside it; the outcome and the folder.</summary>
    private static ExtractOutcome Go(TestFolder folder, byte[] bundle, string? sha = null, string name = BundleName, bool allowOlder = false, long mostUnpacked = Extractor.MaxUnpackedBytes)
    {
        string path = folder.Combine(name);
        File.WriteAllBytes(path, bundle);
        return Extractor.Run(path, sha ?? Sha(bundle), folder.Combine("out"), allowOlder, mostUnpacked);
    }

    /// <summary>A folder that is not there yet is made, however its path is written.</summary>
    [Theory]
    [InlineData("out")]
    [InlineData("out\\")]
    [InlineData("out/")]
    public void TheFolderMayBeGivenWithASeparatorAtItsEnd(string given)
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        string path = folder.Combine(BundleName);
        File.WriteAllBytes(path, bundle);
        ExtractOutcome outcome = Extractor.Run(path, Sha(bundle), Path.GetDirectoryName(path) + Path.DirectorySeparatorChar + given);
        Assert.True(outcome.Done, outcome.Message);
        Assert.Equal(4, Written(folder).Length);
    }

    private static string[] Written(TestFolder folder) => Directory.Exists(folder.Combine("out")) ? [.. Directory.GetFiles(folder.Combine("out")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)] : [];

    private static void AssertRefused(TestFolder folder, ExtractOutcome outcome, string expected)
    {
        Assert.False(outcome.Done, outcome.Message);
        Assert.Contains(expected, outcome.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was written.", outcome.Message, StringComparison.Ordinal);
        Assert.Empty(Written(folder));
    }

    // ---- a good bundle

    [Fact]
    public void AGoodBundleWritesListsManifestAndNotice()
    {
        using TestFolder folder = new();
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        ExtractOutcome outcome = Go(folder, Real(pair));
        Assert.True(outcome.Done, outcome.Message);
        Assert.Equal(["NOTICE.txt", "SHA256SUMS", "geoip", "geoip6"], Written(folder));
        Assert.Equal(pair.V4, File.ReadAllBytes(folder.Combine("out", "geoip")));   // byte for byte
        Assert.Equal(pair.V6, File.ReadAllBytes(folder.Combine("out", "geoip6")));
        GeoIpPin pin = GeoIpManifest.Parse(File.ReadAllText(folder.Combine("out", "SHA256SUMS")))!;
        Assert.Equal((Sha(pair.V4), Sha(pair.V6)), (pin.V4Sha256, pin.V6Sha256));
        Assert.True(pin.Matches(pair));
    }

    [Fact]
    public void TheNoticeNamesTheEntryBundleAndLicence()
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        ExtractOutcome outcome = Go(folder, bundle);
        string notice = File.ReadAllText(folder.Combine("out", "NOTICE.txt"));
        string entry = "**Tor's country lists (`geoip`, `geoip6`)**, from the Tor Expert Bundle 15.0.3, converted by the Tor Project from the IPFire Location database, made 13 Nov 2026. IPFire Project, https://location.ipfire.org/. Licence: Creative Commons Attribution-ShareAlike 4.0 International, https://creativecommons.org/licenses/by-sa/4.0/. The files are shipped unchanged, with their headers.";
        Assert.Equal(entry, outcome.Entry);
        Assert.Single(notice.Split('\n'), line => line == entry);   // the line a test finds in THIRD-PARTY-NOTICES.md too
        Assert.Contains(BundleName, notice, StringComparison.Ordinal);
        Assert.Contains(Sha(bundle), notice, StringComparison.Ordinal);
        Assert.Contains("CC BY-SA 4.0", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAppAcceptsTheFilesItWrites()
    {
        using TestFolder folder = new();
        Assert.True(Go(folder, Real()).Done);
        GeoIpPin? pin = GeoIpManifest.Parse(File.ReadAllText(folder.Combine("out", "SHA256SUMS")));
        PinnedGeoIpSource source = new(new FileReader(), folder.Combine("out", "geoip"), folder.Combine("out", "geoip6"), pin);
        GeoIpFiles? got = await source.FetchAsync(CancellationToken.None);
        Assert.NotNull(got);
        Assert.Null(GeoIpLists.Problem(got));
        Assert.Equal(Made, got.Generated);
    }

    private sealed class FileReader : IGeoIpFileReader
    {
        public byte[]? Read(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    [Fact]
    public void ANewerPairReplacesOldAndARerunIsHarmless()
    {
        using TestFolder folder = new();
        Assert.True(Go(folder, Real()).Done);
        string before = File.ReadAllText(folder.Combine("out", "SHA256SUMS"));
        Assert.True(Go(folder, Real()).Done);
        Assert.Equal(before, File.ReadAllText(folder.Combine("out", "SHA256SUMS")));
        GeoIpFiles newer = GeoIpTestLists.IpFirePair(Made.AddDays(30));
        Assert.True(Go(folder, Real(newer)).Done);
        Assert.Equal(newer.V4, File.ReadAllBytes(folder.Combine("out", "geoip")));
        Assert.Empty(Directory.GetFiles(folder.Combine("out"), "*.tmp"));
    }

    [Fact]
    public void AnOlderPairIsRefusedUnlessAllowed()
    {
        using TestFolder folder = new();
        GeoIpFiles newer = GeoIpTestLists.IpFirePair(Made.AddDays(30));
        Assert.True(Go(folder, Real(newer)).Done);
        byte[] keep = File.ReadAllBytes(folder.Combine("out", "geoip"));
        ExtractOutcome refused = Go(folder, Real());
        Assert.False(refused.Done);
        Assert.Contains("already in the folder was made 13 Dec 2026", refused.Message, StringComparison.Ordinal);
        Assert.Equal(keep, File.ReadAllBytes(folder.Combine("out", "geoip")));   // untouched
        Assert.True(Go(folder, Real(), allowOlder: true).Done);
        Assert.Equal(GeoIpTestLists.IpFirePair(Made).V4, File.ReadAllBytes(folder.Combine("out", "geoip")));
    }

    // ---- the file is the one that was verified

    [Fact]
    public void AWrongOrMalformedHashIsRefused()
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        string other = Sha([1, 2, 3]);
        AssertRefused(folder, Go(folder, bundle, sha: other), "not the " + other);
        AssertRefused(folder, Go(folder, bundle, sha: Sha(bundle).ToUpperInvariant() + "0"), "64 hex digits");
        AssertRefused(folder, Go(folder, bundle, sha: "abc"), "64 hex digits");
        Assert.True(Go(folder, bundle, sha: Sha(bundle).ToUpperInvariant()).Done);   // capitals are the same number
    }

    [Theory]
    [InlineData("geoip.tar.gz")]
    [InlineData("tor-expert-bundle-windows-x86_64-15.0.3.zip")]
    [InlineData("tor-expert-bundle-linux-x86_64-15.0.3.tar.gz")]
    [InlineData("tor-expert-bundle-windows-x86_64-15.0a4.tar.gz")]
    [InlineData("tor-expert-bundle-windows-x86_64-15.0.3.tar.gz.asc")]
    [InlineData("TOR-EXPERT-BUNDLE-WINDOWS-X86_64-15.0.3.TAR.GZ")]
    public void ANameUnlikeAWindowsBundleReleaseIsRefused(string name)
    {
        using TestFolder folder = new();
        AssertRefused(folder, Go(folder, Real(), name: name), "not named like a Tor Expert Bundle");
    }

    [Fact]
    public void AMissingEmptyOrOversizedBundleIsRefused()
    {
        using TestFolder folder = new();
        ExtractOutcome missing = Extractor.Run(folder.Combine(BundleName), new string('a', 64), folder.Combine("out"));
        AssertRefused(folder, missing, "There is no file");
        File.WriteAllBytes(folder.Combine(BundleName), []);
        AssertRefused(folder, Extractor.Run(folder.Combine(BundleName), Sha([]), folder.Combine("out")), "empty or larger");
    }

    [SymlinkFact]
    public void ALinkInPlaceOfTheBundleIsRefused()
    {
        using TestFolder folder = new();
        string real = folder.Combine("real.bin");
        byte[] bundle = Real();
        File.WriteAllBytes(real, bundle);
        File.CreateSymbolicLink(folder.Combine(BundleName), real);
        AssertRefused(folder, Extractor.Run(folder.Combine(BundleName), Sha(bundle), folder.Combine("out")), "is a link");
    }

    [Fact]
    public void RelativePathsAreRefused()
    {
        using TestFolder folder = new();
        ExtractOutcome outcome = Extractor.Run(BundleName, new string('a', 64), folder.Combine("out"));
        AssertRefused(folder, outcome, "full paths");
    }

    // ---- what is inside

    [Fact]
    public void ABundleThatIsNotATarGzIsRefused()
    {
        using TestFolder folder = new();
        AssertRefused(folder, Go(folder, [.. "this is not a gzip file"u8]), "not a tar.gz that can be read");
        byte[] real = Real();
        AssertRefused(folder, Go(folder, real[..(real.Length / 2)]), "not a tar.gz that can be read");   // cut short
    }

    [Fact]
    public void AMissingDoubledOrLinkedListIsRefused()
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        using TestFolder one = new();
        AssertRefused(one, Go(one, Tgz(File_("data/geoip", pair.V4))), "no data/geoip6");
        using TestFolder two = new();
        AssertRefused(two, Go(two, Tgz(File_("data/geoip6", pair.V6))), "no data/geoip.");
        using TestFolder twice = new();
        AssertRefused(twice, Go(twice, Tgz(File_("data/geoip", pair.V4), File_("data/geoip", pair.V4), File_("data/geoip6", pair.V6))), "more than once");
        using TestFolder link = new();
        AssertRefused(link, Go(link, Tgz(("data/geoip", [], TarEntryType.SymbolicLink), File_("data/geoip6", pair.V6))), "not a plain file");
        using TestFolder elsewhere = new();
        AssertRefused(elsewhere, Go(elsewhere, Tgz(File_("tor/data/geoip", pair.V4), File_("other/data/geoip6", pair.V6))), "no data/geoip.");   // only data/ at the top
    }

    [Fact]
    public void AListNamedWithALeadingDotSlashIsStillFound()
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        using TestFolder folder = new();
        Assert.True(Go(folder, Tgz(File_("./data/geoip", pair.V4), File_("./data/geoip6", pair.V6))).Done);
    }

    [Fact]
    public void ABundleThatUnpacksTooLargeIsRefused()
    {
        using TestFolder folder = new();
        byte[] big = Tgz(File_("tor/big.bin", new byte[3_000_000]), File_("data/geoip", GeoIpTestLists.IpFirePair(Made).V4), File_("data/geoip6", GeoIpTestLists.IpFirePair(Made).V6));
        AssertRefused(folder, Go(folder, big, mostUnpacked: 1_000_000), "unpacks to more than");
    }

    [Fact]
    public void AListThatIsNotOneTheProxyCanReadIsRefused()
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        using TestFolder blank = new();
        byte[] withBlank = GeoIpTestLists.WithLine(pair.V4, 30, string.Empty);
        AssertRefused(blank, Go(blank, Real(new GeoIpFiles(withBlank, pair.V6, "x"))), "data/geoip has a blank line");
        using TestFolder small = new();
        AssertRefused(small, Go(small, Real(new GeoIpFiles(pair.V4, GeoIpTestLists.MakeIpFire(true, Made, ranges: 10), "x"))), "data/geoip6 is too small");
    }

    // ---- the licence, from the files' own headers

    [Fact]
    public void ListsWhoseHeadersSayWhatIsExpectedPass()
    {
        GeoIpFiles pair = GeoIpTestLists.IpFirePair(Made);
        Assert.Null(GeoIpLicence.Problem(pair.V4));
        Assert.Null(GeoIpLicence.Problem(pair.V6));
        // a line Tor adds that says nothing about rights does not stop it
        Assert.Null(GeoIpLicence.Problem(GeoIpTestLists.MakeIpFire(false, Made, extraHeader: ["# Converted again by a friendly tool"])));
    }

    public static TheoryData<string, string> WrongHeaders => new()
    {
        { "Vendor:    IPFire Project", "Vendor:    Somebody Else" },
        { "Vendor:    IPFire Project", "Vendor:    IPFire Project Ltd" },
        { "License:   CC BY-SA 4.0", "License:   CC BY-SA 3.0" },
        { "License:   CC BY-SA 4.0", "License:   CC BY-NC-SA 4.0" },
        { "License:   CC BY-SA 4.0", "License:   All rights reserved" },
        { "# This file has been converted from the IPFire Location database", "# This file has been converted from the MaxMind GeoLite database" },
        { "# This database has been obtained from https://location.ipfire.org/", "# This database has been obtained from https://example.com/" },
        { "# Find the full license terms at https://creativecommons.org/licenses/by-sa/4.0/", "# Find the full license terms at https://example.com/" },
    };

    [Theory]
    [MemberData(nameof(WrongHeaders))]
    public void AListWithAWrongHeaderIsRefused(string was, string instead)
    {
        using TestFolder folder = new();
        byte[] four = GeoIpTestLists.MakeIpFire(false, Made, changeHeader: line => line.Trim('#', ' ') == was.Trim('#', ' ') ? "# " + instead.Trim('#', ' ') : line);
        AssertRefused(folder, Go(folder, Real(new GeoIpFiles(four, GeoIpTestLists.MakeIpFire(true, Made), "x"))), "data/geoip ");
    }

    [Theory]
    [InlineData("# Vendor:    IPFire Project")]
    [InlineData("# This database has been obtained from https://location.ipfire.org/")]
    [InlineData("# License:   CC BY-SA 4.0")]
    [InlineData("# This file has been converted from the IPFire Location database")]
    [InlineData("# Find the full license terms at https://creativecommons.org/licenses/by-sa/4.0/")]
    public void AListMissingAnAttributionLineIsRefused(string removed)
    {
        using TestFolder folder = new();
        byte[] six = GeoIpTestLists.MakeIpFire(true, Made, changeHeader: line => line == removed ? null : line);
        AssertRefused(folder, Go(folder, Real(new GeoIpFiles(GeoIpTestLists.MakeIpFire(false, Made), six, "x"))), "data/geoip6 ");
    }

    [Theory]
    [InlineData("# Do not redistribute this file.")]
    [InlineData("# Redistribution is prohibited without permission.")]
    [InlineData("# Copyright IPFire. All rights reserved.")]
    [InlineData("# For non-commercial use only.")]
    [InlineData("# Proprietary and confidential.")]
    [InlineData("# For internal use only.")]
    [InlineData("# Includes data from MaxMind.")]
    [InlineData("# Do not copy.")]
    public void AListThatLimitsRedistributionIsRefused(string extra)
    {
        using TestFolder folder = new();
        byte[] four = GeoIpTestLists.MakeIpFire(false, Made, extraHeader: [extra]);
        Assert.NotNull(GeoIpLicence.Problem(four));
        AssertRefused(folder, Go(folder, Real(new GeoIpFiles(four, GeoIpTestLists.MakeIpFire(true, Made), "x"))), "must be read by a person");
    }

    [Fact]
    public void AListWithNoHeaderFailsTheLicenceCheck()
    {
        byte[] bare = GeoIpTestLists.Make(false, Made);
        byte[] noHeader = Encoding.ASCII.GetBytes(string.Join('\n', Encoding.ASCII.GetString(bare).Split('\n').Where(l => !l.StartsWith('#'))));
        Assert.Contains("no header", GeoIpLicence.Problem(noHeader), StringComparison.Ordinal);
    }

    [Fact]
    public void ListsMustBeDatedAndMadeTogether()
    {
        using TestFolder apart = new();
        GeoIpFiles different = new(GeoIpTestLists.MakeIpFire(false, Made), GeoIpTestLists.MakeIpFire(true, Made.AddDays(1)), "x");
        AssertRefused(apart, Go(apart, Real(different)), "not made at the same time");
        using TestFolder undated = new();
        byte[] noDate = GeoIpTestLists.MakeIpFire(false, Made, changeHeader: line => line.StartsWith("# Generated:", StringComparison.Ordinal) ? null : line);
        AssertRefused(undated, Go(undated, Real(new GeoIpFiles(noDate, GeoIpTestLists.MakeIpFire(true, Made), "x"))), "does not say when it was made");
    }

    // ---- writing

    [Fact]
    public void AMissingParentFolderIsRefusedCleanly()
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        string path = folder.Combine(BundleName);
        File.WriteAllBytes(path, bundle);
        ExtractOutcome outcome = Extractor.Run(path, Sha(bundle), folder.Combine("no", "such", "out"));
        Assert.False(outcome.Done);
        Assert.Contains("Nothing was written.", outcome.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(folder.Combine("no")));
    }

    [Fact]
    public void AMoveThatFailsIsSaidSoAndLeavesNoTemporaryFiles()
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        Assert.True(Go(folder, bundle).Done);
        // a folder named like one of the files makes the last move fail, after the temporary files were written
        File.Delete(folder.Combine("out", "NOTICE.txt"));
        _ = Directory.CreateDirectory(folder.Combine("out", "NOTICE.txt"));
        ExtractOutcome outcome = Go(folder, bundle);
        Assert.False(outcome.Done);
        Assert.Contains("run the tool again", outcome.Message, StringComparison.Ordinal);   // some files may have been replaced, and it says so
        Assert.Empty(Directory.GetFiles(folder.Combine("out"), "*.tmp"));
    }

    // ---- the command line

    [Fact]
    public void CommandLineExitCodesForDoneRefusedAndMistake()
    {
        using TestFolder folder = new();
        byte[] bundle = Real();
        string path = folder.Combine(BundleName);
        File.WriteAllBytes(path, bundle);
        string output = folder.Combine("out");
        Assert.Equal(1, Program.Main([]));
        Assert.Equal(1, Program.Main([path]));                                          // no hash
        Assert.Equal(1, Program.Main([path, "--sha256"]));                              // a hash with no number
        Assert.Equal(1, Program.Main([path, "--sha256", Sha(bundle), "--surprise"]));
        Assert.Equal(1, Program.Main([path, path, "--sha256", Sha(bundle)]));           // two bundles
        Assert.Equal(2, Program.Main([path, "--sha256", Sha([9]), "--out", output]));
        Assert.Empty(Written(folder));
        Assert.Equal(0, Program.Main([path, "--sha256", Sha(bundle), "--out", output]));
        Assert.Equal(["NOTICE.txt", "SHA256SUMS", "geoip", "geoip6"], Written(folder));
    }
}
