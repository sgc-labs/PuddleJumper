// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using WindowsColours = (System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color, System.Windows.Media.Color);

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

/// <summary>What the tray asks the app to do when the person picks a menu entry.</summary>
/// <param name="WindowOpen">Whether the main window is open; then the window asks the proxy, not the tray.</param>
/// <param name="Open">Shows the main window.</param>
/// <param name="Settings">Shows the main window, then the settings.</param>
/// <param name="About">Shows the main window, then the About window.</param>
/// <param name="Exit">Closes Puddle Jumper.</param>
/// <param name="SwitchOn">Shows the main window and switches sharing on there, where Windows asks for permission with its progress window.</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit, Action? SwitchOn = null);

/// <summary>What <see cref="TrayHost"/> reaches the outside through. <see cref="Real"/> is the real one; a test swaps each part.</summary>
/// <param name="Icon">The icon in the tray.</param>
/// <param name="Timer">The timer that asks the proxy while the window is closed.</param>
/// <param name="Read">Asks the proxy's status page.</param>
/// <param name="Control">Starts, pauses or continues the proxy's service.</param>
/// <param name="Look">What the icon has to be drawn for now.</param>
/// <param name="MakeIcon">Draws the icon for a level, or with no badge for none (still checking).</param>
/// <param name="Settle">How long to wait after a menu choice before asking the proxy what it did.</param>
/// <param name="Now">The clock the tray's readings are stamped with (null: the real one); a test sets it to see what happens minutes after the tray started.</param>
/// <param name="Probe">Asks Windows whether sharing's service is there, and stopped or not (null: never asked); the tray asks only while nothing answers, at most every <see cref="ProbeInterval"/>, and once Windows has said it is there and not up, not again until a reading has come and gone, a Start is accepted, the service is said to be up, or (for "stopped" said in the first minutes) those minutes are over.</param>
/// <param name="Program">Looks at sharing's program file (null: never looked at): asked when Windows says sharing is stopped or could not find the program, to say when the program is missing.</param>
internal sealed record TrayParts(
    ITrayIcon Icon,
    ITrayTimer Timer,
    Func<CancellationToken, Task<SnowflakeReading?>> Read,
    Func<ControlAction, CancellationToken, Task<ControlResult>> Control,
    Func<TrayLook> Look,
    Func<SummaryLevel?, TrayLook, System.Drawing.Icon> MakeIcon,
    TimeSpan Settle,
    Func<DateTimeOffset>? Now = null,
    Func<CancellationToken, Task<ControlResult>>? Probe = null,
    Func<CancellationToken, Task<SharingProgramState>>? Program = null)
{
    /// <summary>How often, at most, the tray asks Windows whether sharing is set up while nothing answers; the same pace as the window.</summary>
    internal static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);

    /// <summary>How often the tray asks the proxy while the window is closed.</summary>
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    /// <summary>The real parts: the tray library's icon, a dispatcher timer, the proxy's status page and service, Windows' look.</summary>
    internal static TrayParts Real() => new(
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
        TimeSpan.FromMilliseconds(1500),   // the service takes a moment to change what its page says
        null,
        cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel),
        SharingProgramReader.ReadAsync);
}

/// <summary>The tray as the app holds it: what it says, and its end (the family's <see cref="Sgc.Shell.IShellTray"/>).</summary>
internal interface ITrayHost : Sgc.Shell.IShellTray;

/// <summary>The tray library's icon, as <see cref="ITrayIcon"/>.</summary>
internal sealed class ShellTrayIcon : ITrayIcon
{
    private readonly TaskbarIcon _icon = new();
    private readonly IDisposable _following;
    private Action<TrayCommand> _choose = _ => { };

    /// <summary>Wires the click and menu events, and has the menu follow Windows' light, dark and high contrast looks.</summary>
    internal ShellTrayIcon()
    {
        _icon.TrayLeftMouseUp += (_, _) => Clicked?.Invoke();
        _icon.TrayBalloonTipClicked += (_, _) => Clicked?.Invoke();   // a notification says what there is to see in the window, so pressing it opens the window
        _icon.PreviewTrayContextMenuOpen += (_, _) =>
        {
            // A new right-click means the last menu is gone, even if its Closed event never came (IsOpen stuck true).
            // Put in any waiting entries now, before this menu opens, so a stale menu cannot keep the first entries for good.
            if (_waiting is { } entries) { Apply(entries, force: true); }
        };
        // Told after the application's own follower (it was started first, and each is queued in turn) has put the new set in.
        _following = BrandTheme.FollowWhile(null, RefreshLook);
        _lookedAt = LookNow(BrandTheme.Current);
        _settle = new DispatcherTimer(SettleAfter,DispatcherPriority.Normal, (_, _) => RestyleIfMoved(BrandTheme.Current), Dispatcher.CurrentDispatcher) { IsEnabled = false };
    }

