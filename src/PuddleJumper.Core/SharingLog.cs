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
    /// When the program last started according to its log, or null if that is before the oldest line kept. It may have started again later:
    /// with <see cref="LogsOffSince"/>, a start while logs are off writes no first line.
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

    /// <summary>
    /// Earlier starts with no ending in the log while logs were on: a crash, the process being ended, or the PC losing power.
    /// </summary>
    public int EarlierNoEnding { get; init; }

    /// <summary>
    /// Earlier starts whose ending is not known because logs were off for part of the time: the lines that follow may be a later, unlogged
    /// start's.
    /// </summary>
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

    /// <summary>The newest Windows error of a Start or a Stop, since the app was opened, that it has no words for.</summary>
    internal UnknownServiceError? UnknownError { get; init; }

    /// <summary>What Windows Firewall says about the home network rule, or null if it could not be asked.</summary>
    public FirewallState? Firewall { get; init; }

    /// <summary>The status page's reading, or null when it did not answer.</summary>
    public SnowflakeReading? Reading { get; init; }

    /// <summary>How the log stands.</summary>
    public SharingLogState LogState { get; init; }

    /// <summary>The log's counts, when it was read.</summary>
    public SharingLog? Log { get; init; }

    /// <summary>
    /// Crash records (crash.log, crash.log.1) with something in them, when logs are kept and the folder could be listed; null when it could
    /// not be.
    /// </summary>
    public int? CrashRecords { get; init; }

    /// <summary>When the newest crash record last changed.</summary>
    public DateTime? NewestCrash { get; init; }
}
