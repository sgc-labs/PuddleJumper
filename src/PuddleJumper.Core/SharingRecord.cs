// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>Whether the sharing program keeps a log, and whether it could be read.</summary>
public enum SharingLogState
{
    /// <summary>Logs are kept and the log was read.</summary>
    Read,

    /// <summary>Logs are kept and there is no log (none written yet, or deleted).</summary>
    NoLog,

    /// <summary>Logs are kept and the log could not be read safely.</summary>
    NotReadable,

    /// <summary>The person turned logs off in Settings: the log and the crash log are not read.</summary>
    TurnedOff,

    /// <summary>The settings file is there but could not be read, so whether logs are kept is not known: nothing is read.</summary>
    ChoiceNotKnown,
}

/// <summary>What one fixed line of the sharing program's log says (snowflake/host/host.go). Any other line is not counted.</summary>
public enum HostEvent
{
    /// <summary>"host: SGC Labs Snowflake host ...": the program started.</summary>
    Began,

    /// <summary>"host: starting the proxy (run N, ...)".</summary>
    RunStarted,

    /// <summary>"host: stopping the proxy (run N)".</summary>
    RunStopped,

    /// <summary>"host: the proxy could not run: ...": a run ended by itself.</summary>
    RunFailed,

    /// <summary>"host: paused".</summary>
    Paused,

    /// <summary>"host: resumed".</summary>
    Resumed,

    PausedOnBattery,

    /// <summary>"host: metered connection: paused".</summary>
    PausedOnMetered,

    /// <summary>"host: not on a metered connection for ...: resuming".</summary>
    ResumedOffMetered,

    /// <summary>"host: on mains for ...: resuming".</summary>
    ResumedOnMains,

    /// <summary>"host: data cap of N GB reached; paused until ..." or the day's share of it.</summary>
    PausedByCap,

    /// <summary>"host: how much of the data limit is used is not known any more: sharing waits until it is started".</summary>
    PausedForLostTotals,

    /// <summary>"host: the totals could not be saved for 5m0s, with a data cap set: paused until they are".</summary>
    PausedUntilSaved,

    /// <summary>"host: sharing no longer waits for the totals to be saved: resuming".</summary>
    ResumedAfterSaving,

    /// <summary>"host: the data cap period or day started again (or the cap changed): resuming".</summary>
    ResumedAfterCap,

    /// <summary>"host: stopping": the service was told to stop.</summary>
    Stopping,

    /// <summary>"host: stopped".</summary>
    Stopped,

    /// <summary>"...; exiting so the service starts again cleanly" or "... exiting so the service starts a clean one".</summary>
    Restarting,

    /// <summary>"host: logs are off: ...".</summary>
    LogsOff,

    /// <summary>"host: logs are on again".</summary>
    LogsOn,

    /// <summary>"host: the new settings were refused, the previous ones stay: ...".</summary>
    SettingsRefused,
}

/// <summary>Counts taken from the sharing program's fixed log lines. No log text is kept.</summary>
public sealed record SharingLog
{
    /// <summary>The time of the oldest line read, or null when no line had a time.</summary>
    public DateTime? From { get; init; }

    /// <summary>
    /// When the program last started according to its log, or null if that is before the oldest line kept.
    /// It may have started again later: with <see cref="LogsOffSince"/>, a start while logs are off writes no first line.
    /// </summary>
    public DateTime? LastStart { get; init; }

    /// <summary>Runs of sharing started since it last started (or since the oldest line kept).</summary>
    public int RunsStarted { get; init; }

    /// <summary>Runs stopped when it was asked to, since then.</summary>
    public int RunsStopped { get; init; }

    /// <summary>Runs that stopped by themselves with a problem, since then.</summary>
    public int RunsFailed { get; init; }

    /// <summary>Logs were turned off at some point since then, so some of it may be missing.</summary>
    public bool LogsOffSince { get; init; }

