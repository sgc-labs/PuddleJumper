// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;

namespace PuddleJumper.Core;

/// <summary>The part that puts the facts into words.</summary>
public static partial class SharingRecord
{
    private const string DateFormat = "d MMM yyyy HH:mm";

    /// <summary>Starts with a blank line, so that it follows the helper's part.</summary>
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
    /// The home network rule does nothing while the firewall is off or a group policy blocks locally made rules. FirewallEnabled is the
    /// PC's own setting, which a group policy can override (Microsoft Learn), so it is reported as a setting.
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

    /// <summary>In Windows' own words.</summary>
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
        // a program started while logs were off writes no first line, so the newest start in the log may not be the last one
        line(log.LastStart is { } start
            ? log.LogsOffSince ? $"  It last started at {Time(start)} or later." : $"  It last started {Time(start)}."
            : log.LogsOffSince ? "  It started before the oldest line kept, or while logs were off."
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

    internal static string StartSentence(ServiceConfig config) => config.StartType switch
    {
        "auto" => "Windows starts it when Windows starts.",
        "delayed-auto" => "Windows starts it a short while after Windows starts.",
        "demand" => "Windows starts it only when asked to.",
        "disabled" => "It is switched off in Windows, so it cannot start.",
        _ => "It has a start type this version does not know.",
    };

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
}
