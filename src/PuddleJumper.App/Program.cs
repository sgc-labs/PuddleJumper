// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>Puddle Jumper's entry point (the project's StartupObject), in place of the one WPF writes from App.xaml.</summary>
internal static class Program
{
    /// <summary>
    /// Restarts as the signed-in user if started with administrator rights (<see cref="UnelevatedStart"/>),
    /// then starts WPF as the generated entry point would.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        // An elevated installer or prompt may start us with its own rights. Restart as the user through
        // the desktop shell and exit, before taking the single-instance lock or showing any window.
        StartOutcome outcome = UnelevatedStart.Resolve(args, UnelevatedStart.ReadToken(), new DesktopShellStarter(), Environment.ProcessPath ?? string.Empty);
        if (outcome == StartOutcome.Ended) { return 0; }
        // Setup saves each Options choice by starting this program as the user. Save it and exit
        // without UI, before the single-instance lock. A copy still running elevated writes nothing,
        // because it could be led to write somewhere else.
        if (ReleaseChoice.Asked(args) is { } check) { return MaySave(outcome) ? Save(() => ReleaseChoice.Write(check)) : 1; }
        // Only the installed copy starts at sign-in.
        if (SignInStart.Asked(args) is { } start) { return MaySave(outcome) && SignInStart.Owns() ? Save(() => SignInStart.Write(start)) : 1; }
        App app = new() { StartNote = UnelevatedStart.NoteFor(outcome) };
        app.InitializeComponent();
        return app.Run();
    }

    // the other two outcomes are the elevated half of an administrator that could not start again as the person
    internal static bool MaySave(StartOutcome outcome) => outcome == StartOutcome.CarryOn;

    // nothing is on screen to say it to: a refused write ends with 1, and Settings shows the choice as it is
    private static int Save(Action write)
    {
        try
        {
            write();
            return 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return 1;
        }
    }
}
