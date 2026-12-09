// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace PuddleJumper.App;

/// <summary>What the start of the program does about administrator rights (<see cref="UnelevatedStart.Decide"/>).</summary>
internal enum StartDecision
{
    /// <summary>Nothing to do: the program runs as the person, which is how it is meant to run.</summary>
    CarryOn,

    /// <summary>Start the program again as the person, through the desktop's own shell, and end this copy.</summary>
    Restart,

    /// <summary>Carry on, and say once that the program is running with administrator rights and could not start again without them (<see cref="UnelevatedStart.StillElevatedNote"/>).</summary>
    SayStillElevated,
}

/// <summary>What the start of the program ended up doing (<see cref="UnelevatedStart.Resolve"/>), once the restart, if one was wanted, has been tried.</summary>
internal enum StartOutcome
{
    /// <summary>Carry on starting.</summary>
    CarryOn,

    /// <summary>The program was started again as the person: this copy must end at once, before any window, tray icon or lock.</summary>
    Ended,

    /// <summary>The restart was wanted but could not be done: carry on, and say once how to start the program without administrator rights (<see cref="UnelevatedStart.RestartFailedNote"/>).</summary>
    SayRestartFailed,

    /// <summary>Carry on, and say once that the program is running with administrator rights and could not start again without them (<see cref="UnelevatedStart.StillElevatedNote"/>).</summary>
    SayStillElevated,
}

/// <summary>The two facts of the program's token the decision needs.</summary>
/// <param name="ElevationType">TokenElevationType: 1 default (no split token: UAC off, or the built-in Administrator, or a standard account), 2 full (an administrator's elevated half), 3 limited (the person's own half).</param>
/// <param name="Elevated">TokenIsElevated: whether the token has administrator rights now.</param>
internal readonly record struct TokenFacts(int ElevationType, bool Elevated);

/// <summary>Starts a program as the person, never with administrator rights (the one place a test must never reach for real).</summary>
internal interface IUnelevatedStarter
{
    /// <summary>Starts <paramref name="program"/> with the account's own, limited token.</summary>
    /// <param name="program">The program, by its full path.</param>
    /// <param name="arguments">Its command line after the program's name, already quoted.</param>
    /// <param name="workingDirectory">The folder it starts in.</param>
    /// <returns>True when Windows was asked to start it and did not refuse.</returns>
    bool TryStart(string program, string arguments, string workingDirectory);
}

/// <summary>
/// Issue #73: the earlier MSI's last page had "Launch Puddle Jumper" ticked, and an install started from an elevated prompt (an administrator
/// starting the installer elevated, or a deployment tool) started the program with the installer's own full token, measured in a VM
/// (TokenElevationType 2, high integrity). The setup window now hands that start to the desktop's shell (sgc-shared's <c>ShellOpen</c>), but a
/// copy can still be started elevated another way, from an elevated prompt or a tool that runs elevated. The window and the tray menu would then run with administrator rights they never need: the
/// helper (<c>PuddleJumper.Elevated</c>) is the only part meant to have them. So, first thing at start (before the one-copy lock and any window), a
/// program whose token is a full administrator token starts itself again through the desktop's shell, which gives the person's own token,
/// and ends. When that cannot be done it carries on and says so once: <see cref="RestartFailedNote"/> when the restart failed, and
/// <see cref="StillElevatedNote"/> when a copy that was already started again is still elevated. A token with no limited half (elevation type 1:
/// UAC off, or the built-in Administrator) carries on and says nothing, because every program on that PC runs that way and the person can change
/// nothing about it from here.
/// </summary>
internal static class UnelevatedStart
{
    /// <summary>The argument the restarted copy is given. A copy that has it and is still elevated (Explorer itself is elevated) does not restart again.</summary>
    internal const string RestartedMarker = "--restarted-unelevated";

    /// <summary>
    /// What the person is told, once, when the restart was wanted and could not be done (no desktop to ask, the shell refused or failed, or no full
    /// path to this program). The Start menu is the desktop's own, so a copy opened from it has the person's own rights.
    /// </summary>
    internal const string RestartFailedNote = "Puddle Jumper is running with administrator rights. Close it from the tray menu, then open it from the Start menu.";

    /// <summary>
    /// What the person is told, once, when a copy that was already started again through the desktop's shell is still elevated (the desktop itself
    /// runs with administrator rights), or when the token is elevated with an elevation type other than 1 or 2. It gives no advice: opening the program
    /// from the Start menu would give it the same rights again.
    /// </summary>
    internal const string StillElevatedNote = "Puddle Jumper is running with administrator rights and could not start again without them.";

    private const int TypeDefault = 1, TypeFull = 2;

    /// <summary>The rule alone, on the token's elevation type and flag and whether <see cref="RestartedMarker"/> is among the arguments.</summary>
    internal static StartDecision Decide(int elevationType, bool elevated, bool markerPresent)
    {
        if (!elevated) { return StartDecision.CarryOn; }
        if (elevationType == TypeFull) { return markerPresent ? StartDecision.SayStillElevated : StartDecision.Restart; }   // a copy already restarted once never does it again
        if (elevationType == TypeDefault) { return StartDecision.CarryOn; }   // UAC off or the built-in Administrator: every program runs this way, nothing to restart into and nothing to advise
        return StartDecision.SayStillElevated;   // elevated with any other type (3 is never elevated; 0 or 4 are not Windows' values): never silent, and no restart on a guess
    }