    /// <summary>What the menu's colours come from: Windows' mode, its high contrast colours, and the app's token dictionary (replaced on each reload).</summary>
    private readonly record struct Look(BrandMode Mode, WindowsColours Colours, ResourceDictionary? Tokens);

    private static Look LookNow(BrandMode mode) => new(mode, BrandTheme.Sample(), BrandTheme.TokenSetIn(Application.Current?.Resources));

    /// <summary>When to check the look again after a report: just after the app's own follower rechecks (one second on) and may reload its set.</summary>
    internal static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(1500);

    private Look _lookedAt;
    private readonly DispatcherTimer _settle;

    /// <summary>How many times the menu's styles were put on again (a test counts them).</summary>
    internal int Restyles { get; private set; }

    /// <summary>
    /// Restyles the menu when Windows' mode or colours, or the app's token dictionary, changed. The menu lives in its own popup, so the app's colour swap never reaches it,
    /// and only reapplying its styles rebuilds the brushes its template uses. Unchanged reports are skipped, since a restyle can make an open menu flicker.
    /// It checks once more after <see cref="SettleAfter"/>, in case the app reloads its tokens late.
    /// </summary>
    internal void RefreshLook(BrandMode mode)
    {
        RestyleIfMoved(mode);
        _settle.Stop();
        _settle.Start();
    }

    private void RestyleIfMoved(BrandMode mode)
    {
        _settle.Stop();
        Look now = LookNow(mode);
        if (now == _lookedAt) { return; }
        _lookedAt = now;
        if (_icon.ContextMenu is not { } menu) { return; }
        Restyles++;
        Restyle(menu, MenuStyle);
        foreach (FrameworkElement entry in menu.Items.OfType<FrameworkElement>())
        {
            Restyle(entry, entry is Separator ? SeparatorStyle : ItemStyle);
        }
    }

    private const string MenuStyle = "Brand.Style.ContextMenu";
    private const string ItemStyle = "Brand.Style.MenuItem";
    private const string SeparatorStyle = "Brand.Style.MenuSeparator";

    private static void Restyle(FrameworkElement element, string key)
    {
        element.ClearValue(FrameworkElement.StyleProperty);
        element.SetResourceReference(FrameworkElement.StyleProperty, key);
    }

    /// <inheritdoc />
    public event Action? Clicked;

    /// <summary>What a screen reader says after an entry's name: one plain sentence on what choosing it does.</summary>
    internal static string HelpFor(TrayCommand command) => command switch
    {
        TrayCommand.Open => "Shows the Puddle Jumper window.",
        TrayCommand.Start => "Turns sharing on.",
        TrayCommand.Pause => PauseNotes.PauseHelp,
        TrayCommand.Continue => PauseNotes.ContinueHelp,
        TrayCommand.SwitchOn => "Starts sharing again. Windows asks for your permission first.",
        TrayCommand.Settings => "Shows Puddle Jumper's settings.",
        TrayCommand.About => "Shows the version, the licence and the source.",
        TrayCommand.PauseAndExit => "Pauses sharing, then closes Puddle Jumper. Sharing starts again when you press Start sharing in Puddle Jumper or this PC restarts.",
        _ => "Closes Puddle Jumper. Sharing carries on as it was.",
    };

    /// <summary>The size of the tray menu's text at Windows' default Text size, in points: WPF's own default for a menu.</summary>
    internal const double MenuTextSize = 12;

    /// <summary>The menu now set, or null.</summary>
    internal ContextMenu? Menu => _icon.ContextMenu;

    /// <summary>The tray library's icon, for the tests to raise its events on.</summary>
    internal TaskbarIcon Taskbar => _icon;

    /// <summary>
    /// The tooltip held until the icon is in the tray. Windows' screen-reader name for a tray button joins the tooltip given at add time with the current one,
    /// so the icon is added with no tooltip and given it straight after.
    /// </summary>
    private string _tip = string.Empty;

    private bool _added;

