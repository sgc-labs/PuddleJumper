// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;

namespace PuddleJumper.Core;

/// <summary>
/// Start sharing and Stop sharing, whatever the service is doing. The sharing program keeps a stop itself (<c>data\stopped</c>), so nothing
/// here writes a file or needs more than the rights to start, pause and continue the service. A Stop starts a service that is not running
/// with the one argument that makes it come up stopped, so that Windows starting it later shares nothing.
/// </summary>
public static partial class SnowflakeServiceControl
{
    internal static readonly TimeSpan SwitchStep = TimeSpan.FromMilliseconds(250);

    /// <summary>30 seconds, the time Windows gives a service to start.</summary>
    internal const int SwitchSteps = 120;

    /// <summary>
    /// How many looks (five seconds) a service that was sent a Continue may still read as paused. Once it has been seen on its way, Paused
    /// is its answer.
    /// </summary>
    internal const int LooksForContinue = 20;

    private const int StartPending = 2, StopPending = 3;   // SERVICE_START_PENDING, SERVICE_STOP_PENDING
    private const int ContinuePending = 5;             // SERVICE_CONTINUE_PENDING
    private const int Disabled = 4;                    // SERVICE_DISABLED
    private const int ServiceDisabled = 1058;          // ERROR_SERVICE_DISABLED
    private const int AlreadyRunning = 1056;           // ERROR_SERVICE_ALREADY_RUNNING
    private const int CannotAcceptControl = 1061;      // ERROR_SERVICE_CANNOT_ACCEPT_CTRL: between states; asked again at the next look

    /// <summary>
    /// <see cref="ControlResult.Done"/> when Windows says the service is running and not paused, <see cref="ControlResult.DidNotStart"/>
    /// when the sharing program did not take it, <see cref="ControlResult.Changing"/> when it is still on its way after 30 seconds.
    /// </summary>
    public static Task<ControlResult> StartSharingAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        SwitchSharingAsync(on: true, ThisPc, ServiceControlCalls.Send, service, Task.Delay, cancel, Remember);

    /// <summary>
    /// <see cref="ControlResult.Done"/> when Windows says the service is paused. <see cref="ControlResult.SwitchedOff"/>: nothing is
    /// sharing and nothing here can start it, but no stop is kept either, so whoever switches it on again in Windows decides what it does.
    /// </summary>
    public static Task<ControlResult> StopSharingAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        SwitchSharingAsync(on: false, ThisPc, ServiceControlCalls.Send, service, Task.Delay, cancel, Remember);

    /// <summary>Start type Disabled, so that no press here can start it. False when Windows will not say.</summary>
    public static Task<bool> IsSwitchedOffAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) =>
        IsSwitchedOffAsync(ThisPc, service, cancel);

    internal static Task<bool> IsSwitchedOffAsync(IServiceQuery query, string service, CancellationToken cancel, TimeSpan? wait = null) =>
        IsKeptAsync(query, service, c => c.StartCode == Disabled, wait, cancel);

    /// <summary>False when Windows does not say.</summary>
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

    /// <exception cref="ArgumentOutOfRangeException">Neither Start nor Stop: nothing is done.</exception>
    public static Task<ControlResult> SwitchAsync(ControlAction action, CancellationToken cancel = default) => action switch
    {
        ControlAction.Start => StartSharingAsync(cancel: cancel),
        ControlAction.Stop => StopSharingAsync(cancel: cancel),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    /// <summary>The newest error from Windows that has no result of its own, for the log file.</summary>
    internal static UnknownServiceError? LastUnknownError => s_lastUnknownError;

    private static volatile UnknownServiceError? s_lastUnknownError;

    private static void Remember(ServiceRequest? tried, int error) => s_lastUnknownError = new UnknownServiceError(tried, error, DateTime.UtcNow);

    /// <param name="unknown">Told what was tried (null: reading the state) and Windows' error, when that error has no result of its
    /// own.</param>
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
                    if (startError == ServiceDisabled) { return ControlResult.SwitchedOff; }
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
                    // A program that kept a stop says Running first and Paused a moment later, whoever started it: Running counts once it
                    // has been seen twice. One that has taken this press's Continue is sharing.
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
        // it did not get there in the time Windows gives a service to start
        return onItsWay ? ControlResult.Changing : ControlResult.Failed;
    }
}
