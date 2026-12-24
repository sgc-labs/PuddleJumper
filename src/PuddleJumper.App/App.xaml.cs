// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper, the Snowflake proxy app. It lives in the tray: closing the window hides it, a click on the tray icon
/// shows it, and Close in the tray menu ends the app. The proxy is its own Windows service and carries on as it was.
/// Only one copy runs; starting a second shows the first's window. <see cref="AppShell{TWindow}"/> handles start and
/// exit; this class supplies the real window, tray and lock.
/// </summary>
public partial class App : Application, IDisposable
{
    private AppShell<IMainWindowHost>? _shell;

    /// <summary>What to say once, when the program is up, about it running with administrator rights (<see cref="UnelevatedStart.NoteFor"/>), or null for nothing.</summary>
    internal string? StartNote { get; init; }
    private UnexpectedErrors? _errors;
    private IDisposable? _look;
    private ReleaseNews? _news;
    private ReleaseWatch? _releases;
    private readonly CancellationTokenSource _ending = new();

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        LibraryNames.Give();   // the library's sentences name the app they are in, and its speed limit, and the library does not know which those are
        ThisProgram.Remember();   // first of all: the file this copy runs from, as it is now, so a window can tell later that an upgrade replaced it
        base.OnStartup(e);
        // Last resort: an unexpected error is reported at most once an hour and the app carries on.
        // Installed only in the running app, not in test hosts; removed in OnExit.
        _errors = UnexpectedErrors.Install(Dispatcher, text => _shell?.Say(text));
        TextScale.Watch();   // Windows' Text size, read now and again whenever the person changes it
        WindowChoice.Apply();   // before the look, or the first window would start in Windows' colours and change
        _look = BrandTheme.FollowWhile(Resources);   // the family's look in Windows' light, dark or high contrast colours, and again whenever Windows changes them
        BrandWindow.AppMark = PuddleJumperMark.Image;   // the questions and the progress window wear the family's title bar with the app's mark
        // Under Administrator protection an administrator's everyday token can look like a standard account's.
        // Start sharing stays offered then and explains itself, instead of telling an administrator to sign in as one.
        ProxyStatus proxy = new()
        {
            AccountCanApprove = WindowsElevation.CanApproveItself() || WindowsElevation.AdministratorProtectionOn(),
            AccountCanBeNamed = WindowsElevation.CanApproveItself() && !WindowsElevation.AdministratorProtectionOn(),
            MayControl = () => SnowflakeServiceControl.MayControl(),
            HasShared = SharedBefore.Read,
            HasStarted = SharedBefore.ReadStarted,
            RememberStarted = SharedBefore.RememberStarted,
            RememberStopped = SharedBefore.RememberStopped,
            Pc = new PcWatch(WindowsPcState.Read),
        };
        ReleaseNews news = _news = new();   // a newer version, found by the timed check or About's button, and its download
        string exe = Environment.ProcessPath ?? string.Empty;
        StartWithWindows startup = new(SnowflakeOperations.StartEntryName);   // the name the removal by the installer takes away
        bool ownsSignIn = SignInEntry.Owns(exe, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));   // only the installed copy
        // Clears the 0.8.0 beta's small per-user copy for the person who opened this installed copy,
        // on a worker thread, never as SYSTEM or administrator.
        // Starts before the window and tray icon so a failure there cannot leave it undone.
        // A second copy, which only wakes the first, starts it too: running twice is safe,
        // and once the files are gone it finds nothing to do.
        EarlierBetaLeftovers.Start(ownsSignIn, VelopackLeftovers.RemoveForThisPerson, EarlierBetaLeftovers.TraceLine);
        // What an update left in the person's folder goes the same way: at once, or once the setup that is still at work there has ended.
        _ = UpdateLeftovers.Start(ownsSignIn, new UpdateFolder(ReleaseCheck.Source).RemoveLeftovers, Task.Delay, EarlierBetaLeftovers.TraceLine, _ending.Token);
        // The first start after an update shows a note in the main window. Decided before any window is made; a second copy, which
        // only wakes the first, decides the same and writes nothing new. A copy that could not start again without administrator rights (a start note) writes nothing at all.
        VersionSeen.AtStart(news, mayWrite: StartNote is null);
        Placement.Use(SupportReportFile.AppName);   // the windows reopen where they were left; setup deletes the file under the same name (SetupWording.Facts)
        _shell = new AppShell<IMainWindowHost>(PjShell.Parts(
            // A second copy wakes this one's window; the setup asks it to close before it replaces or removes the program (SetupWording.Facts names the same lock).
            (show, close) => SingleInstance.TryAcquire(PjShell.OneCopyName, () => Dispatcher.BeginInvoke(show), () => Dispatcher.BeginInvoke(close)),
            () => new MainWindowHost(new MainWindow(proxy, news)),
            actions => new TrayHost(proxy, TrayParts.Real(), actions),
            changed => new LookWatcher(Dispatcher, changed),
            () => { if (ownsSignIn) { startup.Refresh(exe, SignInEntry.ProgramName); } },
            Shutdown));
        SessionEnding += (_, _) => _shell.OnSessionEnding();   // Windows is logging off or shutting down: never hold it up
        if (!_shell.Start(e.Args)) { Shutdown(); return; }   // another copy is running: its tray icon is the one
        if (StartNote is { } note) { _shell.Say(note); }
        // Checks for a newer version a random while after start, then about once a day, unless turned off in Settings.
        // With the window closed, the tray says it once; the window's line shows it whenever the window is open.
        news.Found += (_, _) => { if (_shell is { WindowOpen: false } shell && news.Update.Version is { } newer) { shell.Say(news.Update.Step == UpdateStep.Ready ? TrayReady(newer) : TrayNewer(newer)); } };
        _releases = new ReleaseWatch(news.Update);
        _ = _releases.RunAsync();
    }

    /// <summary>Tray notification text for a newer version, kept to one sentence like every notification.</summary>
    internal static string TrayNewer(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is out: open Puddle Jumper to get it.";
    }

    /// <summary>The same for one that is downloaded and waits for the person's Install.</summary>
    internal static string TrayReady(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is ready: open Puddle Jumper to install it.";
    }

    /// <summary>
    /// Opens the installed copy at the full path <paramref name="app"/> and ends this one.
    /// If it cannot start, this copy carries on and tells the person.
    /// </summary>
    /// <returns>True when the installed copy started.</returns>
    internal static bool HandOver(string app)
    {
        if (Current is not App { _shell: { } shell }) { return false; }
        bool done = shell.HandOver(() => RefusalFixes.StartInstalledCopy(app));
        if (!done) { ConfirmWindow.Tell(SupportReportFile.AppName, null, RefusalFixes.CouldNotOpen); }
        return done;
    }

    /// <summary>
    /// Runs <paramref name="startOther"/>, which starts a program that outlives this one, and ends this one if it started.
    /// The one-copy lock is released first and taken back if the start fails.
    /// </summary>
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
        _news?.Dispose();   // a download under way ends, and what it left is deleted
        _news = null;
        _ending.Cancel();
        _ending.Dispose();
        _errors?.Dispose();
        _errors = null;
        _look?.Dispose();   // stops following Windows' colours
        _look = null;
        _shell?.Dispose();
        _shell = null;
        GC.SuppressFinalize(this);
    }
}