    /// <summary>Earlier starts in the log that ended with "host: stopped" and no restart line.</summary>
    public int EarlierStopped { get; init; }

    /// <summary>Earlier starts that ended by ending themselves so Windows starts them again cleanly.</summary>
    public int EarlierRestarted { get; init; }

    /// <summary>Earlier starts with no ending in the log while logs were on (a crash, the process being ended, or the PC losing power look like this).</summary>
    public int EarlierNoEnding { get; init; }

    /// <summary>Earlier starts whose ending is not known because logs were off for part of the time (whatever lines follow, which may be a later, unlogged start's).</summary>
    public int EarlierLogsOff { get; init; }

    /// <summary>The newest fixed line and its time, or null when there is none.</summary>
    public (HostEvent Event, DateTime At)? Last { get; init; }
}

/// <summary>Everything the record says about the sharing program. Fields are numbers, times or values from a closed list.</summary>
public sealed record SharingFacts
{
    /// <summary>Whether Windows answered about the service.</summary>
    public bool WindowsSaid { get; init; }

    /// <summary>The service's state, or null when there is no such service (or Windows did not say).</summary>
    public ServiceStatus? Status { get; init; }

    /// <summary>The service's start type, or null when Windows did not say it.</summary>
    public ServiceConfig? Config { get; init; }

    /// <summary>The newest Windows error of a Start or a Stop that the app has no words for, or null when there was none since it was opened.</summary>
    internal UnknownServiceError? UnknownError { get; init; }

    /// <summary>What Windows Firewall says about the home network rule, or null if it could not be asked.</summary>
    public FirewallState? Firewall { get; init; }

    /// <summary>The status page's reading, or null when it did not answer.</summary>
    public SnowflakeReading? Reading { get; init; }

    /// <summary>How the log stands.</summary>
    public SharingLogState LogState { get; init; }

    /// <summary>The log's counts, when it was read.</summary>
    public SharingLog? Log { get; init; }

    /// <summary>Crash records (crash.log, crash.log.1) with something in them, when logs are kept and the folder could be listed; null when it could not be.</summary>
    public int? CrashRecords { get; init; }

    /// <summary>When the newest crash record last changed.</summary>
    public DateTime? NewestCrash { get; init; }
}

/// <summary>
/// The troubleshooting part of the record about the sharing program: what Windows says of its service, whether Windows Firewall
/// lets the home network rule work, its status page, and its own logs when kept. All of it is read without administrator rights.
/// It is written from closed lists only: the service's state and start type are Windows' numbers, the status page's state is a
/// <see cref="ProxyState"/>, and the log is read only for whole fixed lines of the program's own (<see cref="HostEvent"/>), which are counted.
/// No text from any of them is copied. The crash log needs administrator rights to open, so it is not opened; the record notes only
/// whether a non-empty one is listed in the folder and when it last changed.
/// </summary>
public static partial class SharingRecord
{
    /// <summary>The most of one log file read: the program caps each at 1 MB.</summary>
    internal const int MaxLogBytes = 2 << 20;

    private const string DateFormat = "d MMM yyyy HH:mm";

    /// <summary>The record's part about the sharing program on this PC.</summary>
    public static string ThisPc() => Section(Gather(new WindowsServiceQuery(), SnowflakeProxy.ServiceName, SnowflakeProxy.RootPath, SnowflakeProxy.ConfPath, ReadPage, WindowsHomeNetworkBlocks.ReadState) with
    {
        UnknownError = SnowflakeServiceControl.LastUnknownError,
    });

    private static SnowflakeReading? ReadPage() => SnowflakeProxy.ReadAsync().GetAwaiter().GetResult();

