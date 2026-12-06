// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Reflection;
using PuddleJumper.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The built app carries Tor's country lists exactly when the repository has them (docs/geoip-lists.md): beside the proxy's program as
/// <c>snowflake\geoip</c>, <c>snowflake\geoip6</c> and <c>snowflake\geoip-NOTICE.txt</c>, unchanged, and its Sgc.Core carries the pin read
/// from <c>assets\geoip\SHA256SUMS</c>. A build without the lists carries neither, so country counts are off.
/// </summary>
public sealed class GeoIpBuildOutputTests
{
    private static string AppOutput()
    {
        // tests\PuddleJumper.App.Tests\bin\<configuration>\<framework>\ names the configuration the app was built in too
        DirectoryInfo framework = new(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        string path = Path.Combine(Repo.Root, "src", "PuddleJumper.App", "bin", framework.Parent!.Name, framework.Name);
        Assert.True(File.Exists(Path.Combine(path, "PuddleJumper.App.dll")), $"{path} was not built");
        return path;
    }

    private static bool RepositoryHasTheLists => File.Exists(Repo.File("assets/geoip/geoip")) && File.Exists(Repo.File("assets/geoip/geoip6"))
        && File.Exists(Repo.File("assets/geoip/SHA256SUMS")) && File.Exists(Repo.File("assets/geoip/NOTICE.txt"));

    [Fact]
    public void TheAppsOutputHasTheListsBesideTheProgramExactlyWhenTheRepositoryHasThemAndTheyAreUnchanged()
    {
        string snowflake = Path.Combine(AppOutput(), "snowflake");
        (string Built, string Source)[] files =
        [
            (Path.Combine(snowflake, "geoip"), Repo.File("assets/geoip/geoip")),
            (Path.Combine(snowflake, "geoip6"), Repo.File("assets/geoip/geoip6")),
            (Path.Combine(snowflake, "geoip-NOTICE.txt"), Repo.File("assets/geoip/NOTICE.txt")),
        ];
        foreach ((string built, string source) in files)
        {
            if (RepositoryHasTheLists)
            {
                Assert.True(File.Exists(built), $"{built} is not in the build");
                Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(built));
            }
            else
            {
                Assert.False(File.Exists(built), $"{built} is in the build, but the repository has no lists");
            }
        }
    }

    [Fact]
    public void TheAppsPuddleJumperCoreCarriesThePinExactlyWhenTheRepositoryHasTheManifest()
    {
        // the shared library carries no list's pin (issue sgc-labs/Chappaai#208): only the library of the app that ships the lists does
        Assert.Null(GeoIpManifest.FromResource(Assembly.LoadFile(Path.Combine(AppOutput(), "Sgc.Core.dll"))));
        // the PuddleJumper.Core.dll that was copied next to the app, not only the one this test loaded
        Assembly core = Assembly.LoadFile(Path.Combine(AppOutput(), "PuddleJumper.Core.dll"));
        GeoIpPin? pin = GeoIpManifest.FromResource(core);
        if (RepositoryHasTheLists)
        {
            GeoIpPin expected = GeoIpManifest.Parse(File.ReadAllText(Repo.File("assets/geoip/SHA256SUMS")))!;
            Assert.NotNull(pin);
            Assert.Equal((expected.V4Sha256, expected.V6Sha256), (pin.V4Sha256, pin.V6Sha256));
        }
        else
        {
            Assert.Null(pin);
        }
    }

    [Fact]
    public void TheSettingsWindowSaysCountryCountsAreOnForTheListsTheBuildCarriesAndOffWithAButtonBeforeTheyAreAdded()
    {
        DateTime now = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);
        SnowflakeSettings named = new(10, 12000, 0, 1, false, true, GeoIP: true, GeoIPv6: true);
        if (!RepositoryHasTheLists)
        {
            // a build without them: off, and nothing to press because there is no pair to add
            GeoIpReport none = GeoIpReport.Of(null, null, null, null, now);
            Assert.Equal((GeoIpReport.NotCountingLine, string.Empty), (none.Headline, none.ButtonText));
            return;
        }

        string snowflake = Path.Combine(AppOutput(), "snowflake");
        byte[] four = File.ReadAllBytes(Path.Combine(snowflake, "geoip")), six = File.ReadAllBytes(Path.Combine(snowflake, "geoip6"));
        GeoIpFiles carried = new(four, six, GeoIpFiles.FromInstalled);

        // a proxy that was set up with this pair: on, from the date in the lists' own headers, and no button
        GeoIpReport on = GeoIpReport.Of(named, four[..GeoIpLists.HeaderBytes], six[..GeoIpLists.HeaderBytes], carried, now);
        Assert.Equal(GeoIpState.Current, on.State);
        Assert.Equal((GeoIpReport.CountingLine, string.Empty), (on.Headline, on.ButtonText));
        Assert.Equal(carried.Generated, on.Generated);
        Assert.NotNull(on.Generated);
        Assert.Equal($"Puddle Jumper's list of countries is from {on.Generated.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}.", on.Sentence);

        // a proxy set up without lists: off, with the button that adds this pair
        GeoIpReport off = GeoIpReport.Of(null, null, null, carried, now);
        Assert.Equal((GeoIpReport.NotCountingLine, "Add the list of countries"), (off.Headline, off.ButtonText));
    }

    [Fact]
    public void WhatTheAppCarriesIsExactlyWhatItsPinNames()
    {
        if (!RepositoryHasTheLists) { Assert.Null(SnowflakeOperations.BundledGeoIpPin); return; }
        string snowflake = Path.Combine(AppOutput(), "snowflake");
        GeoIpFiles carried = new(File.ReadAllBytes(Path.Combine(snowflake, "geoip")), File.ReadAllBytes(Path.Combine(snowflake, "geoip6")), GeoIpFiles.FromInstalled);
        Assert.True(SnowflakeOperations.BundledGeoIpPin!.Matches(carried));   // the helper would accept the files the build carries
        Assert.Null(GeoIpLists.Problem(carried));
    }
}
