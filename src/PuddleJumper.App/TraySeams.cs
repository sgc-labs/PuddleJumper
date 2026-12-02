// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows.Controls;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Midway.Core;
using Midway.Shell;

namespace PuddleJumper.App;

/// <summary>The tray icon as <see cref="TrayHost"/> uses it, so the host can be tested without a real tray.</summary>
internal interface ITrayIcon : IDisposable
{
    /// <summary>Raised when the person clicks the icon.</summary>
    event Action? Clicked;

    /// <summary>Puts the icon in the tray.</summary>
    void Show();

    /// <summary>Sets the words shown when the pointer rests on the icon.</summary>
    void SetToolTip(string text);

    /// <summary>Sets the picture. The icon stays the caller's: it is not disposed here.</summary>
    void SetIcon(System.Drawing.Icon icon);

    /// <summary>Replaces the menu; <paramref name="choose"/> is called with the command of the entry the person picks.</summary>
    void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose);

    /// <summary>Says something in a notification next to the icon.</summary>
    void Notify(string title, string text);
}

/// <summary>A repeating timer that ticks on the UI thread.</summary>
internal interface ITrayTimer : IDisposable
{
    /// <summary>Raised at each interval while it runs.</summary>
    event Action? Tick;

    /// <summary>True from <see cref="Start"/> until <see cref="Stop"/>.</summary>
    bool IsEnabled { get; }

    /// <summary>Starts ticking.</summary>
    void Start();

    /// <summary>Stops ticking.</summary>
    void Stop();
}

/// <summary>What the tray does for the app when the person picks something.</summary>
/// <param name="WindowOpen">Whether the main window is open (then it asks the proxy, not the tray).</param>
/// <param name="Open">Shows the main window.</param>
/// <param name="Settings">Shows the main window and then the settings.</param>
/// <param name="About">Shows the main window and then the About window.</param>
/// <param name="Exit">Closes Puddle Jumper.</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit);

/// <summary>What <see cref="TrayHost"/> reaches the outside through. <see cref="Real"/> is the real one; a test swaps each part.</summary>
/// <param name="Icon">The icon in the tray.</param>
/// <param name="Timer">The timer that asks the proxy while the window is closed.</param>
/// <param name="Read">Asks the proxy's status page.</param>
/// <param name="Control">Starts, pauses or continues the proxy's service.</param>
/// <param name="Look">What the icon has to be drawn for now.</param>
/// <param name="MakeIcon">Draws the icon for a level.</param>
/// <param name="StartsWithWindows">Whether Puddle Jumper starts when the person signs in.</param>
/// <param name="SetStartsWithWindows">Turns that on or off.</param>
/// <param name="Settle">How long to wait after a menu choice before asking the proxy what it did.</param>
internal sealed record TrayParts(
    ITrayIcon Icon,
    ITrayTimer Timer,
    Func<CancellationToken, Task<SnowflakeReading?>> Read,
    Func<ControlAction, CancellationToken, Task<ControlResult>> Control,
    Func<TrayLook> Look,
    Func<SummaryLevel, TrayLook, System.Drawing.Icon> MakeIcon,
    Func<bool> StartsWithWindows,
    Action<bool> SetStartsWithWindows,
    TimeSpan Settle)
{
    /// <summary>How often the tray asks the proxy while the window is closed.</summary>
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    /// <summary>The real parts: the tray library's icon, a dispatcher timer, the proxy's status page and service, Windows' look, the Run key.</summary>
    internal static TrayParts Real(StartWithWindows startup, string exePath) => new(
        new ShellTrayIcon(),
        new DispatcherTrayTimer(PollEvery),
        SnowflakeProxy.ReadAsync,
        (action, cancel) => action switch
        {
            ControlAction.Start => SnowflakeServiceControl.StartAsync(cancel: cancel),
            ControlAction.Pause => SnowflakeServiceControl.PauseAsync(cancel: cancel),
            _ => SnowflakeServiceControl.ContinueAsync(cancel: cancel),
        },
        TrayLook.Current,
        TrayIconImage.RenderIcon,
        startup.IsOn,
        on => startup.Set(on, exePath),
        TimeSpan.FromMilliseconds(1500));   // the service takes a moment to change what its page says
}

/// <summary>The tray as the app holds it: what it says, and its end.</summary>
internal interface ITrayHost : IDisposable
{
    /// <summary>Says something in a notification next to the tray icon.</summary>
    void Say(string text);

    /// <summary>Draws the icons again if what they are drawn for changed (high contrast, the taskbar's theme, the scaling).</summary>
    void RefreshLook();
}

/// <summary>The tray library's icon, as <see cref="ITrayIcon"/>.</summary>
internal sealed class ShellTrayIcon : ITrayIcon
{
    private readonly TaskbarIcon _icon = new();

    /// <summary>Wires the icon's click.</summary>
    internal ShellTrayIcon() => _icon.TrayLeftMouseUp += (_, _) => Clicked?.Invoke();

    /// <inheritdoc />
    public event Action? Clicked;

    /// <summary>The menu now set, or null.</summary>
    internal ContextMenu? Menu => _icon.ContextMenu;

    /// <inheritdoc />
    public void Show() => _icon.ForceCreate(enablesEfficiencyMode: false);

    /// <inheritdoc />
    public void SetToolTip(string text) => _icon.ToolTipText = text;

    /// <inheritdoc />
    public void SetIcon(System.Drawing.Icon icon) => _icon.Icon = icon;

    /// <inheritdoc />
    public void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(choose);
        ContextMenu menu = new();
        foreach (TrayMenuItem item in items)
        {
            MenuItem entry = new() { Header = item.Text, IsCheckable = false, IsChecked = item.Checked };
            TrayCommand command = item.Command;
            entry.Click += (_, _) => choose(command);
            _ = menu.Items.Add(entry);
        }
        _icon.ContextMenu = menu;
    }

    /// <inheritdoc />
    public void Notify(string title, string text) => _icon.ShowNotification(title, text, NotificationIcon.Info);

    /// <inheritdoc />
    public void Dispose() => _icon.Dispose();
}

/// <summary>A <see cref="DispatcherTimer"/>, as <see cref="ITrayTimer"/>.</summary>
internal sealed class DispatcherTrayTimer : ITrayTimer
{
    private readonly DispatcherTimer _timer;

    /// <summary>Makes a timer that ticks every <paramref name="every"/> once started.</summary>
    internal DispatcherTrayTimer(TimeSpan every)
    {
        _timer = new DispatcherTimer { Interval = every };
        _timer.Tick += (_, _) => Tick?.Invoke();
    }

    /// <inheritdoc />
    public event Action? Tick;

    /// <inheritdoc />
    public bool IsEnabled => _timer.IsEnabled;

    /// <inheritdoc />
    public void Start() => _timer.Start();

    /// <inheritdoc />
    public void Stop() => _timer.Stop();

    /// <inheritdoc />
    public void Dispose() => _timer.Stop();
}
