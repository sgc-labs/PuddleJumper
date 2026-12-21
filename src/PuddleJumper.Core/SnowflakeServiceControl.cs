// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>What pausing or continuing the proxy's Windows service came to.</summary>
public enum ControlResult
{
    /// <summary>Windows accepted it (or the service was already as asked).</summary>
    Done,

    /// <summary>This account has no right to do it.</summary>
    NotAllowed,

    /// <summary>There is no such service: the proxy is not set up on this PC.</summary>
    NotInstalled,

    /// <summary>The service is not running.</summary>
    NotRunning,

    /// <summary>A look only: the service is there and between states (starting, stopping, pausing), so it is neither stopped nor running.</summary>
    Changing,

    /// <summary>A look only: the service is there and paused, which Windows is told only when a person pauses it.</summary>
    Paused,

    /// <summary>The service does not take that in its current state (for example Continue when it is not paused).</summary>
    Refused,

    /// <summary>Anything else: it did not take the request, or did not answer in time.</summary>
    Failed,

    /// <summary>
    /// The service exists but its program does not, for example because an antivirus removed it.
    /// Windows could not find the file (ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND from StartService).
    /// </summary>
    ProgramMissing,

    /// <summary>
    /// An antivirus would not let the program run: Windows answered ERROR_VIRUS_INFECTED (225).
    /// Only that number counts. A VPN or firewall leaves no such sign, so it is not guessed at.
    /// </summary>
    ProgramBlocked,

    /// <summary>The service exists, but its settings are closed to this Windows account because another account set up sharing.</summary>
    SetUpByAnother,

    /// <summary>The service is switched off in Windows (start type Disabled, ERROR_SERVICE_DISABLED): no press in the app can start it.</summary>
    SwitchedOff,
}

/// <summary>What the person can do with the proxy from its window, given what it is doing.</summary>
public enum ControlAction
{
    /// <summary>Nothing to offer.</summary>
    None,

    /// <summary>Start the service, which is not answering.</summary>
    Start,

    /// <summary>Pause it.</summary>
    Pause,

    /// <summary>Continue it after a pause the person made.</summary>
    Continue,

    /// <summary>Set the proxy up on this PC (it is not there yet).</summary>
    SetUp,

    /// <summary>Switch the proxy on again: it is there and answering, but its settings say it is off (needs Windows' permission, as Set up does).</summary>
    SwitchOn,

    /// <summary>
    /// Save a log file. The proxy retries by itself, so the person only needs the record to give to whoever helps.
    /// The tray offers it through Open.
    /// </summary>
    SaveRecord,

    /// <summary>
    /// Open the download page. The proxy reports a state this version does not know, so a newer version is the fix.
    /// The tray offers it through Open.
    /// </summary>
    GetUpdate,

    /// <summary>
    /// Put the sharing program back from Puddle Jumper's own copy, when the service exists but its program is gone.
    /// Needs Windows' permission, as an update does. The tray offers it through Open.
    /// </summary>
    PutBack,

    /// <summary>
    /// Open Windows Security, where the person can allow the program that an antivirus blocked.
    /// Pressing it also brings Start back for once it is allowed. The tray offers it through Open.
    /// </summary>
    OpenSecurity,

    /// <summary>
    /// Remove what is left of sharing: the service is there but its folder is not. Runs the helper's removal (as Settings does), then Set up is offered.
    /// Needs Windows' permission. Only the main window has it; the tray offers it through Open.
    /// </summary>
    RemoveLeftover,

    /// <summary>
    /// Remove sharing that another Windows account set up, so this account can set up its own. Runs the same removal as <see cref="RemoveLeftover"/>,
    /// then Set up is offered. Needs an administrator and Windows' permission. Only the main window has it; the tray offers it through Open.
    /// </summary>
    RemoveSharing,
}

