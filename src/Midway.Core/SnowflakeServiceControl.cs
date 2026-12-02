// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Midway.Core;

/// <summary>What pausing or continuing the proxy's Windows service came to.</summary>
public enum ControlResult
{
    /// <summary>Windows accepted it.</summary>
    Done,

    /// <summary>This account has no right to do it.</summary>
    NotAllowed,

    /// <summary>There is no such service: the proxy is not set up on this PC.</summary>
    NotInstalled,

    /// <summary>The service is not running.</summary>
    NotRunning,

    /// <summary>Anything else: it did not take the request, or did not answer in time.</summary>
    Failed,
}

/// <summary>What the person can do with the proxy from its window, given what it is doing.</summary>
public enum ControlAction
{
    /// <summary>Nothing to offer.</summary>
    None,

    /// <summary>Pause it.</summary>
    Pause,

    /// <summary>Continue it after a pause the person made.</summary>
    Continue,
}

/// <summary>
/// Pause and Continue for the proxy's service, with the rights Midway's setup gives the person: start, stop, pause and
/// continue, and nothing that changes how the service is set up. It runs System32's sc.exe by its full path (never a
/// name looked up through PATH, which an account can change) with the service name checked first.
/// </summary>
public static partial class SnowflakeServiceControl
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// <summary>The action to offer for a reading: Pause while it runs or starts, Continue after the person paused it.</summary>
    public static ControlAction ActionFor(SnowflakeReading? reading) => reading?.State switch
    {
        ProxyState.Running or ProxyState.Starting => ControlAction.Pause,
        ProxyState.PausedByUser => ControlAction.Continue,
        _ => ControlAction.None,
    };

    /// <summary>Pauses the service.</summary>
    public static Task<ControlResult> PauseAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => RunAsync("pause", service, cancel);

    /// <summary>Continues a paused service.</summary>
    public static Task<ControlResult> ContinueAsync(string service = SnowflakeProxy.ServiceName, CancellationToken cancel = default) => RunAsync("continue", service, cancel);

    /// <summary>One plain sentence on a result, for the window; empty for <see cref="ControlResult.Done"/>.</summary>
    public static string Sentence(ControlResult result) => result switch
    {
        ControlResult.Done => string.Empty,
        ControlResult.NotAllowed => "This account may not pause or continue the proxy. Set it up again from Midway to give the person that right.",
        ControlResult.NotInstalled => "The proxy is not set up on this PC.",
        ControlResult.NotRunning => "The proxy is not running, so there is nothing to pause or continue.",
        _ => "Windows did not take that. Try again in a moment.",
    };

    /// <summary>sc.exe's exit code (a Windows error number) as a result.</summary>
    internal static ControlResult ResultOf(int exitCode) => exitCode switch
    {
        0 => ControlResult.Done,
        5 => ControlResult.NotAllowed,                    // ERROR_ACCESS_DENIED
        1060 => ControlResult.NotInstalled,               // ERROR_SERVICE_DOES_NOT_EXIST
        1062 => ControlResult.NotRunning,                 // ERROR_SERVICE_NOT_ACTIVE
        _ => ControlResult.Failed,
    };

    private static async Task<ControlResult> RunAsync(string verb, string service, CancellationToken cancel)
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
            using Process process = Process.Start(start) ?? throw new InvalidOperationException("sc.exe did not start.");
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(Wait);
            try
            {
                Task<string> output = process.StandardOutput.ReadToEndAsync(limit.Token);   // drained, so a full pipe can never hold it
                await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                _ = await output.ConfigureAwait(false);
                return ResultOf(process.ExitCode);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
                cancel.ThrowIfCancellationRequested();   // the caller's cancel is theirs to see; the time limit is a failure
                return ControlResult.Failed;
            }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return ControlResult.Failed;
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceNamePattern();
}
