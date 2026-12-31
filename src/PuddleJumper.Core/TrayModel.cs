// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What a tray menu entry does.</summary>
public enum TrayCommand
{
    Open,

    Start,

    Stop,

    /// <summary>
    /// Start sharing where something has to be put right first: the main window does it, since Windows asks for permission.
    /// </summary>
    PutRight,

    /// <summary>Only while there are numbers to show.</summary>
    Connections,

    /// <summary>Only once a proxy is set up.</summary>
    Settings,

    About,

    /// <summary>Closes the app; the proxy keeps its own state.</summary>
    Exit,
}

public sealed record TrayMenuItem(string Text, TrayCommand Command);

/// <summary>One of today's numbers, on the card that shows while the pointer rests on the icon.</summary>
public sealed record TrayNumber(string Label, string Value);

/// <summary>What the tray icon shows. The menu has only what the proxy can do now.</summary>
/// <param name="Tooltip">At most <see cref="MaxTooltipCharacters"/>.</param>
/// <param name="Level">For the badge. Null while still checking: the paused ring would read as paused.</param>
public sealed record TrayModel(string Tooltip, SummaryLevel? Level, IReadOnlyList<TrayMenuItem> Menu)
{
    /// <summary>In the main window's words, for the menu's first line and the card.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>What a warning is about, in the main window's sentence. Empty in every other state.</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>Null when there are none to show.</summary>
    public IReadOnlyList<TrayNumber>? Today { get; init; }

    /// <summary>Over the numbers: with the time they go up to where they are the hourly ones.</summary>
    public string TodayTitle { get; init; } = "Today";

    /// <summary>Windows cuts a tooltip there.</summary>
    public const int MaxTooltipCharacters = 127;

    /// <summary>One verb in every state, as on the window's button.</summary>
    public const string StartSharing = "Start sharing";

    public const string StopSharing = "Stop sharing";

    /// <summary>Closing the app leaves the Windows service running.</summary>
    public const string CloseWhileSharing = "Close Puddle Jumper (sharing stays on)";

    public const string Close = "Close Puddle Jumper";

    /// <summary>Close says that sharing stays on only when a reading shows it running or starting.</summary>
    public static TrayModel Of(ProxyView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        SnowflakeSummary.Figure? today = view.Counted?[0];
        return Of(view.Summary, view.StartsInWindow ? ControlAction.None : view.Action, view.Reading is { State: ProxyState.Running or ProxyState.Starting }, today is not null) with
        {
            Today = today is null ? null : [new("Connections", today.Number), new("Data used", today.Data)],
            TodayTitle = view.Shared is { } hourly ? "Today, up to " + SnowflakeSummary.TimeOf(hourly) : "Today",
        };
    }

    /// <param name="sharingOn">Only when a reading shows it, so that Close never claims more than is known.</param>
    /// <param name="counted">Whether the Connections window has numbers to show.</param>
    public static TrayModel Of(SnowflakeSummary summary, ControlAction action, bool sharingOn = false, bool counted = false)
    {
        ArgumentNullException.ThrowIfNull(summary);
        List<TrayMenuItem> menu = [new("Open Puddle Jumper", TrayCommand.Open)];
        switch (action)
        {
            // what it means is said in the window, beside its button
            case ControlAction.Start or ControlAction.PutRight when summary.StartsInWindow: break;
            case ControlAction.Start: menu.Add(new(StartSharing, TrayCommand.Start)); break;
            case ControlAction.PutRight: menu.Add(new(StartSharing, TrayCommand.PutRight)); break;
            case ControlAction.Stop: menu.Add(new(StopSharing, TrayCommand.Stop)); break;
        }
        if (counted) { menu.Add(new("Connections", TrayCommand.Connections)); }   // as the figure in the window that opens it
        // as in the window: nothing to change before it is set up, nor while it is still checking whether it is
        if (summary.OffersSettings) { menu.Add(new("Settings", TrayCommand.Settings)); }
        menu.Add(new("About Puddle Jumper", TrayCommand.About));
        menu.Add(new(sharingOn ? CloseWhileSharing : Close, TrayCommand.Exit));
        // The icon's name ends without dots, so that a screen reader reads every state the same way; the menu and the card show "Checking…"
        // as the window does.
        string state = summary.Headline.TrimEnd('.', ' ');
        string reason = summary.Level == SummaryLevel.Warning ? summary.Line : string.Empty;
        string name = "Puddle Jumper - " + state.TrimEnd('…');
        if (reason.Length > 0) { name += ". " + reason.TrimEnd('.'); }
        return new TrayModel(Fit(name), summary.IsLooking ? null : summary.Level, menu) { State = state, Reason = reason };
    }

    private static string Fit(string text) =>
        text.Length <= MaxTooltipCharacters ? text : string.Concat(text.AsSpan(0, MaxTooltipCharacters - 1), "…");
}
