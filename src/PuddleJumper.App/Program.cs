// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>Puddle Jumper's entry point (the project's StartupObject), in place of the one WPF writes from App.xaml.</summary>
internal static class Program
{
    /// <summary>
    /// Runs the installer's startup code first (<see cref="InstallHooks"/>: it ends the program at once when the installer started it only
    /// to say something happened), then starts the program again as the person when it was started with administrator rights (<see cref="UnelevatedStart"/>, issue #73), then starts WPF exactly as the generated entry did.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (InstallHooks.Run(args)) { return 0; }
        // Started with administrator rights (the installer's Finish page starts the program with the installer's own, when the install was run from an elevated
        // prompt, issue #73): start again as the person through the desktop's shell and end, before the one-copy lock and any window.
        StartOutcome outcome = UnelevatedStart.Resolve(args, UnelevatedStart.ReadToken(), new DesktopShellStarter(), Environment.ProcessPath ?? string.Empty);
        if (outcome == StartOutcome.Ended) { return 0; }
        App app = new() { SaysRunningElevated = outcome == StartOutcome.CarryOnAndSay };
        app.InitializeComponent();
        return app.Run();
    }
}
