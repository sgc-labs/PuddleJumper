// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>
/// The status page and the hourly numbers as the sharing program's own code writes them, read by the app. The files are made by the program's test
/// (snowflake\host\appreads_test.go), which fails when the program writes something else; this one fails when the app no longer reads it.
/// </summary>
public sealed class HostWrittenTests
{
    private static string[] Lines(string name) => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "TestData", "host", name));

    /// <summary>The moment the files are written for, on a PC half an hour off the whole hours.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 5, new TimeSpan(5, 30, 0));

    [Fact]
    public void ThePageIsReadWhole()
    {
        SnowflakeReading r = SnowflakeMetrics.Parse(string.Join('\n', Lines("app-page.txt")));
        Assert.Equal((ProxyState.Running, 0, 2, "open"), (r.State, r.ClientsNow, r.UnopenedInARow, r.NatType));
        Assert.Equal((false, true, true), (r.BrokerOk, r.BridgeOk, r.BrokerNameBlocked));
        Assert.Equal(Now.AddMinutes(-10), r.BrokerLastOk);
        Assert.Equal((20, 100_000_000), (r.RateMbit, r.CapKB));
        Assert.Equal((100, 1), (r.DayKB, r.DayConnections));
        Assert.Equal((1100, 8), (r.PeriodKB, r.PeriodConnections));
        Assert.Equal((new DateTimeOffset(2026, 12, 1, 0, 0, 0, Now.Offset), new DateTimeOffset(2026, 11, 28, 9, 0, 5, Now.Offset)), (r.PeriodStart, r.TotalsSince));
        Assert.Equal((1, "test"), (r.Starts, r.Version));
        Assert.Equal(ConnectionCost.Unmetered, r.ConnectionCost);
        Assert.Equal(64, r.SettingsSha256.Length);
        Assert.Equal([new PastDay(new DateOnly(2026, 11, 28), 3000, 5), new PastDay(new DateOnly(2026, 12, 10), 1000, 7)], r.PastDays);
        Assert.Equal([new PastMonth(new DateOnly(2026, 11, 28), new DateOnly(2026, 11, 30), 3000, 5)], r.PastMonths);
        Assert.Equal(SnowflakeSummary.NameBlockedHeadline, SnowflakeSummary.Of(r, Now).Headline);
    }

    [Fact]
    public void TheHourlyNumbersAreReadWhole()
    {
        SharedNumbers? n = SharedNumbers.Parse(Lines("app-summary.txt"), Now);
        Assert.Equal(new SharedNumbers(Now.AddSeconds(-5), 1, 100, new DateOnly(2026, 12, 1), 8, 1100) { ServersAnswered = false }, n);
    }
}
