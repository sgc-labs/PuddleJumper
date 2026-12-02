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
    /// <summary>The summary for a reading, or for no reading at all (<paramref name="reading"/> null: the host did not answer).</summary>
    /// <param name="reading">The latest reading, or null.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading)
    {
        if (reading is null)
        {
            return new(SummaryLevel.Problem, "The proxy is not running.", "Press Start to turn it on.");
        }
        return reading.State switch
        {
            ProxyState.Starting => new(SummaryLevel.Paused, "Starting up.", "It takes a minute to find out whether it can help anyone."),
            ProxyState.Running => Running(reading),
            ProxyState.PausedByUser => new(SummaryLevel.Paused, "Paused by you.", "Choose Continue to help people again."),
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused while this PC is on battery.", "It continues by itself when the PC is plugged in."),
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused: the data cap for this period is used.", "It continues by itself when a new period starts."),
            ProxyState.Off => new(SummaryLevel.Paused, "Switched off.", "Turn it on in Settings to help people again."),
            ProxyState.Error => new(SummaryLevel.Problem, "The proxy stopped because of an error.", "It starts again by itself. If this keeps happening, please report it."),
            _ => new(SummaryLevel.Problem, "The proxy reported a state this version does not know.", "Update Puddle Jumper."),
        };
    }

    /// <summary>What to show for the first moments after the person pressed Start, before the proxy answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up.", "It takes a minute to find out whether it can help anyone.");

    /// <summary>The traffic and the people helped, as two short lines (today, then this period).</summary>
    public static string Totals(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return string.Create(CultureInfo.CurrentCulture,
            $"Today: {People(reading.DayConnections)}, {Formats.FormatTotal(reading.DayKB * 1000.0)}.{Environment.NewLine}This period: {People(reading.PeriodConnections)}, {Formats.FormatTotal(reading.PeriodKB * 1000.0)}.");
    }

    private static string People(long n) => Formats.FormatCount((int)Math.Min(n, int.MaxValue), "person helped", "people helped");

    private static SnowflakeSummary Running(SnowflakeReading r)
    {
        if (r.BrokerOk == false)
        {
            return new(SummaryLevel.Problem, "Cannot reach the Tor Project, so nobody can be sent to you.",
                "Check this PC's internet connection. The proxy keeps trying by itself.");
        }
        if (r.BridgeOk == false)
        {
            string again = r.BridgeRetryAt is { } at ? $" It checks again at {at.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)}." : string.Empty;
            return new(SummaryLevel.Problem, "The Tor Project's relay did not answer, so the proxy is waiting.", "This is usually the relay or the network, not this PC." + again);
        }
        if (r.ClientsNow > 0)
        {
            return new(SummaryLevel.Good, $"Helping {Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people")} right now.", string.Empty);
        }
        if (r.NatType == "restricted")
        {
            return new(SummaryLevel.Warning, "Ready, but this network works with fewer people.",
                "Some home routers do this. People are still sent to you, just not everyone.");
        }
        return new(SummaryLevel.Good, "Ready: waiting for someone to connect.", string.Empty);
    }
}
