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

    /// <summary>Raised when the icon has been missing for some time (<see cref="TrayIconKeeper.Missing"/>).</summary>
    event Action? Missing;

    /// <summary>Whether the icon is in the tray.</summary>
    bool IsThere { get; }

    /// <summary>Puts the icon in the tray, or keeps trying while Windows does not take it.</summary>
    void Show();

    /// <summary>Sets the words shown when the pointer rests on the icon.</summary>
    void SetToolTip(string text);

    /// <summary>Sets the state and today's numbers, for the menu's first line and the card that shows while the pointer rests on the icon.</summary>
    /// <param name="words">The state in the main window's words.</param>
    /// <param name="level">Its level, or null while still checking.</param>
    /// <param name="today">Today's numbers, or null for none.</param>
    /// <param name="title">The line over them.</param>
    void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today");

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
/// <param name="PutRight">Shows the main window and starts sharing there where something has to be put right first, since Windows asks for permission.</param>
/// <param name="Connections">Shows the main window, then the Connections window.</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit, Action? PutRight = null, Action? Connections = null);

/// <summary>What <see cref="TrayHost"/> reaches the outside through. <see cref="Real"/> is the real one; a test swaps each part.</summary>
/// <param name="Icon">The icon in the tray.</param>
/// <param name="Timer">The timer that asks the proxy while the window is closed.</param>
/// <param name="Read">Asks the proxy's status page.</param>
/// <param name="Control">Starts or stops sharing.</param>
/// <param name="Look">What the icon has to be drawn for now.</param>
/// <param name="MakeIcon">Draws the icon for a level, or with no badge for none (still checking).</param>
/// <param name="Settle">How long to wait after a menu choice before asking the proxy what it did.</param>
/// <param name="Now">The clock the tray's readings are stamped with (null: the real one); a test sets it to see what happens minutes after the tray started.</param>
/// <param name="Probe">Asks Windows whether sharing's service is there, and stopped or not (null: never asked); the tray asks only while nothing answers, at most every <see cref="ProbeInterval"/>, and once Windows has said it is there and not up, not again until a reading has come and gone, a Start is accepted, the service is said to be up, or (for "stopped" said in the first minutes) those minutes are over.</param>
/// <param name="Program">Looks at sharing's program file (null: never looked at): asked when Windows says sharing is stopped or could not find the program, to say when the program is missing.</param>
/// <param name="Details">What more there is to know about the service in the state <paramref name="Probe"/> found (null: nothing).</param>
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
    Func<CancellationToken, Task<SharingProgramState>>? Program = null,
    Func<ControlResult, CancellationToken, Task<ServiceDetails>>? Details = null)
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
        SnowflakeServiceControl.SwitchAsync,
        TrayLook.Current,
        TrayIconImage.RenderIcon,
        TimeSpan.FromMilliseconds(1500),   // the service takes a moment to change what its page says
        null,
        cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel),
        SharingProgramReader.ReadAsync,
        SnowflakeServiceControl.DetailsAsync);
}

/// <summary>The tray as the app holds it: what it says, and its end (the family's <see cref="Sgc.Shell.IShellTray"/>).</summary>
internal interface ITrayHost : Sgc.Shell.IShellTray;

/// <summary>The tray library's icon, as <see cref="ITrayIcon"/>.</summary>
internal sealed class ShellTrayIcon : ITrayIcon
{
    private readonly TaskbarIcon _icon = new();
    private readonly IDisposable _following;
    private readonly TrayKeys _keys;
    private readonly TrayIconKeeper _keeper;
    private readonly ToolTip _card;
    private Action<TrayCommand> _choose = _ => { };

