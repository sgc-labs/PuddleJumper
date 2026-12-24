// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;

namespace PuddleJumper.Core;

/// <summary>
/// The person's Start sharing and Stop sharing, whatever the service is doing when they press. The sharing program keeps a stop itself
/// (the file <c>data\stopped</c>), so both are sent to the service and nothing here writes a file or needs more than the rights to start,
/// pause and continue it.
/// <para>Start: a paused service is continued; one that is not running is started, and continued if it comes up stopped.
/// Stop: a running service is paused; one that is not running is started with the one argument that makes it come up stopped, so that
/// Windows starting it later (after a restart of the PC, or after a failure) shares nothing.</para>
/// </summary>
public static partial class SnowflakeServiceControl
{
    /// <summary>How often the service is asked for its state while a Start or a Stop is going on.</summary>
    internal static readonly TimeSpan SwitchStep = TimeSpan.FromMilliseconds(250);

    /// <summary>The longest a Start or a Stop waits for the service to get there: 30 seconds, the time Windows gives a service to start.</summary>
    internal const int SwitchSteps = 120;

    /// <summary>
    /// How many looks a service that Windows gave a Continue may still read as paused: it takes the request in a moment of its own, so the first looks can be from before
    /// that. Five seconds. Once it has been seen on its way, Paused is its answer.
    /// </summary>
    internal const int LooksForContinue = 20;

    private const int StartPending = 2, StopPending = 3;   // SERVICE_START_PENDING, SERVICE_STOP_PENDING
    private const int ContinuePending = 5;             // SERVICE_CONTINUE_PENDING
    private const int Disabled = 4;                    // SERVICE_DISABLED
    private const int ServiceDisabled = 1058;          // ERROR_SERVICE_DISABLED
    private const int AlreadyRunning = 1056;           // ERROR_SERVICE_ALREADY_RUNNING
    private const int CannotAcceptControl = 1061;      // ERROR_SERVICE_CANNOT_ACCEPT_CTRL: between states; asked again at the next look

    /// <summary>
    /// Starts sharing: when this returns <see cref="ControlResult.Done"/>, Windows says the service is running and not paused. <see cref="ControlResult.DidNotStart"/>
    /// says that the sharing program did not take it, and <see cref="ControlResult.Changing"/> that it is still on its way after 30 seconds, on a very slow PC.
    /// </summary>
    public static Task<ControlResult> StartSharingAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        SwitchSharingAsync(on: true, ThisPc, ServiceControlCalls.Send, service, Task.Delay, cancel, Remember);

    /// <summary>
    /// Stops sharing so that it stays stopped: when this returns <see cref="ControlResult.Done"/>, Windows says the service is paused.
    /// <see cref="ControlResult.SwitchedOff"/> says the service is switched off in Windows: nothing is sharing and nothing here can start it, but no
    /// stop is kept either, so whoever switches it on again in Windows decides what it does.
    /// </summary>
    public static Task<ControlResult> StopSharingAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        SwitchSharingAsync(on: false, ThisPc, ServiceControlCalls.Send, service, Task.Delay, cancel, Remember);

    /// <summary>Whether the service is switched off in Windows (start type Disabled), so that no press here can start it. False when Windows will not say.</summary>
    public static Task<bool> IsSwitchedOffAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        IsSwitchedOffAsync(ThisPc, service, cancel);

    internal static Task<bool> IsSwitchedOffAsync(IServiceQuery query, string service, CancellationToken cancel, TimeSpan? wait = null) =>
        IsKeptAsync(query, service, c => c.StartCode == Disabled, wait, cancel);

    /// <summary>Whether Windows says the service has no identity of its own (<see cref="ServiceConfig.HasIdentity"/>). False when it does not say.</summary>
    internal static Task<bool> HasNoIdentityAsync(IServiceQuery query, string service, CancellationToken cancel, TimeSpan? wait = null) =>
        IsKeptAsync(query, service, c => !c.HasIdentity, wait, cancel);

