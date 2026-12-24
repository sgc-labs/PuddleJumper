// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

public enum ControlResult
{
    /// <summary>Accepted, or the service was already as asked.</summary>
    Done,

    NotAllowed,

    /// <summary>There is no such service.</summary>
    NotInstalled,

    NotRunning,

    /// <summary>
    /// Between states (starting, stopping, pausing): from a look, or from a Start that Windows took and that is still on its way after the
    /// time it is waited for.
    /// </summary>
    Changing,

    /// <summary>
    /// A look only. A person paused it, or sharing waits until the settings are saved or the data count starts again
    /// (<see cref="StopFound"/>).
    /// </summary>
    Paused,

    /// <summary>Not in its current state, for example Continue when it is not paused.</summary>
    Refused,

    /// <summary>Anything else: it did not take the request, or did not answer in time.</summary>
    Failed,

    /// <summary>
    /// ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND from StartService, for example because an antivirus removed the program.
    /// </summary>
    ProgramMissing,

    /// <summary>
    /// An antivirus would not let the program run: ERROR_VIRUS_INFECTED (225) and only that. A VPN or firewall leaves no such sign, so it
    /// is not guessed at.
    /// </summary>
    ProgramBlocked,

    /// <summary>Start type Disabled (ERROR_SERVICE_DISABLED): no plain start can work.</summary>
    SwitchedOff,

    /// <summary>
    /// Windows took a Start, and the service went back to Paused before it was ever running: after a settings reset, until the settings are
    /// saved, and when the sharing program cannot read the file that says why sharing is stopped (<c>startHeld</c> in
    /// snowflake\host\choice.go). Trying again does not help.
    /// </summary>
    DidNotStart,
}

/// <summary>What the person can do with the proxy from its window.</summary>
public enum ControlAction
{
    None,

    /// <summary>The service is started, or let go on after a stop. Windows asks nothing.</summary>
    Start,

    /// <summary>Sharing stays stopped until Start.</summary>
    Stop,

    /// <summary>
    /// Start sharing where it is missing, damaged or switched off, or runs an earlier program: Windows asks for permission once, the helper
    /// puts it right (<see cref="SnowflakeInstall"/>), then sharing starts. The button says the same as <see cref="Start"/> and wears the
    /// shield.
    /// </summary>
    PutRight,

    /// <summary>Open the download page: the proxy reports a state this version does not know. The tray offers it through Open.</summary>
    GetUpdate,

    /// <summary>
    /// Open Windows Security, where the person can allow a blocked program. The window has Check again beside it. The tray offers it
    /// through Open.
    /// </summary>
    OpenSecurity,

    /// <summary>Look again whether the program is allowed, once Windows Security was opened. The tray offers it through Open.</summary>
    CheckAgain,

    /// <summary>
    /// After a settings reset sharing starts only once they are saved. The tray offers it through Open, and by its own Settings.
    /// </summary>
    OpenSettings,
}

