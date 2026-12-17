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
    /// The service is there but the program it runs is not (#81): Windows could not find the file to start (ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND, which StartService documents as
    /// "the service binary file could not be found"), for example because an antivirus removed it.
    /// </summary>
    ProgramMissing,

    /// <summary>
    /// The program is there but an antivirus would not let it run (#82): Windows answered ERROR_VIRUS_INFECTED (225), which Microsoft documents as "the file contains a virus or potentially
    /// unwanted software". Only this number is taken to mean that: a VPN, filter or firewall that stops sharing leaves no such sign, so it is never guessed at.
    /// </summary>
    ProgramBlocked,

    /// <summary>A look only: the service is there, and its settings are closed to this Windows account (another account set sharing up), so nothing here can be read or changed.</summary>
    SetUpByAnother,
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
    /// Save a record for troubleshooting: the proxy reports an error and tries again by itself, so what is left for the person is the record to give to whoever helps them
    /// (DESIGN_SYSTEM section 12: a problem has a button that fixes it or says what to do; #119). The window's own; the tray offers it through Open.
    /// </summary>
    SaveRecord,

    /// <summary>
    /// Open the page Puddle Jumper is downloaded from: the proxy reports a state this version does not know, so a newer version is what fixes it (DESIGN_SYSTEM section 12: a problem has a
    /// button that fixes it). The same page the refused-permission fixes open. The window's own; the tray offers it through Open.
    /// </summary>
    GetUpdate,

    /// <summary>
    /// Put the sharing program back (#81): the service is there but its program is not, for example because an antivirus removed it, and Puddle Jumper's own copy can replace it (needs
    /// Windows' permission, as an update does). The window's own; the tray offers it through Open.
    /// </summary>
    PutBack,

    /// <summary>
    /// Open Windows Security (#82): an antivirus would not let the program run, and allowing it there is the fix, which only the person can do. The window's own; the tray offers it through
    /// Open. Pressing it also puts Start back, for once it is allowed.
    /// </summary>
    OpenSecurity,
}