    /// <summary>Reads the facts. Errors are not thrown; anything unreadable is recorded as such.</summary>
    internal static SharingFacts Gather(IServiceQuery windows, string service, string root, string confPath, Func<SnowflakeReading?> page, Func<FirewallState?> firewall)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(firewall);
        bool said = true;
        ServiceStatus? status = null;
        ServiceConfig? config = null;
        try
        {
            status = windows.Status(service);
            if (status is not null) { config = windows.Config(service); }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            said = status is not null;   // the state was read, the start type was not
        }
        SnowflakeReading? reading = null;
        try { reading = page(); }
#pragma warning disable CA1031 // a status page that does not answer, whatever the reason, is said so; the record is still made
        catch (Exception) { }
#pragma warning restore CA1031
        FirewallState? wall = null;
        try { wall = firewall(); }
#pragma warning disable CA1031 // Windows Firewall that cannot be read, whatever the reason, is said so; the record is still made
        catch (Exception) { }
#pragma warning restore CA1031
        SharingLogState state = SnowflakeLogChoice.Read(confPath) switch
        {
            SnowflakeLogChoice.Choice.Off => SharingLogState.TurnedOff,
            SnowflakeLogChoice.Choice.Unknown => SharingLogState.ChoiceNotKnown,
            _ => SharingLogState.Read,
        };
        SharingLog? log = null;
        int? crashes = null;
        DateTime? newestCrash = null;
        if (state == SharingLogState.Read)
        {
            (state, log) = ReadLog(root);
            (crashes, newestCrash) = ListCrashRecords(root);
        }
        return new SharingFacts { WindowsSaid = said, Status = status, Config = config, Firewall = wall, Reading = reading,LogState = state, Log = log, CrashRecords = crashes, NewestCrash = newestCrash };
    }

    /// <summary>The log and the one before it, read through handles that follow no link, and counted.</summary>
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

    /// <summary>
    /// Counts non-empty crash records and finds when the newest changed, from the folder listing only.
    /// Only administrators, SYSTEM and the service can open them, and the program writes only crash output there. Null if the folder cannot be listed.
    /// </summary>
    private static (int?, DateTime?) ListCrashRecords(string root)
    {
        try
        {
            // the folders are opened first through handles that follow no link; only administrators and the service may change them
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
            int count = 0;
            DateTime? newest = null;
            foreach (FileInfo file in new DirectoryInfo(Path.Combine(root, "data")).EnumerateFiles())   // sizes and times from the folder's list: no file is opened
            {
                if (file.Name is not ("crash.log" or "crash.log.1") || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length == 0) { continue; }
                count++;
                if (newest is null || file.LastWriteTimeUtc > newest) { newest = file.LastWriteTimeUtc; }
            }
            return (count, newest);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return (0, null);
        }
#pragma warning disable CA1031 // a folder that cannot be listed is said so
        catch (Exception)
        {
            return (null, null);
        }
#pragma warning restore CA1031
    }

    /// <summary>Counts the fixed lines of the log before the newest one (<paramref name="older"/>, snowflake.log.1) and the newest (snowflake.log).</summary>
    internal static SharingLog Count(byte[]? older, byte[]? newer)
    {
        List<(HostEvent Event, DateTime At)> events = [];
        DateTime? from = null;
        foreach (byte[]? part in new[] { older, newer })
        {
            if (part is null) { continue; }
            foreach (string raw in Encoding.Latin1.GetString(part).Split('\n'))
            {
                Match m = Stamped().Match(raw.TrimEnd('\r'));
                if (!m.Success || !DateTime.TryParseExact(m.Groups["at"].Value, "yyyy'/'MM'/'dd HH':'mm':'ss", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime at)) { continue; }
                from ??= at;
                if (Read(m.Groups["msg"].Value) is { } e) { events.Add((e, at)); }
            }
        }

        // the log split into the program's starts: each begins with its first line, and the part before the first is a start older than the log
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

    /// <summary>The fixed line a message is, or null for any other line (pion's, the library's, the hourly summary, an error's own text).</summary>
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

    /// <summary>The record's part, CRLF line endings, starting with a blank line so it follows the helper's part.</summary>
    public static string Section(SharingFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        StringBuilder text = new();
        void Line(string s = "") => text.Append(s).Append("\r\n");
        Line();
        Line("The sharing program, when this record was made");
        Line();
        Line("This says what Windows and the sharing program said about it. It is made only from a fixed list of words and numbers: nothing is copied from its log.");
        Line();
        Line("What Windows says:");
        if (!facts.WindowsSaid && facts.Status is null) { Line("  Windows did not say."); }
        else if (facts.Status is null) { Line("  The sharing program is not on this PC."); }
        else
        {
            Line($"  It is {Say(facts.Status)}.");
            Line(facts.Config is null ? "  Windows did not say when it starts it." : $"  {StartSentence(facts.Config)}");
        }
        if (facts.UnknownError is { } unknown) { Line($"  {Say(unknown)}"); }
        Line();
        Line("Windows Firewall:");
        FirewallLines(facts.Firewall, Line);
        Line();
        Line("What the sharing program says:");
        if (facts.Reading is null) { Line("  It did not answer."); }
        else
        {
            Line($"  {Capital(Say(facts.Reading.State))}.");
            Line($"  Sharing started {Times(facts.Reading.Starts)} since the sharing program started.");
        }
        Line();
        Line("The sharing program's log:");
        switch (facts.LogState)
        {
            case SharingLogState.TurnedOff:
                Line("  Logs are turned off in Settings, so its log and crash log were not read.");
                break;
            case SharingLogState.ChoiceNotKnown:
                Line("  Its settings could not be read, so its log and crash log were not read.");
                break;
            case SharingLogState.NoLog:
                Line("  There is no log.");
                break;
            case SharingLogState.NotReadable:
                Line("  Its log could not be read.");
                break;
            default:
                if (facts.Log is { } log) { LogLines(log, Line); }
                break;
        }
        if (facts.LogState is SharingLogState.Read or SharingLogState.NoLog or SharingLogState.NotReadable)
        {
            Line();
            Line("Crash log:");
            Line(facts.CrashRecords switch
            {
                null => "  It could not be seen whether there is one.",
                0 => "  There is none.",
                1 => $"  There is one, last changed {Time(facts.NewestCrash)}. Only an administrator can open it.",
                int n => $"  There are {n.ToString(CultureInfo.InvariantCulture)}, the newest last changed {Time(facts.NewestCrash)}. Only an administrator can open them.",
            });
        }
        return text.ToString();
    }

    /// <summary>
    /// Whether the home network rule can work: it does nothing while the firewall is off or a group policy blocks locally made rules.
    /// FirewallEnabled reads the PC's own setting, which a group policy can override (Microsoft Learn), so it is reported as a setting.
    /// </summary>
    private static void FirewallLines(FirewallState? wall, Action<string> line)
    {
        if (wall is null) { line("  It could not be read."); return; }
        FirewallProfiles current = wall.Current ?? FirewallProfiles.None;
        List<FirewallProfiles> kinds = [.. new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public }.Where(k => (current & k) != 0)];
        if (kinds.Count == 0) { line("  It did not say what kind of network this PC is on."); }
        else
        {
            line(kinds.Count == 1
                ? $"  It counts the network this PC is on now as {Say(kinds[0])}."
                : $"  It counts the networks this PC is on now as {string.Join(", ", kinds.Take(kinds.Count - 1).Select(Say))} and {Say(kinds[^1])}.");
            foreach (FirewallProfiles kind in kinds)
            {
                line((wall.On & kind) != 0 ? $"  Its setting on this PC for {Say(kind)} networks is on."
                    : (wall.Off & kind) != 0 ? $"  Its setting on this PC for {Say(kind)} networks is off. Unless a group policy turns it on, the sharing program's home network rule does nothing there."
                    : $"  Its setting on this PC for {Say(kind)} networks could not be read.");
            }
        }
        line(wall.LocalRules switch
        {
            LocalRulesUse.Used => "  It uses rules made on this PC.",
            LocalRulesUse.UsedOnSome => "  It uses rules made on this PC on some of the networks this PC is on now, not all.",
            LocalRulesUse.IgnoredByPolicy => "  A group policy stops it using rules made on this PC, so the sharing program's home network rule does nothing.",
            LocalRulesUse.IgnoredByPolicyOnSome => "  A group policy stops it using rules made on this PC on some of the networks this PC is on now, so the sharing program's home network rule does nothing there.",
            LocalRulesUse.InboundBlocked => "  It said only that it blocks all incoming connections, not whether it uses rules made on this PC.",
            LocalRulesUse.InboundBlockedOnSome => "  It said only that it blocks all incoming connections on some of the networks this PC is on now, not whether it uses rules made on this PC.",
            LocalRulesUse.NotKnown => "  It gave an answer this version does not know to whether it uses rules made on this PC.",
            _ => "  Whether it uses rules made on this PC could not be read.",
        });
    }

    /// <summary>A kind of network, in Windows' own words.</summary>
    internal static string Say(FirewallProfiles kind) => kind switch
    {
        FirewallProfiles.Domain => "domain",
        FirewallProfiles.Private => "private",
        FirewallProfiles.Public => "public",
        _ => "a kind this version does not know",
    };

    private static void LogLines(SharingLog log, Action<string> line)
    {
        if (log.From is null) { line("  It has no lines with a time."); return; }
        line($"  The oldest line kept is from {Time(log.From)}.");
        // a program started while logs were off writes no first line, so after logs were off the newest start in the log may not be the last one
        line(log.LastStart is { } start
            ? log.LogsOffSince ? $"  It last started at {Time(start)} or later." : $"  It last started {Time(start)}."
            : "  It started before the oldest line kept.");
        line($"  Since then sharing started {Times(log.RunsStarted)}, was stopped {Times(log.RunsStopped)}, and stopped by itself with a problem {Times(log.RunsFailed)}.");
        if (log.LogsOffSince) { line("  Logs were off for part of that time, so some of it, a start included, may not be in the log."); }
        int earlier = log.EarlierStopped + log.EarlierRestarted + log.EarlierNoEnding + log.EarlierLogsOff;
        if (earlier > 0)
        {
            List<string> how = [];
            if (log.EarlierStopped > 0) { how.Add($"it stopped when asked {Times(log.EarlierStopped)}"); }
            if (log.EarlierRestarted > 0) { how.Add($"it ended itself to be started again cleanly {Times(log.EarlierRestarted)}"); }
            if (log.EarlierNoEnding > 0) { how.Add($"the log has no ending for it {Times(log.EarlierNoEnding)}"); }
            if (log.EarlierLogsOff > 0) { how.Add($"logs were off, so how it ended is not known, {Times(log.EarlierLogsOff)}"); }
            line($"  Before that it started {Times(earlier)} in the log: {string.Join("; ", how)}.");
        }
        if (log.Last is { } last) { line($"  The newest line: {Say(last.Event)}, {Time(last.At)}."); }
    }

    /// <summary>The service's state, in words, from Windows' number.</summary>
    internal static string Say(ServiceStatus status) => status.State switch
    {
        1 => "stopped",
        2 => "starting",
        3 => "stopping",
        4 => "running",
        5 => "continuing",
        6 => "pausing",
        7 => "paused",
        _ => "in a state this version does not know",
    };

    /// <summary>What a Start or a Stop tried, with Windows' error number.</summary>
    internal static string Say(UnknownServiceError unknown)
    {
        string tried = unknown.Tried switch
        {
            ServiceRequest.Start => "Starting it",
            ServiceRequest.StartStopped => "Starting it without sharing",
            ServiceRequest.Pause => "Pausing it",
            ServiceRequest.Continue => "Continuing it",
            _ => "Reading its state for a Start or a Stop",
        };
        return $"{tried} failed with Windows error {unknown.Error.ToString(CultureInfo.InvariantCulture)}, {Time(unknown.At)}.";
    }

    /// <summary>When Windows starts the service, from its start type.</summary>
    internal static string StartSentence(ServiceConfig config) => config.StartType switch
    {
        "auto" => "Windows starts it when Windows starts.",
        "delayed-auto" => "Windows starts it a short while after Windows starts.",
        "demand" => "Windows starts it only when asked to.",
        "disabled" => "It is switched off in Windows, so it cannot start.",
        _ => "It has a start type this version does not know.",
    };

    /// <summary>The status page's state, in words.</summary>
    internal static string Say(ProxyState state) => state switch
    {
        ProxyState.Starting => "starting",
        ProxyState.Running => "sharing",
        ProxyState.PausedByUser => "paused",
        ProxyState.PausedOnBattery => "paused while the PC is on battery",
        ProxyState.PausedOnMetered => "paused while the connection has limited data",
        ProxyState.PausedByCap => "paused because the data limit is reached",
        ProxyState.PausedForLostTotals => "paused because how much of the data limit is used is not known any more",
        ProxyState.PausedUntilSaved => "paused because the data totals cannot be saved",
        ProxyState.Off => "switched off in its settings",
        ProxyState.Error => "something went wrong",
        _ => "in a state this version does not know",
    };

    /// <summary>A fixed line of the log, in words.</summary>
    internal static string Say(HostEvent e) => e switch
    {
        HostEvent.Began => "the sharing program started",
        HostEvent.RunStarted => "sharing started",
        HostEvent.RunStopped => "sharing was stopped",
        HostEvent.RunFailed => "sharing stopped by itself with a problem",
        HostEvent.Paused => "paused",
        HostEvent.Resumed => "continued",
        HostEvent.PausedOnBattery => "paused because the PC went on battery",
        HostEvent.ResumedOnMains => "continued because the PC was back on mains power",
        HostEvent.PausedOnMetered => "paused because the connection had limited data",
        HostEvent.ResumedOffMetered => "continued because the connection no longer had limited data",
        HostEvent.PausedByCap => "paused because the data limit was reached",
        HostEvent.PausedForLostTotals => "paused because how much of the data limit is used was not known any more",
        HostEvent.PausedUntilSaved => "paused because the data totals could not be saved",
        HostEvent.ResumedAfterSaving => "continued: it no longer waited for the data totals to be saved",
        HostEvent.ResumedAfterCap => "continued because a new month or day of the data limit began, or the limit changed",
        HostEvent.Stopping => "the sharing program was asked to stop",
        HostEvent.Stopped => "the sharing program stopped",
        HostEvent.Restarting => "the sharing program ended itself to be started again cleanly",
        HostEvent.LogsOff => "logs were turned off",
        HostEvent.LogsOn => "logs were turned on again",
        HostEvent.SettingsRefused => "new settings were refused and the ones before kept",
        _ => "something this version does not know",
    };

    private static string Times(long n) => n == 1 ? "1 time" : n.ToString(CultureInfo.InvariantCulture) + " times";

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static string Time(DateTime? at) => at is { } t ? t.ToUniversalTime().ToString(DateFormat, CultureInfo.InvariantCulture) + " UTC" : "at a time not known";

    [GeneratedRegex(@"^(?<at>[0-9]{4}/[0-9]{2}/[0-9]{2} [0-9]{2}:[0-9]{2}:[0-9]{2}) (?<msg>host: .*)\z", RegexOptions.CultureInvariant)]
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

    [GeneratedRegex(@"^host: (the proxy has not stopped after [0-9a-z.]+|[0-9]+ error answers from the broker or the NAT probe have left as many connections open|[0-9]+ proxy runs in this process); exiting so the service starts (again cleanly|a clean one)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RestartLine();
}
