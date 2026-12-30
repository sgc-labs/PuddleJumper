// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>Whether the sharing program keeps a log, and whether it could be read.</summary>
public enum SharingLogState
{
    Read,

    /// <summary>Logs are kept and there is none: not written yet, or deleted.</summary>
    NoLog,

    /// <summary>It could not be read safely.</summary>
    NotReadable,

    /// <summary>Turned off in Settings: neither the log nor the crash log is read.</summary>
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

/// <summary>Counts from the sharing program's fixed log lines. No log text is kept.</summary>
public sealed record SharingLog
{
    /// <summary>The time of the oldest line read, whoever wrote it.</summary>
    public DateTime? From { get; init; }

    /// <summary>
    /// Null when the last start is before the oldest line kept. The program may have started again later: a start while logs are off writes
    /// no first line (<see cref="LogsOffSince"/>).
    /// </summary>
    public DateTime? LastStart { get; init; }

    /// <summary>Since the program last started, or since the oldest line kept.</summary>
    public int RunsStarted { get; init; }

    /// <summary>Those that stopped when asked to, since then.</summary>
    public int RunsStopped { get; init; }

    /// <summary>Those that stopped by themselves with a problem, since then.</summary>
    public int RunsFailed { get; init; }

    /// <summary>Logs were off at some point since then, so some of it may be missing.</summary>
    public bool LogsOffSince { get; init; }

    /// <summary>Earlier starts that ended with "host: stopped" and no restart line.</summary>
    public int EarlierStopped { get; init; }

    /// <summary>Earlier starts that ended themselves so that Windows starts them again cleanly.</summary>
    public int EarlierRestarted { get; init; }

    /// <summary>Earlier starts with no ending while logs were on: a crash, the process being ended, or the PC losing power.</summary>
    public int EarlierNoEnding { get; init; }

    /// <summary>
    /// Earlier starts whose ending is not known: logs were off for a time, so the lines that follow may be a later start's.
    /// </summary>
    public int EarlierLogsOff { get; init; }

    /// <summary>The newest fixed line.</summary>
    public (HostEvent Event, DateTime At)? Last { get; init; }
}

/// <summary>What the record says about the sharing program: numbers, times and values from closed lists only.</summary>
public sealed record SharingFacts
{
    /// <summary>Whether Windows answered about the service.</summary>
    public bool WindowsSaid { get; init; }

    /// <summary>Null when there is no such service, or Windows did not say.</summary>
    public ServiceStatus? Status { get; init; }

    public ServiceConfig? Config { get; init; }

    /// <summary>The newest Windows error of a Start or a Stop, since the app was opened, that the app has no words for.</summary>
    internal UnknownServiceError? UnknownError { get; init; }

    /// <summary>Whether Windows Firewall lets the home network rule work; null when it could not be asked.</summary>
    public FirewallState? Firewall { get; init; }

    /// <summary>Null when the status page did not answer.</summary>
    public SnowflakeReading? Reading { get; init; }

    public SharingLogState LogState { get; init; }

    public SharingLog? Log { get; init; }

    /// <summary>Crash logs with something in them, when logs are kept; null when the folder could not be listed.</summary>
    public int? CrashRecords { get; init; }

    public DateTime? NewestCrash { get; init; }
}
