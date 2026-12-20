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

    /// <summary>Close Puddle Jumper itself (the proxy keeps its own state).</summary>
    Exit,

    /// <summary>Pause the proxy, and close Puddle Jumper once Windows has said it is paused.</summary>
    PauseAndExit,
}

/// <summary>One entry in the tray menu.</summary>
public sealed record TrayMenuItem(string Text, TrayCommand Command);

/// <summary>
/// What the tray icon shows: a tooltip, the health badge level, and a short menu.
/// The menu lists only what the proxy can do now, so every entry works.
/// </summary>
/// <param name="Tooltip">At most 127 characters; Windows cuts a tray tooltip there.</param>
/// <param name="Level">Badge level. Null while still checking, so no badge shows (the paused ring would read as paused).</param>
/// <param name="Menu">The menu, top to bottom.</param>
public sealed record TrayModel(string Tooltip, SummaryLevel? Level, IReadOnlyList<TrayMenuItem> Menu)
{
    /// <summary>The most characters a tray tooltip may have.</summary>
    public const int MaxTooltipCharacters = 127;

    /// <summary>What every entry that turns sharing on says: one verb in every state (the window's button says the same).</summary>
    public const string StartSharing = "Start sharing";

    /// <summary>What the entry that pauses sharing and then closes says; it is there only while sharing is on and this account can pause it, beside <see cref="CloseWhileSharing"/>.</summary>
    public const string PauseAndClose = "Pause sharing and close Puddle Jumper";

    /// <summary>What Close says while sharing is on: closing the app leaves the Windows service running, so sharing carries on.</summary>
    public const string CloseWhileSharing = "Close Puddle Jumper (sharing stays on)";

    /// <summary>What Close says otherwise.</summary>
    public const string Close = "Close Puddle Jumper";

    /// <summary>The tray's model for a view of the proxy: Close says sharing stays on only when a reading shows it running or starting.</summary>
    public static TrayModel Of(ProxyView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return Of(view.Summary, view.Action, view.Reading is { State: ProxyState.Running or ProxyState.Starting });
    }

    /// <summary>The tray's model for a summary and the action the person can take.</summary>
    /// <param name="sharingOn">True only when a reading shows sharing running or starting, so the Close entry never claims more than is known.</param>
    public static TrayModel Of(SnowflakeSummary summary, ControlAction action, bool sharingOn = false)
    {
        ArgumentNullException.ThrowIfNull(summary);
        List<TrayMenuItem> menu = [new("Open Puddle Jumper", TrayCommand.Open)];
        switch (action)
        {
            case ControlAction.Start: menu.Add(new(StartSharing, TrayCommand.Start)); break;
            case ControlAction.Pause: menu.Add(new("Pause sharing", TrayCommand.Pause)); break;
            case ControlAction.Continue: menu.Add(new(StartSharing, TrayCommand.Continue)); break;
            case ControlAction.SwitchOn: menu.Add(new(StartSharing, TrayCommand.SwitchOn)); break;
        }
        // as in the window: nothing to change before it is set up, nor while it is still checking whether it is (the window's Settings is not there yet either)
        if (!summary.HasNoSharingHere && !summary.IsLooking) { menu.Add(new("Settings", TrayCommand.Settings)); }
        menu.Add(new("About Puddle Jumper", TrayCommand.About));
        menu.Add(new(sharingOn ? CloseWhileSharing : Close, TrayCommand.Exit));
        // the two closes say what each does to sharing; pausing it first only where this account may pause it (an account without the right is offered nothing to do)
        if (sharingOn && action == ControlAction.Pause) { menu.Add(new(PauseAndClose, TrayCommand.PauseAndExit)); }
        // The headline does not name the app, so prefix it. Trailing dots and ellipses are cut
        // so every state reads the same way for a screen reader ("Checking…" becomes "Checking").
        string tooltip = "Puddle Jumper - " + summary.Headline.TrimEnd('…', '.', ' ');
        // A pause is the one state whose line the tray says too: the pause does not last a restart, and the tray is where a person sees "Paused" with the window closed.
        if (summary.LineInTooltip) { tooltip += ". " + summary.Line.TrimEnd('…', '.', ' '); }
        return new TrayModel(Fit(tooltip), summary.IsLooking ? null : summary.Level, menu);
    }

    private static string Fit(string text) =>
        text.Length <= MaxTooltipCharacters ? text : string.Concat(text.AsSpan(0, MaxTooltipCharacters - 1), "…");
}
