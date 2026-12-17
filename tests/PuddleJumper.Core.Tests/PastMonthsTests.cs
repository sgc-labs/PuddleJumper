// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>The months that are over: read from the proxy's page, and as the lines the window shows and copies (issue #22).</summary>
public sealed class PastMonthsTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public PastMonthsTests() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    private static string Month(string from, string to, long inKB, long outKB, long connections) => string.Create(CultureInfo.InvariantCulture, $$"""
        sgc_snowflake_past_month_kb{from="{{from}}",to="{{to}}",dir="in"} {{inKB}}
        sgc_snowflake_past_month_kb{from="{{from}}",to="{{to}}",dir="out"} {{outKB}}
        sgc_snowflake_past_month_connections{from="{{from}}",to="{{to}}"} {{connections}}

        """);

    private static IReadOnlyList<PastMonth> Read(string months) => SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"running\"} 1\n" + months).PastMonths;

    [Fact]
    public void TheMonthsAreReadNewestFirstWithBothWaysTogether()
    {
        IReadOnlyList<PastMonth> months = Read(Month("2026-10-12", "2026-10-31", 100, 200, 3) + Month("2026-11-01", "2026-11-30", 1200, 3400, 41));
        Assert.Equal([new(new(2026, 11, 1), new(2026, 11, 30), 4600, 41), new(new(2026, 10, 12), new(2026, 10, 31), 300, 3)], months);
    }

    [Fact]
    public void APageWithNoMonthsHasNone()
    {
        Assert.Empty(Read(string.Empty));
        Assert.Empty(new SnowflakeReading().PastMonths);
        Assert.Equal(string.Empty, PastMonths.CopyText([]));
    }

    [Theory]
    [InlineData("2026-11-30", "2026-11-01")]   // ends before it starts
    [InlineData("2026-13-01", "2026-12-31")]
    [InlineData("1/11/2026", "30/11/2026")]
    [InlineData("", "")]
    public void AMonthWithDaysThatMakeNoSenseIsLeftOut(string from, string to)
    {
        PastMonth only = Assert.Single(Read(Month(from, to, 1, 1, 1) + Month("2026-11-01", "2026-11-30", 1, 1, 1)));
        Assert.Equal(new DateOnly(2026, 11, 1), only.From);
    }

    [Fact]
    public void NoMoreMonthsAreReadThanTheProxyKeeps()
    {
        var page = new StringBuilder();
        for (int i = 0; i < 40; i++)
        {
            DateOnly from = new DateOnly(2023, 1, 1).AddMonths(i);
            page.Append(Month(from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), from.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), 1, 1, 1));
        }
        Assert.Equal(PastMonths.Most, Read(page.ToString()).Count);
    }

    [Theory]
    [InlineData("2026-11-01", "2026-11-30", "November 2026")]
    [InlineData("2028-02-01", "2028-02-29", "February 2028")]
    [InlineData("2026-11-12", "2026-11-30", "12 Nov to 30 Nov 2026")]   // the month sharing was set up in
    [InlineData("2026-12-15", "2027-01-14", "15 Dec 2026 to 14 Jan 2027")]
    public void AWholeCalendarMonthIsNamedAndAnyOtherSaysItsDays(string from, string to, string title) =>
        Assert.Equal(title, new PastMonth(DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), 0, 0).Title);

    [Fact]
    public void ALineSaysTheConnectionsAndTheTraffic()
    {
        PastMonth one = new(new(2026, 11, 1), new(2026, 11, 30), 350_000, 1);
        Assert.Equal("1 connection, 350.0 MB data used", one.Detail);
        Assert.Equal("November 2026: 1 connection, 350.0 MB data used", one.Line);
        Assert.StartsWith("0 connections, ", (one with { Connections = 0, KB = 0 }).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineGroupsThousandsInTheConnections()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-AU");
        try
        {
            Assert.StartsWith("9,874 connections, ", new PastMonth(new(2026, 11, 1), new(2026, 11, 30), 0, 9874).Detail, StringComparison.Ordinal);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheCopiedTextIsAHeadingAndOneLineForEachMonth()
    {
        string text = PastMonths.CopyText(Read(Month("2026-10-01", "2026-10-31", 100, 200, 3) + Month("2026-11-01", "2026-11-30", 1200, 3400, 41)));
        string[] lines = text.Split(Environment.NewLine);
        Assert.Equal(3, lines.Length);
        Assert.Equal("Puddle Jumper, past months", lines[0]);
        Assert.StartsWith("November 2026: 41 connections, ", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("October 2026: 3 connections, ", lines[2], StringComparison.Ordinal);
    }
}
