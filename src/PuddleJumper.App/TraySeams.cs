// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
    event Action? Clicked;

    /// <summary>Raised when the icon has been missing for some time (<see cref="TrayIconKeeper.Missing"/>).</summary>
    event Action? Missing;

    bool IsThere { get; }

    /// <summary>Keeps trying while Windows does not take the icon.</summary>
    void Show();

    void SetToolTip(string text);

    /// <summary>For the menu's first line and the card that shows while the pointer rests on the icon.</summary>
    /// <param name="words">The state in the main window's words.</param>
    /// <param name="level">Null while still checking.</param>
    /// <param name="title">The line over them.</param>
    void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today");

    /// <summary>The icon stays the caller's: it is not disposed here.</summary>
    void SetIcon(System.Drawing.Icon icon);

    /// <summary>Replaces the menu; <paramref name="choose"/> gets the command of the entry the person picks.</summary>
    void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose);

    void Notify(string title, string text);
}

/// <summary>Ticks on the UI thread.</summary>
internal interface ITrayTimer : IDisposable
{
    event Action? Tick;

    bool IsEnabled { get; }

    void Start();

    void Stop();
}

/// <summary>What the tray asks the app to do when the person picks a menu entry.</summary>
/// <param name="WindowOpen">Whether the main window is open; then the window asks the proxy, not the tray.</param>
/// <param name="PutRight">Start sharing where something has to be put right first: in the main window, since Windows asks for
/// permission.</param>
internal sealed record TrayActions(Func<bool> WindowOpen, Action Open, Action Settings, Action About, Action Exit, Action? PutRight = null, Action? Connections = null);

/// <summary>What <see cref="TrayHost"/> reaches the outside through. A test swaps each part.</summary>
/// <param name="Look">What the icon has to be drawn for now.</param>
/// <param name="MakeIcon">Draws the icon for a level, or with no badge for none (still checking).</param>
/// <param name="Settle">How long to wait after a menu choice before asking the proxy what it did.</param>
/// <param name="Now">The clock the tray's readings are stamped with (null: the real one).</param>
/// <param name="Probe">Asks Windows about sharing's service (null: never asked); only while nothing answers, at most every
/// <see cref="ProbeInterval"/>.</param>
/// <param name="Program">Looks at sharing's program file (null: never looked at), when Windows says sharing is stopped or could not find
/// the program.</param>
/// <param name="Details">What more there is to know about the service in the state <paramref name="Probe"/> found (null: nothing).</param>
/// <param name="IsFolderOpen">Whether others can change sharing's folder (null: never looked at), at each Start.</param>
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
    Func<ControlResult, CancellationToken, Task<ServiceDetails>>? Details = null,
    Func<Task<bool>>? IsFolderOpen = null)
{
    /// <summary>The window's own pace.</summary>
    internal static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);

    /// <summary>While the window is closed.</summary>
    internal static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(30);

    internal static TrayParts Real() => new(
        new ShellTrayIcon(),
        new DispatcherTrayTimer(PollEvery),
        SnowflakeProxy.ReadAsync,
        SnowflakeServiceControl.SwitchAsync,
        TrayLook.Current,
        TrayIconImage.RenderIcon,
        TimeSpan.FromMilliseconds(1500),   // the service takes a moment to change its page
        null,
        cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel),
        SharingProgramReader.ReadAsync,
        SnowflakeServiceControl.DetailsAsync,
        () => SharingProgramReader.IsFolderOpenAsync(helperFollows: false));
}

internal interface ITrayHost : Sgc.Shell.IShellTray;

internal sealed class ShellTrayIcon : ITrayIcon
{
    private readonly TaskbarIcon _icon = new();
    private readonly IDisposable _following;
    private readonly TrayKeys _keys;
    private readonly TrayIconKeeper _keeper;
    private readonly ToolTip _card;
    private Action<TrayCommand> _choose = _ => { };

