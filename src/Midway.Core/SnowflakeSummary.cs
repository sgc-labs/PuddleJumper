// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace Midway.Core;

/// <summary>How much attention a <see cref="SnowflakeSummary"/> asks for; picks the health dot and the colour.</summary>
public enum SummaryLevel
{
    /// <summary>Working, or doing nothing it should not.</summary>
    Good,

    /// <summary>Not helping right now, on purpose or for a reason that clears by itself.</summary>
    Paused,

    /// <summary>Working, but something may keep people from being sent to it.</summary>
    Warning,

    /// <summary>Not working, and the person can do something about it.</summary>
    Problem,
}

/// <summary>One plain sentence on what the proxy is doing, and when it is not working, the next step.</summary>
/// <param name="Level">How much attention it asks for.</param>
/// <param name="Headline">The state in one sentence.</param>
/// <param name="NextStep">What to do, or what happens by itself; empty when nothing needs saying.</param>
public sealed record SnowflakeSummary(SummaryLevel Level, string Headline, string NextStep)
{
    private const string StartingNextStep = "It can take a few minutes to find out whether it can help anyone.";

    /// <summary>What to show for the first moments after the person pressed Start, before the proxy answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up.", StartingNextStep);

    /// <summary>The summary for a reading, or for no reading at all (<paramref name="reading"/> null: the host did not answer).</summary>
    /// <param name="reading">The latest reading, or null.</param>
    /// <param name="now">The time the reading was taken (for how far off a retry is); the clock when omitted.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading, DateTimeOffset? now = null)
    {
        if (reading is null) { return new(SummaryLevel.Problem, "The proxy is not running.", "Press Start to turn it on."); }
        return reading.State switch
        {
            ProxyState.Starting => new(SummaryLevel.Paused, "Starting up.", StartingNextStep),
            ProxyState.Running => Running(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedByUser => new(SummaryLevel.Paused, "Paused by you.", "Choose Continue to help people again."),
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused while this PC is on battery.", "It continues by itself when the PC is plugged in."),
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused: the data limit for this period is used.", "It continues by itself when a new period starts."),
            ProxyState.Off => new(SummaryLevel.Paused, "Switched off in its settings.", "It stays off until it is switched on there."),
            ProxyState.Error => new(SummaryLevel.Problem, "The proxy ran into an error.", "It tries again every 5 minutes by itself. If this keeps happening, please report it."),
            _ => new(SummaryLevel.Problem, "The proxy reported a state this version does not know.", "Update Puddle Jumper."),
        };
    }

    /// <summary>The connections and traffic, as two short lines (today, then since the current period started).</summary>
    public static string Totals(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        string since = reading.PeriodStart is { } start
            ? "Since " + start.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture)
            : "This period";
        return string.Create(CultureInfo.CurrentCulture,
            $"Today: {Connections(reading.DayConnections)}, {Formats.FormatTotal(reading.DayKB * 1000.0)}.{Environment.NewLine}{since}: {Connections(reading.PeriodConnections)}, {Formats.FormatTotal(reading.PeriodKB * 1000.0)}.");
    }

    private static string Connections(long n) => Formats.FormatCount((int)Math.Min(n, int.MaxValue), "connection", "connections");

    private static SnowflakeSummary Running(SnowflakeReading r, DateTimeOffset now)
    {
        string? problem = null;
        string again = string.Empty;
        if (r.BrokerOk == false) { problem = "the Tor Project did not answer"; }
        else if (r.BridgeOk == false)
        {
            problem = "the Tor Project's relay did not answer";
            // The retry time is the host's estimate, and its waits run up to a day: only a time still ahead, and near, is worth saying.
            if (r.BridgeRetryAt is { } at && at > now && at - now <= TimeSpan.FromHours(12))
            {
                again = " It tries again at " + at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) + ".";
            }
        }
        if (r.ClientsNow > 0)
        {
            string helping = $"Helping {Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people")} right now.";
            return problem is null
                ? new(SummaryLevel.Good, helping, string.Empty)
                : new(SummaryLevel.Warning, helping, $"New people cannot be sent to you at the moment: {problem}. The proxy keeps trying by itself.{again}");
        }
        if (r.BrokerOk == false)
        {
            return new(SummaryLevel.Problem, "Cannot reach the Tor Project, so nobody can be sent to you.",
                "Check this PC's internet connection. The proxy keeps trying by itself.");
        }
        if (r.BridgeOk == false)
        {
            return new(SummaryLevel.Problem, "The Tor Project's relay did not answer, so the proxy is waiting.", "This is usually the relay or the network, not this PC." + again);
        }
        if (r.NatType == "restricted")
        {
            return new(SummaryLevel.Warning, "Ready, but this network works with fewer people.",
                "Some home routers do this. People are still sent to you, just not everyone.");
        }
        return new(SummaryLevel.Good, "Ready: waiting for someone to connect.", string.Empty);
    }
}
