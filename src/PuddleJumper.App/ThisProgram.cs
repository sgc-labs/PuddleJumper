// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Has the program file been replaced since this copy started? An upgrade while the app is open removes the helper from its folder, so the
/// old copy can change nothing and should open the new one.
/// </summary>
internal interface IProgramReplaced
{
    /// <summary>False for "not sure". Never on the caller's thread, never throws.</summary>
    Task<bool> HasBeenReplacedAsync();
}

/// <summary>Off the window's thread, because it reads the file's size, time and version resource.</summary>
internal sealed class ReplacedProgramCheck(RunningProgram program) : IProgramReplaced
{
    internal RunningProgram Program => program;

    public Task<bool> HasBeenReplacedAsync() => Task.Run(() =>
    {
        try { return program.HasBeenReplaced(); }
        // not sure is not "replaced": never send the person away on a guess
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }
    });
}

internal static class ThisProgram
{
    private static readonly Lock s_lock = new();
    private static ReplacedProgramCheck? s_check;

    /// <summary>Called first thing at start. Calling it again starts afresh.</summary>
    internal static void Remember()
    {
        ReplacedProgramCheck check = new(RunningProgram.RememberThisProgram());
        lock (s_lock) { s_check = check; }
    }

    /// <summary>Null in the app. Set for every test, so that none depends on the program file on its PC.</summary>
    internal static IProgramReplaced? TestCheck { get; set; }

    internal static IProgramReplaced Check => Choose(TestCheck, () => RealPc.Counts.Reached(RealPcSeam.ProgramCheck));

    /// <summary>A window in a test host remembers the program on first use.</summary>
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

internal static class UpdatedWhileOpen
{
    internal const string Sentence = "A newer Puddle Jumper is installed. Open it to make changes.";

    internal const string Button = "Open the new version";

    /// <summary>Null in the app. For every window a test builds, unless it sets its own.</summary>
    internal static Action? TestOpenNew { get; set; }

    /// <summary>Opens the installed copy and ends this one, or tells the person that it could not be opened.</summary>
    internal static void OpenNew()
    {
        if (TestOpenNew is { } fake) { fake(); return; }
        RealPc.Counts.Reached(RealPcSeam.OpenInstalledCopy);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string app = Path.Join(programFiles, RefusalFixes.InstallFolderName, RefusalFixes.InstalledApp);
        if (!File.Exists(app)) { ConfirmWindow.Tell(MainWindow.AppName, null, RefusalFixes.CouldNotOpen); return; }
        // it tells the person itself when it could not
        _ = App.HandOver(app);
    }
}
