// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Asked before a window changes anything through the elevated helper: has the program file been replaced since this copy started?
/// An upgrade while the app is open removes the helper from its folder, so the old copy cannot change anything and should open the new one.
/// </summary>
internal interface IProgramReplaced
{
    /// <summary>True when the program this copy started from is known to have been replaced (false for "not sure"). Never on the caller's thread, never throws.</summary>
    Task<bool> HasBeenReplacedAsync();
}

/// <summary>The real check, run off the window's thread because it reads the file's size, time and version resource.</summary>
/// <param name="program">The program as it was when this copy started.</param>
internal sealed class ReplacedProgramCheck(RunningProgram program) : IProgramReplaced
{
    /// <summary>The program as it was at the start.</summary>
    internal RunningProgram Program => program;

    /// <inheritdoc />
    public Task<bool> HasBeenReplacedAsync() => Task.Run(() =>
    {
        try { return program.HasBeenReplaced(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // not sure is not "replaced": never a guess that sends the person away
    });
}

/// <summary>This copy of the program and whether it is still the one on disk.</summary>
internal static class ThisProgram
{
    private static readonly Lock s_lock = new();
    private static ReplacedProgramCheck? s_check;

    /// <summary>Takes note of the program file as it is now. The app calls it first thing when it starts; calling it again starts the noting afresh (the tests).</summary>
    internal static void Remember()
    {
        ReplacedProgramCheck check = new(RunningProgram.RememberThisProgram());
        lock (s_lock) { s_check = check; }
    }

    /// <summary>Stand-in check set by the tests' start-up so no test depends on the program file on its PC; null in the app.</summary>
    internal static IProgramReplaced? TestCheck { get; set; }

    /// <summary>The check windows ask: the stand-in a test start-up set, else the real one (counted).</summary>
    internal static IProgramReplaced Check => Choose(TestCheck, () => RealPc.Counts.Reached(RealPcSeam.ProgramCheck));

    /// <summary>
    /// Returns <paramref name="standIn"/> if set, else calls <paramref name="reached"/> and returns the real check.
    /// If nothing was remembered at start-up (a window in a test host), the program is remembered on first use.
    /// Kept apart from <see cref="Check"/> so a test can see which check it gets without a count.
    /// </summary>
    internal static IProgramReplaced Choose(IProgramReplaced? standIn, Action reached)
    {
        if (standIn is { } fake) { return fake; }
        reached();
        lock (s_lock)
        {
            s_check ??= new ReplacedProgramCheck(RunningProgram.RememberThisProgram());
            return s_check;
        }
    }
}

/// <summary>What a person is told, and what the button does, when the app was replaced by an upgrade while it was open.</summary>
internal static class UpdatedWhileOpen
{
    /// <summary>Said where a change would have been made: what happened, and what to do.</summary>
    internal const string Sentence = "Puddle Jumper was updated while it was open. Open the new version to make changes.";

    /// <summary>The button that goes with it.</summary>
    internal const string Button = "Open the new version";

    /// <summary>What the button does, to a screen reader.</summary>
    internal const string ButtonHelp = "Opens the new version of Puddle Jumper that was installed, and closes this one.";

    /// <summary>Default stand-in for starting the installed copy, used by every window a test builds unless the test sets its own. Null in the app.</summary>
    internal static Action? TestOpenNew { get; set; }

    /// <summary>Opens the installed copy and ends this one; says by itself when the installed copy could not be started.</summary>
    internal static void OpenNew()
    {
        if (TestOpenNew is { } fake) { fake(); return; }
        RealPc.Counts.Reached(RealPcSeam.OpenInstalledCopy);
        string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), RefusalFixes.InstallFolderName, RefusalFixes.InstalledApp);
        if (!File.Exists(app)) { ConfirmWindow.Tell(MainWindow.AppName, null, RefusalFixes.CouldNotOpen); return; }
        _ = App.HandOver(app);   // says by itself when the installed copy could not be started; the same path as this program's, now the new version's file
    }
}
