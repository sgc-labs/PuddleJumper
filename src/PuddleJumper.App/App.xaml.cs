// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Midway.Core;
using Midway.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper: the family's Snowflake proxy app (issue #126). It lives in the tray: closing the window hides it, a
/// click on the tray icon shows it, and Close in the tray menu ends the app (the proxy is its own Windows service and
/// carries on as it was). Only one copy runs at a time: starting a second shows the first one's window.
/// </summary>
public partial class App : Application, IDisposable
{
    private readonly ProxyStatus _proxy = new();
    private SingleInstance? _single;
    private MainWindow? _window;
    private TrayHost? _tray;
    private bool _exiting;
    private bool _toldAboutTray;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = SingleInstance.TryAcquire("SGCLabs.PuddleJumper", () => Dispatcher.BeginInvoke(ShowWindow));   // a second copy wakes this one's window
        if (_single is null)
        {
            Shutdown();   // another copy is running: its tray icon is the one
            return;
        }
        SessionEnding += (_, _) => _exiting = true;   // Windows is logging off or shutting down: never hold it up
        _window = new MainWindow(_proxy);
        _window.Closing += (_, closing) =>
        {
            if (_exiting) { return; }
            closing.Cancel = true;
            _window.Hide();
            if (!_toldAboutTray)
            {
                _toldAboutTray = true;
                _tray?.Say("Puddle Jumper is still here in the tray. Close it from the tray menu. The proxy carries on by itself.");
            }
        };
        _tray = new TrayHost(_proxy, () => _window.IsVisible, ShowWindow, CloseApp);
        _window.Show();
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        Dispose();
        base.OnExit(e);
    }

    /// <summary>Removes the tray icon and lets go of the one-copy lock.</summary>
    public void Dispose()
    {
        _tray?.Dispose();
        _single?.Dispose();
        (_tray, _single) = (null, null);
        GC.SuppressFinalize(this);
    }

    private void ShowWindow()
    {
        if (_window is null) { return; }
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) { _window.WindowState = WindowState.Normal; }
        _ = _window.Activate();
    }

    private void CloseApp()
    {
        _exiting = true;
        Shutdown();
    }
}