    /// <summary>Wires the click and menu events, and has the menu follow Windows' light, dark and high contrast looks.</summary>
    internal ShellTrayIcon()
    {
        _keeper = new TrayIconKeeper(Add, () => InTray(_icon), e => Log("no tray icon yet: " + e.Message));
        _icon.TrayIcon.MessageWindow.TaskbarCreated += (_, _) => PutAgain();   // the library has added it with its tooltip, or failed and said nothing
        // Windows 10 tells of the keys on the icon with messages of their own, Windows 11 with the mouse's: one press acts once
        _keys = new TrayKeys(() => Clicked?.Invoke(), () => _icon.TrayIcon.Id, _icon.ShowContextMenu, () => _icon.ContextMenu);
        _icon.TrayLeftMouseUp += (_, _) => _keys.Click();
        _icon.TrayKeyboardKeySelect += (_, _) => _keys.Select();
        _icon.TrayKeyboardContextMenu += (_, _) => _keys.Menu();
        _icon.TrayBalloonTipClicked += (_, _) => Clicked?.Invoke();   // a notification says what there is to see in the window, so pressing it opens the window
        _icon.PreviewTrayContextMenuOpen += (_, e) =>
        {
            if (!_keys.MenuOpens()) { e.Handled = true; return; }   // the same press again
            _card!.IsOpen = false;
            // A new right-click means the last menu is gone, even if its Closed event never came (IsOpen stuck true).
            // Put in any waiting entries now, before this menu opens, so a stale menu cannot keep the first entries for good.
            if (_waiting is { } entries) { Apply(entries, force: true); }
        };
        _card = NewCard();
        _icon.PreviewTrayToolTipOpen += (_, _) => _card.Content = CardNow();   // made as it opens, so it has the words, the numbers and the colours of that moment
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
        if (menu.Items.OfType<TrayState>().FirstOrDefault() is { } row) { menu.Items[menu.Items.IndexOf(row)] = StateRow(); }   // its look is its own: a new row has the new colours
        foreach (FrameworkElement entry in menu.Items.OfType<FrameworkElement>())
        {
            if (entry is not TrayState) { Restyle(entry, entry is Separator ? SeparatorStyle : ItemStyle); }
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
        TrayCommand.Start => SwitchNotes.StartHelp,
        TrayCommand.Stop => SwitchNotes.StopHelp,
        TrayCommand.PutRight => SwitchNotes.PutRightHelp,
        TrayCommand.Connections => "Shows the connections and the data.",
        TrayCommand.Settings => "Shows Puddle Jumper's settings.",
        TrayCommand.About => "Shows the version, the licence and the source.",
        _ => "Closes Puddle Jumper. Sharing carries on as it was.",
    };

    /// <summary>The letter that chooses an entry while the menu is open: each once in a menu.</summary>
    private static char LetterOf(TrayCommand command) => command switch
    {
        TrayCommand.Open => 'O',
        TrayCommand.Start or TrayCommand.Stop or TrayCommand.PutRight => 'S',
        TrayCommand.Connections => 'n',
        TrayCommand.Settings => 'e',
        TrayCommand.About => 'A',
        _ => 'C',
    };

    /// <summary>The entry's words with its letter marked (WPF's own underscore), or as they are when they do not have it.</summary>
    internal static string Lettered(TrayMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        int at = item.Text.IndexOf(LetterOf(item.Command), StringComparison.Ordinal);
        return at < 0 ? item.Text : item.Text.Insert(at, "_");
    }

    /// <summary>The menu now set, or null.</summary>
    internal ContextMenu? Menu => _icon.ContextMenu;

    /// <summary>The tray library's icon, for the tests to raise its events on.</summary>
    internal TaskbarIcon Taskbar => _icon;

    /// <summary>
    /// The tooltip held until the icon is in the tray. Windows' screen-reader name for a tray button joins the tooltip given at add time with the current one,
    /// so the icon is added with no tooltip and given it straight after.
    /// </summary>
    private string _tip = string.Empty;

    /// <summary>The tooltip as the tray library holds it now: empty until the icon is in the tray, then the words last set.</summary>
    internal string AppliedToolTip => _icon.ToolTipText ?? string.Empty;

    private (string Words, SummaryLevel? Level, IReadOnlyList<TrayNumber>? Today, string Title) _state = (string.Empty, null, null, string.Empty);

    /// <inheritdoc />
    public void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today")
    {
        _state = (words, level, today, title);
        if (_icon.ContextMenu?.Items.OfType<TrayState>().FirstOrDefault() is { } row) { Say(row); }   // in the menu that is there, open or not: only words change
        if (_card.IsOpen) { _card.Content = CardNow(); }
    }

    private void Say(TrayState row) => (row.Words, row.Checking, row.Level) = (_state.Words, _state.Level is null, _state.Level ?? SummaryLevel.Paused);

    private TrayState StateRow()
    {
        TrayState row = new();
        Say(row);
        return row;
    }

    /// <summary>The card as it stands now.</summary>
    internal TrayCard CardNow() => new()
    {
        AppName = MainWindow.AppName,
        State = _state.Words,
        Checking = _state.Level is null,
        Level = _state.Level ?? SummaryLevel.Paused,
        FiguresTitle = _state.Title,
        Figures = _state.Today is { } today ? [.. today.Select(n => new TrayFigure(n.Label, n.Value))] : null,
    };

    /// <summary>What Windows shows in the place of its own note while the pointer rests on the icon: the card alone, whose edge and colours are its own.</summary>
    private static ToolTip NewCard() => new()
    {
        Style = null,
        OverridesDefaultStyle = true,
        HasDropShadow = false,
        Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
    };

    /// <summary>Adds the icon to the tray. A test swaps it to check the order of add and tooltip without a real tray icon.</summary>
    internal Action<TaskbarIcon> AddToTray { get; set; } = icon => icon.ForceCreate(enablesEfficiencyMode: false);

    /// <summary>Whether the icon is in the tray. A test swaps it with <see cref="AddToTray"/>.</summary>
    internal Func<TaskbarIcon, bool> InTray { get; set; } = icon => icon.IsCreated;

    /// <summary>What puts the icon in the tray and keeps it there.</summary>
    internal TrayIconKeeper Keeper => _keeper;

    /// <summary>The app's log. A test reads what is written.</summary>
    internal Action<string> Log { get; set; } = EarlierBetaLeftovers.TraceLine;

    /// <inheritdoc />
    public event Action? Missing
    {
        add => _keeper.Missing += value;
        remove => _keeper.Missing -= value;
    }

    /// <inheritdoc />
    public bool IsThere => _keeper.IsThere;

    /// <inheritdoc />
    public void Show()
    {
        if (!_icon.TrayIcon.MessageWindow.IsCreated) { _icon.TrayIcon.MessageWindow.Create(); }   // it hears of a new taskbar, also before the first add
        _icon.TrayIcon.UseStandardTooltip = false;   // the card is shown instead; the words stay the icon's name
        _keeper.Put();
    }

    private void Add()
    {
        _ = _icon.TrayIcon.TryRemove();         // the library would do nothing for an icon it added to a taskbar that is gone
        _icon.TrayToolTip = null;               // first, as it puts the words back; with a card and no words the package would name the icon "ToolTip"
        _icon.TrayIcon.UpdateToolTip(string.Empty);
        _ = _icon.UpdateIcon(_icon.Icon);       // it can still hold a picture that was deleted
        AddToTray(_icon);
        _icon.ToolTipText = _tip;   // after the add, never in it
        _icon.TrayIcon.UpdateToolTip(_tip);   // the same words again do not reach Windows by the property
        _icon.TrayToolTip = _card;   // after the words: with a card and no words the package would put in words of its own
    }

    /// <inheritdoc />
    public void SetToolTip(string text)
    {
        _tip = text;
        if (!IsThere) { return; }   // the add gives it the words it has by then
        try { _icon.ToolTipText = text; }
        catch (InvalidOperationException) { PutAgain(); }
    }

    /// <summary>Takes the icon away and adds it as it is now, or keeps trying.</summary>
    private void PutAgain()
    {
        _ = _icon.TrayIcon.TryRemove();
        _keeper.Put();
    }

    /// <inheritdoc />
    /// <remarks>Stores a copy: the library disposes its old icon when given a new one, and the caller sets the same icons again.</remarks>
    public void SetIcon(System.Drawing.Icon icon)
    {
        _icon.Icon = (System.Drawing.Icon)icon.Clone();
        if (IsThere && !_icon.UpdateIcon(_icon.Icon)) { PutAgain(); }   // the property does not say when Windows refuses
    }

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
        if (_state.Words.Length > 0)
        {
            _ = menu.Items.Add(StateRow());
            _ = menu.Items.Add(NewSeparator());
        }
        foreach (TrayMenuItem item in items)
        {
            if (item.Command == TrayCommand.Exit && menu.Items.Count > 0) { _ = menu.Items.Add(NewSeparator()); }   // the choices about the window and sharing, then Close
            MenuItem entry = new() { Header = Labelled(item), Tag = item.Command };
            if (item.Command == TrayCommand.Open) { entry.FontWeight = FontWeights.SemiBold; }   // what a click on the icon does, as Windows marks it
            AutomationProperties.SetName(entry, item.Text);
            entry.SetResourceReference(FrameworkElement.StyleProperty, ItemStyle);
            AutomationProperties.SetHelpText(entry, HelpFor(item.Command));
            TrayCommand command = item.Command;
            entry.Click += (_, _) => _choose(command);
            _ = menu.Items.Add(entry);
        }
        _icon.ContextMenu = menu;
    }

    /// <summary>An entry's words, with Windows' shield before them where choosing it ends in Windows' question.</summary>
    private static object Labelled(TrayMenuItem item)
    {
        AccessText words = new() { Text = Lettered(item), VerticalAlignment = VerticalAlignment.Center };
        if (item.Command != TrayCommand.PutRight) { return words; }
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { new UacShieldMark { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, words } };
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
        && menu.Items.OfType<MenuItem>().Zip(items).All(p => p.First.Tag is TrayCommand c && c == p.Second.Command && AutomationProperties.GetName(p.First) == p.Second.Text);

    /// <inheritdoc />
    public void Notify(string title, string text)
    {
        if (!IsThere) { return; }
        try { _icon.ShowNotification(title, text, NotificationIcon.None); }
        catch (InvalidOperationException e) { Log("no notification: " + e.Message); }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _keeper.Dispose();
        _following.Dispose();
        _settle.Stop();
        _card.IsOpen = false;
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
