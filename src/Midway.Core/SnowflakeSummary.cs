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

    /// <summary>What to add when a Tor Project server did not answer: the proxy keeps trying by itself, and the only thing the person can check is their own connection.</summary>
    internal const string CheckConnection = "If it does not clear within an hour, check this PC's internet connection.";

    /// <summary>
    /// What a pause comes to, which the person should know after pressing Pause: it disconnects anyone using the proxy (a pause stops the
    /// proxy's run), it lasts until Continue (the host keeps it only in memory, so it ends when Windows restarts, which starts the proxy
    /// again), and the proxy then waits at least 3 minutes before it helps again (see <c>docs\proxy-host-facts.md</c>).
    /// </summary>
    internal const string PausedNextStep = "Choose Continue to help people again; it can take a few minutes to start. Anyone who was using it was disconnected. If Windows restarts, it helps again by itself.";

    /// <summary>What to show for the first moments after the person pressed Start, before the proxy answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up.", StartingNextStep);

    /// <summary>What to show when the person pressed Start, it was accepted, and the proxy still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "The proxy did not stay on.", "Press Start to try again.");

    /// <summary>What to show when Windows says there is no proxy on this PC: nothing can be started.</summary>
    public static SnowflakeSummary NotSetUp { get; } = new(SummaryLevel.Problem, "The proxy is not set up on this PC yet.", "Press Set up. Windows will ask for your permission first.");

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
            ProxyState.PausedByUser => new(SummaryLevel.Paused, "Paused by you.", PausedNextStep),
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused while this PC is on battery.", "It continues by itself when the PC is plugged in."),
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused: the data limit for this period is used.", "It continues by itself when a new period starts."),
            ProxyState.Off => new(SummaryLevel.Paused, "The proxy is switched off.", "Press Switch on to turn it on again. Windows asks for your permission first."),
            ProxyState.Error => new(SummaryLevel.Problem, "The proxy ran into an error.", "It tries again every 5 minutes by itself. If this keeps happening, open About and press Save a support report, then send the file to whoever is helping you."),
            _ => new(SummaryLevel.Problem, "The proxy reported a state this version does not know.", "Update Puddle Jumper."),
        };
    }

    /// <summary>
    /// The connections and traffic, as two short lines (today, then since the current period started). The traffic is a sentence of its
    /// own: it is everything the proxy passed on, connections still open included, not only the traffic of the connections that finished
    /// (see <c>docs\proxy-host-facts.md</c>).
    /// </summary>
    public static string Totals(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        string since = reading.PeriodStart is { } start && start <= DateTimeOffset.Now.AddDays(1)   // a start in the future is a clock that was ahead: not shown
            ? "Since " + start.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture)
            : "This period";
        return string.Create(CultureInfo.CurrentCulture,
            $"Today: {Connections(reading.DayConnections)}. {Passed(reading.DayKB)}{Environment.NewLine}{since}: {Connections(reading.PeriodConnections)}. {Passed(reading.PeriodKB)}");
    }

    private static string Passed(long kb) => Formats.FormatTotal(kb * 1000.0) + " passed through.";

    private static string Connections(long n) => Formats.FormatCount((int)Math.Min(n, int.MaxValue), "connection finished", "connections finished");

    private static SnowflakeSummary Running(SnowflakeReading r, DateTimeOffset now)
    {
        string? problem = null;
        string again = string.Empty;
        if (r.BrokerOk == false) { problem = "a Tor Project server did not answer properly"; }
        else if (r.BridgeOk == false)
        {
            problem = "a Tor Project server did not answer properly";
            // The retry time is the host's estimate, and its waits run up to a day: only a time still ahead, and near, is worth saying.
            if (r.BridgeRetryAt is { } at && at > now && at - now <= TimeSpan.FromHours(12))
            {
                again = " It tries again at about " + at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) + ".";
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
            return new(SummaryLevel.Warning, "The Tor Project did not give this proxy any work just now.",
                "If this PC is online, this usually clears by itself. The proxy keeps trying. " + CheckConnection);
        }
        if (r.BridgeOk == false)
        {
            return new(SummaryLevel.Warning, "A Tor Project server did not answer, so the proxy is waiting.", "This usually clears by itself." + again + " " + CheckConnection);
        }
        if (r.Reach == NetworkReach.FewerKinds)
        {
            return new(SummaryLevel.Warning, "Ready, but this network suits fewer kinds of visitor.",
                "Some home routers do this. You can still help people, just not everyone.");
        }
        return new(SummaryLevel.Good, "Ready: waiting for someone to connect.", string.Empty);
    }
}