    private static async Task<bool> IsKeptAsync(IServiceQuery query, string service, Func<ServiceConfig, bool> so, TimeSpan? wait, CancellationToken cancel)
    {
        CheckName(service);
        try
        {
            return await Task.Run(() => query.Config(service) is { } config && so(config), cancel).WaitAsync(wait ?? Wait, cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is Win32Exception or TimeoutException)
        {
            return false;   // not being able to tell is "no": a press then gets Windows' own answer
        }
    }

    /// <summary>What a press of Start sharing or Stop sharing does: <see cref="StartSharingAsync"/> or <see cref="StopSharingAsync"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Any other action: nothing is done.</exception>
    public static Task<ControlResult> SwitchAsync(ControlAction action, CancellationToken cancel = default) => action switch
    {
        ControlAction.Start => StartSharingAsync(cancel: cancel),
        ControlAction.Stop => StopSharingAsync(cancel: cancel),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    /// <summary>The newest error a Start or a Stop got from Windows that has no result of its own, since the app was opened. For the log file.</summary>
    internal static UnknownServiceError? LastUnknownError => s_lastUnknownError;

    private static volatile UnknownServiceError? s_lastUnknownError;

    private static void Remember(ServiceRequest? tried, int error) => s_lastUnknownError = new UnknownServiceError(tried, error, DateTime.UtcNow);

    /// <summary><see cref="StartSharingAsync"/> and <see cref="StopSharingAsync"/> with the service manager, the sender and the wait given (for the tests).</summary>
    /// <param name="unknown">Told what was tried (null: reading the state) and Windows' error, when that error has no result of its own.</param>
    internal static async Task<ControlResult> SwitchSharingAsync(
        bool on, IServiceQuery query, Func<string, ServiceRequest, int> send, string service, Func<TimeSpan, CancellationToken, Task> delay, CancellationToken cancel,
        Action<ServiceRequest?, int>? unknown = null)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(delay);
        CheckName(service);
        ControlResult Answer(ServiceRequest? tried, int error)
        {
            ControlResult result = ResultOf(error);
            if (result == ControlResult.Failed) { unknown?.Invoke(tried, error); }
            return result;
        }
        bool started = false, sent = false, onItsWay = false;
        int runningSeen = 0, pausedSeen = 0;
        for (int step = 0; step < SwitchSteps; step++)
        {
            cancel.ThrowIfCancellationRequested();
            (ServiceStatus? status, int? error) = await Task.Run(() => Read(query, service), cancel).ConfigureAwait(false);
            if (error is { } refused) { return Answer(null, refused); }
            if (status is null) { return ControlResult.NotInstalled; }
            switch (status.State)
            {
                case StoppedState when started:
                    return ControlResult.Failed;   // it started and ended again
                case StoppedState:
                    ServiceRequest start = on ? ServiceRequest.Start : ServiceRequest.StartStopped;
                    int startError = await Task.Run(() => send(service, start), cancel).ConfigureAwait(false);
                    if (startError == ServiceDisabled) { return ControlResult.SwitchedOff; }   // switched off in Windows: nothing shares, nothing here starts it, and no stop is kept
                    if (startError is not (0 or AlreadyRunning)) { return Answer(start, startError); }
                    started = true;
                    break;
                case RunningState when !on:
                    if (!sent)
                    {
                        int pauseError = await Task.Run(() => send(service, ServiceRequest.Pause), cancel).ConfigureAwait(false);
                        if (pauseError is not (0 or CannotAcceptControl)) { return Answer(ServiceRequest.Pause, pauseError); }
                        sent = pauseError == 0;
                    }
                    break;
                case RunningState:
                    // A program that kept a stop says Running first and Paused a moment later, whoever started it (this press, or Windows as the PC
                    // started): Running counts once it has been seen twice. One that has taken this press's Continue is sharing.
                    if (sent || ++runningSeen >= 2) { return ControlResult.Done; }
                    break;
                case PausedState when !on:
                    return ControlResult.Done;
                case PausedState when sent:
                    if (onItsWay || ++pausedSeen >= LooksForContinue) { return ControlResult.DidNotStart; }
                    break;
                case PausedState:
                    int continueError = await Task.Run(() => send(service, ServiceRequest.Continue), cancel).ConfigureAwait(false);
                    if (continueError is not (0 or CannotAcceptControl)) { return Answer(ServiceRequest.Continue, continueError); }
                    sent = continueError == 0;
                    break;
                case ContinuePending when sent:
                    onItsWay = true;
                    break;
                case StartPending or StopPending:
                default:
                    break;   // between states: looked at again
            }
            await delay(SwitchStep, cancel).ConfigureAwait(false);
        }
        return onItsWay ? ControlResult.Changing : ControlResult.Failed;   // it did not get there in the time Windows gives a service to start
    }
}
