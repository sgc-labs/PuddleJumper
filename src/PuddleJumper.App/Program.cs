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
        // Setup saves what the person chose under Options by starting this program as them, once for each choice (#111): save it, show nothing and end, before the
        // one-copy lock. A copy still holding an administrator's elevated half writes nothing (issue #73): it could be led to write somewhere else.
        if (ReleaseChoice.Asked(args) is { } check) { return MaySave(outcome) ? Save(() => ReleaseChoice.Write(check)) : 1; }
        // only the installed copy starts at sign-in (#68)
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
