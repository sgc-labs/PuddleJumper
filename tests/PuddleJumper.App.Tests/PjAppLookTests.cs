// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The installed app's look path (#248). Every other window test has no Application, so each window and the tray menu are given the look of their own by
/// <c>BrandWindow.Prepare</c>: they test the fallback. This one runs the path the installed app takes, in a process of its own (<see cref="AppLookHost"/>):
/// the real <c>App</c> with App.xaml's resources, <c>BrandTheme.Follow</c> on them, the main window and the tray's real menu taking their styles from the
/// application, the open window following Windows through light, dark and high contrast, and a tray menu made in each set wearing it. How the rounded menu
/// looks when it is open is not tested: an open menu takes the mouse, so it is looked at on the installed copy.
/// </summary>
public sealed class PjAppLookTests
{
    /// <summary>The <c>dotnet</c> that runs the tests: the one <c>dotnet test</c> names, else the one above the running .NET.</summary>
    private static string Host()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } named && File.Exists(named)) { return named; }
        string root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));   // shared\Microsoft.NETCore.App\<version>\ is three below it
        return Path.Combine(root, "dotnet.exe");
    }

    [Fact]
    public async Task TheInstalledAppsLookPathFindsEveryStyleFromTheApplicationAndFollowsWindowsInAProcessOfItsOwn()
    {
        string host = Host();
        Assert.True(File.Exists(host), host + " is not there");
        ProcessStartInfo start = new(host)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };
        foreach (string a in new[] { "exec", typeof(PjAppLookTests).Assembly.Location, AppLookHost.Switch }) { start.ArgumentList.Add(a); }
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("the look check did not end by itself: " + await output + await errors);
        }
        process.WaitForExit();
        string said = await output + await errors;
        Assert.True(process.ExitCode == 0, $"the look check failed (exit {process.ExitCode}):\n{said}");
        Assert.Contains(AppLookHost.Done, said, StringComparison.Ordinal);
        Assert.Contains("HighContrast: the open window follows", said, StringComparison.Ordinal);   // the sets were run, high contrast among them
    }

    [Fact]
    public void RunWithNothingTheEntryPointDoesNothingAsTheOneTheTestSdkWritesDid()
    {
        // the test runner never calls it; a stray run of the test program must not open windows
        System.Reflection.MethodInfo main = typeof(AppLookHost).GetMethod("Main", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        Assert.Same(main, typeof(PjAppLookTests).Assembly.EntryPoint);
        Assert.Equal(0, main.Invoke(null, [Array.Empty<string>()]));
    }
}
