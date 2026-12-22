// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>A torrc is read by tor's own rules: quotes, escapes, comments and lines carried on.</summary>
public sealed class TorrcTests
{
    [Theory]
    [InlineData("GeoIPFile C:/Tor/geoip", "C:/Tor/geoip")]
    [InlineData("  GeoIPFile \t C:/Tor/geoip \t ", "C:/Tor/geoip")]
    [InlineData("GeoIPFile C:/Tor/geoip # mine", "C:/Tor/geoip")]
    [InlineData("GeoIPFile C:/geo#x", "C:/geo")]                                     // unquoted, a "#" starts a comment anywhere
    [InlineData("GeoIPFile \"C:/Tor #1/geoip\"", "C:/Tor #1/geoip")]                  // quoted, it does not
    [InlineData("GeoIPFile \"C:/Tor #1/geoip\" # mine", "C:/Tor #1/geoip")]
    [InlineData("GeoIPFile \"C:\\\\Tor\\\\geoip\"\r\nX 1", "C:\\Tor\\geoip")]
    [InlineData("GeoIPFile \"a\\x41\\101\\7\\'\\\"\\t\"", "aAA\a'\"\t")]
    [InlineData("GeoIPFile \"\\xc3\\xa9\"", "\u00e9")]                                // two bytes, one letter
    [InlineData("GeoIPFile C:/T\\\nor/geoip", "C:/Tor/geoip")]                        // carried on: nothing is put between
    [InlineData("GeoIPFile C:/T\\\r\nor/geoip\r\nX 1", "C:/Tor/geoip")]
    [InlineData("GeoIPFile C:/T\\\n# a word between\nor/geoip", "C:/Tor/geoip")]
    [InlineData("GeoIPFile\\\nC:/Tor/geoip", "C:/Tor/geoip")]
    [InlineData("GeoIPFile C:/x\\\n", "C:/x\\")]                                      // carried on to nothing: tor trims the end first, so the backslash stays
    [InlineData("GeoIPFile C:/x \\\n# only a word", "C:/x ")]
    [InlineData("GeoIPFile", "")]
    [InlineData("GeoIPFile# none", "")]
    [InlineData("+GeoIPFile C:/Tor/geoip", "C:/Tor/geoip")]
    [InlineData("/GeoIPFile C:/Tor/geoip", "")]
    [InlineData("GeoIPFile one\"two\"", "one\"two\"")]                                // a quote counts only at the start
    [InlineData("GeoIPFile C:\\Tor\\", "C:\\Tor\\")]                                  // a backslash at the very end carries nothing on
    public void AValueIsWhatTorWouldRead(string text, string value)
    {
        IReadOnlyList<TorrcLine> lines = Torrc.Read(text, out bool whole);
        Assert.True(whole);
        Assert.Equal(new TorrcLine("GeoIPFile", value), lines[0]);
        Assert.Equal(text.Contains("X 1", StringComparison.Ordinal) ? 2 : 1, lines.Count);
    }

    [Theory]
    [InlineData("\"not closed")]
    [InlineData("\"not closed\nX 1\"")]
    [InlineData("\"closed\" and more")]
    [InlineData("\"\\q\"")]
    [InlineData("\"\\x4\"")]
    [InlineData("\"\\777\"")]
    [InlineData("\"\\")]
    public void AQuotedValueTorRefusesEndsTheReading(string value)
    {
        IReadOnlyList<TorrcLine> lines = Torrc.Read("ORPort 9001\nGeoIPFile " + value, out bool whole);
        Assert.False(whole);
        Assert.Equal([new TorrcLine("ORPort", "9001")], lines);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n \t\r\n# GeoIPFile x\n  # y")]
    public void NothingButSpaceAndCommentsHoldsNoLines(string text)
    {
        Assert.Empty(Torrc.Read(text, out bool whole));
        Assert.True(whole);
    }
}
