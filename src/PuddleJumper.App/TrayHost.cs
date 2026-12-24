// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The tray icon. Its badge and tooltip follow the same <see cref="ProxyStatus"/> as the window, a click opens the window,
/// and the short menu offers only what works now. It asks the proxy every 30 seconds while the window is closed; while the
/// window is open, the window's own faster polling feeds the same status. Menu results are shown in a notification, since
/// the window may be hidden. Outside parts come in through <see cref="TrayParts"/> so tests can run it without a real tray.
/// </summary>
internal sealed class TrayHost : ITrayHost
{
    private readonly ProxyStatus _status;
    private readonly TrayParts _parts;
    private readonly TrayActions _actions;
    private readonly CancellationTokenSource _stop = new();
    private const int NoBadge = -1;   // the key of the icon drawn while still checking
    private Dictionary<int, System.Drawing.Icon> _icons = [];
    private ProxyView? _view;
    private string _tooltip = string.Empty;
    private (string State, SummaryLevel? Level, string Today) _said;
    private IReadOnlyList<TrayMenuItem> _menu = [];
    private int? _drawn;
    private TrayLook _look;
    private readonly Func<DateTimeOffset> _now;
    private bool _asking;
    private bool _acting;
    private DateTimeOffset _probedAt = DateTimeOffset.MinValue;
    private bool _knownThere;
    private bool _stoppedInGrace;   // Windows said "stopped" in the first minutes, as a service set to start after Windows reads until then: ask once more after them
    private int _startsSeen;        // the accepted Starts already counted: each one (the tray's or the window's) makes "is sharing up" a new question
    private bool _disposed;

    /// <summary>Puts the icon in the tray and starts asking the proxy.</summary>
    internal TrayHost(ProxyStatus status, TrayParts parts, TrayActions actions)
    {
        (_status, _parts, _actions) = (status, parts, actions);
        _now = parts.Now ?? (() => DateTimeOffset.Now);
        _look = parts.Look();
        parts.Icon.Clicked += OnClicked;
        _status.Changed += Apply;
        _ = _status.ShowLooking(_now());   // raises Changed: the first icon, tooltip and menu: checking, until the first reading is in
        parts.Icon.Show();
        parts.Timer.Tick += OnTick;
        parts.Timer.Start();
        _ = AskAsync();
    }

    /// <inheritdoc />
    public event Action? Missing
    {
        add => _parts.Icon.Missing += value;
        remove => _parts.Icon.Missing -= value;
    }

    /// <inheritdoc />
    public bool IsThere => _parts.Icon.IsThere;

    /// <summary>The kinds of icon drawn and kept so far (one per badge seen, none included, until the look changes).</summary>
    internal int CachedIcons => _icons.Count;

    /// <summary>
    /// Shows text in a notification by the tray icon. It sets no title or icon because Windows already shows the app's name and icon.
    /// </summary>
    public void Say(string text)
    {
        if (_disposed || text.Length == 0) { return; }
        _parts.Icon.Notify(string.Empty, text);
    }

