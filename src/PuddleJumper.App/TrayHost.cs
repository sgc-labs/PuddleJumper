// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using H.NotifyIcon;
using Midway.Core;

namespace PuddleJumper.App;

/// <summary>
/// The tray icon (issue #170): the health dot and tooltip follow the proxy, a click opens the window, and a short menu
/// offers only what works now. It asks the proxy every 30 seconds whether or not the window is open, so the dot is
/// right when the window is closed.
/// </summary>
internal sealed class TrayHost : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private readonly TaskbarIcon _icon = new();
    private readonly DispatcherTimer _timer = new() { Interval = Every };
    private readonly CancellationTokenSource _stop = new();
    private readonly Action _open;
    private readonly Action _exit;
    private bool _asking;
    private bool _acting;

    /// <summary>Creates the icon and starts asking the proxy.</summary>
    /// <param name="open">Shows the main window.</param>
    /// <param name="exit">Closes Puddle Jumper.</param>
    internal TrayHost(Action open, Action exit)
    {
        (_open, _exit) = (open, exit);
        _icon.TrayLeftMouseUp += (_, _) => _open();
        Apply(null);
        _icon.ForceCreate(enablesEfficiencyMode: false);
        _timer.Tick += async (_, _) => await AskAsync();
        _timer.Start();
        _ = AskAsync();
    }

    /// <summary>Shows a reading (null: no answer) on the icon, tooltip and menu.</summary>
    internal void Apply(SnowflakeReading? reading)
    {
        TrayModel model = TrayModel.Of(SnowflakeSummary.Of(reading), SnowflakeServiceControl.ActionFor(reading));
        _icon.ToolTipText = model.Tooltip;
        _icon.IconSource = TrayIconImage.Render(model.Level);
        ContextMenu menu = new();
        foreach (TrayMenuItem item in model.Menu)
        {
            MenuItem entry = new() { Header = item.Text };
            TrayCommand command = item.Command;
            entry.Click += async (_, _) => await RunAsync(command);
            menu.Items.Add(entry);
        }
        _icon.ContextMenu = menu;
    }

    private async Task RunAsync(TrayCommand command)
    {
        switch (command)
        {
            case TrayCommand.Open: _open(); return;
            case TrayCommand.Exit: _exit(); return;
        }
        if (_acting) { return; }
        _acting = true;
        try
        {
            _ = command switch
            {
                TrayCommand.Start => await SnowflakeServiceControl.StartAsync(cancel: _stop.Token),
                TrayCommand.Pause => await SnowflakeServiceControl.PauseAsync(cancel: _stop.Token),
                _ => await SnowflakeServiceControl.ContinueAsync(cancel: _stop.Token),
            };
            await Task.Delay(TimeSpan.FromMilliseconds(1500), _stop.Token);   // the service takes a moment to change what its page says
            await AskAsync();
        }
        catch (OperationCanceledException)
        {
            // Puddle Jumper is closing
        }
        finally
        {
            _acting = false;
        }
    }

    private async Task AskAsync()
    {
        if (_asking) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await SnowflakeProxy.ReadAsync(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            Apply(reading);
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>Removes the icon from the tray and stops asking.</summary>
    public void Dispose()
    {
        _timer.Stop();
        _stop.Cancel();
        _icon.Dispose();
        _stop.Dispose();
    }
}
