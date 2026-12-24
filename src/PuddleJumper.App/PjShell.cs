// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The main window as the family's <see cref="AppShell{TWindow}"/> and Puddle Jumper's tray use it, so the app's start and end can be
/// tested without one.
/// </summary>
internal interface IMainWindowHost : IShellWindow
{
    /// <summary>Shows the About window over it, or brings forward the progress window a run has up over it.</summary>
    void ShowAbout();

    /// <summary>Shows the Connections window over it, or brings forward the progress window a run has up over it.</summary>
    void ShowConnections();

    /// <summary>
    /// Shows the settings over it (when a proxy is set up), or brings forward the progress window a run has up over it or over Settings.
    /// </summary>
    void OpenSettings();

    /// <summary>
    /// Starts sharing where something has to be put right first (<see cref="ControlAction.PutRight"/>). Windows asks for permission, with
    /// the progress window over that prompt. If a run's progress window is still up, brings that forward and starts nothing.
    /// </summary>
    void PutRight();
}

/// <summary>
/// Puddle Jumper's part of the shared <see cref="AppShell{TWindow}"/>: its closed-to-tray note and its tray menu entries. Each entry brings
/// the main window forward before opening anything over it.
/// </summary>
internal static class PjShell
{
    /// <summary>What the person is told the first time the window is closed to the tray.</summary>
    internal const string ClosedToTrayNote = "Still here, by the clock or under its arrow: right-click it or press Shift+F10 to close.";

    /// <summary>
    /// The name of the app's one-copy lock (<see cref="SingleInstance"/>); the setup asks the copy holding it to close by the same name
    /// (<c>SetupWording.Facts.OneCopyName</c>).
    /// </summary>
    internal const string OneCopyName = "SGCLabs.PuddleJumper";

    /// <summary>Builds the shell's parts. createTray makes the tray icon from its menu's entries.</summary>
    /// <param name="acquireSingleInstance">Takes the one-copy lock; returns null when another copy has it. Its callbacks show the window (a
    /// second copy asked) and close the app as Close in the tray menu does (the setup asked, just before it replaces or removes the
    /// program).</param>
    /// <param name="createWindow">Makes the main window without showing it.</param>
    /// <param name="watchLook">Calls back when Windows' theme, high contrast or scaling may have changed.</param>
    /// <param name="refreshStartup">If start-with-Windows is on, points it at this program.</param>
    /// <param name="shutdown">Ends the app.</param>
    internal static ShellParts<IMainWindowHost> Parts(
        Func<Action, Action, IDisposable?> acquireSingleInstance,
        Func<IMainWindowHost> createWindow,
        Func<TrayActions, ITrayHost> createTray,
        Func<Action, IDisposable> watchLook,
        Action refreshStartup,
        Action shutdown) =>
        new(acquireSingleInstance, createWindow, shell => createTray(TrayActionsFor(shell)), watchLook, refreshStartup, shutdown, ClosedToTrayNote);

    /// <summary>The tray menu's entries: each reaches the window through the shell, the window first and then what opens over it.</summary>
    /// <param name="shell">The shell.</param>
    internal static TrayActions TrayActionsFor(AppShell<IMainWindowHost> shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        return new TrayActions(
            () => shell.WindowOpen,
            shell.ShowWindow,
            () => shell.ShowWindowThen(w => w.OpenSettings()),
            () => shell.ShowWindowThen(w => w.ShowAbout()),
            shell.CloseApp,
            // Windows' permission question and the progress window belong over the window, not over nothing
            () => shell.ShowWindowThen(w => w.PutRight()),
            () => shell.ShowWindowThen(w => w.ShowConnections()));
    }
}

/// <summary>The real main window, as <see cref="IMainWindowHost"/>.</summary>
internal sealed class MainWindowHost : IMainWindowHost
{
    private readonly MainWindow _window;

    /// <summary>Wraps the window and forwards its closing.</summary>
    internal MainWindowHost(MainWindow window)
    {
        _window = window;
        window.Closing += (_, closing) => Closing?.Invoke(closing);
    }

    /// <inheritdoc />
    public event Action<CancelEventArgs>? Closing;

    /// <inheritdoc />
    public bool IsVisible => _window.IsVisible;

    /// <inheritdoc />
    public bool IsMinimised => _window.WindowState == WindowState.Minimized;

    /// <inheritdoc />
    public void Show() => _window.Show();

    /// <inheritdoc />
    public void Hide() => _window.Hide();

    /// <inheritdoc />
    public void Restore() => _window.WindowState = WindowState.Normal;

    /// <inheritdoc />
    public void Activate() => _ = _window.Activate();

    /// <inheritdoc />
    public void ShowAbout() => _window.ShowAboutFromTray();

    /// <inheritdoc />
    public void ShowConnections() => _window.ShowConnectionsFromTray();

    /// <inheritdoc />
    public void OpenSettings() => _ = _window.OpenSettingsAsync();

    /// <inheritdoc />
    public void PutRight() => _ = _window.PutRightFromTrayAsync();
}
