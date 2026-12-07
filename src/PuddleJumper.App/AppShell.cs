// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>The main window as <see cref="AppShell"/> uses it, so the app's startup and shutdown can be tested with no real window.</summary>
internal interface IMainWindowHost
{
    /// <summary>Raised when the person closes the window; setting Cancel keeps it.</summary>
    event Action<CancelEventArgs>? Closing;

    /// <summary>True while the window is on screen (not hidden to the tray).</summary>
    bool IsVisible { get; }

    /// <summary>True while it is minimised.</summary>
    bool IsMinimised { get; }

    /// <summary>Shows it.</summary>
    void Show();

    /// <summary>Hides it (it stays alive, in the tray).</summary>
    void Hide();

    /// <summary>Brings it back from minimised.</summary>
    void Restore();

    /// <summary>Brings it to the front.</summary>
    void Activate();

    /// <summary>Shows the About window over it.</summary>
    void ShowAbout();

    /// <summary>Shows the settings over it (when a proxy is set up).</summary>
    void OpenSettings();

    /// <summary>Switches sharing on again (when its settings say it is off): Windows asks for permission, with the progress window over it.</summary>
    void SwitchOn();
}

/// <summary>What <see cref="AppShell"/> reaches the outside through. The app passes the real ones; a test swaps each.</summary>
/// <param name="AcquireSingleInstance">Takes the one-copy lock, or null when another copy has it; the callback is called on the UI thread when a second copy asks this one to show itself.</param>
/// <param name="CreateWindow">Makes the main window (not shown).</param>
/// <param name="CreateTray">Makes the tray icon.</param>
/// <param name="WatchLook">Calls back, on the UI thread, when Windows' theme, high contrast or scaling may have changed; dispose it to stop.</param>
/// <param name="RefreshStartup">Points the start-with-Windows choice, if it is on, at this program.</param>
/// <param name="Shutdown">Ends the app.</param>
internal sealed record ShellParts(
    Func<Action, IDisposable?> AcquireSingleInstance,
    Func<IMainWindowHost> CreateWindow,
    Func<TrayActions, ITrayHost> CreateTray,
    Func<Action, IDisposable> WatchLook,
    Action RefreshStartup,
    Action Shutdown);

/// <summary>
/// How Puddle Jumper starts and ends (issue #35), apart from the WPF application that hosts it: only one copy runs (a second
/// shows the first one's window); the window is shown unless it was started at sign-in with --tray; closing it hides it to the
/// tray, and the person is told once; Close in the tray menu, or Windows logging off, ends the app and never holds it up.
/// </summary>
internal sealed class AppShell : IDisposable
{
    /// <summary>What the person is told the first time the window is closed to the tray.</summary>
    internal const string ClosedToTrayNote = "Still here, by the clock or under ^. Sharing isn't affected. Right-click it to close.";

    private readonly ShellParts _parts;
    private IDisposable? _single;
    private IMainWindowHost? _window;
    private ITrayHost? _tray;
    private IDisposable? _watch;
    private bool _exiting;
    private bool _toldAboutTray;

    /// <summary>Makes the shell; nothing starts until <see cref="Start"/>.</summary>
    internal AppShell(ShellParts parts) => _parts = parts;

    /// <summary>True once the app is ending (closed from the tray, or Windows is logging off): closing the window then really closes it.</summary>
    internal bool IsExiting => _exiting;

