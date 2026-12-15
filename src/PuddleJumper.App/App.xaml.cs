// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper: the family's Snowflake proxy app (issue #37). It lives in the tray: closing the window hides it, a
/// click on the tray icon shows it, and Close in the tray menu ends the app (the proxy is its own Windows service and
/// carries on as it was). Only one copy runs at a time: starting a second shows the first one's window. How it starts and
/// ends is the family's <see cref="AppShell{TWindow}"/>'s (<see cref="PjShell"/>); this class only hands it the real window, tray and lock.
/// </summary>
public partial class App : Application, IDisposable
{
    private AppShell<IMainWindowHost>? _shell;

    /// <summary>What to say once, when the program is up, about it running with administrator rights (<see cref="UnelevatedStart.NoteFor"/>), or null for nothing.</summary>
    internal string? StartNote { get; init; }
    private UnexpectedErrors? _errors;
    private IDisposable? _look;
    private ReleaseWatch? _releases;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        LibraryNames.Give();   // the library's sentences name the app they are in, and its speed limit, and the library does not know which those are
        ThisProgram.Remember();   // first of all: the file this copy runs from, as it is now, so a window can tell later that an upgrade replaced it (sgc-labs/Chappaai#225)
        base.OnStartup(e);
        // The last resort (sgc-labs/Chappaai#207): an error nobody expected is said once an hour and the app carries on. Only here, in the running app, never
        // in a test host; taken off again in OnExit.
        _errors = UnexpectedErrors.Install(Dispatcher, text => _shell?.Say(text));
        TextScale.Watch();   // Windows' Text size, read now and again whenever the person changes it
        _look = BrandTheme.FollowWhile(Resources);   // the family's look in Windows' light, dark or high contrast colours, and again whenever Windows changes them
        // Under Windows' Administrator protection an administrator's everyday token can look like a standard account's: Set up is then still offered, and says
        // itself that it cannot run there, rather than telling an administrator to sign in as one (#201).
        ProxyStatus proxy = new()
        {
            AccountCanApprove = WindowsElevation.CanApproveItself() || WindowsElevation.AdministratorProtectionOn(),
            MayControl = () => SnowflakeServiceControl.MayControl(),
        };
        ReleaseNews news = new();   // a newer version, found by the timed check or About's button (#111)
        string exe = Environment.ProcessPath ?? string.Empty;
        StartWithWindows startup = new(SnowflakeOperations.StartEntryName);   // the name the removal by the installer takes away (sgc-labs/Chappaai#310)
        bool ownsSignIn = SignInEntry.Owns(exe, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));   // only the installed copy (#68)
        // the 0.8.0 beta's small per-user copy, for whoever opened this installed copy, on a worker thread, never as SYSTEM or administrator (#142); started before
        // the window and the tray icon are made, so nothing that goes wrong with them can leave it undone. A second copy, which only wakes the first, starts it too:
        // it is safe to run twice, and once the files are gone it finds nothing to do.
        EarlierBetaLeftovers.Start(ownsSignIn, VelopackLeftovers.RemoveForThisPerson, EarlierBetaLeftovers.TraceLine);
        Placement.Use(SupportReportFile.AppName);   // the windows reopen where they were left (sgc-labs/sgc-shared#58); setup deletes the file under the same name (SetupWording.Facts)
        _shell = new AppShell<IMainWindowHost>(PjShell.Parts(
            show => SingleInstance.TryAcquire("SGCLabs.PuddleJumper", () => Dispatcher.BeginInvoke(show)),   // a second copy wakes this one's window
            () => new MainWindowHost(new MainWindow(proxy, news)),
            actions => new TrayHost(proxy, TrayParts.Real(), actions),
            changed => new LookWatcher(Dispatcher, changed),
            () => { if (ownsSignIn) { startup.Refresh(exe, SignInEntry.ProgramName); } },
            Shutdown));
        SessionEnding += (_, _) => _shell.OnSessionEnding();   // Windows is logging off or shutting down: never hold it up
        if (!_shell.Start(e.Args)) { Shutdown(); return; }   // another copy is running: its tray icon is the one
        if (StartNote is { } note) { _shell.Say(note); }
        // A random while after each start, then about once a day while it runs, unless turned off in Settings (#111). A newer version found while the window is not on screen is said once in the
        // tray's notification; the window's card says it whenever the window is open.
        news.Found += (_, _) => { if (_shell is { WindowOpen: false } shell && news.Newer is { } newer) { shell.Say(TrayNewer(newer)); } };
        _releases = new ReleaseWatch(news);
        _ = _releases.RunAsync();
    }

    /// <summary>What the tray's notification says when a newer version is found while the window is not on screen (#111): one sentence, as every notification is.</summary>
    internal static string TrayNewer(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is out: open Puddle Jumper to get it.";
    }

    /// <summary>
    /// Opens the installed copy of the app and ends this one (the button beside a refusal for a folder the person can change). When the installed
    /// copy cannot be started this one carries on and the person is told so.
    /// </summary>
    /// <param name="app">The installed copy's program, by its full path.</param>
    /// <returns>True when the installed copy started.</returns>
    internal static bool HandOver(string app)
    {
        if (Current is not App { _shell: { } shell }) { return false; }
        bool done = shell.HandOver(() => RefusalFixes.StartInstalledCopy(app));
        if (!done) { ConfirmWindow.Tell(SupportReportFile.AppName, null, RefusalFixes.CouldNotOpen); }
        return done;
    }

    /// <summary>
    /// Runs <paramref name="startOther"/> (which starts something that carries on without this program) and, when it says it did, ends this one;
    /// the one-copy lock is let go first and taken again when it says it did not (the removal of the app, issue sgc-labs/Chappaai#193).
    /// </summary>
    /// <param name="startOther">Starts the other program; true when it started.</param>
    /// <returns>True when this program is ending.</returns>
    internal static bool EndWith(Func<bool> startOther) => Current is App { _shell: { } shell } && shell.HandOver(startOther);

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    /// <summary>Removes the tray icon, lets go of the one-copy lock and stops following Windows' colours.</summary>
    public void Dispose()
    {
        _releases?.Dispose();   // a check under way is cut short
        _releases = null;
        _errors?.Dispose();
        _errors = null;
        _look?.Dispose();   // stops following Windows' colours (#120)
        _look = null;
        _shell?.Dispose();
        _shell = null;
        GC.SuppressFinalize(this);
    }
}
