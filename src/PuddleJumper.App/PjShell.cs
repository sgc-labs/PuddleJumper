// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>The main window as the family's <see cref="AppShell{TWindow}"/> and Puddle Jumper's tray use it, so the app's start and end can be tested with no real window.</summary>
internal interface IMainWindowHost : IShellWindow
{
    /// <summary>Shows the About window over it, or brings forward the progress window a run has up over it.</summary>
    void ShowAbout();

    /// <summary>Shows the settings over it (when a proxy is set up), or brings forward the progress window a run has up over it or over Settings.</summary>
    void OpenSettings();

    /// <summary>
    /// Switches sharing on again (when its settings say it is off): Windows asks for permission, with the progress window over it. While a run's progress window is
    /// still up it brings that forward and starts nothing.
    /// </summary>
    void SwitchOn();
}

/// <summary>
/// What Puddle Jumper gives the family's <see cref="AppShell{TWindow}"/> (issue #35): its own words for closing to the tray, and its tray menu's entries, each of
/// which brings the window to the front before it opens anything over it. How the app starts and ends is the shell's.
/// </summary>
internal static class PjShell
{
    /// <summary>What the person is told the first time the window is closed to the tray.</summary>
    internal const string ClosedToTrayNote = "Still here, by the clock or under the arrow beside it: right-click it to close, and sharing carries on.";

    /// <summary>The shell's parts, with Puddle Jumper's tray made from its tray menu's entries.</summary>
    /// <param name="acquireSingleInstance">Takes the one-copy lock, or null when another copy has it.</param>
    /// <param name="createWindow">Makes the main window (not shown).</param>
    /// <param name="createTray">Makes the tray icon from its menu's entries.</param>
    /// <param name="watchLook">Calls back when Windows' theme, high contrast or scaling may have changed.</param>
    /// <param name="refreshStartup">Points the start-with-Windows choice, if it is on, at this program.</param>
    /// <param name="shutdown">Ends the app.</param>
    internal static ShellParts<IMainWindowHost> Parts(
        Func<Action, IDisposable?> acquireSingleInstance,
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
            () => shell.ShowWindowThen(w => w.SwitchOn()));   // Windows' permission question and the progress window belong over the window, not over nothing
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
    public void OpenSettings() => _ = _window.OpenSettingsAsync();

    /// <inheritdoc />
    public void SwitchOn() => _ = _window.SwitchOnFromTrayAsync();
}
