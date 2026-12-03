// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>Puddle Jumper's entry point (the project's StartupObject), in place of the one WPF writes from App.xaml.</summary>
internal static class Program
{
    /// <summary>
    /// Runs the installer's startup code first (<see cref="InstallHooks"/>: it ends the program at once when the installer started it only
    /// to say something happened), then starts WPF exactly as the generated entry did.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        if (InstallHooks.Run(args)) { return 0; }
        App app = new();
        app.InitializeComponent();
        return app.Run();
    }
}
