// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>Totals for one day before today, by this PC's clock. No time of day, address or country is stored with them.</summary>
/// <param name="Day">The day.</param>
/// <param name="KB">Traffic relayed in KB, both directions, with the people helped and with Tor.</param>
/// <param name="Connections">Client connections that ended.</param>
public sealed record PastDay(DateOnly Day, long KB, long Connections);

/// <summary>The days before today, as a chart needs them.</summary>
public static class PastDays
{
    /// <summary>The days a chart shows: as many as the proxy's page has (<c>snowflake/host/days.go</c>).</summary>
    public const int Most = 30;

    /// <summary>
    /// The <see cref="Most"/> days before <paramref name="today"/>, oldest first, each one once. The proxy has no entry for a day on which nothing was shared: it is 0 here.
    /// Empty when there is not one day to show, as with a proxy that does not count days yet.
    /// </summary>
    /// <param name="days">The days of a reading.</param>
    /// <param name="today">Today by this PC's clock. It is not among them: its numbers are still growing.</param>
    public static IReadOnlyList<PastDay> Chart(IReadOnlyList<PastDay> days, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (today.DayNumber < Most) { return []; }
        PastDay[] all = [.. Enumerable.Range(0, Most).Select(i => today.AddDays(i - Most)).Select(day => days.FirstOrDefault(d => d.Day == day) ?? new PastDay(day, 0, 0))];
        return days.Any(d => d.Day >= all[0].Day && d.Day < today) ? all : [];
    }
}
