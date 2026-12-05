// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The installed app's look path (#19). Every other window test has no Application, so each window and the tray menu are given the look of their own by
/// <c>BrandWindow.Prepare</c>: they test the fallback. This one runs the path the installed app takes, in a process of its own (<see cref="AppLookHost"/>):
/// the real <c>App</c> with App.xaml's resources, <c>BrandTheme.Follow</c> on them, the main window and the tray's real menu taking their styles from the
/// application, the open window following Windows through light, dark and high contrast, and a tray menu made in each set wearing it. No menu is opened (an
/// open menu takes the mouse): its first opening is stood in for by the step WPF takes then, and how the open menu looks is checked by eye on the installed copy.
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

    /// <summary>Runs the test program with <paramref name="check"/> in a process of its own and returns what it said, after asserting it passed.</summary>
    private static async Task<string> RunAsync(string check)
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
        foreach (string a in new[] { "exec", typeof(PjAppLookTests).Assembly.Location, check }) { start.ArgumentList.Add(a); }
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
        return said;
    }

    [Fact]
    public async Task TheInstalledAppsLookPathFindsEveryStyleFromTheApplicationAndFollowsWindowsInAProcessOfItsOwn()
    {
        string said = await RunAsync(AppLookHost.Switch);
        Assert.Contains("HighContrast: the open window follows", said, StringComparison.Ordinal);   // the sets were run, high contrast among them
        Assert.Contains("the menu kept since the start wears the set when it is first opened", said, StringComparison.Ordinal);
    }

    /// <summary>
    /// A tray menu opened once and opened again after Windows changed theme wears the new set (sgc-labs/Chappaai#309). TrayHost keeps the menu while its entries are the same
    /// (ShellTrayIcon.SetMenu), the menu keeps the popup its first opening made, and no window holds either, so the application's swap of the token set did not reach its
    /// card, which stayed the light set's white in dark. ShellTrayIcon now follows Windows itself and has the held menu look its colours up again; the menu stays the same one.
    /// </summary>
    [Fact]
    public async Task ATrayMenuOpenedBeforeWindowsChangesThemeWearsTheNewSetWhenOpenedAgain()
    {
        string said = await RunAsync(AppLookHost.OpenedMenuSwitch);
        foreach (string mode in new[] { "Dark", "Light", "HighContrast" }) { Assert.Contains(mode + ": the menu opened before the change wears the set", said, StringComparison.Ordinal); }
        // and a menu that is open at the moment Windows changes is neither closed nor swapped, and wears the new set (sgc-labs/Chappaai#309)
        foreach (string mode in new[] { "Dark", "HighContrast", "Light" }) { Assert.Contains(mode + ": a menu that was open when Windows changed is still open and wears the set", said, StringComparison.Ordinal); }
        // and a report that moves nothing does not make its templates anew (sgc-labs/Chappaai#325), so an open menu does not flicker
        Assert.Contains("a report that moves nothing leaves the open menu alone, and a change restyles it once", said, StringComparison.Ordinal);
        Assert.Contains("a replaced token dictionary restyles the menu once, a late one is caught at the next look, and nothing moved restyles it no times", said, StringComparison.Ordinal);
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
