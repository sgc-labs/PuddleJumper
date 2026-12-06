// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The tray icon (issue #35): the health badge and tooltip follow the proxy through the same <see cref="ProxyStatus"/> as the
/// window, a click opens the window, and a short menu offers only what works now. It asks the proxy every 30 seconds while the
/// window is closed (while it is open the window's own, faster, asking feeds the same status). What a menu choice came to is
/// said in a notification, since the window may be hidden. Everything it reaches outside itself comes in through
/// <see cref="TrayParts"/>, so the tests run it with no real tray.
/// </summary>
internal sealed class TrayHost : ITrayHost
{
    private readonly ProxyStatus _status;
    private readonly TrayParts _parts;
    private readonly TrayActions _actions;
    private readonly CancellationTokenSource _stop = new();
    private Dictionary<SummaryLevel, System.Drawing.Icon> _icons = [];
    private ProxyView? _view;
    private string _tooltip = string.Empty;
    private string _menuKey = string.Empty;
    private SummaryLevel? _level;
    private TrayLook _look;
    private readonly Func<DateTimeOffset> _now;
    private readonly bool _canStartWithWindows;

    /// <summary>Said when this copy may not own the sign-in entry (#68): not the installed one, or one that cannot tell where its program is.</summary>
    internal const string NotThisCopy = "Only Puddle Jumper as installed on this PC can start by itself when you sign in.";
    private bool _startsWithWindows;
    private bool _asking;
    private bool _acting;
    private DateTimeOffset _probedAt = DateTimeOffset.MinValue;
    private bool _knownThere;
    private bool _disposed;

    /// <summary>Puts the icon in the tray and starts asking the proxy.</summary>
    /// <param name="status">What is known about the proxy; shared with the window.</param>
    /// <param name="parts">What the tray reaches outside itself through.</param>
    /// <param name="actions">What a menu choice does for the app.</param>
    internal TrayHost(ProxyStatus status, TrayParts parts, TrayActions actions)
    {
        (_status, _parts, _actions) = (status, parts, actions);
        _now = parts.Now ?? (() => DateTimeOffset.Now);
        _look = parts.Look();
        // Only the installed copy offers Start-with-Windows (SignInEntry.Owns, #68); any other copy leaves it alone. Its tick is read here, when
        // the menu opens and after a change, never at each poll (it is the person's registry, and nothing about it changes by itself).
        _canStartWithWindows = parts.CanStartWithWindows?.Invoke() ?? true;
        _startsWithWindows = _canStartWithWindows && ReadStartsWithWindows();
        parts.Icon.Clicked += OnClicked;
        parts.Icon.MenuOpening += OnMenuOpening;
        _status.Changed += Apply;
        _ = _status.ShowLooking(_now());   // raises Changed: the first icon, tooltip and menu: checking, until the first reading is in (sgc-labs/Chappaai#228)
        parts.Icon.Show();
        parts.Timer.Tick += OnTick;
        parts.Timer.Start();
        _ = AskAsync();
    }

    /// <summary>The kinds of icon drawn and kept so far (one per level seen, until the look changes).</summary>
    internal int CachedIcons => _icons.Count;

    /// <summary>Says something in a notification next to the tray icon.</summary>
    public void Say(string text)
    {
        if (_disposed || text.Length == 0) { return; }
        _parts.Icon.Notify("Puddle Jumper", text);
    }

