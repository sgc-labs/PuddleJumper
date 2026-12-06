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

    /// <summary>Pause the proxy.</summary>
    Pause,

    /// <summary>Continue the proxy after the person paused it.</summary>
    Continue,

    /// <summary>Switch the proxy on again after its settings say it is off (Windows asks for permission, as the main window's button does).</summary>
    SwitchOn,

    /// <summary>Show the main window and then the settings (only once a proxy is set up).</summary>
    Settings,

    /// <summary>Show the About window.</summary>
    About,

    /// <summary>Switch Puddle Jumper starting when the person signs in to Windows on or off.</summary>
    StartWithWindows,

    /// <summary>Close Puddle Jumper itself (the proxy keeps its own state).</summary>
    Exit,
}

/// <summary>One entry of the tray menu.</summary>
/// <param name="Text">What the person reads.</param>
/// <param name="Command">What it does.</param>
/// <param name="Checked">Whether it is a choice that is on now (shown with a tick).</param>
public sealed record TrayMenuItem(string Text, TrayCommand Command, bool Checked = false);

/// <summary>
/// What the tray icon shows for a summary: the tooltip (Windows cuts a tray tooltip at 127 characters), the level for
/// the health dot, and a short menu. Only what the proxy can do now is in the menu, so every entry works.
/// </summary>
/// <param name="Tooltip">The tooltip, at most 127 characters.</param>
/// <param name="Level">The level for the health dot.</param>
/// <param name="Menu">The menu, top to bottom.</param>
public sealed record TrayModel(string Tooltip, SummaryLevel Level, IReadOnlyList<TrayMenuItem> Menu)
{
    /// <summary>The most characters a tray tooltip may have.</summary>
    public const int MostTooltipCharacters = 127;

    /// <summary>The tray's model for a summary and the action the person can take.</summary>
    public static TrayModel Of(SnowflakeSummary summary, ControlAction action, bool startsWithWindows = false)
    {
        ArgumentNullException.ThrowIfNull(summary);
        List<TrayMenuItem> menu = [new("Open Puddle Jumper", TrayCommand.Open)];
        switch (action)
        {
            case ControlAction.Start: menu.Add(new("Start sharing", TrayCommand.Start)); break;
            case ControlAction.Pause: menu.Add(new("Pause sharing", TrayCommand.Pause)); break;
            case ControlAction.Continue: menu.Add(new("Continue sharing", TrayCommand.Continue)); break;
            case ControlAction.SwitchOn: menu.Add(new("Switch sharing on", TrayCommand.SwitchOn)); break;
        }
        // as in the window: nothing to change before it is set up, nor while it is still checking whether it is (the window's Settings is not there yet either)
        if (action != ControlAction.SetUp && !summary.IsLooking) { menu.Add(new("Settings", TrayCommand.Settings)); }
        menu.Add(new("About Puddle Jumper", TrayCommand.About));
        menu.Add(new("Start when I sign in to Windows", TrayCommand.StartWithWindows, startsWithWindows));
        menu.Add(new("Close Puddle Jumper", TrayCommand.Exit));
        // the headline is short and does not name the app, so the tooltip is "Puddle Jumper - " and the headline: it always says whose it is. It is also the icon's name for a screen
        // reader, so every state's reads the same way: no state ends in a stop or an ellipsis ("Checking…" in the window is "Checking" here) (sgc-labs/Chappaai#312).
        string tooltip = "Puddle Jumper - " + summary.Headline.TrimEnd('…', '.', ' ');
        return new TrayModel(Fit(tooltip), summary.Level, menu);
    }

    private static string Fit(string text) =>
        text.Length <= MostTooltipCharacters ? text : string.Concat(text.AsSpan(0, MostTooltipCharacters - 1), "…");
}
