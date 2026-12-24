// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>snowflake.conf as the Go host reads it: the C# writer makes what the host's own test files hold, and the reader is as strict as the host.</summary>
public sealed class SnowflakeConfTests
{
    private static string Host(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "host", name)).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Crlf(string s) => s.Replace("\r\n", "\n", StringComparison.Ordinal);

    [Fact]
    public void TheWriterMakesExactlyWhatTheHostsOwnTestFileHolds()
    {
        SnowflakeSettings s = new(20, 23456, 100, 15, PauseOnBattery: true, Enabled: true, GeoIP: true, GeoIPv6: true);
        Assert.Equal(Host("chappaai-written.conf"), Crlf(SnowflakeConf.Write(s)));
    }

    [Fact]
    public void LogsOffWritesKeepLogsZeroOnly()
    {
        SnowflakeSettings off = new(20, 23456, 100, 15, PauseOnBattery: true, Enabled: true, GeoIP: true, GeoIPv6: true, KeepLogs: false);
        Assert.Equal(Host("chappaai-written-nologs.conf"), Crlf(SnowflakeConf.Write(off)));
        Assert.DoesNotContain("KeepLogs", SnowflakeConf.Write(off with { KeepLogs = true }), StringComparison.Ordinal);   // logs on is the file it always was
        Assert.True(SnowflakeConf.TryParse(Host("chappaai-written-nologs.conf"), out SnowflakeSettings? back, out _));
        Assert.Equal(off, back);
        Assert.True(SnowflakeConf.TryParse("MetricsPort=2000\r\n", out SnowflakeSettings? none, out _));
        Assert.True(none!.KeepLogs);   // a conf from before the key keeps logs
    }

    [Theory]
    [InlineData("MetricsPort=2000\nKeepLogs=2\n")]
    [InlineData("MetricsPort=2000\nKeepLogs=\n")]
    [InlineData("MetricsPort=2000\nKeepLogs=false\n")]
    [InlineData("MetricsPort=2000\nKeepLogs=0\nKeepLogs=0\n")]
    [InlineData("MetricsPort=2000\nkeeplogs=0\n")]
    public void AKeepLogsThatIsNotZeroOrOneOrIsGivenTwiceIsRefused(string text) =>
        Assert.False(SnowflakeConf.TryParse(text, out _, out _));

    [Fact]
    public void TestProxyConfMatchesTheHostsFile()
    {
        SnowflakeSettings s = new(0, 1024, 0, 28, PauseOnBattery: false, Enabled: false, TestRun: true);
        Assert.Equal(Host("chappaai-written-testrun.conf"), Crlf(SnowflakeConf.Write(s)));
    }

    [Fact]
    public void WrittenConfReadsBackAndHostFilesParse()
    {
        SnowflakeSettings s = new(5, 40000, 7, 3, true, false, true, false);
        Assert.True(SnowflakeConf.TryParse(SnowflakeConf.Write(s), out SnowflakeSettings? back, out _));
        Assert.Equal(s, back);
        Assert.True(SnowflakeConf.TryParse(Host("chappaai-written.conf"), out SnowflakeSettings? a, out _));
        Assert.Equal(20, a!.Capacity);
        Assert.True(SnowflakeConf.TryParse(Host("chappaai-written-testrun.conf"), out SnowflakeSettings? b, out _));
        Assert.True(b!.TestRun);
    }

    [Fact]
    public void CapSpreadIsWrittenOnlyWhenOn()
    {
        SnowflakeSettings s = new(10, 20000, 100, 1, PauseOnBattery: false, Enabled: true, CapSpread: true);
        Assert.Equal(Host("chappaai-written-spread.conf"), Crlf(SnowflakeConf.Write(s)));
        Assert.DoesNotContain("CapSpread", SnowflakeConf.Write(s with { CapSpread = false }), StringComparison.Ordinal);   // an old file reads back the same
        Assert.True(SnowflakeConf.TryParse(Host("chappaai-written-spread.conf"), out SnowflakeSettings? back, out _));
        Assert.Equal(s, back);
        Assert.True(SnowflakeConf.TryParse(SnowflakeConf.Write(s), out SnowflakeSettings? again, out _));
        Assert.True(again!.CapSpread);
        Assert.True(SnowflakeConf.TryParse("MetricsPort=2000\nCapSpread=0\n", out SnowflakeSettings? off, out _));
        Assert.False(off!.CapSpread);
    }

    [Theory]
    [InlineData("MetricsPort=2000\nCapSpread=2\n")]
    [InlineData("MetricsPort=2000\nCapSpread=yes\n")]
    [InlineData("MetricsPort=2000\nCapSpread=\n")]
    [InlineData("MetricsPort=2000\nCapSpread=1\nCapSpread=1\n")]
    public void ACapSpreadThatIsNotZeroOrOneIsRefused(string text)
    {
        Assert.False(SnowflakeConf.TryParse(text, out SnowflakeSettings? s, out string why));
        Assert.Null(s);
        Assert.NotEmpty(why);
    }

    /// <summary>The same table as the host's TestDailyShareKB (snowflake\host\state_test.go): a thirtieth of the cap in KB, rounded down.</summary>
    [Theory]
    [InlineData(0, 0L)]
    [InlineData(-1, 0L)]
    [InlineData(1, 33333L)]
    [InlineData(30, 1_000_000L)]
    [InlineData(100, 3_333_333L)]
    [InlineData(999999, 33_333_300_000L)]
    public void DailyShareIsCapOverThirtyRoundedDown(int capGb, long kb)
    {
        Assert.Equal(kb, SnowflakeSettings.DailyShareKB(capGb));
    }

    [Theory]
    [InlineData(-1, 2000, 0, 1)]
    [InlineData(201, 2000, 0, 1)]
    [InlineData(10, 1023, 0, 1)]
    [InlineData(10, 65536, 0, 1)]
    [InlineData(10, 2000, -1, 1)]
    [InlineData(10, 2000, 1000000, 1)]
    [InlineData(10, 2000, 0, 0)]
    [InlineData(10, 2000, 0, 29)]
    public void AValueOutOfItsRangeIsNeverWritten(int capacity, int port, int capGb, int capDay)
    {
        Assert.Throws<ArgumentException>(() => SnowflakeConf.Write(new SnowflakeSettings(capacity, port, capGb, capDay, false, true)));
    }

    [Theory]
    [InlineData("MetricsPort=2000\nCapacity=10\nCapacity=11\n")]                 // a key twice
    [InlineData("MetricsPort=2000\nUnknown=1\n")]                                // a key Puddle Jumper does not write
    [InlineData("Capacity=10\n")]                                                // no MetricsPort
    [InlineData("MetricsPort=02000\n")]                                          // a leading zero
    [InlineData("MetricsPort=+2000\n")]
    [InlineData("MetricsPort=2000\nCapacity=201\n")]
    [InlineData("MetricsPort=2000\nGeoIP=other\n")]
    [InlineData("MetricsPort=2000\nTestRun=2\n")]
    [InlineData("MetricsPort=2000\nBroker=http://example.invalid/\n")]           // test endpoints only for a test proxy
    [InlineData("MetricsPort=2000\nTestRun=1\nBroker=http://example.invalid/\nRelay=ws://127.0.0.1:9/\nStun=stun:127.0.0.1:9\nNatProbe=http://127.0.0.1:9/\n")]   // and only the fixed ones
    [InlineData("MetricsPort=2000\nTestRun=1\n")]                                // a test proxy with no endpoints
    [InlineData("MetricsPort=2000\nnot a pair\n")]
    [InlineData("MetricsPort=2000\nCapacity=١٠\n")]                    // not ASCII
    [InlineData("MetricsPort=2000\tCapacity=10\n")]
    [InlineData(null)]
    public void AConfThatTheWriterCouldNotHaveMadeIsRefused(string? text)
    {
        Assert.False(SnowflakeConf.TryParse(text, out SnowflakeSettings? s, out string why));
        Assert.Null(s);
        Assert.NotEmpty(why);
    }

    [Fact]
    public void AnUnknownKeyIsNamedWithThisAppsName()
    {
        Assert.False(SnowflakeConf.TryParse("MetricsPort=2000\nUnknown=1\n", out _, out string why));
        Assert.Equal("a key Puddle Jumper does not write: Unknown", why);
    }

    [Fact]
    public void OversizedConfIsRefusedAndMissingKeysDefault()
    {
        Assert.False(SnowflakeConf.TryParse("MetricsPort=2000\n# " + new string('x', SnowflakeConf.MaxBytes), out _, out _));
        Assert.True(SnowflakeConf.TryParse("MetricsPort=2000\r\n", out SnowflakeSettings? s, out _));
        Assert.Equal(new SnowflakeSettings(10, 2000, 0, 1, false, true), s);
    }

    // ---- pause on a metered connection

    [Fact]
    public void PauseOnMeteredIsWrittenOnlyWhenOn()
    {
        SnowflakeSettings s = new(10, 20000, 0, 1, PauseOnBattery: true, Enabled: true, PauseOnMetered: true);
        Assert.Equal(Host("chappaai-written-metered.conf"), Crlf(SnowflakeConf.Write(s)));
        Assert.DoesNotContain("PauseOnMetered", SnowflakeConf.Write(s with { PauseOnMetered = false }), StringComparison.Ordinal);   // off is the file it always was
        Assert.True(SnowflakeConf.TryParse(Host("chappaai-written-metered.conf"), out SnowflakeSettings? back, out _));
        Assert.Equal(s, back);
        Assert.True(SnowflakeConf.TryParse("MetricsPort=2000\r\n", out SnowflakeSettings? old, out _));
        Assert.False(old!.PauseOnMetered);   // a proxy set up before the setting is not changed by it
        Assert.True(SnowflakeConf.TryParse("MetricsPort=2000\nPauseOnMetered=0\n", out SnowflakeSettings? off, out _));
        Assert.False(off!.PauseOnMetered);
    }

    [Theory]
    [InlineData("MetricsPort=2000\nPauseOnMetered=2\n")]
    [InlineData("MetricsPort=2000\nPauseOnMetered=yes\n")]
    [InlineData("MetricsPort=2000\nPauseOnMetered=\n")]
    [InlineData("MetricsPort=2000\nPauseOnMetered=1\nPauseOnMetered=1\n")]
    [InlineData("MetricsPort=2000\npauseonmetered=1\n")]
    public void MalformedPauseOnMeteredIsRefused(string text) =>
        Assert.False(SnowflakeConf.TryParse(text, out _, out _));

    // ---- the speed limit

    /// <summary>The line is there only when there is a limit: an earlier sharing program refuses a file with it.</summary>
    [Fact]
    public void TheSpeedLimitIsWrittenOnlyWhenThereIsOne()
    {
        Assert.DoesNotContain("RateMbit", SnowflakeConf.Write(SnowflakeSetup.StartingSettings), StringComparison.Ordinal);
        foreach (int rate in new[] { 1, 20, SnowflakeProxy.MaxMbit })
        {
            string text = SnowflakeConf.Write(SnowflakeSetup.StartingSettings with { PauseOnMetered = true, RateMbit = rate, GeoIP = true });
            Assert.Contains($"PauseOnMetered=1\r\nRateMbit={rate}\r\nGeoIP=geoip\r\n", text, StringComparison.Ordinal);   // where the program's own Format puts it
            Assert.True(SnowflakeConf.TryParse(text, out SnowflakeSettings? back, out _));
            Assert.Equal(rate, back!.RateMbit);
        }
        Assert.Throws<ArgumentException>(() => SnowflakeConf.Write(SnowflakeSetup.StartingSettings with { RateMbit = -1 }));
        Assert.Throws<ArgumentException>(() => SnowflakeConf.Write(SnowflakeSetup.StartingSettings with { RateMbit = SnowflakeProxy.MaxMbit + 1 }));
    }

    /// <summary>The same values the sharing program takes, and no others.</summary>
    [Theory]
    [InlineData("RateMbit=0", true)]
    [InlineData("RateMbit=10000", true)]
    [InlineData("RateMbit=10001", false)]
    [InlineData("RateMbit=-1", false)]
    [InlineData("RateMbit=+5", false)]
    [InlineData("RateMbit=1.5", false)]
    [InlineData("RateMbit=01", false)]
    [InlineData("RateMbit=", false)]
    [InlineData("RateMbit=5\r\nRateMbit=5", false)]
    [InlineData("ratembit=5", false)]
    public void ASpeedLimitLineIsReadAsTheProgramReadsIt(string line, bool good) =>
        Assert.Equal(good, SnowflakeConf.TryParse(SnowflakeConf.Write(SnowflakeSetup.StartingSettings) + line + "\r\n", out _, out _));

    // ---- what a damaged file still says

    private static readonly SnowflakeSettings Whole = SnowflakeSetup.StartingSettings with { Capacity = 25, MetricsPort = 23456, CapGB = 50, CapDay = 7, CapSpread = true, RateMbit = 20, PauseOnBattery = false, PauseOnMetered = true, Enabled = true, KeepLogs = false };

    [Fact]
    public void AWholeFileIsSalvagedAsItIs()
    {
        foreach (SnowflakeSettings s in new[] { Whole, Whole with { CapSpread = false, PauseOnMetered = false, KeepLogs = true }, Whole with { TestRun = true } })
        {
            Assert.Equal(new SnowflakeConf.Salvaged(s, LimitKnown: true, PortKnown: true), SnowflakeConf.Salvage(SnowflakeConf.Write(s)));
        }
    }

    /// <summary>Wherever the file is cut, a limit is called known only when it is the person's own.</summary>
    [Fact]
    public void AFileCutShortAnywhereNeverGivesAWrongLimit()
    {
        string text = SnowflakeConf.Write(Whole);
        for (int length = 0; length < text.Length; length++)
        {
            if (SnowflakeConf.TryParse(text[..length], out _, out _)) { continue; }   // settings to both readers, the sharing program's too: nothing to salvage
            SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(text[..length]);
            if (some.LimitKnown) { Assert.Equal((Whole.CapGB, Whole.CapDay, Whole.CapSpread, Whole.RateMbit), (some.Settings.CapGB, some.Settings.CapDay, some.Settings.CapSpread, some.Settings.RateMbit)); }
            if (some.PortKnown) { Assert.Equal(Whole.MetricsPort, some.Settings.MetricsPort); }
        }
    }

    /// <summary>A damaged file with no speed limit line keeps its limit where the lines on either side of that place are there; otherwise a lost speed limit counts as a lost limit.</summary>
    [Fact]
    public void ASpeedLimitThatMayHaveBeenLostIsNotTakenForNone()
    {
        string none = SnowflakeConf.Write(Whole with { RateMbit = 0 }).Replace("MetricsPort=", "MetricsPort", StringComparison.Ordinal);
        SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(none);
        Assert.True(some.LimitKnown);
        Assert.Equal((Whole.CapGB, 0), (some.Settings.CapGB, some.Settings.RateMbit));
        foreach (string between in new[] { "\0\0\0\0\r\n", "\r\n", "RateMbit\r\n" })
        {
            Assert.False(SnowflakeConf.Salvage(none.Replace("KeepLogs=", between + "KeepLogs=", StringComparison.Ordinal)).LimitKnown, between);
        }
        // whole lines gone, the speed limit's place among them: what is above the lost part is not the line that comes before that place
        // (with no data limit, so that the lost lines of one are not what makes it unknown)
        string[] lines = SnowflakeConf.Write(Whole with { CapGB = 0, CapSpread = false, RateMbit = 0 }).Replace("MetricsPort=", "MetricsPort", StringComparison.Ordinal).Split('\n');
        int enabled = Array.FindIndex(lines, l => l.StartsWith("Enabled=", StringComparison.Ordinal)), keep = Array.FindIndex(lines, l => l.StartsWith("KeepLogs=", StringComparison.Ordinal));
        Assert.True(enabled > 0 && keep > enabled);
        Assert.False(SnowflakeConf.Salvage(string.Join('\n', lines.Where((_, i) => i < enabled || i >= keep))).LimitKnown);
        some = SnowflakeConf.Salvage(SnowflakeConf.Write(Whole).Replace("MetricsPort=", "MetricsPort", StringComparison.Ordinal));
        Assert.Equal((true, Whole.RateMbit), (some.LimitKnown, some.Settings.RateMbit));
    }

    /// <summary>A letter wrong in a line's name: the line is lost, though the file still looks whole. What it said is not taken for "off".</summary>
    [Fact]
    public void ALineWithALetterWrongInItsNameIsALostLine()
    {
        string[] lines = SnowflakeConf.Write(Whole).Split('\n');
        for (int i = 1; i < lines.Length - 1; i++)   // the first is the comment
        {
            string name = lines[i][..lines[i].IndexOf('=', StringComparison.Ordinal)];
            for (int at = 0; at < name.Length; at++)
            {
                string[] damaged = [.. lines];
                damaged[i] = name[..at] + 'x' + name[(at + 1)..] + lines[i][name.Length..];
                SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(string.Join('\n', damaged));
                Assert.Equal(name is not ("CapGB" or "CapDay" or "CapSpread" or "RateMbit"), some.LimitKnown);
                Assert.True(some.Settings.PauseOnMetered, damaged[i]);   // on, as a new installation has it, where nobody can tell any more
            }
        }
        Assert.True(SnowflakeConf.Salvage(SnowflakeConf.Write(Whole with { TestRun = true }).Replace("TestRun=", "TestRux=", StringComparison.Ordinal)).Settings.TestRun);   // never the real servers
    }

    /// <summary>The same for a file with one line of it lost or turned to nothing readable.</summary>
    [Fact]
    public void AFileWithOneLineLostNeverGivesAWrongLimit()
    {
        string[] lines = SnowflakeConf.Write(Whole).Split('\n');
        for (int i = 0; i < lines.Length - 1; i++)
        {
            foreach (string put in new[] { "\0\0\0\0\r", "\u00FF=\r", "CapGB=9999999999\r", "CapGB=51\r", "RateMbiu=20\r" })
            {
                string[] damaged = [.. lines];
                damaged[i] = put;
                SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(string.Join('\n', damaged));
                if (put == "CapGB=51\r" && lines[i].StartsWith("CapGB=", StringComparison.Ordinal)) { continue; }   // a whole file with another limit
                if (some.LimitKnown) { Assert.Equal((Whole.CapGB, Whole.CapDay, Whole.CapSpread, Whole.RateMbit), (some.Settings.CapGB, some.Settings.CapDay, some.Settings.CapSpread, some.Settings.RateMbit)); }
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nothing here")]
    public void NothingReadableGivesTheStartingSettingsAndNoKnownLimit(string? text)
    {
        SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(text);
        Assert.False(some.LimitKnown);
        Assert.False(some.PortKnown);
        Assert.Equal(SnowflakeSetup.StartingSettings.Capacity, some.Settings.Capacity);
        Assert.True(SnowflakeConf.TryParse(SnowflakeConf.Write(some.Settings with { MetricsPort = 23456 }), out _, out _));
    }
}
