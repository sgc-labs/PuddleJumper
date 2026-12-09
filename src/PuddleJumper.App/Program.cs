// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>Puddle Jumper's entry point (the project's StartupObject), in place of the one WPF writes from App.xaml.</summary>
internal static class Program
{
    /// <summary>
    /// Starts the program again as the person when it was started with administrator rights (<see cref="UnelevatedStart"/>, issue #73), then starts WPF
    /// exactly as the generated entry did.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        // Started with administrator rights (an installer or a prompt that was run elevated started it with its own rights, issue #73): start again as the person through the desktop's shell and end, before the one-copy lock and any window.
        StartOutcome outcome = UnelevatedStart.Resolve(args, UnelevatedStart.ReadToken(), new DesktopShellStarter(), Environment.ProcessPath ?? string.Empty);
        if (outcome == StartOutcome.Ended) { return 0; }
        App app = new() { StartNote = UnelevatedStart.NoteFor(outcome) };
        app.InitializeComponent();
        return app.Run();
    }
}
