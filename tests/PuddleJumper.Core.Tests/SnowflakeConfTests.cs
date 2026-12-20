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
}
