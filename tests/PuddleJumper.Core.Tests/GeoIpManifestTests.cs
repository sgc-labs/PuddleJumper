// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The list of the pair of country lists that come with the app (assets\geoip\SHA256SUMS): exactly the two lists, and the pin read from it.</summary>
public sealed class GeoIpManifestTests
{
    private const string A = "1111111111111111111111111111111111111111111111111111111111111111", B = "2222222222222222222222222222222222222222222222222222222222222222";

    [Fact]
    public void TheManifestIsTheTwoListsInSha256sumsForm()
    {
        Assert.Equal($"{A}  geoip\n{B}  geoip6\n", GeoIpManifest.Write(A, B));
    }

    [Fact]
    public void AWrittenManifestReadsBackToTheSameTwoHashes()
    {
        GeoIpPin pin = GeoIpManifest.Parse(GeoIpManifest.Write(A, B))!;
        Assert.Equal((A, B), (pin.V4Sha256, pin.V6Sha256));
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void TheLineEndsOfAnyCheckoutAreRead(string eol)
    {
        GeoIpPin? pin = GeoIpManifest.Parse($"{A}  geoip{eol}{B}  geoip6{eol}");
        Assert.NotNull(pin);
        Assert.Equal(A, pin.V4Sha256);
    }

    [Fact]
    public void TheOrderOfTheTwoLinesDoesNotMatterButWhichHashIsWhichDoes()
    {
        GeoIpPin pin = GeoIpManifest.Parse($"{B}  geoip6\n{A}  geoip\n")!;
        Assert.Equal((A, B), (pin.V4Sha256, pin.V6Sha256));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n")]                                                                                              // only one list
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n1111111111111111111111111111111111111111111111111111111111111111  geoip\n")]                  // the same list twice, none for IPv6
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n1111111111111111111111111111111111111111111111111111111111111111  geoip6\n")] // a third line
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n# a comment\n")]  // anything else in it
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111 geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n")]               // one space
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  *geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n")]             // binary-mode mark
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n2222222222222222222222222222222222222222222222222222222222222222  other\n")]              // another name
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  GEOIP\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n")]              // names are exact
    [InlineData("111111111111111111111111111111111111111111111111111111111111111  geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n")]               // 63 digits
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111  geoip\n222222222222222222222222222222222222222222222222222222222222222G  geoip6\n")]              // not hex
    [InlineData("AAAA111111111111111111111111111111111111111111111111111111111111  geoip\n2222222222222222222222222222222222222222222222222222222222222222  geoip6\n")]              // capitals: the pin is lowercase
    public void AnythingButExactlyTheTwoListsIsNotAManifest(string text)
    {
        Assert.Null(GeoIpManifest.Parse(text));
    }

    [Fact]
    public void ATextTooLongToBeOneIsNotRead()
    {
        Assert.Null(GeoIpManifest.Parse($"{A}  geoip\n{B}  geoip6\n" + new string('\n', 2000)));
        Assert.Null(GeoIpManifest.Parse(null));
    }

    [Fact]
    public void AnAssemblyThatCarriesAManifestGivesItsPinAndOneThatDoesNotGivesNone()
    {
        // this test assembly embeds TestData\geoip-manifest-sample.txt under the app's resource name
        GeoIpPin? pin = GeoIpManifest.FromResource(typeof(GeoIpManifestTests).Assembly);
        Assert.NotNull(pin);
        Assert.Equal((A, B), (pin.V4Sha256, pin.V6Sha256));
        Assert.Null(GeoIpManifest.FromResource(typeof(object).Assembly));   // the framework has none
    }

    [Fact]
    public void ThisBuildCarriesAPinExactlyWhenTheRepositoryHasTheManifestAndThePinIsWhatItSays()
    {
        string manifest = Path.Combine(RepoRoot.Path, "assets", "geoip", "SHA256SUMS");
        GeoIpPin? bundled = SnowflakeOperations.BundledGeoIpPin;
        if (File.Exists(manifest))
        {
            GeoIpPin expected = GeoIpManifest.Parse(File.ReadAllText(manifest))!;
            Assert.NotNull(bundled);
            Assert.Equal((expected.V4Sha256, expected.V6Sha256), (bundled.V4Sha256, bundled.V6Sha256));
        }
        else
        {
            Assert.Null(bundled);   // no lists approved: the app's own copies are never used
        }
    }
}
