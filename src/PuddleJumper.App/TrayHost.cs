// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Midway.Core;

namespace PuddleJumper.App;

/// <summary>
/// The tray icon (issue #170): the health dot and tooltip follow the proxy through the same <see cref="ProxyStatus"/> as the
/// window, a click opens the window, and a short menu offers only what works now. It asks the proxy every 30 seconds while
/// the window is closed (while it is open the window's own, faster, asking feeds the same status). What a menu choice came to
/// is said in a notification, since the window may be hidden.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private readonly TaskbarIcon _icon = new();
    private readonly DispatcherTimer _timer = new() { Interval = Every };
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<SummaryLevel, System.Drawing.Icon> _icons = [];
    private readonly ProxyStatus _status;
    private readonly Func<bool> _windowOpen;
    private readonly Action _open;
    private readonly Action _exit;
    private readonly Action _about;
    private readonly StartWithWindows _startup;
    private readonly string _exePath;
    private ProxyView? _view;
    private string _tooltip = string.Empty;
    private string _menuKey = string.Empty;
    private SummaryLevel? _level;
    private bool _asking;
    private bool _acting;
    private bool _disposed;

    /// <summary>Creates the icon and starts asking the proxy.</summary>
    /// <param name="status">What is known about the proxy; shared with the window.</param>
    /// <param name="windowOpen">Whether the window is open (then it asks, not the tray).</param>
    /// <param name="open">Shows the main window.</param>
    /// <param name="exit">Closes Puddle Jumper.</param>
    /// <param name="about">Shows the About window.</param>
    /// <param name="startup">The person's choice to start with Windows.</param>
    /// <param name="exePath">The program Windows should start at sign-in.</param>
    internal TrayHost(ProxyStatus status, Func<bool> windowOpen, Action open, Action exit, Action about, StartWithWindows startup, string exePath)
    {
        (_status, _windowOpen, _open, _exit, _about, _startup, _exePath) = (status, windowOpen, open, exit, about, startup, exePath);
        _icon.TrayLeftMouseUp += (_, _) => _open();
        _status.Changed += Apply;
        Apply(_status.Show(null, DateTimeOffset.Now));
        _icon.ForceCreate(enablesEfficiencyMode: false);
        _timer.Tick += async (_, _) =>
        {
            if (!_windowOpen()) { await AskAsync(); }
        };
        _timer.Start();
        _ = AskAsync();
    }

    /// <summary>Says something in a notification next to the tray icon.</summary>
    internal void Say(string text)
    {
        if (_disposed || text.Length == 0) { return; }
        _icon.ShowNotification("Puddle Jumper", text, NotificationIcon.Info);
    }

    private void Apply(ProxyView view)
    {
        if (_disposed) { return; }
        try
        {
            _view = view;
            TrayModel model = TrayModel.Of(view.Summary, view.Action, StartsWithWindows());
            // Only what changed is touched: each icon update is a call to the shell, and a menu that is open must not be swapped under the person.
            if (model.Tooltip != _tooltip) { _icon.ToolTipText = _tooltip = model.Tooltip; }
            if (model.Level != _level)
            {
                if (!_icons.TryGetValue(model.Level, out System.Drawing.Icon? image)) { _icons[model.Level] = image = TrayIconImage.RenderIcon(model.Level); }
                _icon.Icon = image;
                _level = model.Level;
            }
            string key = string.Join('|', model.Menu.Select(m => m.Command + (m.Checked ? "+" : string.Empty)));
            if (key == _menuKey) { return; }
            _menuKey = key;
            ContextMenu menu = new();
            foreach (TrayMenuItem item in model.Menu)
            {
                MenuItem entry = new() { Header = item.Text, IsCheckable = false, IsChecked = item.Checked };
                TrayCommand command = item.Command;
                entry.Click += async (_, _) => await RunAsync(command);
                menu.Items.Add(entry);
            }
            _icon.ContextMenu = menu;
        }
        catch (Exception)
        {
            // the tray is a convenience: a failure drawing it must not end the app
        }
    }

    private bool StartsWithWindows()
    {
        try { return _startup.IsOn(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private void ToggleStartWithWindows()
    {
        bool turnOn = !StartsWithWindows();
        try
        {
            _startup.Set(turnOn, _exePath);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Say("Windows would not let Puddle Jumper change that.");
            return;
        }
        Say(turnOn ? "Puddle Jumper will start in the tray when you sign in to Windows." : "Puddle Jumper will not start by itself any more.");
        _menuKey = string.Empty;   // redraw the menu with its tick
        if (_view is { } view) { Apply(view); }
    }

    private async Task RunAsync(TrayCommand command)
    {
        if (_disposed) { return; }
        try
        {
            switch (command)
            {
                case TrayCommand.Open: _open(); return;
                case TrayCommand.Exit: _exit(); return;
                case TrayCommand.About: _about(); return;
                case TrayCommand.StartWithWindows: ToggleStartWithWindows(); return;
            }
            // A menu that was open while the proxy changed may offer what no longer fits: do nothing rather than the wrong thing.
            ControlAction offered = command switch { TrayCommand.Start => ControlAction.Start, TrayCommand.Pause => ControlAction.Pause, _ => ControlAction.Continue };
            if (_acting || _status.Current?.Action != offered) { return; }
            _acting = true;
            CancellationToken stop = _stop.Token;
            ControlResult result = command switch
            {
                TrayCommand.Start => await SnowflakeServiceControl.StartAsync(cancel: stop),
                TrayCommand.Pause => await SnowflakeServiceControl.PauseAsync(cancel: stop),
                _ => await SnowflakeServiceControl.ContinueAsync(cancel: stop),
            };
            if (command == TrayCommand.Start && result == ControlResult.Done) { _status.NoteStartAccepted(DateTimeOffset.Now); }
            if (command == TrayCommand.Start && result == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
            Say(SnowflakeServiceControl.Sentence(result));
            await Task.Delay(TimeSpan.FromMilliseconds(1500), stop);   // the service takes a moment to change what its page says
            await AskAsync();
        }
        catch (OperationCanceledException)
        {
            // Puddle Jumper is closing
        }
        catch (Exception)
        {
            Say(SnowflakeServiceControl.Sentence(ControlResult.Failed));
        }
        finally
        {
            _acting = false;
        }
    }

    private async Task AskAsync()
    {
        if (_asking || _disposed) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await SnowflakeProxy.ReadAsync(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            _ = _status.Observe(reading, DateTimeOffset.Now);   // raises Changed, which draws it
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>Removes the icon from the tray and stops asking.</summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _status.Changed -= Apply;
        _timer.Stop();
        _stop.Cancel();
        _icon.Dispose();
        foreach (System.Drawing.Icon icon in _icons.Values) { icon.Dispose(); }
        _stop.Dispose();
    }
}
