// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The totals of one month that is over (issue #22): the days it ran, the traffic relayed and the connections helped. Totals only: the proxy keeps
/// no address, no country and no time of day with them.
/// </summary>
/// <param name="From">The first day that was counted.</param>
/// <param name="To">The last day of the month, as the person's month runs (it starts on the day they chose).</param>
/// <param name="KB">Traffic relayed, in KB, both ways together, with the people helped and with Tor.</param>
/// <param name="Connections">Client connections that ended.</param>
public sealed record PastMonth(DateOnly From, DateOnly To, long KB, long Connections)
{
    /// <summary>The month's name when the days are exactly one calendar month ("November 2026"), otherwise the days ("15 Nov to 14 Dec 2026").</summary>
    public string Title
    {
        get
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            if (From.Day == 1 && To == From.AddMonths(1).AddDays(-1)) { return From.ToString("MMMM yyyy", culture); }
            return From.ToString(From.Year == To.Year ? "d MMM" : "d MMM yyyy", culture) + " to " + To.ToString("d MMM yyyy", culture);
        }
    }

    /// <summary>What it came to: "1,200 connections, 350.0 MB data used".</summary>
    public string Detail => Formats.FormatCount((int)Math.Min(Connections, int.MaxValue), "connection", "connections") + ", " + Formats.FormatTotal(KB * 1000.0) + " data used";

    /// <summary>The whole line, as it is copied and as a screen reader is given it.</summary>
    public string Line => Title + ": " + Detail;
}

/// <summary>The months that are over, as text to copy.</summary>
public static class PastMonths
{
    /// <summary>The most months read from one page: as many as the proxy keeps (<c>snowflake/host/past.go</c>).</summary>
    public const int Most = 24;

    /// <summary>The months, newest first, one to a line under a heading; empty when there are none.</summary>
    /// <param name="months">The months, newest first.</param>
    public static string CopyText(IReadOnlyList<PastMonth> months)
    {
        ArgumentNullException.ThrowIfNull(months);
        return months.Count == 0 ? string.Empty : "Puddle Jumper, past months" + Environment.NewLine + string.Join(Environment.NewLine, months.Select(m => m.Line));
    }
}
