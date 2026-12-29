// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper lives in the tray: closing the window hides it, and Close in the tray menu ends the app. Sharing is a Windows service of
/// its own and carries on as it was.
/// </summary>
public partial class App : Application, IDisposable
{
    private AppShell<IMainWindowHost>? _shell;

    /// <summary>
    /// Said once, about running with administrator rights (<see cref="UnelevatedStart.NoteFor"/>); null when there is nothing to say.
    /// </summary>
    internal string? StartNote { get; init; }
    private UnexpectedErrors? _errors;
    private IDisposable? _look;
    private ReleaseNews? _news;
    private ReleaseWatch? _releases;
    private readonly CancellationTokenSource _ending = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        LibraryNames.Give();   // the library's sentences name the app they are in, and the library does not know which that is
        ThisProgram.Remember();   // first, so a window can tell later that an upgrade replaced this file
        base.OnStartup(e);
        // never installed in test hosts, so that a test sees its own failures
        _errors = UnexpectedErrors.Install(Dispatcher, text => _shell?.Say(text));
        TextScale.Watch();
        WindowChoice.Apply();   // before the look, or the first window would start in Windows' colours and change
        _look = BrandTheme.FollowWhile(Resources);   // follows Windows' light, dark and high contrast colours
        BrandWindow.AppMark = PuddleJumperMark.Image;
        // Under Administrator protection an administrator's everyday token can look like a standard account's. Start sharing then stays
        // offered and explains itself, instead of telling an administrator to sign in as one.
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
        ReleaseNews news = _news = new();
        string exe = Environment.ProcessPath ?? string.Empty;
        StartWithWindows startup = new(SnowflakeOperations.StartEntryName);   // the name the installer's removal takes away
        // only the installed copy
        bool ownsSignIn = SignInEntry.Owns(exe, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        // Removes the 0.8.0 beta's small per-user copy. Before the window and tray icon, so a failure there cannot leave that undone. A
        // second copy that only wakes the first does it too: running twice is safe.
        EarlierBetaLeftovers.Start(ownsSignIn, VelopackLeftovers.RemoveForThisPerson, EarlierBetaLeftovers.TraceLine);
        // Removes what an update left. The setup may still hold those files, so the removal is tried again later.
        _ = UpdateLeftovers.Start(ownsSignIn, new UpdateFolder(ReleaseCheck.Source).RemoveLeftovers, Task.Delay, EarlierBetaLeftovers.TraceLine, _ending.Token);
        // Decided before any window is made. A copy that could not start again without administrator rights (a start note) writes nothing.
        VersionSeen.AtStart(news, mayWrite: StartNote is null);
        KeepWindowPlaces(Placement.Use);
        _shell = new AppShell<IMainWindowHost>(PjShell.Parts(
            // The setup asks this copy to close before it replaces or removes the program, by the same lock name (SetupWording.Facts).
            (show, close) => SingleInstance.TryAcquire(PjShell.OneCopyName, () => Dispatcher.BeginInvoke(show), () => Dispatcher.BeginInvoke(close)),
            () => new MainWindowHost(new MainWindow(proxy, news)),
            actions => new TrayHost(proxy, TrayParts.Real(), actions),
            changed => new LookWatcher(Dispatcher, changed),
            () => SignInStart.Refresh(ownsSignIn, () => startup.Refresh(exe, SignInEntry.ProgramName)),
            Shutdown));
        SessionEnding += (_, _) => _shell.OnSessionEnding();   // never hold Windows up
        if (!_shell.Start(e.Args)) { Shutdown(); return; }   // another copy is running
        if (StartNote is { } note) { _shell.Say(note); }
        // The open window has a line of its own for this.
        news.Found += (_, _) => { if (_shell is { WindowOpen: false } shell && news.Update.Version is { } newer) { shell.Say(news.Update.Step == UpdateStep.Ready ? TrayReady(newer) : TrayNewer(newer)); } };
        _releases = new ReleaseWatch(news.Update);
        _ = _releases.RunAsync();
    }

    /// <summary>
    /// The places are kept in a file of the person's, which setup deletes under the same name (SetupWording.Facts). A copy that may not
    /// write opens its windows at their designed place.
    /// </summary>
    internal static void KeepWindowPlaces(Action<string> use)
    {
        ArgumentNullException.ThrowIfNull(use);
        if (PersonalWrites.Allowed) { use(SupportReportFile.AppName); }
    }

    internal static string TrayNewer(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is out: open Puddle Jumper to get it.";
    }

    /// <summary>For one that is downloaded and waits for Install.</summary>
    internal static string TrayReady(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is ready: open Puddle Jumper to install it.";
    }

    /// <summary>
    /// Opens the installed copy at <paramref name="app"/> and ends this one. If it cannot start, this copy tells the person and carries on.
    /// </summary>
    internal static bool HandOver(string app)
    {
        if (Current is not App { _shell: { } shell }) { return false; }
        bool done = shell.HandOver(() => RefusalFixes.StartInstalledCopy(app));
        if (!done) { ConfirmWindow.Tell(SupportReportFile.AppName, null, RefusalFixes.CouldNotOpen); }
        return done;
    }

    /// <summary>
    /// Ends this program if the other one started. The one-copy lock is released first, and taken back if the start fails.
    /// </summary>
    internal static bool EndWith(Func<bool> startOther) => Current is App { _shell: { } shell } && shell.HandOver(startOther);

    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    public void Dispose()
    {
        _releases?.Dispose();
        _releases = null;
        _news?.Dispose();   // a download under way ends, and what it left is deleted
        _news = null;
        _ending.Cancel();
        _ending.Dispose();
        _errors?.Dispose();
        _errors = null;
        _look?.Dispose();
        _look = null;
        _shell?.Dispose();
        _shell = null;
        GC.SuppressFinalize(this);
    }
}