    /// <summary>True when the program was started with the argument Windows' sign-in uses: only the tray icon, no window.</summary>
    internal static bool StartsInTray(IEnumerable<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Contains(StartWithWindows.TrayArgument, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Starts this copy. Returns false, having made nothing, when another copy is running (it is asked to show its window).</summary>
    internal bool Start(IEnumerable<string> args)
    {
        _single = _parts.AcquireSingleInstance(ShowWindow);
        if (_single is null) { return false; }
        _window = _parts.CreateWindow();
        _window.Closing += OnClosing;
        try { _parts.RefreshStartup(); }   // if they chose it, keep it pointing at this program
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* not now: the choice still works as it was */ }
        IMainWindowHost window = _window;
        _tray = _parts.CreateTray(new TrayActions(() => IsOpen(window), ShowWindow, ShowSettings, ShowAbout, CloseApp, ShowSwitchOn));
        _watch = _parts.WatchLook(() => _tray?.RefreshLook());
        if (!StartsInTray(args)) { _window.Show(); }   // started at sign-in: only the tray icon
        return true;
    }

    /// <summary>
    /// Whether the window is open in the sense the tray needs: it is asking the proxy itself, so the tray need not. A window that is hidden
    /// to the tray, or minimised, is not (a minimised window stops its own timer), so the tray keeps asking and its dot and tooltip stay true.
    /// </summary>
    internal static bool IsOpen(IMainWindowHost window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return window.IsVisible && !window.IsMinimised;
    }

    /// <summary>Windows is logging off or shutting down: never hold it up, so closing the window closes it.</summary>
    internal void OnSessionEnding() => _exiting = true;

    /// <summary>Shows the window, restored and in front.</summary>
    internal void ShowWindow()
    {
        if (_window is null) { return; }
        _window.Show();
        if (_window.IsMinimised) { _window.Restore(); }
        _window.Activate();
    }

    /// <summary>Says something in a notification next to the tray icon, if there is one yet.</summary>
    internal void Say(string text) => _tray?.Say(text);

    /// <summary>Removes the tray icon, stops watching Windows' settings and lets go of the one-copy lock.</summary>
    public void Dispose()
    {
        _watch?.Dispose();
        _tray?.Dispose();
        _single?.Dispose();
        if (_window is not null) { _window.Closing -= OnClosing; }
        (_watch, _tray, _single, _window) = (null, null, null, null);
    }

    private void OnClosing(CancelEventArgs closing)
    {
        if (_exiting || _window is null) { return; }
        closing.Cancel = true;
        _window.Hide();
        if (_toldAboutTray) { return; }
        _toldAboutTray = true;
        _tray?.Say(ClosedToTrayNote);
    }

    private void ShowSettings()
    {
        ShowWindow();
        _window?.OpenSettings();
    }

    private void ShowAbout()
    {
        ShowWindow();
        _window?.ShowAbout();
    }

    private void ShowSwitchOn()
    {
        ShowWindow();   // Windows' permission question and the progress window belong over the window, not over nothing
        _window?.SwitchOn();
    }

    /// <summary>
    /// Passes the person on to another copy of the app and ends this one. The one-copy lock is let go first, since the other copy would otherwise
    /// find it held, ask this copy to show itself and end; if the other copy cannot be started the lock is taken again and this copy carries on.
    /// </summary>
    /// <param name="startOther">Starts the other copy; true when it started.</param>
    /// <returns>True when the other copy started and this one is ending.</returns>
    internal bool HandOver(Func<bool> startOther)
    {
        ArgumentNullException.ThrowIfNull(startOther);
        _single?.Dispose();
        _single = null;
        if (!startOther())
        {
            _single = _parts.AcquireSingleInstance(ShowWindow);
            return false;
        }
        CloseApp();
        return true;
    }

    private void CloseApp()
    {
        _exiting = true;
        _parts.Shutdown();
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
    public void ShowAbout() => _window.ShowAbout();

    /// <inheritdoc />
    public void OpenSettings() => _ = _window.OpenSettingsAsync();

    /// <inheritdoc />
    public void SwitchOn() => _ = _window.SwitchOnFromTrayAsync();
}

/// <summary>
/// Tells the app when Windows' theme, high contrast or scaling may have changed while it runs, so the tray icons are drawn again.
/// It calls back at once and once more a second later: the system's colours settle a moment after the message that says they
/// changed.
/// </summary>
internal sealed class LookWatcher : IDisposable
{
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(1);

    private readonly Dispatcher _dispatcher;
    private readonly Action _changed;
    private readonly DispatcherTimer _again;
    private readonly UserPreferenceChangedEventHandler _preference;
    private readonly EventHandler _display;
    private readonly System.ComponentModel.PropertyChangedEventHandler _parameter;
    private bool _disposed;

    /// <summary>Starts listening; <paramref name="changed"/> is called on <paramref name="dispatcher"/>'s thread.</summary>
    internal LookWatcher(Dispatcher dispatcher, Action changed)
    {
        (_dispatcher, _changed) = (dispatcher, changed);
        _again = new DispatcherTimer(Settling, DispatcherPriority.Normal, (_, _) => Settled(), dispatcher) { IsEnabled = false };
        _preference = (_, _) => Raise();
        _display = (_, _) => Raise();
        _parameter = (_, e) => { if (e.PropertyName == nameof(SystemParameters.HighContrast)) { Raise(); } };
        SystemEvents.UserPreferenceChanged += _preference;
        SystemEvents.DisplaySettingsChanged += _display;
        SystemParameters.StaticPropertyChanged += _parameter;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        SystemEvents.UserPreferenceChanged -= _preference;
        SystemEvents.DisplaySettingsChanged -= _display;
        SystemParameters.StaticPropertyChanged -= _parameter;
        _again.Stop();
    }

    private void Raise()
    {
        if (_disposed) { return; }
        _ = _dispatcher.InvokeAsync(() =>
        {
            if (_disposed) { return; }
            _changed();
            _again.Stop();
            _again.Start();
        });
    }

    private void Settled()
    {
        _again.Stop();
        if (!_disposed) { _changed(); }
    }
}
