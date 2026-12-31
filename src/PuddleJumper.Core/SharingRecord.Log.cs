// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The part that reads the sharing program's log.</summary>
public static partial class SharingRecord
{
    /// <summary>The most read of one log file, with room to spare: the program caps each at 1 MB.</summary>
    internal const int MaxLogBytes = 2 << 20;

    /// <summary>The log and the one before it, through handles that follow no link.</summary>
    private static (SharingLogState, SharingLog?) ReadLog(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
            byte[]? older = ReadOne(data, "snowflake.log.1");
            byte[]? newer = ReadOne(data, "snowflake.log");
            return older is null && newer is null ? (SharingLogState.NoLog, null) : (SharingLogState.Read, Count(older, newer));
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return (SharingLogState.NoLog, null);
        }
#pragma warning disable CA1031 // a log that cannot be read safely, whatever the reason, is said so
        catch (Exception)
        {
            return (SharingLogState.NotReadable, null);
        }
#pragma warning restore CA1031
    }

    private static byte[]? ReadOne(SafeNode data, string name)
    {
        try
        {
            using SafeNode file = SafeFs.OpenChild(data, name, directory: false, SafeAccess.Read);
            return SafeFs.ReadAll(file, MaxLogBytes);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return null;
        }
    }

    /// <param name="older">snowflake.log.1.</param>
    /// <param name="newer">snowflake.log.</param>
    internal static SharingLog Count(byte[]? older, byte[]? newer)
    {
        List<(HostEvent Event, DateTime At)> events = [];
        DateTime? from = null;
        foreach (byte[]? part in new[] { older, newer })
        {
            if (part is null) { continue; }
            foreach (string line in Encoding.Latin1.GetString(part).Split('\n').Select(raw => raw.TrimEnd('\r')))
            {
                Match m = Stamped().Match(line);
                if (!m.Success || !DateTime.TryParseExact(m.Groups["at"].Value, "yyyy'/'MM'/'dd HH':'mm':'ss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime at)) { continue; }
                from ??= at;
                if (Read(m.Groups["msg"].Value) is { } e) { events.Add((e, at)); }
            }
        }

        // each start begins with its first line; the part before the first is a start older than the log
        int lastBegan = events.FindLastIndex(e => e.Event == HostEvent.Began);
        int stopped = 0, restarted = 0, noEnding = 0, logsOff = 0;
        int segment = events.FindIndex(e => e.Event == HostEvent.Began);
        while (segment >= 0 && segment < lastBegan)
        {
            int next = events.FindIndex(segment + 1, e => e.Event == HostEvent.Began);
            List<(HostEvent Event, DateTime At)> part = events.GetRange(segment, next - segment);
            // logs off first: a program started while they were off writes no first line, so an ending after them may be a later start's
            if (part.Any(e => e.Event == HostEvent.LogsOff)) { logsOff++; }
            else if (part.Any(e => e.Event == HostEvent.Restarting)) { restarted++; }
            else if (part.Any(e => e.Event == HostEvent.Stopped)) { stopped++; }
            else { noEnding++; }
            segment = next;
        }
        List<(HostEvent Event, DateTime At)> current = lastBegan < 0 ? events : events.GetRange(lastBegan, events.Count - lastBegan);
        return new SharingLog
        {
            From = from,
            LastStart = lastBegan < 0 ? null : events[lastBegan].At,
            RunsStarted = current.Count(e => e.Event == HostEvent.RunStarted),
            RunsStopped = current.Count(e => e.Event == HostEvent.RunStopped),
            RunsFailed = current.Count(e => e.Event == HostEvent.RunFailed),
            LogsOffSince = current.Any(e => e.Event == HostEvent.LogsOff),
            EarlierStopped = stopped,
            EarlierRestarted = restarted,
            EarlierNoEnding = noEnding,
            EarlierLogsOff = logsOff,
            Last = events.Count == 0 ? null : events[^1],
        };
    }

    /// <summary>Null for any line that is not a fixed one, such as pion's, the library's, or an error's own text.</summary>
    internal static HostEvent? Read(string message) => message switch
    {
        "host: paused" => HostEvent.Paused,
        "host: resumed" => HostEvent.Resumed,
        "host: on battery: paused" => HostEvent.PausedOnBattery,
        "host: metered connection: paused" => HostEvent.PausedOnMetered,
        "host: how much of the data limit is used is not known any more: sharing waits until it is started" => HostEvent.PausedForLostTotals,
        "host: the data cap period or day started again (or the cap changed): resuming" => HostEvent.ResumedAfterCap,
        "host: the totals could not be saved for 5m0s, with a data cap set: paused until they are" => HostEvent.PausedUntilSaved,
        "host: sharing no longer waits for the totals to be saved: resuming" => HostEvent.ResumedAfterSaving,
        "host: stopping" => HostEvent.Stopping,
        "host: stopped" => HostEvent.Stopped,
        "host: logs are off: nothing more is written to the log or the crash log" => HostEvent.LogsOff,
        "host: logs are on again" => HostEvent.LogsOn,
        _ when message.StartsWith("host: SGC Labs Snowflake host ", StringComparison.Ordinal) => HostEvent.Began,
        _ when RunStartedLine().IsMatch(message) => HostEvent.RunStarted,
        _ when RunStoppedLine().IsMatch(message) => HostEvent.RunStopped,
        _ when message.StartsWith("host: the proxy could not run: ", StringComparison.Ordinal) => HostEvent.RunFailed,
        _ when OnMainsLine().IsMatch(message) => HostEvent.ResumedOnMains,
        _ when OffMeteredLine().IsMatch(message) => HostEvent.ResumedOffMetered,
        _ when CapLine().IsMatch(message) => HostEvent.PausedByCap,
        _ when RestartLine().IsMatch(message) => HostEvent.Restarting,
        _ when message.StartsWith("host: the new settings were refused, the previous ones stay: ", StringComparison.Ordinal) => HostEvent.SettingsRefused,
        _ => null,
    };

    [GeneratedRegex(@"^(?<at>[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}) (?<msg>.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Stamped();

    [GeneratedRegex(@"^host: starting the proxy \(run [0-9]+, people at once [^()]*\)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RunStartedLine();

    [GeneratedRegex(@"^host: stopping the proxy \(run [0-9]+\)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RunStoppedLine();

    [GeneratedRegex(@"^host: on mains for [0-9a-z.]+: resuming\z", RegexOptions.CultureInvariant)]
    private static partial Regex OnMainsLine();

    [GeneratedRegex(@"^host: not on a metered connection for [0-9a-z.]+: resuming\z", RegexOptions.CultureInvariant)]
    private static partial Regex OffMeteredLine();

    [GeneratedRegex(@"^host: (data cap of [0-9]+ GB reached|the day's share of the data cap \(a thirtieth of [0-9]+ GB\) is used); paused until ", RegexOptions.CultureInvariant)]
    private static partial Regex CapLine();

    [GeneratedRegex(@"^host: ((the proxy has not stopped|the first NAT check has not finished) after [0-9a-z.]+|[0-9]+ error answers from the broker or the NAT probe have left as many connections open|[0-9]+ proxy runs in this process); exiting so the service starts (again cleanly|a clean one)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RestartLine();
}
