// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Sgc.Core;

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

    /// <summary>The service does not take that in its current state (for example Continue when it is not paused).</summary>
    Refused,

    /// <summary>Anything else: it did not take the request, or did not answer in time.</summary>
    Failed,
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
}

/// <summary>
/// Start, Pause and Continue for the proxy's service, with the rights Chappa'ai's setup gives the person: start, stop, pause and
/// continue, and nothing that changes how the service is set up. It runs System32's sc.exe by its full path (never a
/// name looked up through PATH, which an account can change) with the service name checked first.
/// </summary>
public static partial class SnowflakeServiceControl
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <summary>The action to offer for a reading: Start when it does not answer, Pause while it runs or starts, Continue after the person paused it, Switch on when its settings say it is off.</summary>
    public static ControlAction ActionFor(SnowflakeReading? reading) => reading is null ? ControlAction.Start : reading.State switch
    {
        ProxyState.Running or ProxyState.Starting => ControlAction.Pause,
        ProxyState.PausedByUser => ControlAction.Continue,
        ProxyState.Off => ControlAction.SwitchOn,
        _ => ControlAction.None,
    };

    /// <summary>
    /// Whether the service exists and is up: Done when it exists and is not stopped, NotRunning when it exists and is stopped, NotInstalled when it does not
    /// exist, anything else when that could not be told. A stopped service answers the query with success, so the state is read from what it prints
    /// (the same reading the setup uses). If it cannot be read, the service counts as not stopped, which leaves the first minutes of grace as they were.
    /// </summary>
    public static Task<ControlResult> ProbeAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => ProbeAsync(RunAsync, service, cancel);

    /// <summary>The probe with what runs sc.exe swapped (a test gives it the output a stopped, a starting and a missing service print, so the mapping itself is tested).</summary>
    internal static async Task<ControlResult> ProbeAsync(Func<string, string, CancellationToken, Task<(ControlResult Result, string Output)>> run, string service, CancellationToken cancel)
    {
        (ControlResult result, string output) = await run("query", service, cancel).ConfigureAwait(false);
        return result == ControlResult.Done && IsStopped(output) ? ControlResult.NotRunning : result;
    }

    /// <summary>Whether what <c>sc query</c> printed says the service is stopped (STOPPED). Nothing else counts: an answer that cannot be read is not "stopped".</summary>
    internal static bool IsStopped(string output) => SnowflakeServiceCommands.ParseState(output) == "STOPPED";

    /// <summary>Starts the service.</summary>
    public static async Task<ControlResult> StartAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => (await RunAsync("start", service, cancel).ConfigureAwait(false)).Result;

    /// <summary>Pauses the service.</summary>
    public static async Task<ControlResult> PauseAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => (await RunAsync("pause", service, cancel).ConfigureAwait(false)).Result;

    /// <summary>Continues a paused service.</summary>
    public static async Task<ControlResult> ContinueAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => (await RunAsync("continue", service, cancel).ConfigureAwait(false)).Result;

    /// <summary>One plain sentence on a result, for the window (where it takes the place of the hero's line, so at most eight words) and the tray's notification; empty for <see cref="ControlResult.Done"/>.</summary>
    public static string Sentence(ControlResult result) => result switch
    {
        ControlResult.Done => string.Empty,
        ControlResult.NotAllowed => "Use the Windows account that set up sharing.",
        ControlResult.NotInstalled => "Sharing is not set up yet.",
        ControlResult.NotRunning => "Sharing is not running right now.",
        ControlResult.Refused => "Sharing cannot do that in its current state.",
        _ => "Windows did not take that. Try again.",
    };

    /// <summary>sc.exe's exit code (a Windows error number) as a result.</summary>
    internal static ControlResult ResultOf(int exitCode) => exitCode switch
    {
        0 or 1056 => ControlResult.Done,                  // 1056: ERROR_SERVICE_ALREADY_RUNNING, which is what a start wanted
        5 => ControlResult.NotAllowed,                    // ERROR_ACCESS_DENIED
        1060 => ControlResult.NotInstalled,               // ERROR_SERVICE_DOES_NOT_EXIST
        1062 => ControlResult.NotRunning,                 // ERROR_SERVICE_NOT_ACTIVE
        1052 or 1058 => ControlResult.Refused,            // ERROR_INVALID_SERVICE_CONTROL; ERROR_SERVICE_DISABLED: retrying will not help
        _ => ControlResult.Failed,
    };

    private static async Task<(ControlResult Result, string Output)> RunAsync(string verb, string service, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!ServiceNamePattern().IsMatch(service)) { throw new ArgumentException($"Not a service name: '{service}'.", nameof(service)); }
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "sc.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(verb);
        start.ArgumentList.Add(service);
        try
        {
            using Process process = await Task.Run(() => Process.Start(start), CancellationToken.None).ConfigureAwait(false) ?? throw new InvalidOperationException("sc.exe did not start.");   // off the UI thread: starting a process can stall
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(Wait);
            try
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);   // both pipes drained, so a full one can never hold it
                Task<string> errors = process.StandardError.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                string text = await output.ConfigureAwait(false);
                _ = await errors.ConfigureAwait(false);
                return (ResultOf(process.ExitCode), text);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                cancel.ThrowIfCancellationRequested();   // the caller's cancel is theirs to see; the time limit is a failure
                return (ControlResult.Failed, string.Empty);
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return (ControlResult.Failed, string.Empty);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();
}