    /// <summary>The tooltip as the tray library holds it now: empty until the icon is in the tray, then the words last set.</summary>
    internal string AppliedToolTip => _icon.ToolTipText ?? string.Empty;

    /// <summary>Adds the icon to the tray. A test swaps it to check the order of add and tooltip without a real tray icon.</summary>
    internal Action<TaskbarIcon> AddToTray { get; set; } = icon => icon.ForceCreate(enablesEfficiencyMode: false);

    /// <inheritdoc />
    public void Show()
    {
        AddToTray(_icon);
        _added = true;
        _icon.ToolTipText = _tip;   // after the add, never in it
    }

    /// <inheritdoc />
    public void SetToolTip(string text)
    {
        _tip = text;
        if (_added) { _icon.ToolTipText = text; }
    }

    /// <inheritdoc />
    /// <remarks>Stores a copy: the library disposes its old icon when given a new one, and the caller sets the same icons again.</remarks>
    public void SetIcon(System.Drawing.Icon icon) => _icon.Icon = (System.Drawing.Icon)icon.Clone();

    /// <inheritdoc />
    public void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(choose);
        _choose = choose;
        Apply(items, force: false);
    }

    /// <summary>Puts <paramref name="items"/> in the menu: as a new menu when the entries changed, and, unless <paramref name="force"/>, not at all while the held menu is open.</summary>
    private void Apply(IReadOnlyList<TrayMenuItem> items, bool force)
    {
        if (_icon.ContextMenu is { } shown)
        {
            if (SameEntries(shown, items))
            {
                _waiting = null;   // the entries are what is shown again: nothing is left to put in when it closes
                return;
            }
            if (shown.IsOpen && !force)
            {
                // The entries changed while the menu is open. The first reading, soon after start, changes them from "checking" to what the state offers.
                // Swapping the menu would pull it from under the person, so keep it and put the newest entries in when it closes.
                _waiting = items;
                shown.Closed -= OnShownClosed;
                shown.Closed += OnShownClosed;
                return;
            }
        }
        if (_icon.ContextMenu is { } old) { old.Closed -= OnShownClosed; }
        _waiting = null;
        ContextMenu menu = new();
        BrandWindow.Prepare(menu);   // a menu with no application look (a test) wears the family's styles and colours of its own
        menu.SetResourceReference(FrameworkElement.StyleProperty, MenuStyle);   // the card surface, the family's radius and type
        AutomationProperties.SetName(menu, "Puddle Jumper");
        TextScale.SetFontSize(menu, MenuTextSize);   // the menu is its own popup, so it does not take the window's size: it follows Windows' Text size itself
        foreach (TrayMenuItem item in items)
        {
            if (item.Command == TrayCommand.Exit && menu.Items.Count > 0) { _ = menu.Items.Add(NewSeparator()); }   // the choices about the window and sharing, then Close
            MenuItem entry = new() { Header = item.Text, Tag = item.Command };
            entry.SetResourceReference(FrameworkElement.StyleProperty, ItemStyle);
            AutomationProperties.SetHelpText(entry, HelpFor(item.Command));
            TrayCommand command = item.Command;
            entry.Click += (_, _) => _choose(command);
            _ = menu.Items.Add(entry);
        }
        _icon.ContextMenu = menu;
    }

    /// <summary>The newest entries set while the menu was open, to be put in when it closes; null when there are none.</summary>
    private IReadOnlyList<TrayMenuItem>? _waiting;

    private void OnShownClosed(object? sender, RoutedEventArgs e)
    {
        if (sender is ContextMenu closed) { closed.Closed -= OnShownClosed; }
        if (_waiting is { } entries) { Apply(entries, force: false); }   // clears _waiting
    }

    private static Separator NewSeparator()
    {
        Separator line = new();
        line.SetResourceReference(FrameworkElement.StyleProperty, SeparatorStyle);
        return line;
    }

    private static bool SameEntries(ContextMenu menu, IReadOnlyList<TrayMenuItem> items) =>
        menu.Items.OfType<MenuItem>().Count() == items.Count
        && menu.Items.OfType<MenuItem>().Zip(items).All(p => p.First.Tag is TrayCommand c && c == p.Second.Command && Equals(p.First.Header, p.Second.Text));

    /// <inheritdoc />
    public void Notify(string title, string text) => _icon.ShowNotification(title, text, NotificationIcon.None);

    /// <inheritdoc />
    public void Dispose()
    {
        _following.Dispose();
        _settle.Stop();
        _icon.Dispose();
    }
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