/// <summary>
/// Start, Pause and Continue for the proxy's service, with the rights Chappa'ai's setup gives the person: start, stop, pause and
/// continue, and nothing that changes how the service is set up. It asks Windows' own service functions directly
/// (<see cref="ServiceControlCalls"/>, #120), with the service name checked first, and judges the answer by Windows' error number; the probe reads
/// the service's state through the same functions (<see cref="WindowsServiceQuery"/>), never from words a Windows in another language translates (#58).
/// </summary>
public static partial class SnowflakeServiceControl
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <summary>The action to offer for a reading: Start when it does not answer, Pause while it runs or starts, Continue after the person paused it, Switch on when its settings say it is off, Save a record when it reports an error, the download page when it reports a state this version does not know.</summary>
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
    /// Whether the service exists and is up: Done when it is running, Paused when it is paused, NotRunning when it is stopped, Changing in between, NotInstalled when it does not
    /// exist, NotAllowed when Windows refuses this account a look, Failed when it could not be told otherwise, not within 15 seconds, or while an
    /// earlier read is still waiting for the service manager. Only Windows' state number for stopped (1) counts as stopped: any other, documented or
    /// not, leaves the first minutes of grace as they were.
    /// For the proxy's own service, a service that is there with its settings closed to this Windows account is SetUpByAnother.
    /// </summary>
    public static async Task<ControlResult> ProbeAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        ForThisAccount(await ProbeAsync(ThisPc, service, cancel).ConfigureAwait(false), service == SnowflakeProxy.ServiceName ? SnowflakeProxy.SettingsRefused : static () => false);

    /// <summary>
    /// A probe's result as this Windows account gets it: a service that is there (running, paused, stopped or between states) whose settings Windows refuses this account
    /// (<paramref name="settingsRefused"/>) is <see cref="ControlResult.SetUpByAnother"/>. Anything else is returned as it is, and the settings are not looked at.
    /// </summary>
    internal static ControlResult ForThisAccount(ControlResult probed, Func<bool> settingsRefused) =>
        probed is (ControlResult.Done or ControlResult.Paused or ControlResult.NotRunning or ControlResult.Changing) && settingsRefused() ? ControlResult.SetUpByAnother : probed;

    /// <summary>
    /// The probe with the service query and the time limit swapped (a test gives it a stopped, a starting, a missing, a refused and a blocked service,
    /// so the mapping itself is tested). A read is shared from the moment it starts (#58): another probe of the same service through the same query (the
    /// tray and the window ask on their own) waits on that read for what is left of the time limit, and once the read has outlived the limit, the next
    /// probe is Failed at once. Either way no probe blocks one more thread on a service manager that has not answered, or holds its caller up longer
    /// than the limit.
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
    /// One read, with Windows' refusal as a number rather than an exception: a read still going when the probe has stopped waiting must end without an
    /// exception nobody reads, which the app would count as an unexpected error.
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
    /// How long after Windows started that a stopped service set to start a short while after Windows does is still waiting for Windows to start it (#159). Windows starts such a service
    /// about two minutes after the last automatic one has started; a slow PC takes longer, and after this it is taken to be stopped.
    /// </summary>
    internal static readonly TimeSpan StartsSoonAfterBoot = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Whether Windows will start the service by itself shortly (#159): it is set to start automatically after a delay, and Windows started less than <see cref="StartsSoonAfterBoot"/> ago
    /// (<see cref="Environment.TickCount64"/>, the time since Windows started). False when it could not be told. Ask it only of a service Windows says is stopped.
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

    private static readonly ControlRight ThisService = new(() => ServiceControlCalls.Rights(SnowflakeProxy.ServiceName), RightsWait);

    /// <summary>
    /// Whether Windows lets this account start and pause the service. False only when Windows refuses the right itself: not being able to tell (no service, an error, no
    /// answer yet) keeps what was last known, at first true, so the button stays and Windows answers the press. Asked while the window is being drawn, so the wait is
    /// short and a call still out is not asked again.
    /// </summary>
    public static bool MayControl() => ThisService.Held();

    /// <summary>One right, asked of Windows one call at a time: a service manager that does not answer costs one short wait and one thread, not one of each per look.</summary>
    /// <param name="ask">Asks Windows; returns 0 or its error number.</param>
    /// <param name="wait">How long a look waits for a new call.</param>
    internal sealed class ControlRight(Func<int> ask, TimeSpan wait)
    {
        private readonly Lock _gate = new();
        private Task<int>? _out;
        private bool _held = true;

        public bool Held()
        {
            lock (_gate)
            {
                if (_out is null)
                {
                    _out = Task.Run(ask);
                    if (!_out.Wait(wait)) { return _held; }
                }
                else if (!_out.IsCompleted) { return _held; }
                _held = _out.Result != AccessDenied;
                _out = null;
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

    /// <summary>One plain sentence on a result, for the window (where it takes the place of the hero's line, so at most eight words) and the tray's notification; empty for <see cref="ControlResult.Done"/>.</summary>
    public static string Sentence(ControlResult result) => result switch
    {
        ControlResult.Done => string.Empty,
        ControlResult.NotAllowed => "Use the Windows account that set up sharing.",
        ControlResult.NotInstalled => "Sharing is not set up yet.",
        ControlResult.NotRunning => "Sharing is not running right now.",
        ControlResult.Refused => "Sharing cannot do that in its current state.",
        ControlResult.ProgramMissing => "Snowflake is missing from this PC.",
        ControlResult.ProgramBlocked => "Your antivirus stopped Snowflake from starting.",
        _ => "Windows did not take that, so try again.",
    };

    /// <summary>Windows' error number for a start, pause or continue (0 when it was accepted) as a result.</summary>
    internal static ControlResult ResultOf(int error) => error switch
    {
        0 or 1056 => ControlResult.Done,                  // 1056: ERROR_SERVICE_ALREADY_RUNNING, which is what a start wanted
        2 or 3 => ControlResult.ProgramMissing,           // ERROR_FILE_NOT_FOUND; ERROR_PATH_NOT_FOUND: the program the service runs is not there (#81)
        226 => ControlResult.ProgramMissing,              // ERROR_VIRUS_DELETED: an antivirus removed the file (#81, #82)
        225 => ControlResult.ProgramBlocked,              // ERROR_VIRUS_INFECTED: an antivirus would not let it run (#82)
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
    /// Asks Windows' service manager on a worker thread (it can be slow to answer) and waits at most <see cref="Wait"/>. A call still going after
    /// that is left to end on its own: it holds one thread and two handles, which it closes when Windows answers.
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
