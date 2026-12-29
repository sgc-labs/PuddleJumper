// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>What the start of the program does about administrator rights (<see cref="UnelevatedStart.Decide"/>).</summary>
internal enum StartDecision
{
    /// <summary>The program runs as the person, or could not run any other way.</summary>
    CarryOn,

    /// <summary>Start the program again as the person, and end this copy.</summary>
    Restart,

    /// <summary>Carry on, and show <see cref="UnelevatedStart.StillElevatedNote"/> once.</summary>
    SayStillElevated,
}

/// <summary>What the start ended up doing, once a wanted restart has been tried.</summary>
internal enum StartOutcome
{
    CarryOn,

    /// <summary>The program was started again as the person: this copy must end at once, before any window, tray icon or lock.</summary>
    Ended,

    /// <summary>Carry on, and show <see cref="UnelevatedStart.RestartFailedNote"/> once.</summary>
    SayRestartFailed,

    /// <summary>Carry on, and show <see cref="UnelevatedStart.StillElevatedNote"/> once.</summary>
    SayStillElevated,
}

/// <summary>What the decision needs to know of the token.</summary>
/// <param name="ElevationType">TokenElevationType: 1 default (no split token: UAC off, the built-in Administrator, or a standard account),
/// 2 full (an administrator's elevated half), 3 limited.</param>
/// <param name="Elevated">TokenIsElevated: whether the token has administrator rights now.</param>
internal readonly record struct TokenFacts(int ElevationType, bool Elevated);

/// <summary>Starts a program as the person, never with administrator rights.</summary>
internal interface IUnelevatedStarter
{
    /// <param name="program">A full path.</param>
    /// <param name="arguments">Already quoted.</param>
    /// <returns>True when Windows was asked to start it and did not refuse.</returns>
    bool TryStart(string program, string arguments, string workingDirectory);
}

/// <summary>
/// Only the helper (<c>PuddleJumper.Elevated</c>) is meant to have administrator rights. An app started from an elevated prompt or tool
/// starts itself again through the desktop's shell, as the person, before the one-copy lock and any window. When that cannot be done it
/// carries on and says so once.
/// <para>With no limited half of the token (elevation type 1) it carries on and says nothing: the account has no normal rights to start
/// again with, and the app never moves itself to another account.</para>
/// </summary>
internal static class UnelevatedStart
{
    /// <summary>Given to the restarted copy. One that is still elevated (Explorer itself is) does not restart again.</summary>
    internal const string RestartedMarker = "--restarted-unelevated";

    /// <summary>
    /// Shown once when the restart was wanted but failed. The Start menu belongs to the desktop, so a copy opened from it gets the person's
    /// own rights.
    /// </summary>
    internal const string RestartFailedNote = "Puddle Jumper has administrator rights. Close it from the tray, then open it from the Start menu.";

    /// <summary>
    /// Shown once when a restarted copy is still elevated, or the elevation type is neither 1 nor 2. It gives no advice: opening from the
    /// Start menu could give the same rights again.
    /// </summary>
    internal const string StillElevatedNote = "Puddle Jumper has administrator rights and could not start again without them.";

    private const int TypeDefault = 1, TypeFull = 2;

    internal static StartDecision Decide(int elevationType, bool elevated, bool markerPresent)
    {
        if (!elevated) { return StartDecision.CarryOn; }
        // a copy already restarted once never does it again
        if (elevationType == TypeFull) { return markerPresent ? StartDecision.SayStillElevated : StartDecision.Restart; }
        // UAC off or the built-in Administrator: every program runs this way, nothing to restart into and nothing to advise
        if (elevationType == TypeDefault) { return StartDecision.CarryOn; }
        // elevated with any other type (3 is never elevated; 0 or 4 are not Windows' values): never silent, and no restart on a guess
        return StartDecision.SayStillElevated;
    }

    /// <summary>Null when there is nothing to say.</summary>
    internal static string? NoteFor(StartOutcome outcome) => outcome switch
    {
        StartOutcome.SayRestartFailed => RestartFailedNote,
        StartOutcome.SayStillElevated => StillElevatedNote,
        _ => null,
    };

    internal static bool HasMarker(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(RestartedMarker, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Decides, and tries the restart when one is wanted.</summary>
    /// <param name="token">Null when Windows would not say; the program then carries on.</param>
    /// <param name="program">This program's full path; empty means no restart is possible.</param>
    internal static StartOutcome Resolve(IReadOnlyList<string> args, TokenFacts? token, IUnelevatedStarter starter, string program)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(starter);
        if (token is not { } facts) { return StartOutcome.CarryOn; }
        switch (Decide(facts.ElevationType, facts.Elevated, HasMarker(args)))
        {
            case StartDecision.Restart:
                bool started = false;
                if (!string.IsNullOrEmpty(program) && Path.IsPathFullyQualified(program))
                {
                    string folder = Path.GetDirectoryName(program) ?? string.Empty;
                    try { started = starter.TryStart(program, CommandLine([.. args, RestartedMarker]), folder); }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        // No shell, or it refused. Nothing may escape: this runs before anything can report an unexpected error.
                        started = false;
                    }
                }
                return started ? StartOutcome.Ended : StartOutcome.SayRestartFailed;
            case StartDecision.SayStillElevated:
                return StartOutcome.SayStillElevated;
            default:
                return StartOutcome.CarryOn;
        }
    }

    /// <summary>Each argument quoted the way Windows' command line parsing reads it back.</summary>
    internal static string CommandLine(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return string.Join(' ', args.Select(Quote));
    }

    private static string Quote(string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0) { return arg; }
        StringBuilder quoted = new("\"");
        int backslashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { backslashes++; continue; }
            if (c == '"') { quoted.Append('\\', backslashes * 2 + 1).Append('"'); }
            else { quoted.Append('\\', backslashes).Append(c); }
            backslashes = 0;
        }
        return quoted.Append('\\', backslashes * 2).Append('"').ToString();
    }

    /// <summary>Null when Windows would not say.</summary>
    internal static TokenFacts? ReadToken() =>
        ProcessToken.OfThisProcess() is { } token ? new TokenFacts(token.ElevationType, token.Elevated) : null;
}

/// <summary>
/// Asks the desktop's Explorer to start the program, so it gets the person's own token. A start that was not answered in time counts as
/// started: staying could leave a second, elevated copy that the one-copy lock may not keep out.
/// </summary>
internal sealed class DesktopShellStarter : IUnelevatedStarter
{
    public bool TryStart(string program, string arguments, string workingDirectory) =>
        UnelevatedShell.ThroughDesktop(program, arguments, workingDirectory).Outcome is ShellStartOutcome.Started or ShellStartOutcome.TimedOut;
}
