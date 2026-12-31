// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.Tray;

namespace PuddleJumper.App;

/// <summary>Puddle Jumper's menu and card on the family's tray icon.</summary>
internal sealed class PjTrayIcon : ITrayIcon
{
    private readonly Sgc.Tray.ITrayIcon _icon;
    private IReadOnlyList<TrayMenuItem> _entries = [];
    private Action<TrayCommand> _choose = _ => { };
    private TrayState? _row;
    private string _words = string.Empty, _title = string.Empty, _reason = string.Empty;
    private SummaryLevel? _level;
    private IReadOnlyList<TrayNumber>? _today;

    /// <param name="icon">The icon, which this one owns.</param>
    internal PjTrayIcon(Sgc.Tray.ITrayIcon icon)
    {
        _icon = icon;
        _icon.MakeMenu = MenuNow;
        _icon.MakeCard = CardNow;
    }

    internal static PjTrayIcon Real() => new(new ShellTrayIcon(MainWindow.AppName, Log));

    private static void Log(string what, Exception error) => EarlierBetaLeftovers.TraceLine($"the tray, {what}: {error.Message}");

    /// <inheritdoc />
    /// <remarks>What a notification tells of is in the window, so a click on one opens it too.</remarks>
    public event Action? Clicked
    {
        add
        {
            _icon.Clicked += value;
            _icon.NotificationClicked += value;
        }

        remove
        {
            _icon.Clicked -= value;
            _icon.NotificationClicked -= value;
        }
    }

    /// <inheritdoc />
    public event Action? Missing
    {
        add => _icon.Missing += value;
        remove => _icon.Missing -= value;
    }

    /// <inheritdoc />
    public bool IsThere => _icon.IsThere;

    /// <inheritdoc />
    public void Show() => _icon.Show();

    /// <inheritdoc />
    public void SetToolTip(string text) => _icon.SetToolTip(text);

    /// <inheritdoc />
    public void SetIcon(System.Drawing.Icon icon) => _icon.SetIcon(icon);

    /// <inheritdoc />
    public void Notify(string title, string text) => _ = _icon.Notify(text, title);

    /// <inheritdoc />
    public void SetState(string words, SummaryLevel? level, IReadOnlyList<TrayNumber>? today, string title = "Today", string reason = "")
    {
        (_words, _level, _today, _title, _reason) = (words, level, today, title, reason);
        if (_row is not null) { Say(_row); }   // also in a menu that is open: only words change
        _icon.RefreshCard();
    }

    /// <inheritdoc />
    public void SetMenu(IReadOnlyList<TrayMenuItem> items, Action<TrayCommand> choose)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(choose);
        (_entries, _choose) = (items, choose);
    }

    /// <summary>The menu as it opens now.</summary>
    internal ContextMenu MenuNow()
    {
        ContextMenu menu = new();
        BrandWindow.Prepare(menu);   // a test has no application look
        menu.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.ContextMenu");
        AutomationProperties.SetName(menu, MainWindow.AppName);
        TrayState? row = null;
        if (_words.Length > 0)
        {
            row = new TrayState();
            Say(row);
            _ = menu.Items.Add(row);
            _ = menu.Items.Add(NewSeparator());
        }
        foreach (TrayMenuItem item in _entries)
        {
            if (item.Command == TrayCommand.Exit && menu.Items.Count > 0) { _ = menu.Items.Add(NewSeparator()); }
            _ = menu.Items.Add(Entry(item));
        }
        _row = row;   // only now: when this one cannot be made the last one opens
        return menu;
    }

    internal TrayCard CardNow() => new()
    {
        AppName = MainWindow.AppName,
        State = _words,
        Reason = _reason,
        Checking = _level is null,
        Level = _level ?? SummaryLevel.Paused,
        FiguresTitle = _title,
        Figures = _today is { } today ? [.. today.Select(n => new TrayFigure(n.Label, n.Value))] : null,
    };

    private void Say(TrayState row) => (row.Words, row.Checking, row.Level) = (_words, _level is null, _level ?? SummaryLevel.Paused);

    private MenuItem Entry(TrayMenuItem item)
    {
        TrayCommand command = item.Command;
        MenuItem entry = new() { Header = Labelled(item), Tag = command };
        // what a click on the icon does, as Windows marks it
        if (command == TrayCommand.Open) { entry.FontWeight = FontWeights.SemiBold; }
        entry.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuItem");
        AutomationProperties.SetName(entry, item.Text);
        AutomationProperties.SetHelpText(entry, HelpFor(command));
        entry.Click += (_, _) => _choose(command);
        return entry;
    }

    /// <summary>With Windows' shield where choosing the entry ends in Windows' question.</summary>
    private static object Labelled(TrayMenuItem item)
    {
        AccessText words = new() { Text = Lettered(item), VerticalAlignment = VerticalAlignment.Center };
        if (item.Command != TrayCommand.PutRight) { return words; }
        UacShieldMark shield = new() { Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { shield, words } };
    }

    private static Separator NewSeparator()
    {
        Separator line = new();
        line.SetResourceReference(FrameworkElement.StyleProperty, "Brand.Style.MenuSeparator");
        return line;
    }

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

    /// <inheritdoc />
    public void Dispose() => _icon.Dispose();
}
