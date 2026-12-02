// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper: the family's Snowflake proxy app (issue #126). It lives in the tray: closing the window hides it, a
/// click on the tray icon shows it, and Close in the tray menu ends the app (the proxy is its own Windows service and
/// carries on as it was). Only one copy runs at a time.
/// </summary>
public partial class App : Application, IDisposable
{
    private Mutex? _single;
    private MainWindow? _window;
    private TrayHost? _tray;
    private bool _exiting;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _single = new Mutex(initiallyOwned: true, @"Local\SGCLabs.PuddleJumper", out bool first);
        if (!first)
        {
            Shutdown();   // another copy is running: its tray icon is the one
            return;
        }
        _window = new MainWindow();
        _window.Closing += (_, closing) =>
        {
            if (_exiting) { return; }
            closing.Cancel = true;
            _window.Hide();
        };
        _tray = new TrayHost(ShowWindow, CloseApp);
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
