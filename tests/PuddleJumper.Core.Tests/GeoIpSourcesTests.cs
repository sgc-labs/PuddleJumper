// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Where country lists come from: the pair that came with the app (only when it is the pinned one), a relay on this PC (only from where administrators alone can change it), and the first of several.</summary>
public sealed class GeoIpSourcesTests
{
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);
    private const string App = @"C:\Program Files\Puddle Jumper\snowflake";

    /// <summary>Files by path; a path in <see cref="Unsafe"/> is refused as a file others could change.</summary>
    private sealed class Disk : IGeoIpFileReader
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Unsafe { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Reads { get; } = [];

        public byte[]? Read(string path)
        {
            Reads.Add(path);
            if (Unsafe.Contains(path)) { throw new UnsafePathException($"{path} can be changed by Users"); }
            return Files.GetValueOrDefault(path);
        }
    }

    private static GeoIpPin PinOf(GeoIpFiles f) => new(SnowflakeLayout.Sha256(f.V4), SnowflakeLayout.Sha256(f.V6));

    // ---- the pair that came with the app

    [Fact]
    public async Task APairThatIsExactlyThePinnedOneIsUsed()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [App + @"\geoip"] = pair.V4, [App + @"\geoip6"] = pair.V6 } };
        GeoIpFiles? got = await new PinnedGeoIpSource(disk, App + @"\geoip", App + @"\geoip6", PinOf(pair)).FetchAsync(CancellationToken.None);
        Assert.NotNull(got);
        Assert.Equal(pair.V4, got.V4);
        Assert.Equal(pair.V6, got.V6);
        Assert.Equal(GeoIpFiles.FromInstalled, got.From);
    }

    [Fact]
    public async Task WithNoPinNothingIsEverUsedHoweverGoodTheFilesAre()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [App + @"\geoip"] = pair.V4, [App + @"\geoip6"] = pair.V6 } };
        Assert.Null(await new PinnedGeoIpSource(disk, App + @"\geoip", App + @"\geoip6", pin: null).FetchAsync(CancellationToken.None));
        Assert.Empty(disk.Reads);   // not even read
    }

    [Fact]
    public async Task AFileOtherThanThePinnedOneIsRefused()
    {
        GeoIpFiles pinned = GeoIpTestLists.Pair(Made);
        GeoIpFiles other = GeoIpTestLists.Pair(Made, country: "NZ");   // a perfectly good pair, but not the one this version was built with
        foreach ((byte[] four, byte[] six) in new[] { (other.V4, pinned.V6), (pinned.V4, other.V6), (other.V4, other.V6) })
        {
            Disk disk = new() { Files = { [App + @"\geoip"] = four, [App + @"\geoip6"] = six } };
            _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new PinnedGeoIpSource(disk, App + @"\geoip", App + @"\geoip6", PinOf(pinned)).FetchAsync(CancellationToken.None));
        }
    }

    [Fact]
    public async Task NoListsGiveNoneButOnlyOneIsAnError()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Assert.Null(await new PinnedGeoIpSource(new Disk(), App + @"\geoip", App + @"\geoip6", PinOf(pair)).FetchAsync(CancellationToken.None));
        Disk half = new() { Files = { [App + @"\geoip"] = pair.V4 } };
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => new PinnedGeoIpSource(half, App + @"\geoip", App + @"\geoip6", PinOf(pair)).FetchAsync(CancellationToken.None));
    }

    [Fact]
    public async Task APinnedFileOthersCouldChangeIsRefused()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [App + @"\geoip"] = pair.V4, [App + @"\geoip6"] = pair.V6 }, Unsafe = { App + @"\geoip6" } };
        _ = await Assert.ThrowsAsync<UnsafePathException>(() => new PinnedGeoIpSource(disk, App + @"\geoip", App + @"\geoip6", PinOf(pair)).FetchAsync(CancellationToken.None));
    }

    [Fact]
    public void TheAppsOwnCopyIsBesideItsProgram()
    {
        (string four, string six) = SnowflakeOperations.InstalledGeoIpPaths(@"C:\Program Files\Puddle Jumper");
        Assert.Equal(@"C:\Program Files\Puddle Jumper\snowflake\geoip", four);
        Assert.Equal(@"C:\Program Files\Puddle Jumper\snowflake\geoip6", six);
        // Whether this build pins a pair is GeoIpManifestTests.ThisBuildCarriesAPinExactlyWhenTheRepositoryHasTheManifest...
    }

    // ---- a relay on this PC

    private static TorService Tor(string exe = @"C:\Tor\tor\tor.exe", string torrc = @"C:\Tor\data\torrc", string? text = "", bool adminOnly = true) => new("TorRelay", torrc, text, exe, adminOnly);

    [Fact]
    public void WithoutATorrcLineTorsOwnFoldersAreSearched()
    {
        Assert.Equal([@"C:\Tor\tor\geoip", @"C:\Tor\tor\data\geoip", @"C:\Tor\data\geoip"], RelayGeoIpSource.Candidates(Tor(text: "SocksPort 0\n"), "geoip", "GeoIPFile"));
        Assert.Equal([@"C:\Tor\tor\geoip6", @"C:\Tor\tor\data\geoip6", @"C:\Tor\data\geoip6"], RelayGeoIpSource.Candidates(Tor(text: null), "geoip6", "GeoIPv6File"));
        Assert.Empty(RelayGeoIpSource.Candidates(Tor(exe: string.Empty), "geoip", "GeoIPFile"));
        Assert.Empty(RelayGeoIpSource.Candidates(Tor(exe: @"tor\tor.exe"), "geoip", "GeoIPFile"));   // never a path that depends on the current folder
    }

    [Theory]
    [InlineData("GeoIPFile D:\\Lists\\geoip", "D:\\Lists\\geoip")]
    [InlineData("geoipfile D:\\Lists\\geoip", "D:\\Lists\\geoip")]                                   // an option's name is not case sensitive
    [InlineData("  GeoIPFile   D:\\Lists\\geoip  ", "D:\\Lists\\geoip")]
    [InlineData("GeoIPFile \"D:\\\\Lists\\\\geoip\"", "D:\\Lists\\geoip")]                            // quoted, with its backslashes doubled
    [InlineData("GeoIPFile \"D:\\\\Tor Lists\\\\geoip\"", "D:\\Tor Lists\\geoip")]
    [InlineData("GeoIPFile D:\\Lists\\geoip # mine", "D:\\Lists\\geoip")]                            // a comment after it
    [InlineData("GeoIPFile \"D:/Tor #1/geoip\" # mine", "D:/Tor #1/geoip")]                           // a "#" in quotes is part of the name
    [InlineData("GeoIPFile D:\\Lists\\\\\ngeoip", "D:\\Lists\\geoip")]                              // carried on to the next line
    [InlineData("GeoIPFile lists\\geoip", "C:\\Tor\\data\\lists\\geoip")]                              // beside the torrc
    [InlineData("GeoIPFile C:\\one\\geoip\nGeoIPFile D:\\Lists\\geoip", "D:\\Lists\\geoip")]        // the last one counts
    public void WhenTheTorrcNamesAListOnlyThatOneIsLookedAt(string torrc, string expected)
    {
        Assert.Equal([expected], RelayGeoIpSource.Candidates(Tor(text: torrc), "geoip", "GeoIPFile"));
    }

    [Fact]
    public async Task WhatATorrcOthersCanChangeNamesIsNotLookedAt()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [@"D:\Lists\geoip"] = pair.V4, [@"D:\Lists\geoip6"] = pair.V6 } };
        const string Named = "GeoIPFile D:\\Lists\\geoip\nGeoIPv6File D:\\Lists\\geoip6\n";
        Assert.Empty(RelayGeoIpSource.Candidates(Tor(text: Named, adminOnly: false), "geoip", "GeoIPFile"));
        Assert.Null(await new RelayGeoIpSource(new Pc(Tor(text: Named, adminOnly: false)), disk).FetchAsync(CancellationToken.None));
        Assert.NotNull(await new RelayGeoIpSource(new Pc(Tor(text: Named)), disk).FetchAsync(CancellationToken.None));
        Assert.Equal(3, RelayGeoIpSource.Candidates(Tor(text: "SocksPort 0", adminOnly: false), "geoip", "GeoIPFile").Count);   // it names nothing: beside tor.exe, as ever
    }

    [Fact]
    public void UnrelatedOrCommentedTorrcLinesNameNothing()
    {
        string[] unnamed = RelayGeoIpSource.Candidates(Tor(text: "GeoIPv6File D:\\Lists\\geoip6\n# GeoIPFile D:\\x\\geoip\nGeoIPFileX D:\\y\n"), "geoip", "GeoIPFile").ToArray();
        Assert.Equal(3, unnamed.Length);
        Assert.StartsWith(@"C:\Tor\tor\", unnamed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnusableTorrcFallsBackToBesideTor()
    {
        Assert.Equal(3, RelayGeoIpSource.Candidates(Tor(text: null), "geoip", "GeoIPFile").Count);
        Assert.Equal(3, RelayGeoIpSource.Candidates(Tor(torrc: string.Empty, text: "GeoIPFile D:\\Lists\\geoip"), "geoip", "GeoIPFile").Count);
        Assert.Equal(3, RelayGeoIpSource.Candidates(Tor(torrc: "torrc", text: "GeoIPFile lists\\geoip"), "geoip", "GeoIPFile").Count);
    }

    private sealed class Pc(params TorService[] tors) : IPcInventory
    {
        public IReadOnlyList<TorService> TorServices() => tors;

        public IReadOnlyList<string> SnowflakeServices() => [];

        public IReadOnlyList<int> SnowflakePorts() => [];
    }

    [Fact]
    public async Task ARelaysGoodListsBesideItsProgramAreUsed()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [@"C:\Tor\tor\geoip"] = pair.V4, [@"C:\Tor\tor\geoip6"] = pair.V6 } };
        GeoIpFiles? got = await new RelayGeoIpSource(new Pc(Tor()), disk).FetchAsync(CancellationToken.None);
        Assert.NotNull(got);
        Assert.Equal(pair.V4, got.V4);
        Assert.Equal(pair.V6, got.V6);
        Assert.Equal(GeoIpFiles.FromRelay, got.From);
    }

    [Fact]
    public async Task ListsNamedInTheTorrcWinOverOnesBesideTor()
    {
        GeoIpFiles named = GeoIpTestLists.Pair(Made, country: "NZ");
        GeoIpFiles beside = GeoIpTestLists.Pair(Made, country: "AU");
        Disk disk = new()
        {
            Files = { [@"D:\Lists\geoip"] = named.V4, [@"D:\Lists\geoip6"] = named.V6, [@"C:\Tor\tor\geoip"] = beside.V4, [@"C:\Tor\tor\geoip6"] = beside.V6 },
        };
        TorService tor = Tor(text: "GeoIPFile D:\\Lists\\geoip\nGeoIPv6File D:\\Lists\\geoip6\n");
        GeoIpFiles? got = await new RelayGeoIpSource(new Pc(tor), disk).FetchAsync(CancellationToken.None);
        Assert.Equal(named.V4, got!.V4);
        Assert.Equal(named.V6, got.V6);
    }

    [Fact]
    public async Task ARelayWithOnlyOneListOrABadOneGivesNothingAndTheNextRelayIsTried()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        byte[] blank = GeoIpTestLists.WithLine(pair.V6, 10, string.Empty);
        Disk disk = new() { Files = { [@"C:\Tor\tor\geoip"] = pair.V4, [@"C:\Tor\tor\geoip6"] = blank, [@"E:\Other\tor\geoip"] = pair.V4, [@"E:\Other\tor\geoip6"] = pair.V6 } };
        TorService first = Tor();
        TorService second = Tor(exe: @"E:\Other\tor\tor.exe", torrc: @"E:\Other\data\torrc");
        GeoIpFiles? got = await new RelayGeoIpSource(new Pc(first, second), disk).FetchAsync(CancellationToken.None);
        Assert.Equal(pair.V6, got!.V6);   // the second relay's, whole
        Assert.Null(await new RelayGeoIpSource(new Pc(first), disk).FetchAsync(CancellationToken.None));
        Assert.Null(await new RelayGeoIpSource(new Pc(), disk).FetchAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ListsOthersCouldChangeGiveWayToTheNextPlaceOrNone()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        GeoIpFiles bad = GeoIpTestLists.Pair(Made, country: "NZ");
        Disk disk = new()
        {
            Files = { [@"C:\Tor\tor\geoip"] = bad.V4, [@"C:\Tor\tor\geoip6"] = bad.V6, [@"C:\Tor\tor\data\geoip"] = pair.V4, [@"C:\Tor\tor\data\geoip6"] = pair.V6 },
            Unsafe = { @"C:\Tor\tor\geoip", @"C:\Tor\tor\geoip6" },
        };
        GeoIpFiles? got = await new RelayGeoIpSource(new Pc(Tor()), disk).FetchAsync(CancellationToken.None);
        Assert.Equal(pair.V4, got!.V4);
        Assert.Equal(pair.V6, got.V6);
        // and when every place is one others could change, there is no list
        disk.Unsafe.UnionWith([@"C:\Tor\tor\data\geoip", @"C:\Tor\tor\data\geoip6"]);
        Assert.Null(await new RelayGeoIpSource(new Pc(Tor()), disk).FetchAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AMissingNamedListIsNotReplacedByBesideTor()
    {
        GeoIpFiles pair = GeoIpTestLists.Pair(Made);
        Disk disk = new() { Files = { [@"C:\Tor\tor\geoip"] = pair.V4, [@"C:\Tor\tor\geoip6"] = pair.V6 } };
        TorService tor = Tor(text: "GeoIPFile D:\\Gone\\geoip\nGeoIPv6File D:\\Gone\\geoip6\n");
        Assert.Null(await new RelayGeoIpSource(new Pc(tor), disk).FetchAsync(CancellationToken.None));   // tor itself would not find them either
    }

    // ---- the first of several

    private sealed class Fixed(GeoIpFiles? files, Exception? fails = null) : IGeoIpSource
    {
        public int Asked { get; private set; }

        public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel)
        {
            Asked++;
            return fails is not null ? throw fails : Task.FromResult(files);
        }
    }

    [Fact]
    public async Task TheFirstSourceWithListsWinsAndTheRestAreNotAsked()
    {
        GeoIpFiles one = GeoIpTestLists.Pair(Made, country: "NZ"), two = GeoIpTestLists.Pair(Made);
        Fixed a = new(one), b = new(two);
        Assert.Same(one, await new FirstGeoIpSource(a, b).FetchAsync(CancellationToken.None));
        Assert.Equal(0, b.Asked);
    }

    [Fact]
    public async Task AnEmptyOrFailingSourceIsSkipped()
    {
        GeoIpFiles good = GeoIpTestLists.Pair(Made);
        GeoIpFiles unreadable = new(Encoding.ASCII.GetBytes("junk"), good.V6, GeoIpFiles.FromRelay);
        foreach (IGeoIpSource first in new IGeoIpSource[] { new Fixed(null), new Fixed(unreadable), new Fixed(null, new IOException("x")), new Fixed(null, new InvalidOperationException("x")), new Fixed(null, new UnauthorizedAccessException("x")), new Fixed(null, new System.Security.SecurityException("x")), new Fixed(null, new UnsafePathException("x")) })
        {
            Assert.Same(good, await new FirstGeoIpSource(first, new Fixed(good)).FetchAsync(CancellationToken.None));
        }
        Assert.Null(await new FirstGeoIpSource(new Fixed(null), new Fixed(unreadable)).FetchAsync(CancellationToken.None));
        Assert.Null(await new FirstGeoIpSource().FetchAsync(CancellationToken.None));
    }

    [Fact]
    public async Task UnreadableServicesFallBackToTheAppsLists()
    {
        GeoIpFiles pinned = GeoIpTestLists.Pair(Made);
        FakePc pc = new() { InventoryThrows = new UnauthorizedAccessException("services") };
        Fixed next = new(pinned);
        Assert.Same(pinned, await new FirstGeoIpSource(new RelayGeoIpSource(pc, new Disk()), next).FetchAsync(CancellationToken.None));
        Assert.Equal(1, next.Asked);
    }

    [Fact]
    public async Task AnAskedToStopIsNotPassedOver()
    {
        using CancellationTokenSource stop = new();
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new FirstGeoIpSource(new Fixed(GeoIpTestLists.Pair(Made))).FetchAsync(stop.Token));
    }
}
