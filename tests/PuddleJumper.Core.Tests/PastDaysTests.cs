// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PuddleJumper.Core.Tests;

/// <summary>The totals of each day before today: how they are read from the proxy's page, and the days a chart shows.</summary>
public sealed class PastDaysTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static string Kb(string day, string value) => $"sgc_snowflake_past_day_kb{{day=\"{day}\"}} {value}\n";

    private static string Count(string day, string value) => $"sgc_snowflake_past_day_connections{{day=\"{day}\"}} {value}\n";

    private static SnowflakeReading Page(string days) => SnowflakeMetrics.Parse("sgc_snowflake_state{state=\"running\"} 1\nsgc_snowflake_day_connections 7\n" + days);

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public void TheDaysAreReadOldestFirst()
    {
        Assert.Equal([new(new(2026, 12, 20), 1200, 5), new(new(2026, 12, 22), 34, 1)],
            Page(Kb("2026-12-22", "34") + Kb("2026-12-20", "1200") + Count("2026-12-20", "5") + Count("2026-12-22", "1")).PastDays);
    }

    /// <summary>A program from before the days were counted has neither series: nothing else on its page reads differently.</summary>
    [Fact]
    public void AnOlderProgramHasNoDays()
    {
        SnowflakeReading older = Page(string.Empty);
        Assert.Empty(older.PastDays);
        Assert.Equal(7, older.DayConnections);
        Assert.Empty(new SnowflakeReading().PastDays);
        Assert.Empty(PastDays.Chart(older.PastDays, Today));
    }

    [Fact]
    public void ALineThatMakesNoSenseIsLeftOutAloneAndCostsNoOtherDay()
    {
        string good = Kb("2026-12-22", "34") + Count("2026-12-22", "1");
        foreach (string bad in new[] { Kb("2026-02-30", "9"), Kb("22/12/2026", "9"), Kb(string.Empty, "9"), "sgc_snowflake_past_day_kb 9\n", "sgc_snowflake_past_day_kb{to=\"2026-12-21\"} 9\n", Kb("2026-12-21", "many") })
        {
            Assert.Equal([new PastDay(new(2026, 12, 22), 34, 1)], Page(bad + good).PastDays);
        }
        Assert.Equal([new PastDay(new(2026, 12, 22), 0, 1)], Page(Kb("2026-12-22", "-5") + Count("2026-12-22", "1")).PastDays);
        Assert.Equal([new PastDay(new(2026, 12, 22), 34, 0)], Page(Kb("2026-12-22", "34")).PastDays);   // one series of the two
        Assert.Equal([new PastDay(new(2026, 12, 22), 34, 1)], Page(good + good).PastDays);              // the same day twice is one day
    }

    [Fact]
    public void AChartShowsTheNewestThirtyDaysHoweverManyThePageHas()
    {
        // fifty past days, and thirty still to come from a clock that was put back: those take no real day's place
        string many = string.Concat(Enumerable.Range(1, 50).Select(i => -i).Concat(Enumerable.Range(1, 30)).Select(Today.AddDays).Select(d => Kb(Text(d), "1") + Count(Text(d), "1")));
        IReadOnlyList<PastDay> days = PastDays.Chart(Page(many).PastDays, Today);
        Assert.Equal(PastDays.Most, days.Count);
        Assert.Equal((Today.AddDays(-30), Today.AddDays(-1)), (days[0].Day, days[^1].Day));
        Assert.All(days, d => Assert.Equal((1, 1), (d.KB, d.Connections)));
    }

    [Fact]
    public void AChartHasThirtyDaysInARowWithZeroForOneThatIsMissing()
    {
        PastDay oldest = new(Today.AddDays(-30), 9, 2), yesterday = new(Today.AddDays(-1), 34, 1);
        IReadOnlyList<PastDay> chart = PastDays.Chart([oldest, yesterday], Today);
        Assert.Equal(Enumerable.Range(0, 30).Select(i => Today.AddDays(i - 30)), chart.Select(d => d.Day));
        Assert.Equal((oldest, yesterday), (chart[0], chart[^1]));
        Assert.All(chart.Skip(1).SkipLast(1), d => Assert.Equal((0, 0), (d.KB, d.Connections)));
    }

    /// <summary>Today, a day ahead of a clock that was put back, and a day that is too old are not in the chart; with nothing else there is none.</summary>
    [Fact]
    public void DaysOutsideTheChartAreNotDrawn()
    {
        PastDay[] outside = [new(Today.AddDays(-31), 9, 9), new(Today, 9, 9), new(Today.AddDays(3), 9, 9)];
        Assert.Empty(PastDays.Chart(outside, Today));
        IReadOnlyList<PastDay> chart = PastDays.Chart([.. outside, new(Today.AddDays(-2), 1, 1)], Today);
        Assert.Equal((30, 1L), (chart.Count, chart.Sum(d => d.KB)));
        Assert.Empty(PastDays.Chart([new(DateOnly.MinValue, 1, 1)], DateOnly.MinValue));   // a clock at the first day there is
    }
}