    internal ShellTrayIcon()
    {
        _keeper = new TrayIconKeeper(Add, () => InTray(_icon), e => Log("no tray icon yet: " + e.Message));
        _icon.TrayIcon.MessageWindow.TaskbarCreated += (_, _) => PutAgain();   // the library says nothing when it cannot add it again
        // Windows 10 tells of the keys on the icon with messages of its own, Windows 11 with the mouse's: one press acts once
        _keys = new TrayKeys(Click, () => _icon.TrayIcon.Id, _icon.ShowContextMenu, () => _icon.ContextMenu);
        _icon.TrayLeftMouseUp += (_, _) => _keys.Click();
        _icon.TrayKeyboardKeySelect += (_, _) => _keys.Select();
        _icon.TrayKeyboardContextMenu += (_, _) => _keys.Menu();
        _icon.TrayBalloonTipClicked += (_, _) => _keys.Notice();   // what a notification tells of is in the window
        _icon.PreviewTrayContextMenuOpen += (_, e) =>
        {
            if (!_keys.MenuOpens()) { e.Handled = true; return; }   // the same press again
            _card!.IsOpen = false;
            if (EmptyTakesNoticesOff) { Notify(string.Empty, string.Empty); }   // off the menu (Microsoft Learn, NOTIFYICONDATA)
            // A new right-click means the last menu is gone, even if its Closed event never came (IsOpen stuck true). Waiting entries go in
            // now, or a stale menu would keep the first ones for good.
            // When they cannot be made, the last menu opens: it still has the way to close the app.
            if (_waiting is { } entries) { _ = Try("the menu", () => Apply(entries, force: true)); }
        };
        // otherwise a notice goes with the icon; not before the menu is up, as the icon can have the keyboard
        _icon.TrayContextMenuOpen += (_, _) =>
        {
            if (_noticed) { PutAgain(); }
        };
        // the package shows no card over a menu it takes for open; the pointer moves on the icon before it rests there
        _icon.TrayMouseMove += (_, _) => LetTheCardShow();
        _card = NewCard();
        _icon.PreviewTrayToolTipOpen += (_, e) =>
        {
            // so it has the words, numbers and colours of that moment
            e.Handled = !Try("the card", () => _card.Content = CardNow());
            if (!e.Handled) { TrayCardPlace.ClearOf(_icon.TrayIcon.Id, _card); }
        };
        // Queued after the application's own follower, which was started first and has put the new set in by then.
        _following = BrandTheme.FollowWhile(null, RefreshLook);
        _lookedAt = LookNow(BrandTheme.Current);
        _settle = new DispatcherTimer(SettleAfter,DispatcherPriority.Normal, (_, _) => RestyleIfMoved(BrandTheme.Current), Dispatcher.CurrentDispatcher) { IsEnabled = false };
    }

    // Windows 11 leaves the card open after a click
    private void Click()
    {
        _card.IsOpen = false;
        _ = Try("a click on the icon", () => Clicked?.Invoke());
    }

    // a menu can go and leave IsOpen true; the same entries go into a new one
    private void LetTheCardShow()
    {
        if (_icon.ContextMenu is not { IsOpen: true } menu || PresentationSource.FromVisual(menu) is not null) { return; }
        IReadOnlyList<TrayMenuItem> entries = _waiting ?? _entries;
        _ = Try("the menu", () => Apply(entries, force: true, anew: true));
    }

