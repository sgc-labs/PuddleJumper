// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// What a window asks before it changes anything through the elevated helper (issue sgc-labs/Chappaai#225): whether the program this copy started from has been replaced since, which is
/// what an upgrade does while the app is open in somebody else's session. A copy left open across an upgrade cannot change anything (the helper it starts is gone from
/// its own folder), so it is better told to open the new one.
/// </summary>
internal interface IProgramReplaced
{
    /// <summary>True when the program this copy started from is known to have been replaced (false for "not sure"). Never on the caller's thread, never throws.</summary>
    Task<bool> HasBeenReplacedAsync();
}

/// <summary>The real check: <see cref="RunningProgram"/>, looked at away from the window's thread (it reads the file's size, time and version resource).</summary>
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

    /// <summary>What a window gets instead of the real check; null in the app. The tests' start-up sets it, so no test depends on the program file on the PC it runs on (issue #1).</summary>
    internal static IProgramReplaced? TestCheck { get; set; }

    /// <summary>The check windows ask: the stand-in a test start-up set, else the real one (counted).</summary>
    internal static IProgramReplaced Check => Choose(TestCheck, () => RealPc.Counts.Reached(RealPcSeam.ProgramCheck));

    /// <summary>
    /// What <see cref="Check"/> answers: <paramref name="standIn"/> when there is one, else the real check, after <paramref name="reached"/> has said it was reached. When nothing was remembered at the
    /// start (a window in a test host) the program is remembered the first time it is asked for. Apart from <see cref="Check"/> so a test can see which of the two a given stand-in gets, without a count.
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

    /// <summary>What every window a test builds does instead of starting the installed copy, unless the test sets its own; null in the app (issue #1).</summary>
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