    /// <summary>The note the person is told once for <paramref name="outcome"/>, or null when there is nothing to say.</summary>
    internal static string? NoteFor(StartOutcome outcome) => outcome switch
    {
        StartOutcome.SayRestartFailed => RestartFailedNote,
        StartOutcome.SayStillElevated => StillElevatedNote,
        _ => null,
    };

    /// <summary>True when <paramref name="args"/> carry <see cref="RestartedMarker"/>.</summary>
    internal static bool HasMarker(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(RestartedMarker, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Decides, and when the decision is to restart, restarts through <paramref name="starter"/> with the same arguments and the marker.
    /// </summary>
    /// <param name="args">The command line this copy was started with.</param>
    /// <param name="token">The token's facts, or null when Windows would not say (the program carries on, as before).</param>
    /// <param name="starter">Starts the program as the person.</param>
    /// <param name="program">This program, by its full path (empty when Windows does not say: no restart is then possible).</param>
    /// <returns>What the start does next.</returns>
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
                        // No shell to ask, or it said no, in whatever form: COM's own errors, and what the late-bound call throws for a member or
                        // argument the shell does not take (RuntimeBinderException, ArgumentException, MissingMemberException,
                        // TargetParameterCountException, OverflowException, InvalidComObjectException). This runs before anything that could report
                        // an unexpected error exists, so nothing may escape: the program carries on and says so.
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

    /// <summary>The arguments as one command line after the program's name, each quoted the way Windows' command line parsing reads them back.</summary>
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

    /// <summary>The token of this process, or null when Windows would not say (never throws).</summary>
    internal static TokenFacts? ReadToken()
    {
        try
        {
            using WindowsIdentity me = WindowsIdentity.GetCurrent();   // opened with query access, which is all the two questions need
            if (!Query(me, TokenElevationType, out int type) || !Query(me, TokenElevation, out int elevated)) { return null; }
            return new TokenFacts(type, elevated != 0);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or Win32Exception)
        {
            return null;
        }
    }

    private const int TokenElevationType = 18, TokenElevation = 20;

    private static bool Query(WindowsIdentity me, int information, out int value)
    {
        IntPtr buffer = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            if (!GetTokenInformation(me.AccessToken, information, buffer, sizeof(int), out _)) { value = 0; return false; }
            value = Marshal.ReadInt32(buffer);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(Microsoft.Win32.SafeHandles.SafeAccessTokenHandle token, int information, IntPtr buffer, int length, out int needed);
}

/// <summary>
/// The real <see cref="IUnelevatedStarter"/>: asks the desktop's own Explorer to start the program, so it runs with Explorer's token (the person's,
/// unelevated), the way Windows' documented route for it goes: the shell's windows give the desktop's view, the view's application is the shell's
/// own <c>Shell.Application</c> (<c>IShellDispatch2</c>), and its <c>ShellExecute</c> is run by Explorer, not by this process. No password, no scheduled task
/// and no token of this process is used.
/// </summary>
internal sealed class DesktopShellStarter : IUnelevatedStarter
{
    private static readonly Guid ShellWindowsClass = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private const int DesktopLocation = 0;       // CSIDL_DESKTOP
    private const int DesktopClass = 8;          // SWC_DESKTOP
    private const int NeedDispatch = 1;          // SWFO_NEEDDISPATCH
    private const int ShowNormal = 1;            // SW_SHOWNORMAL

    /// <inheritdoc />
    public bool TryStart(string program, string arguments, string workingDirectory)
    {
        Type? windowsType = Type.GetTypeFromCLSID(ShellWindowsClass);
        if (windowsType is null) { return false; }
        object? windows = Activator.CreateInstance(windowsType);
        if (windows is null) { return false; }
        object? desktop = null, document = null, application = null;
        try
        {
            object location = DesktopLocation, root = Type.Missing;
            int window = 0;
            desktop = ((dynamic)windows).FindWindowSW(ref location, ref root, DesktopClass, out window, NeedDispatch);
            if (desktop is null) { return false; }   // Explorer has no desktop to ask
            document = ((dynamic)desktop).Document;
            if (document is null) { return false; }
            application = ((dynamic)document).Application;
            if (application is null) { return false; }
            // Explorer, not this process, starts the new copy, so this process's right to bring a window to the front (it was started from the
            // installer's Finish button) would not pass to it: hand that right to Explorer first, through the object's proxy. Its answer is not
            // needed: without it the window still opens, only perhaps behind others.
            _ = CoAllowSetForegroundWindow(application, IntPtr.Zero);
            ((dynamic)application).ShellExecute(program, arguments, workingDirectory, "open", ShowNormal);
            return true;
        }
        finally
        {
            foreach (object? com in new[] { application, document, desktop, windows })
            {
                if (com is not null && Marshal.IsComObject(com)) { _ = Marshal.ReleaseComObject(com); }
            }
        }
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CoAllowSetForegroundWindow([MarshalAs(UnmanagedType.IUnknown)] object unknown, IntPtr reserved);
}