    // Esc gives the keyboard back to the icons (Microsoft Learn, NIM_SETFOCUS)
    private void MenuKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) { return; }
        ContextMenu menu = (ContextMenu)sender;
        _ = menu.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (menu.IsOpen || !IsThere) { return; }
            try { _icon.TrayIcon.SetFocus(); }
            catch (InvalidOperationException error) { Log("the icons did not take the keyboard: " + error.Message); }
        });
    }

    private bool _noticed;

    /// <summary>What the menu's colours come from.</summary>
    private readonly record struct Look(BrandMode Mode, WindowsColours Colours, ResourceDictionary? Tokens);

    private static Look LookNow(BrandMode mode) => new(mode, BrandTheme.Sample(), BrandTheme.TokenSetIn(Application.Current?.Resources));

    /// <summary>
    /// The app's own follower checks again one second after a report and may reload its set, so the menu looks after that.
    /// </summary>
    internal static readonly TimeSpan SettleAfter = TimeSpan.FromMilliseconds(1500);

    private Look _lookedAt;
    private readonly DispatcherTimer _settle;

    internal int Restyles { get; private set; }

    /// <summary>
    /// The menu lives in its own popup, so the app's colour swap never reaches it: only putting its styles on again rebuilds the brushes
    /// its template uses. Reports that change nothing are skipped, since that can make an open menu flicker. It looks once more after
    /// <see cref="SettleAfter"/>, in case the app reloads its tokens late.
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
        // a new row has the new colours
        if (menu.Items.OfType<TrayState>().FirstOrDefault() is { } row) { menu.Items[menu.Items.IndexOf(row)] = StateRow(); }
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

    /// <summary>What a screen reader says after an entry's name.</summary>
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

    /// <summary>Each once in a menu.</summary>
    private static char LetterOf(TrayCommand command) => command switch
    {
        TrayCommand.Open => 'O',
        TrayCommand.Start or TrayCommand.Stop or TrayCommand.PutRight => 'S',
        TrayCommand.Connections => 'n',
        TrayCommand.Settings => 'e',
        TrayCommand.About => 'A',
        _ => 'C',
    };

    /// <summary>The entry's words with its letter marked (WPF's underscore), or as they are when they do not have it.</summary>
    internal static string Lettered(TrayMenuItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        int at = item.Text.IndexOf(LetterOf(item.Command), StringComparison.Ordinal);
        return at < 0 ? item.Text : item.Text.Insert(at, "_");
    }

    internal ContextMenu? Menu => _icon.ContextMenu;

    /// <summary>The tests raise events on it.</summary>
    internal TaskbarIcon Taskbar => _icon;

    /// <summary>Windows 11 names the icon by its tip when it is added or moved, and never again: a state would grow old there.</summary>
    internal bool TipIsTheNameAlone { get; init; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Windows 10 can keep a notice after an empty one (seen in the test machines).</summary>
    internal bool EmptyTakesNoticesOff { get; init; } = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Held until the icon is in the tray: Windows 11 keeps the words of the add in the icon's name for good.</summary>
    private string _tip = string.Empty;

    /// <summary>Empty until the icon is in the tray.</summary>
    internal string AppliedToolTip => _icon.ToolTipText ?? string.Empty;

    private (string Words, SummaryLevel? Level, IReadOnlyList<TrayNumber>? Today, string Title) _state = (string.Empty, null, null, string.Empty);

    /// <inheritdoc />
    public void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today")
    {
        _state = (words, level, today, title);
        // also in a menu that is open: only words change
        if (_icon.ContextMenu?.Items.OfType<TrayState>().FirstOrDefault() is { } row) { Say(row); }
        if (_card.IsOpen) { _card.Content = CardNow(); }
    }

    private void Say(TrayState row) => (row.Words, row.Checking, row.Level) = (_state.Words, _state.Level is null, _state.Level ?? SummaryLevel.Paused);

    private TrayState StateRow()
    {
        TrayState row = new();
        Say(row);
        return row;
    }

    internal TrayCard CardNow() => new()
    {
        AppName = MainWindow.AppName,
        State = _state.Words,
        Checking = _state.Level is null,
        Level = _state.Level ?? SummaryLevel.Paused,
        FiguresTitle = _state.Title,
        Figures = _state.Today is { } today ? [.. today.Select(n => new TrayFigure(n.Label, n.Value))] : null,
    };

    /// <summary>The card alone: its edge and colours are its own.</summary>
    private static ToolTip NewCard() => new()
    {
        Style = null,
        OverridesDefaultStyle = true,
        HasDropShadow = false,
        Template = new ControlTemplate(typeof(ToolTip)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
    };

    /// <summary>A test swaps it to check the order of add and tooltip without a real tray icon.</summary>
    internal Action<TaskbarIcon> AddToTray { get; set; } = icon => icon.ForceCreate(enablesEfficiencyMode: false);

    internal Func<TaskbarIcon, bool> InTray { get; set; } = icon => icon.IsCreated;

    internal TrayIconKeeper Keeper => _keeper;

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
        // it hears of a new taskbar, also before the first add
        if (!_icon.TrayIcon.MessageWindow.IsCreated) { _icon.TrayIcon.MessageWindow.Create(); }
        _icon.TrayIcon.UseStandardTooltip = false;   // the card is shown instead; the words stay the icon's name
        _keeper.Put();
    }

    private void Add()
    {
        _ = _icon.TrayIcon.TryRemove();         // the library would do nothing for an icon it added to a taskbar that is gone
        _icon.TrayToolTip = _card;              // first, as it puts other words in: with none yet, the package's "ToolTip"
        _icon.TrayIcon.UpdateToolTip(MainWindow.AppName);
        _ = _icon.UpdateIcon(_icon.Icon);       // it can still hold a picture that was deleted
        AddToTray(_icon);
        _icon.ToolTipText = _tip;   // after the add, never in it
        _icon.TrayIcon.UpdateToolTip(_tip);   // the same words again do not reach Windows by the property
    }

    /// <inheritdoc />
    public void SetToolTip(string text)
    {
        _tip = TipIsTheNameAlone ? MainWindow.AppName : text;
        if (!IsThere) { return; }   // the add gives it the words it has by then
        try { _icon.ToolTipText = _tip; }
        catch (InvalidOperationException) { PutAgain(); }
    }

    /// <summary>Takes the icon away and adds it as it is now, or keeps trying.</summary>
    private void PutAgain()
    {
        _card.IsOpen = false;   // Windows does not take it away with a taskbar that is gone
        _ = _icon.TrayIcon.TryRemove();
        _noticed = false;
        _keeper.Put();
    }

    /// <inheritdoc />
    /// <remarks>A copy: the library disposes its old icon when given a new one, and the caller sets the same icons again.</remarks>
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

    /// <summary>A new menu only when the entries changed and, unless <paramref name="force"/>, not while the held menu is open.</summary>
    private void Apply(IReadOnlyList<TrayMenuItem> items, bool force, bool anew = false)
    {
        if (_icon.ContextMenu is { } shown && !anew)
        {
            if (SameEntries(shown, items))
            {
                _waiting = null;   // the entries are what is shown again
                return;
            }
            if (shown.IsOpen && !force)
            {
                // Swapping an open menu would pull it from under the person: the newest entries go in when it closes. The first reading,
                // soon after start, changes them.
                _waiting = items;
                shown.Closed -= OnShownClosed;
                shown.Closed += OnShownClosed;
                return;
            }
        }
        ContextMenu menu = new();
        menu.PreviewKeyDown += MenuKey;
        BrandWindow.Prepare(menu);   // a test has no application look
        menu.SetResourceReference(FrameworkElement.StyleProperty, MenuStyle);
        AutomationProperties.SetName(menu, MainWindow.AppName);
        if (_state.Words.Length > 0)
        {
            _ = menu.Items.Add(StateRow());
            _ = menu.Items.Add(NewSeparator());
        }
        foreach (TrayMenuItem item in items)
        {
            if (item.Command == TrayCommand.Exit && menu.Items.Count > 0) { _ = menu.Items.Add(NewSeparator()); }
            MenuItem entry = new() { Header = Labelled(item), Tag = item.Command };
            // what a click on the icon does, as Windows marks it
            if (item.Command == TrayCommand.Open) { entry.FontWeight = FontWeights.SemiBold; }
            AutomationProperties.SetName(entry, item.Text);
            entry.SetResourceReference(FrameworkElement.StyleProperty, ItemStyle);
            AutomationProperties.SetHelpText(entry, HelpFor(item.Command));
            TrayCommand command = item.Command;
            entry.Click += (_, _) => _choose(command);
            _ = menu.Items.Add(entry);
        }
        // only now: entries that could not be made are tried again when the menu opens next
        if (_icon.ContextMenu is { } old) { old.Closed -= OnShownClosed; }
        _waiting = null;
        _entries = items;
        _icon.ContextMenu = menu;
    }

    /// <summary>With Windows' shield where choosing the entry ends in Windows' question.</summary>
    private static object Labelled(TrayMenuItem item)
    {
        AccessText words = new() { Text = Lettered(item), VerticalAlignment = VerticalAlignment.Center };
        if (item.Command != TrayCommand.PutRight) { return words; }
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { new UacShieldMark { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, words } };
    }

    /// <summary>The newest entries set while the menu was open, or null.</summary>
    private IReadOnlyList<TrayMenuItem>? _waiting;

    /// <summary>Those the menu was made from.</summary>
    private IReadOnlyList<TrayMenuItem> _entries = [];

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
        try
        {
            _icon.ShowNotification(title, text, NotificationIcon.None);
            _noticed = text.Length > 0;
        }
        catch (InvalidOperationException e) { Log("no notification: " + e.Message); }
    }

    // these run inside the package's window procedure, where the application's own handler does not see an error
    private bool Try(string what, Action act)
    {
        try { act(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log("the tray could not make " + what + ": " + e.Message);
            return false;
        }
        return true;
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

internal sealed class DispatcherTrayTimer : ITrayTimer
{
    private readonly DispatcherTimer _timer;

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