/// <summary>
/// Start and Stop for the proxy's service. The setup program lets everyone signed in at the PC start, pause and continue it, and nothing
/// that changes how it is set up; Stop is a pause, which the sharing program keeps through a restart. Every answer is judged by Windows'
/// number, never by text that a Windows in another language translates.
/// </summary>
public static partial class SnowflakeServiceControl
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    public static ControlAction ActionFor(SnowflakeReading? reading) => reading is null ? ControlAction.Start : reading.State switch
    {
        ProxyState.Running or ProxyState.Starting => ControlAction.Stop,
        ProxyState.Error => ControlAction.Stop,   // it is on and tries again by itself, so switching it off is the choice there is
        // it goes on by itself, so stopping it is still a choice to make
        ProxyState.PausedOnBattery or ProxyState.PausedOnMetered or ProxyState.PausedByCap or ProxyState.PausedUntilSaved => ControlAction.Stop,
        ProxyState.PausedByUser or ProxyState.PausedForLostTotals => ControlAction.Start,
        ProxyState.Off => ControlAction.PutRight,
        _ => ControlAction.GetUpdate,   // a state this version does not know
    };

    /// <summary>
    /// Whether the service exists and is up. Failed means it could not be told, no answer came within 15 seconds, or an earlier read is
    /// still waiting for the service manager. Only state number 1 counts as stopped; any other number, documented or not, leaves the first
    /// minutes of grace as they were.
    /// </summary>
    public static Task<ControlResult> ProbeAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => ProbeAsync(ThisPc, service, cancel);

    /// <summary>
    /// A read is shared: a second probe of the same service waits on it for the rest of the limit, and once it has outlived the limit the
    /// next probe fails at once. So no probe piles another thread onto a service manager that is not answering.
    /// </summary>
    internal static async Task<ControlResult> ProbeAsync(IServiceQuery query, string service, CancellationToken cancel, TimeSpan? wait = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        CheckName(service);
        cancel.ThrowIfCancellationRequested();
        TimeSpan limit = wait ?? Wait;
        Task<(ServiceStatus? Status, int? Error)> read;
        lock (StillReading)
        {
            if (StillReading.TryGetValue(query, out InFlight? earlier) && !earlier.Read.IsCompleted && earlier.Service == service)
            {
                TimeSpan waited = Stopwatch.GetElapsedTime(earlier.Started);
                if (waited >= limit) { return ControlResult.Failed; }   // asking again would not help
                read = earlier.Read;
                limit -= waited;
            }
            else
            {
                read = Task.Run(() => Read(query, service), CancellationToken.None);   // the service manager can be slow to answer
                StillReading.AddOrUpdate(query, new InFlight(read, service, Stopwatch.GetTimestamp()));
            }
        }
        try
        {
            (ServiceStatus? status, int? error) = await read.WaitAsync(limit, cancel).ConfigureAwait(false);
            return error is { } code ? code == AccessDenied ? ControlResult.NotAllowed : ControlResult.Failed
                : status is null ? ControlResult.NotInstalled
                : status.State == StoppedState ? ControlResult.NotRunning
                : status.State == RunningState ? ControlResult.Done
                : status.State == PausedState ? ControlResult.Paused
                : ControlResult.Changing;
        }
        catch (TimeoutException)
        {
            return ControlResult.Failed;   // the time limit is a failure; the caller's cancel is theirs to see
        }
    }

    /// <summary>
    /// A read that outlives the probe must not end in an unread exception, which the app would count as unexpected: a refusal is returned
    /// as a number.
    /// </summary>
    private static (ServiceStatus? Status, int? Error) Read(IServiceQuery query, string service)
    {
        try
        {
            return (query.Status(service), null);
        }
        catch (Win32Exception e)
        {
            return (null, e.NativeErrorCode);
        }
#pragma warning disable CA1031 // a read nobody may be waiting for must end without an exception: any other one is a failure to read
        catch (Exception)
        {
            return (null, UnknownError);
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Windows starts a delayed-start service about two minutes after the last automatic one, and a slow PC takes longer. After this it
    /// counts as stopped.
    /// </summary>
    internal static readonly TimeSpan StartsSoonAfterBoot = TimeSpan.FromMinutes(5);

    /// <summary>
    /// True for delayed automatic start when Windows booted less than <see cref="StartsSoonAfterBoot"/> ago, false when it cannot be told.
    /// Ask only of a service Windows says is stopped.
    /// </summary>
    public static Task<bool> StartsByItselfSoonAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default)
    {
        CheckName(service);
        TimeSpan sinceBoot = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return StartsByItselfSoonAsync(ThisPc, service, sinceBoot, cancel);
    }

    /// <summary>A service manager that does not answer within <see cref="Wait"/> is a "no".</summary>
    internal static async Task<bool> StartsByItselfSoonAsync(IServiceQuery query, string service, TimeSpan sinceBoot, CancellationToken cancel, TimeSpan? wait = null)
    {
        try
        {
            return await Task.Run(() => StartsByItselfSoon(query, service, sinceBoot), cancel).WaitAsync(wait ?? Wait, cancel).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    internal static bool StartsByItselfSoon(IServiceQuery query, string service, TimeSpan sinceBoot)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (sinceBoot < TimeSpan.Zero || sinceBoot >= StartsSoonAfterBoot) { return false; }
        try
        {
            return query.Config(service) is { StartCode: AutoStart, Delayed: true };
        }
#pragma warning disable CA1031 // not being able to tell is "no": the window says "Not running", as it did before
        catch (Exception)
        {
            return false;
        }
#pragma warning restore CA1031
    }

    private const int AutoStart = 2;   // SERVICE_AUTO_START

    private static readonly WindowsServiceQuery ThisPc = new();

    /// <summary>Each query's read in flight: a hung service manager is one PC's, whatever service was asked about.</summary>
    private static readonly ConditionalWeakTable<IServiceQuery, InFlight> StillReading = new();

    /// <param name="Started">By <see cref="Stopwatch.GetTimestamp"/>.</param>
    private sealed record InFlight(Task<(ServiceStatus? Status, int? Error)> Read, string Service, long Started);

    private const int UnknownError = -1;   // not a Windows error number: the read failed some other way

    private const int StoppedState = 1;   // SERVICE_STOPPED
    private const int RunningState = 4;   // SERVICE_RUNNING
    private const int PausedState = 7;    // SERVICE_PAUSED

    private const int AccessDenied = 5;   // ERROR_ACCESS_DENIED

    private static readonly TimeSpan RightsWait = TimeSpan.FromSeconds(1);

    // an account's rights seldom change, and a press is still answered by Windows
    private static readonly TimeSpan RightsKept = TimeSpan.FromMinutes(1);

    private static readonly ControlRight ThisService = new(() => ServiceControlCalls.Rights(SnowflakeProxy.ServiceName), RightsWait, RightsKept);

    /// <summary>
    /// False only when Windows refuses the right itself. When it cannot tell, the last known answer stays (true at first), so the button
    /// stays and Windows answers the press. It runs while the window is drawn, so the wait is short and an answer is kept for a minute.
    /// </summary>
    public static bool MayControl() => ThisService.Held();

    /// <summary>
    /// One right, asked of Windows one call at a time, so a silent service manager costs one short wait and one thread, not one per look.
    /// </summary>
    /// <param name="ask">Asks Windows; returns 0 or Windows' error number.</param>
    /// <param name="wait">How long a look waits for a new call.</param>
    /// <param name="keep">How long an answer is used before Windows is asked again; zero asks at every look.</param>
    /// <param name="clock">Milliseconds that only go up.</param>
    internal sealed class ControlRight(Func<int> ask, TimeSpan wait, TimeSpan keep = default, Func<long>? clock = null)
    {
        private readonly Lock _gate = new();
        private Task<int>? _out;
        private bool _held = true;
        private long? _answeredAt;

        private long Now => clock?.Invoke() ?? Environment.TickCount64;

        public bool Held()
        {
            lock (_gate)
            {
                if (_out is null && _answeredAt is { } at && Now - at < (long)keep.TotalMilliseconds) { return _held; }
                if (_out is null)
                {
                    _out = Task.Run(ask);
                    if (!_out.Wait(wait)) { return _held; }
                }
                else if (!_out.IsCompleted) { return _held; }
                _held = _out.Result != AccessDenied;
                _out = null;
                _answeredAt = Now;
                return _held;
            }
        }
    }

    /// <summary>For the hero's line (so held to its eight words by the tests) and the tray notification. Empty for Done.</summary>
    /// <param name="action">What was pressed: a refusal says what did not happen, and what to do, by it.</param>
    public static string Sentence(ControlResult result, ControlAction action = ControlAction.None) => result switch
    {
        ControlResult.Done => string.Empty,
        ControlResult.NotAllowed => "Windows does not let this account do that.",
        ControlResult.NotInstalled => "Sharing is missing from this PC.",
        ControlResult.NotRunning => "Sharing is not running right now.",
        ControlResult.Refused => action switch
        {
            ControlAction.Stop => "Sharing was not stopped. Try again shortly.",
            ControlAction.Start => "Sharing did not start. Try again shortly.",
            _ => Sentence(ControlResult.Failed),
        },
        ControlResult.ProgramMissing => "Snowflake is missing from this PC.",
        ControlResult.ProgramBlocked => "Your antivirus stopped Snowflake from starting.",
        ControlResult.SwitchedOff => SnowflakeSummary.SwitchedOffLine,
        ControlResult.DidNotStart => DidNotStartSentence,
        ControlResult.Changing when action == ControlAction.Start => string.Empty,   // "Starting up" says it
        _ => "Puddle Jumper could not do that. Try again.",
    };

    /// <summary>For a Start that the sharing program did not take.</summary>
    public const string DidNotStartSentence = "Sharing did not start.";

    /// <summary>From Windows' error number for a start, pause or continue; 0 when it was accepted.</summary>
    internal static ControlResult ResultOf(int error) => error switch
    {
        0 or 1056 => ControlResult.Done,                  // 1056: ERROR_SERVICE_ALREADY_RUNNING, which is what a start wanted
        2 or 3 => ControlResult.ProgramMissing,           // ERROR_FILE_NOT_FOUND, ERROR_PATH_NOT_FOUND
        226 => ControlResult.ProgramMissing,              // ERROR_VIRUS_DELETED: an antivirus removed the file
        225 => ControlResult.ProgramBlocked,              // ERROR_VIRUS_INFECTED: an antivirus would not let it run
        5 => ControlResult.NotAllowed,                    // ERROR_ACCESS_DENIED
        1060 => ControlResult.NotInstalled,               // ERROR_SERVICE_DOES_NOT_EXIST
        1062 => ControlResult.NotRunning,                 // ERROR_SERVICE_NOT_ACTIVE
        1052 => ControlResult.Refused,                    // ERROR_INVALID_SERVICE_CONTROL: not in its state just now
        1058 => ControlResult.SwitchedOff,                // ERROR_SERVICE_DISABLED: trying again will not help
        _ => ControlResult.Failed,
    };

    private static void CheckName(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!ServiceNamePattern().IsMatch(service)) { throw new ArgumentException($"Not a service name: '{service}'.", nameof(service)); }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();
}