/// <summary>
/// Start, Pause and Continue for the proxy's service. Puddle Jumper's setup gives the person the rights to start, stop,
/// pause and continue it, and nothing that changes how the service is set up.
/// It calls Windows' service functions directly (<see cref="ServiceControlCalls"/>) after checking the service name,
/// and judges each answer by Windows' error number. The probe reads state the same way (<see cref="WindowsServiceQuery"/>),
/// never from text that a Windows in another language translates.
/// </summary>
public static partial class SnowflakeServiceControl
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <summary>The action to offer for a reading, or Start when the proxy does not answer.</summary>
    public static ControlAction ActionFor(SnowflakeReading? reading) => reading is null ? ControlAction.Start : reading.State switch
    {
        ProxyState.Running or ProxyState.Starting => ControlAction.Pause,
        ProxyState.PausedByUser => ControlAction.Continue,
        ProxyState.Off => ControlAction.SwitchOn,
        ProxyState.Error => ControlAction.SaveRecord,
        ProxyState.PausedOnBattery or ProxyState.PausedOnMetered or ProxyState.PausedByCap => ControlAction.None,   // it continues by itself
        _ => ControlAction.GetUpdate,   // every state SnowflakeSummary.Of calls "Needs an update"

    };

    /// <summary>
    /// Reports whether the service exists and is up: Done (running), Paused, NotRunning (stopped), Changing (in between),
    /// NotInstalled (does not exist), or NotAllowed (Windows refuses this account a look).
    /// Failed means it could not be told otherwise, no answer came within 15 seconds, or an earlier read is still waiting for the service manager.
    /// Only state number 1 counts as stopped; any other number, documented or not, leaves the first minutes of grace as they were.
    /// For the proxy's own service, settings closed to this account give SetUpByAnother.
    /// </summary>
    public static async Task<ControlResult> ProbeAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        ForThisAccount(await ProbeAsync(ThisPc, service, cancel).ConfigureAwait(false), service == SnowflakeProxy.ServiceName ? SnowflakeProxy.SettingsRefused : static () => false);

    /// <summary>
    /// Turns a probe result into <see cref="ControlResult.SetUpByAnother"/> when the service exists but Windows refuses this account its settings.
    /// Other results pass through and the settings are not read.
    /// </summary>
    internal static ControlResult ForThisAccount(ControlResult probed, Func<bool> settingsRefused) =>
        probed is (ControlResult.Done or ControlResult.Paused or ControlResult.NotRunning or ControlResult.Changing) && settingsRefused() ? ControlResult.SetUpByAnother : probed;

    /// <summary>
    /// The probe with the query and time limit passed in, so tests can check the mapping.
    /// A read is shared: a second probe of the same service waits on it for the rest of the limit, and once it has outlived the limit,
    /// the next probe fails at once. No probe piles another thread onto a service manager that is not answering.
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
                if (waited >= limit) { return ControlResult.Failed; }   // the service manager has not answered within the limit: asking again would not help
                read = earlier.Read;
                limit -= waited;
            }
            else
            {
                read = Task.Run(() => Read(query, service), CancellationToken.None);   // off the UI thread: the service manager can be slow to answer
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
    /// One read, returning Windows' refusal as a number. A read that outlives the probe must not end in an unread exception, which the app would count as unexpected.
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
    /// How long after Windows starts a delayed-start service is still counted as waiting to start.
    /// Windows starts such a service about two minutes after the last automatic one. A slow PC takes longer, so after this it counts as stopped.
    /// </summary>
    internal static readonly TimeSpan StartsSoonAfterBoot = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether Windows will start the service shortly: it is set to delayed automatic start and Windows booted less than <see cref="StartsSoonAfterBoot"/> ago.
    /// False when this cannot be told. Ask only of a service Windows says is stopped.
    /// </summary>
    public static Task<bool> StartsByItselfSoonAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default)
    {
        CheckName(service);
        TimeSpan sinceBoot = TimeSpan.FromMilliseconds(Environment.TickCount64);
        return StartsByItselfSoonAsync(ThisPc, service, sinceBoot, cancel);
    }

    /// <summary>Off the UI thread, and waited for at most <see cref="Wait"/>: a service manager that does not answer is "no" (for the tests, with the query and the wait given).</summary>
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

    /// <summary><see cref="StartsByItselfSoonAsync"/> with the service query and the time since Windows started given (for the tests).</summary>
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

    /// <summary>Each query's read in flight, from when it starts until it ends (a hung service manager is one PC's, whatever service was asked about).</summary>
    private static readonly ConditionalWeakTable<IServiceQuery, InFlight> StillReading = new();

    /// <summary>A read in flight: the read, the service it asks about, and when it started (<see cref="Stopwatch.GetTimestamp"/>).</summary>
    private sealed record InFlight(Task<(ServiceStatus? Status, int? Error)> Read, string Service, long Started);

    private const int UnknownError = -1;   // not a Windows error number: the read failed some other way

    private const int StoppedState = 1;   // SERVICE_STOPPED
    private const int RunningState = 4;   // SERVICE_RUNNING
    private const int PausedState = 7;    // SERVICE_PAUSED

    private const int AccessDenied = 5;   // ERROR_ACCESS_DENIED

    private static readonly TimeSpan RightsWait = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan RightsKept = TimeSpan.FromMinutes(1);   // an account's rights seldom change, and a press is still answered by Windows

    private static readonly ControlRight ThisService = new(() => ServiceControlCalls.Rights(SnowflakeProxy.ServiceName), RightsWait, RightsKept);

    /// <summary>
    /// Whether Windows lets this account start and pause the service. False only when Windows refuses the right itself.
    /// When it cannot tell, the last known answer stays (true at first), so the button stays and Windows answers the press.
    /// It runs while the window is drawn, so the wait is short, a call still out is not repeated, and an answer is kept for a minute before Windows is asked again.
    /// </summary>
    public static bool MayControl() => ThisService.Held();

    /// <summary>One right, asked of Windows one call at a time, so a silent service manager costs one short wait and one thread, not one per look.</summary>
    /// <param name="ask">Asks Windows; returns 0 or Windows' error number.</param>
    /// <param name="wait">How long a look waits for a new call.</param>
    /// <param name="keep">How long an answer is used before Windows is asked again; zero asks at every look.</param>
    /// <param name="clock">Milliseconds that only go up, for the tests; <see cref="Environment.TickCount64"/> otherwise.</param>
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

    /// <summary>Starts the service.</summary>
    public static Task<ControlResult> StartAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => RunAsync(ServiceRequest.Start, service, cancel);

    /// <summary>Pauses the service.</summary>
    public static Task<ControlResult> PauseAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => RunAsync(ServiceRequest.Pause, service, cancel);

    /// <summary>Continues a paused service.</summary>
    public static Task<ControlResult> ContinueAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => RunAsync(ServiceRequest.Continue, service, cancel);

    /// <summary>
    /// What a refused start says: sharing is switched off in Windows, and only removing sharing and setting it up again puts it back.
    /// Longer than the hero line's eight words, which the tests allow for this one sentence: here, being clear beats being short.
    /// </summary>
    public const string SwitchedOffInWindows = "Sharing is switched off in Windows. Remove sharing in Settings, then start sharing again.";

    /// <summary>A plain sentence for a result, shown in the window (in place of the hero line, so held to its eight words by the tests, all but <see cref="SwitchedOffInWindows"/>) and the tray notification. Empty for Done.</summary>
    /// <param name="result">What Windows answered.</param>
    /// <param name="action">What was pressed: a refusal says what did not happen, and what to do, by it.</param>
    public static string Sentence(ControlResult result, ControlAction action = ControlAction.None) => result switch
    {
        ControlResult.Done => string.Empty,
        ControlResult.NotAllowed => "Use the Windows account that first started sharing.",
        ControlResult.NotInstalled => "Sharing has not been started on this PC.",
        ControlResult.NotRunning => "Sharing is not running right now.",
        ControlResult.Refused => Refusal(action),
        ControlResult.ProgramMissing => "Snowflake is missing from this PC.",
        ControlResult.ProgramBlocked => "Your antivirus stopped Snowflake from starting.",
        ControlResult.SwitchedOff => SwitchedOffInWindows,
        _ => "Windows did not take that, so try again.",
    };

    /// <summary>
    /// A refusal, by what was pressed. Windows refuses a start only when the service is switched off in Windows
    /// (ERROR_SERVICE_DISABLED), which waiting does not change and which removing sharing and setting it up again does;
    /// it refuses a pause or a continue that the service does not take at that moment (ERROR_INVALID_SERVICE_CONTROL),
    /// which it takes once it is done changing.
    /// </summary>
    private static string Refusal(ControlAction action) => action switch
    {
        ControlAction.Pause => "Sharing was not paused. Try again shortly.",
        ControlAction.Continue => "Sharing did not start. Try again shortly.",
        ControlAction.Start => SwitchedOffInWindows,
        _ => Sentence(ControlResult.Failed),
    };

    /// <summary>Windows' error number for a start, pause or continue (0 when it was accepted) as a result.</summary>
    internal static ControlResult ResultOf(int error) => error switch
    {
        0 or 1056 => ControlResult.Done,                  // 1056: ERROR_SERVICE_ALREADY_RUNNING, which is what a start wanted
        2 or 3 => ControlResult.ProgramMissing,           // ERROR_FILE_NOT_FOUND; ERROR_PATH_NOT_FOUND: the program the service runs is not there
        226 => ControlResult.ProgramMissing,              // ERROR_VIRUS_DELETED: an antivirus removed the file
        225 => ControlResult.ProgramBlocked,              // ERROR_VIRUS_INFECTED: an antivirus would not let it run
        5 => ControlResult.NotAllowed,                    // ERROR_ACCESS_DENIED
        1060 => ControlResult.NotInstalled,               // ERROR_SERVICE_DOES_NOT_EXIST
        1062 => ControlResult.NotRunning,                 // ERROR_SERVICE_NOT_ACTIVE
        1052 or 1058 => ControlResult.Refused,            // ERROR_INVALID_SERVICE_CONTROL; ERROR_SERVICE_DISABLED: retrying will not help
        _ => ControlResult.Failed,
    };

    private static void CheckName(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!ServiceNamePattern().IsMatch(service)) { throw new ArgumentException($"Not a service name: '{service}'.", nameof(service)); }
    }

    /// <summary>
    /// Asks the service manager on a worker thread, since it can be slow, and waits at most <see cref="Wait"/>.
    /// A call still going after that ends on its own, holding one thread and two handles until Windows answers.
    /// </summary>
    internal static async Task<ControlResult> RunAsync(ServiceRequest request, string service, CancellationToken cancel, TimeSpan? wait = null)
    {
        CheckName(service);
        cancel.ThrowIfCancellationRequested();
        Task<int> call = Task.Run(() => ServiceControlCalls.Send(service, request), CancellationToken.None);
        try
        {
            return ResultOf(await call.WaitAsync(wait ?? Wait, cancel).ConfigureAwait(false));
        }
        catch (TimeoutException)
        {
            return ControlResult.Failed;   // the time limit is a failure; the caller's cancel is theirs to see
        }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();
}
