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

    /// <summary>Raised just before the menu opens, so what it shows can be brought up to date (and nothing is read while it is shut).</summary>
    event Action? MenuOpening;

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
/// <param name="SwitchOn">Shows the main window and switches sharing on through it (Windows asks for permission there, with its progress window).</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit, Action? SwitchOn = null);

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
/// <param name="CanStartWithWindows">Whether this copy is the installed one (<see cref="SignInEntry.Owns"/>, #68), so the choice can be offered at all (null: it can).</param>
/// <param name="Now">The clock the tray's readings are stamped with (null: the real one); a test sets it to see what happens minutes after the tray started.</param>
/// <param name="Probe">Asks Windows whether sharing's service is there, and stopped or not (null: never asked); the tray asks only while nothing answers, at most every <see cref="ProbeEvery"/>, and once Windows has said it is there, not again until a reading has come and gone.</param>
internal sealed record TrayParts(
    ITrayIcon Icon,
    ITrayTimer Timer,
    Func<CancellationToken, Task<SnowflakeReading?>> Read,
    Func<ControlAction, CancellationToken, Task<ControlResult>> Control,
    Func<TrayLook> Look,
    Func<SummaryLevel, TrayLook, System.Drawing.Icon> MakeIcon,
    Func<bool> StartsWithWindows,
    Action<bool> SetStartsWithWindows,
    TimeSpan Settle,
    Func<bool>? CanStartWithWindows = null,
    Func<DateTimeOffset>? Now = null,
    Func<CancellationToken, Task<ControlResult>>? Probe = null)
{
    /// <summary>How often, at most, the tray asks Windows whether sharing is set up while nothing answers: the pace the window asks at (sgc-labs/Chappaai#282).</summary>
    internal static readonly TimeSpan ProbeEvery = TimeSpan.FromSeconds(30);

    /// <summary>How often the tray asks the proxy while the window is closed.</summary>
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    /// <summary>The real parts: the tray library's icon, a dispatcher timer, the proxy's status page and service, Windows' look, the Run key.</summary>
    /// <param name="startup">The sign-in entry.</param>
    /// <param name="exePath">The program this copy runs as.</param>
    /// <param name="ownsSignIn">Whether this copy is the installed one (<see cref="SignInEntry.Owns"/>): any other copy does not offer the sign-in choice (#68).</param>
    internal static TrayParts Real(StartWithWindows startup, string exePath, bool ownsSignIn) => new(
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
        TimeSpan.FromMilliseconds(1500),   // the service takes a moment to change what its page says
        () => ownsSignIn,   // only the installed copy: another may be deleted afterwards, leaving the entry starting nothing (#68)
        null,
        cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel));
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
    private readonly IDisposable _following;
    private Action<TrayCommand> _choose = _ => { };

    /// <summary>Wires the icon's click and the menu about to open, and has the menu follow Windows' light, dark and high contrast looks while the app runs (sgc-labs/Chappaai#309).</summary>
    internal ShellTrayIcon()
    {
        _icon.TrayLeftMouseUp += (_, _) => Clicked?.Invoke();
        _icon.PreviewTrayContextMenuOpen += (_, _) =>
        {
            // A right-click again means the menu that was open is gone. If its "closed" was never told to us (IsOpen left true), the entries that waited for it go in now, before this
            // menu opens, so a stale "open" can never keep the first entries for good.
            if (_waiting is { } entries) { Apply(entries, force: true); }
            MenuOpening?.Invoke();
        };
        // Told after the application's own follower (it was started first, and each is queued in turn) has put the new set in.
        _following = BrandTheme.FollowWhile(null, RefreshLook);
        _lookedAt = LookNow(BrandTheme.Current);
        _settle = new DispatcherTimer(SettleAfter,DispatcherPriority.Normal, (_, _) => RestyleIfMoved(BrandTheme.Current), Dispatcher.CurrentDispatcher) { IsEnabled = false };
    }

    /// <summary>What the menu's colours come from: the set Windows asks for, the colours of Windows it takes in high contrast, and the token dictionary the application holds (a new one each time it reloads the set).</summary>
    private readonly record struct Look(BrandMode Mode, WindowsColours Colours, ResourceDictionary? Tokens);

    private static Look LookNow(BrandMode mode) => new(mode, BrandTheme.Sample(), BrandTheme.TokenSetIn(Application.Current?.Resources));

    /// <summary>How long after a report the look is checked once more: a little after the application's own follower looks again (one second, to let the system's colours settle), which is when it may reload its set.</summary>
    internal static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(1500);

    private Look _lookedAt;
    private readonly DispatcherTimer _settle;

    /// <summary>How many times the menu's styles were put on again (a test counts them).</summary>
    internal int Restyles { get; private set; }

    /// <summary>
    /// Makes the menu we hold look its colours up again (sgc-labs/Chappaai#309). A menu lives in a popup of its own, outside every window, so the application's swap of the colour set (which
    /// tells each open window) never reaches it, and it kept the colours of the set it was first opened in. Neither a change to its resources nor an invalidation reaches the
    /// brushes its template names, so its styles are put on again: that makes each template, and the brushes in it, anew from the set that is in. The menu stays the same
    /// one, so it is never swapped under the person. It is done only when the set or the colours it takes moved since it was last done (sgc-labs/Chappaai#325): Windows reports many settings
    /// that change neither, and every restyle makes the open menu's templates anew, which can make it flicker. "Moved" includes the application's token dictionary being replaced: the
    /// application reloads it on its own schedule (a late colour update included), and what the menu was last drawn from is then not what the application holds. So after each report it
    /// is looked at once more when the application has settled, whether or not the follower tells it again.
    /// </summary>
    /// <param name="mode">The set Windows asks for now.</param>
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

    /// <inheritdoc />
    public event Action? MenuOpening;

    /// <summary>What a screen reader says after an entry's name: one plain sentence on what choosing it does.</summary>
    internal static string HelpFor(TrayCommand command) => command switch
    {
        TrayCommand.Open => "Shows the Puddle Jumper window.",
        TrayCommand.Start => "Turns sharing on.",
        TrayCommand.Pause => PauseNotes.PauseHelp,
        TrayCommand.Continue => PauseNotes.ContinueHelp,
        TrayCommand.SwitchOn => "Switches sharing on again. Windows asks your permission first.",
        TrayCommand.Settings => "Shows Puddle Jumper's settings.",
        TrayCommand.About => "Shows the version, the licence and the source.",
        TrayCommand.StartWithWindows => "When ticked, Puddle Jumper starts in the tray when you sign in to Windows.",
        _ => "Closes Puddle Jumper. Sharing carries on as it was.",
    };

    /// <summary>The size of the tray menu's text at Windows' default Text size, in points: WPF's own default for a menu.</summary>
    internal const double MenuTextSize = 12;

    /// <summary>True for the one choice that is on or off, which a screen reader must hear as a tick box, not a plain entry.</summary>
    internal static bool IsSwitch(TrayCommand command) => command == TrayCommand.StartWithWindows;

    /// <summary>The menu now set, or null.</summary>
    internal ContextMenu? Menu => _icon.ContextMenu;

    /// <summary>The tray library's icon, for the tests to raise its events on.</summary>
    internal TaskbarIcon Taskbar => _icon;

    /// <summary>
    /// The words held for the tooltip until the icon is in the tray. Windows builds the name a screen reader says for a tray button from the tooltip the icon was added with and the
    /// current one ("Puddle Jumper - Checking. Puddle Jumper - Sharing, with a warning"), so the icon is added with none and given its tooltip straight after: the name is then
    /// the current tooltip alone (seen with Windows' own accessibility tree, in a trial with a bare icon). A tooltip set before the icon is added waits here.
    /// </summary>
    private string _tip = string.Empty;

    private bool _added;

    /// <summary>The tooltip as the tray library holds it now: empty until the icon is in the tray, then the words last set.</summary>
    internal string AppliedToolTip => _icon.ToolTipText ?? string.Empty;

    /// <summary>What puts the icon in the tray: the library's own add. A test swaps it, so the order of the add and the tooltip is tried without an icon in the person's real tray.</summary>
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
    public void SetIcon(System.Drawing.Icon icon) => _icon.Icon = icon;

    /// <inheritdoc />
    public void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(choose);
        _choose = choose;
        Apply(items, force: false);
    }

    /// <summary>Puts <paramref name="items"/> in the menu: in place when only a tick changed, as a new menu when the entries did, and, unless <paramref name="force"/>, not at all while the held menu is open.</summary>
    private void Apply(IReadOnlyList<TrayMenuItem> items, bool force)
    {
        if (_icon.ContextMenu is { } shown)
        {
            if (SameEntries(shown, items))
            {
                // Only a tick changed: it is updated where it stands, so a menu that is open (or about to open) is never swapped.
                _waiting = null;   // the entries are what is shown again: nothing is left to put in when it closes
                MenuItem[] entries = [.. shown.Items.OfType<MenuItem>()];
                for (int i = 0; i < items.Count; i++) { entries[i].IsChecked = items[i].Checked; }
                return;
            }
            if (shown.IsOpen && !force)
            {
                // The entries changed while the person has the menu open (the first reading, a second or so after the app starts, changes them from "checking" to what the state offers).
                // Swapping the menu then took it from under them: it is kept as it is, and the newest entries are put in when it closes (sgc-labs/Chappaai#312).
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
            if (item.Command == TrayCommand.StartWithWindows) { _ = menu.Items.Add(NewSeparator()); }   // the choices about the window and sharing, then the one about Windows, then Close
            // A tick box must be one for a screen reader too: IsCheckable is what makes WPF report it as a switch with a state.
            MenuItem entry = new() { Header = item.Text, IsCheckable = IsSwitch(item.Command), IsChecked = item.Checked, Tag = item.Command };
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
    public void Notify(string title, string text) => _icon.ShowNotification(title, text, NotificationIcon.Info);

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
