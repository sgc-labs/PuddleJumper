// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

namespace PuddleJumper.Core.Tests;

/// <summary>The country lists that came with the app, used only when they are the pinned pair and administrators alone can change them.</summary>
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
}
