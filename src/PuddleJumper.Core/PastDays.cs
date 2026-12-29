// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>One day before today, by this PC's clock. No time of day, address or country is stored with it.</summary>
/// <param name="KB">Both directions, with the people helped and with Tor.</param>
/// <param name="Connections">Those that ended.</param>
public sealed record PastDay(DateOnly Day, long KB, long Connections);

public static class PastDays
{
    /// <summary>As many as the proxy's page has (<c>snowflake/host/days.go</c>).</summary>
    public const int Most = 30;

    /// <summary>
    /// The <see cref="Most"/> days before today, oldest first. A day on which nothing was shared has no entry in the proxy and is 0 here.
    /// Empty when there is not one day to show, as with a proxy that does not count days yet.
    /// </summary>
    /// <param name="today">Not among them: its numbers are still growing.</param>
    public static IReadOnlyList<PastDay> Chart(IReadOnlyList<PastDay> days, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(days);
        if (today.DayNumber < Most) { return []; }
        PastDay[] all = [.. Enumerable.Range(0, Most).Select(i => today.AddDays(i - Most)).Select(day => days.FirstOrDefault(d => d.Day == day) ?? new PastDay(day, 0, 0))];
        return days.Any(d => d.Day >= all[0].Day && d.Day < today) ? all : [];
    }
}