    /// <summary>
    /// Draws the icons again if high contrast, the taskbar's theme or the scaling changed since they were drawn. Called when
    /// Windows says its settings changed; does nothing when they are the same, so it is cheap to call for any change.
    /// </summary>
    public void RefreshLook()
    {
        if (_disposed) { return; }
        TrayLook now;
        try { now = _parts.Look(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return; }
        if (now == _look) { return; }
        _look = now;
        System.Drawing.Icon[] old = [.. _icons.Values];
        _icons = [];
        _level = null;   // draw the current one again, now, not at the next change of level
        if (_view is { } view) { Apply(view); }
        foreach (System.Drawing.Icon icon in old) { icon.Dispose(); }   // after the tray has the new one
    }

    /// <summary>Does what a menu entry says. The tray library calls it on a click; the tests call it and wait.</summary>
    internal async Task RunAsync(TrayCommand command)
    {
        if (_disposed) { return; }
        switch (command)
        {
            case TrayCommand.Open: Do(_actions.Open); return;
            case TrayCommand.Settings: Do(_actions.Settings); return;
            case TrayCommand.About: Do(_actions.About); return;
            case TrayCommand.Exit: Do(_actions.Exit); return;
            case TrayCommand.StartWithWindows: ToggleStartWithWindows(); return;
            case TrayCommand.SwitchOn:
                // the window does it (it has the progress window and asks Windows); a menu that was open while sharing changed offers it no more: nothing then
                if (_status.Current?.Action == ControlAction.SwitchOn && _actions.SwitchOn is { } switchOn) { Do(switchOn); }
                return;
        }
        // A menu that was open while the proxy changed may offer what no longer fits: do nothing rather than the wrong thing.
        ControlAction offered = command switch { TrayCommand.Start => ControlAction.Start, TrayCommand.Pause => ControlAction.Pause, _ => ControlAction.Continue };
        if (_acting || _status.Current?.Action != offered) { return; }   // not inside the try: a press turned away must not free the one still working
        _acting = true;
        bool pressing = command == TrayCommand.Start;
        if (pressing) { _ = _status.NoteStartPressed(_now()); }   // "Starting up" from the press, as in the window (sgc-labs/Chappaai#288); raises Changed, which draws it
        try
        {
            CancellationToken stop = _stop.Token;
            ControlResult result = await _parts.Control(offered, stop);
            if (pressing && result == ControlResult.Done) { _status.NoteStartAccepted(_now()); }
            else if (pressing) { _status.NoteStartNotAccepted(); }   // what was shown before the press comes back
            pressing = false;
            if (command == TrayCommand.Start && result == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
            Say(SnowflakeServiceControl.Sentence(result));
            await Task.Delay(_parts.Settle, stop);   // the service takes a moment to change what its page says
            await AskAsync();
        }
        catch (OperationCanceledException)
        {
            // Puddle Jumper is closing
        }
        catch (Exception)
        {
            Say(SnowflakeServiceControl.Sentence(ControlResult.Failed));
        }
        finally
        {
            if (pressing) { _status.NoteStartNotAccepted(); }   // it failed or Puddle Jumper is closing: no "Starting up" for a press that was not accepted
            _acting = false;
        }
    }

    /// <summary>Asks the proxy once, unless an ask is already under way; the answer reaches the status, which draws it.</summary>
    internal async Task AskAsync()
    {
        if (_asking || _disposed) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await _parts.Read(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            if (_disposed) { return; }
            if (reading is not null) { _knownThere = false; }   // it answered: if it stops answering, whether it is still there is a new question
            if (reading is null && !_status.IsNotInstalled && !_knownThere && _parts.Probe is { } probe && _now() - _probedAt >= TrayParts.ProbeEvery)
            {
                _probedAt = _now();   // no answer: is it that sharing is not set up on this PC at all? (sgc-labs/Chappaai#282)
                ControlResult probed = ControlResult.Failed;
                try { probed = await probe(_stop.Token); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* not told: it stays as it was */ }
                if (_disposed) { return; }
                // Only "not there" is told. A service that is there and stopped is what a service set to start a little after Windows looks like for its first minutes (sgc-labs/Chappaai#228): the tray,
                // which nobody is looking at, keeps "Checking" for those minutes rather than offer a Start the service may not need.
                if (probed == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
                // Windows gave an answer (there and stopped, there and not stopped, or no right to ask): asking again changes nothing the tray does, so it is not asked again until a
                // reading has come and gone. A service that stays stopped would otherwise cost a question to Windows' service manager every 30 seconds for as long as the tray runs. Removing sharing through
                // Puddle Jumper says "not set up" itself. Only a probe that failed (Windows did not answer, or not in time) is asked again, at the usual pace.
                _knownThere = probed != ControlResult.Failed;
            }
            _ = _status.Observe(reading, _now());   // raises Changed, which draws it
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>Removes the icon from the tray and stops asking.</summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _status.Changed -= Apply;
        _parts.Icon.Clicked -= OnClicked;
        _parts.Icon.MenuOpening -= OnMenuOpening;
        _parts.Timer.Tick -= OnTick;
        _parts.Timer.Stop();
        _stop.Cancel();
        _parts.Timer.Dispose();
        _parts.Icon.Dispose();
        foreach (System.Drawing.Icon icon in _icons.Values) { icon.Dispose(); }
        _icons = [];
        _stop.Dispose();
    }

    private void OnClicked() => Do(_actions.Open);

    /// <summary>Runs something the app does for a menu choice: if it fails, the person is told rather than the app ended.</summary>
    private void Do(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Say("Puddle Jumper could not do that. Try again in a moment.");
        }
    }

    private void OnTick()
    {
        if (!_actions.WindowOpen()) { _ = AskAsync(); }   // while the window is open it asks, faster
    }

    /// <summary>The menu is about to open: its tick is made true to Windows now (the person may have changed it in Windows' Startup apps).</summary>
    private void OnMenuOpening()
    {
        if (_disposed || !_canStartWithWindows) { return; }
        bool now = ReadStartsWithWindows();
        if (now == _startsWithWindows) { return; }
        _startsWithWindows = now;
        Redraw();
    }

    /// <summary>Draws the menu again, even if its entries are the same (a tick may have been flipped by the click that is being handled).</summary>
    private void Redraw()
    {
        _menuKey = string.Empty;
        if (_view is { } view) { Apply(view); }
    }

    private void Apply(ProxyView view)
    {
        if (_disposed) { return; }
        try
        {
            _view = view;
            TrayModel model = TrayModel.Of(view.Summary, view.Action, _startsWithWindows);
            IReadOnlyList<TrayMenuItem> menu = _canStartWithWindows ? model.Menu : [.. model.Menu.Where(m => m.Command != TrayCommand.StartWithWindows)];
            // Only what changed is touched: each icon update is a call to the shell, and a menu that is open must not be swapped under the person.
            if (model.Tooltip != _tooltip)
            {
                _parts.Icon.SetToolTip(model.Tooltip);
                _tooltip = model.Tooltip;
            }
            if (model.Level != _level)
            {
                if (!_icons.TryGetValue(model.Level, out System.Drawing.Icon? image)) { _icons[model.Level] = image = _parts.MakeIcon(model.Level, _look); }
                _parts.Icon.SetIcon(image);
                _level = model.Level;
            }
            string key = string.Join('|', menu.Select(m => m.Command + (m.Checked ? "+" : string.Empty)));
            if (key == _menuKey) { return; }
            _menuKey = key;
            _parts.Icon.SetMenu(menu, command => _ = RunAsync(command));
        }
        catch (Exception)
        {
            // the tray is a convenience: a failure drawing it must not end the app
        }
    }

    private bool ReadStartsWithWindows()
    {
        try { return _parts.StartsWithWindows(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private void ToggleStartWithWindows()
    {
        if (!_canStartWithWindows)
        {
            Say(NotThisCopy);   // the choice is not offered; only a stale click gets here
            return;
        }
        bool turnOn = !ReadStartsWithWindows();
        try
        {
            _parts.SetStartsWithWindows(turnOn);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Say("Windows would not let Puddle Jumper change that.");
            _startsWithWindows = ReadStartsWithWindows();
            Redraw();   // the click flipped the tick on screen: put it back to what is true
            return;
        }
        catch (ArgumentException)
        {
            Say("Puddle Jumper cannot tell where its program is, so it cannot start by itself.");
            _startsWithWindows = ReadStartsWithWindows();
            Redraw();
            return;
        }
        Say(turnOn ? "Puddle Jumper will start in the tray when you sign in to Windows." : "Puddle Jumper will not start by itself any more.");
        _startsWithWindows = ReadStartsWithWindows();   // what Windows now says, which may differ (its own Startup apps switch)
        Redraw();   // with its tick
    }
}
