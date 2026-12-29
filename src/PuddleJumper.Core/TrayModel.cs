// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What a tray menu entry does.</summary>
public enum TrayCommand
{
    /// <summary>Show the main window.</summary>
    Open,

    /// <summary>Start the proxy.</summary>
    Start,

    /// <summary>Stop sharing, so that it stays stopped.</summary>
    Stop,

    /// <summary>
    /// Start sharing where something has to be put right first: the main window does it, since Windows asks for permission.
    /// </summary>
    PutRight,

    /// <summary>Show the main window and then the Connections window (only while there are numbers to show).</summary>
    Connections,

    /// <summary>Show the main window and then the settings (only once a proxy is set up).</summary>
    Settings,

    /// <summary>Show the About window.</summary>
    About,

    /// <summary>Close Puddle Jumper itself (the proxy keeps its own state).</summary>
    Exit,
}

/// <summary>One entry in the tray menu.</summary>
public sealed record TrayMenuItem(string Text, TrayCommand Command);

/// <summary>One of today's numbers on the card that shows while the pointer rests on the icon.</summary>
public sealed record TrayNumber(string Label, string Value);

/// <summary>
/// What the tray icon shows: a tooltip, the health badge level, the state with today's numbers, and a short menu of only what the proxy can
/// do now.
/// </summary>
/// <param name="Tooltip">At most 127 characters; Windows cuts a tray tooltip there.</param>
/// <param name="Level">Badge level. Null while still checking, so no badge shows (the paused ring would read as paused).</param>
/// <param name="Menu">The menu, top to bottom.</param>
public sealed record TrayModel(string Tooltip, SummaryLevel? Level, IReadOnlyList<TrayMenuItem> Menu)
{
    /// <summary>The state in the main window's words, for the menu's first line and the card.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>Today's numbers for the card, or null when there are none to show.</summary>
    public IReadOnlyList<TrayNumber>? Today { get; init; }

    /// <summary>The line over them: with the time they go up to where they are the hourly ones.</summary>
    public string TodayTitle { get; init; } = "Today";

    /// <summary>The most characters a tray tooltip may have.</summary>
    public const int MaxTooltipCharacters = 127;

    /// <summary>What every entry that turns sharing on says: one verb in every state (the window's button says the same).</summary>
    public const string StartSharing = "Start sharing";

    /// <summary>What the entry that turns it off says, as the window's button.</summary>
    public const string StopSharing = "Stop sharing";

    /// <summary>What Close says while sharing is on: closing the app leaves the Windows service running, so sharing carries on.</summary>
    public const string CloseWhileSharing = "Close Puddle Jumper (sharing stays on)";

    /// <summary>What Close says otherwise.</summary>
    public const string Close = "Close Puddle Jumper";

    /// <summary>
    /// The tray's model for a view of the proxy: Close says sharing stays on only when a reading shows it running or starting.
    /// </summary>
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

    /// <summary>The tray's model for a summary and the action the person can take.</summary>
    /// <param name="sharingOn">True only when a reading shows sharing running or starting, so the Close entry never claims more than is
    /// known.</param>
    /// <param name="counted">Whether there are numbers for the Connections window to show.</param>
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
        // The headline does not name the app, so prefix it. The icon's name ends without dots, so a screen reader reads every state the
        // same way; the menu and the card show "Checking…" as the window does.
        string state = summary.Headline.TrimEnd('.', ' ');
        return new TrayModel(Fit("Puddle Jumper - " + state.TrimEnd('…')), summary.IsLooking ? null : summary.Level, menu) { State = state };
    }

    private static string Fit(string text) =>
        text.Length <= MaxTooltipCharacters ? text : string.Concat(text.AsSpan(0, MaxTooltipCharacters - 1), "…");
}