    /// <summary>
    /// Redraws the icons if high contrast, the taskbar theme or scaling changed. Call it on any Windows settings change;
    /// it does nothing when the look is the same.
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
        _drawn = null;   // draw the current one again, now, not at the next change of level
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
            case TrayCommand.Connections: Do(_actions.Connections ?? _actions.Open); return;
            case TrayCommand.Settings: Do(_actions.Settings); return;
            case TrayCommand.About: Do(_actions.About); return;
            case TrayCommand.Exit: Do(_actions.Exit); return;
            case TrayCommand.PutRight:
                // the window does it (it has the progress window and asks Windows); a menu that was open while sharing changed offers it no more: nothing then
                if (_status.Current?.Action == ControlAction.PutRight && _actions.PutRight is { } putRight) { Do(putRight); }
                return;
        }
        if (command == TrayCommand.Start && _status.Current is { StartsInWindow: true }) { Do(_actions.Open); return; }   // the window asks about Tor first
        // A menu that was open while the proxy changed may offer what no longer fits: do nothing rather than the wrong thing.
        ControlAction offered = command == TrayCommand.Start ? ControlAction.Start : ControlAction.Stop;
        if (_acting || _status.Current?.Action != offered) { return; }   // not inside the try: a press turned away must not free the one still working
        _acting = true;
        bool pressing = command == TrayCommand.Start;
        if (pressing) { _ = _status.NoteStartPressed(_now()); }   // "Starting up" from the press, as in the window; raises Changed, which draws it
        try
        {
            CancellationToken stop = _stop.Token;
            ControlResult result = await _parts.Control(offered, stop);
            if (pressing && result is ControlResult.Done or ControlResult.Changing) { _status.NoteStartAccepted(_now()); }
            else if (pressing) { _status.NoteStartNotAccepted(); }   // what was shown before the press comes back
            if (result == ControlResult.DidNotStart) { _ = _status.NoteDidNotStart(_now()); }
            pressing = false;
            if (command == TrayCommand.Stop && result == ControlResult.Done) { _status.NoteStopDone(_now()); }   // a silent service then says "Stopped", until Windows says otherwise
            if (result == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
            if (result == ControlResult.SwitchedOff) { _status.NoteSwitchedOff(); }
            if (result == ControlResult.ProgramMissing) { await LookAtProgramAsync(stop); }   // the icon then says it is missing, and Start sharing puts it back
            if (result == ControlResult.ProgramBlocked) { _ = _status.NoteProgramBlocked(true); }   // the icon then says an antivirus blocked it, and Open offers Windows Security
            Say(SnowflakeServiceControl.Sentence(result, offered));
            await Task.Delay(_parts.Settle, stop);   // the service takes a moment to change what its page says
            await AskAsync(waitIfBusy: true);
            string untilARestart = SnowflakeSummary.StoppedUntilARestart.Line;
            if (command == TrayCommand.Stop && result == ControlResult.Done && _status.Current?.Summary.Line == untilARestart) { Say(untilARestart); }   // an earlier sharing program: nothing else in the tray says that it comes back
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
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
    /// <param name="waitIfBusy">True after a press: an ask already under way is older than the change, so it is waited for, 4 seconds at most, and the proxy is asked again once it has ended.</param>
    internal async Task AskAsync(bool waitIfBusy = false)
    {
        for (int i = 0; waitIfBusy && _asking && !_disposed && i < 40; i++) { await Task.Delay(100, _stop.Token); }
        if (_asking || _disposed) { return; }
        _asking = true;
        // cancelled by Dispose, so it answers "gone?" after each await
        CancellationToken stop = _stop.Token;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await _parts.Read(stop); }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            if (stop.IsCancellationRequested) { return; }
            if (reading is not null) { _knownThere = _stoppedInGrace = false; }   // it answered: if it stops answering, whether it is still there is a new question
            if (_startsSeen != _status.StartsAccepted) { _startsSeen = _status.StartsAccepted; _knownThere = false; _probedAt = DateTimeOffset.MinValue; }   // or "Did not stay on" could be said of one that runs
            if (_stoppedInGrace && !_status.InSignInGrace(_now())) { _stoppedInGrace = _knownThere = false; }   // or "Start sharing" could be offered for one that has started since
            // A service reported up (by the tray or a since-closed window) is still probed,
            // whatever was learned before: it may stop at any time, and only Windows can tell.
            if (reading is null && !_status.IsNotInstalled && (!_knownThere || _status.IsServiceUp) && _parts.Probe is { } probe && _now() - _probedAt >= TrayParts.ProbeInterval)
            {
                _probedAt = _now();   // no answer: is it that sharing is not set up on this PC at all?
                ControlResult probed = ControlResult.Failed;
                try { probed = await probe(stop); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* not told: it stays as it was */ }
                ServiceDetails details = ServiceDetails.None;
                if (_parts.Details is { } more)
                {
                    try { details = await more(probed, stop); }
                    catch (OperationCanceledException) { return; }
                    catch (Exception) { /* nothing more is known */ }
                }
                if (stop.IsCancellationRequested) { return; }
                if (probed is ControlResult.Done or ControlResult.Paused or ControlResult.NotRunning or ControlResult.Changing) { _status.NoteDetails(details); }
                // Only "not installed" is reported from a stopped service. A service set to start after Windows looks stopped for its first minutes,
                // so the tray keeps showing "Checking" then rather than offer a Start it may not need. One a person stopped, or that is switched off, does not start by itself.
                if (probed == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
                else if (probed == ControlResult.Done) { _status.NoteStopped(false); }   // up and silent: its status cannot be read, not "Not running"
                else if (probed == ControlResult.Changing) { _status.NoteChanging(); }
                else if (probed == ControlResult.Paused) { _status.NotePaused(); }
                else if (probed == ControlResult.NotRunning)
                {
                    _stoppedInGrace = _status.InSignInGrace(_now());
                    if (_status.IsServiceUp || details.SwitchedOff || details.NoIdentity || details.Stop is { There: true }) { _status.NoteStopped(true, details.StartsSoon); }   // it was said to be up and is not: that must not stay said
                    await LookAtProgramAsync(stop);   // stopped may be a program that is gone; asked as seldom as the probe itself
                }
                if (stop.IsCancellationRequested) { return; }
                // Once Windows gives a firm answer (stopped, or no right to ask), stop probing until something makes it a new question:
                // a reading comes and goes, a Start is accepted, the first minutes end, or the service is said to be up. This avoids asking
                // the service manager every 30 seconds for a service that stays stopped. Removing sharing through Puddle Jumper says
                // "not set up" itself. A failed probe (Windows did not answer, or not in time) is asked again at the usual pace, and so is
                // a service that is up and silent, stopped by a person, or closed to this account: no reading will ever say that it has started.
                _knownThere = probed is not (ControlResult.Failed or ControlResult.Done or ControlResult.Changing or ControlResult.Paused) && !details.Closed;
            }
            _ = _status.Observe(reading, _now());   // raises Changed, which draws it
        }
        finally
        {
            _asking = false;
        }
    }

    /// <summary>Tells the status whether sharing's program is missing. A failed check tells it nothing.</summary>
    private async Task LookAtProgramAsync(CancellationToken stop)
    {
        if (_parts.Program is not { } program) { return; }
        SharingProgramState state;
        try { state = await program(stop); }
        catch (Exception) { return; }   // Puddle Jumper is closing, or the look failed: nothing is told
        if (_disposed || stop.IsCancellationRequested) { return; }
        // Asked only of a service that is not running, and with no folder or no program at its name it cannot start by itself: the first minutes' "Checking" has nothing to wait for.
        if (state is SharingProgramState.NotSetUp or SharingProgramState.NeedsRepair) { _status.NoteStopped(true); }
        _ = _status.NoteProgram(state);
    }

    /// <summary>Removes the icon from the tray and stops asking.</summary>
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _status.Changed -= Apply;
        _parts.Icon.Clicked -= OnClicked;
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

    private void Apply(ProxyView view)
    {
        if (_disposed) { return; }
        try
        {
            _view = view;
            TrayModel model = TrayModel.Of(view);
            IReadOnlyList<TrayMenuItem> menu = model.Menu;
            // Only what changed is touched: each icon update is a call to the shell, and a menu that is open must not be swapped under the person.
            if (model.Tooltip != _tooltip)
            {
                _parts.Icon.SetToolTip(model.Tooltip);
                _tooltip = model.Tooltip;
            }
            (string, SummaryLevel?, string) said = (model.State, model.Level, string.Join("/", model.Today?.Select(n => n.Value).Append(model.TodayTitle) ?? []));
            if (said != _said)
            {
                _parts.Icon.SetState(model.State, model.Level, model.Today, model.TodayTitle);
                _said = said;
            }
            int badge = model.Level is { } level ? (int)level : NoBadge;
            if (badge != _drawn)
            {
                try
                {
                    if (!_icons.TryGetValue(badge, out System.Drawing.Icon? image)) { _icons[badge] = image = _parts.MakeIcon(model.Level, _look); }
                    _parts.Icon.SetIcon(image);
                    _drawn = badge;
                }
                catch (Exception)
                {
                    // The icon is retried at the next reading; the menu below still updates.
                }
            }
            if (menu.SequenceEqual(_menu)) { return; }   // the words too: Close can change what it says while every entry does the same
            _menu = menu;
            _parts.Icon.SetMenu(menu, command => _ = RunAsync(command));
        }
        catch (Exception)
        {
            // the tray is a convenience: a failure drawing it must not end the app
        }
    }
}
