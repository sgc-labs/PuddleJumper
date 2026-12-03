// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Sgc.Core;

/// <summary>What the window and the tray both show for the proxy at one moment.</summary>
/// <param name="Reading">The proxy's reading, or null when it did not answer.</param>
/// <param name="Summary">The one sentence and its next step.</param>
/// <param name="Action">The one button that fixes or changes something, or none.</param>
/// <param name="Taken">When the reading was taken.</param>
public sealed record ProxyView(SnowflakeReading? Reading, SnowflakeSummary Summary, ControlAction Action, DateTimeOffset Taken);

/// <summary>
/// What the app knows about the proxy between readings, in one place so the window and the tray never disagree: that
/// Start was just accepted (so "starting up", then "did not stay on"), that no proxy is set up on this PC (so no Start
/// button that cannot work), and that one missed poll after a good reading is not "not running". Used from the UI thread.
/// </summary>
public sealed class ProxyStatus
{
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(30);

    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private bool _notInstalled;
    private bool _shownReading;
    private bool _observed;
    private int _misses;

    /// <summary>Raised when a new view is worked out (by <see cref="Observe"/> or <see cref="Show"/>).</summary>
    public event Action<ProxyView>? Changed;

    /// <summary>The latest view, or null before the first.</summary>
    public ProxyView? Current { get; private set; }

    /// <summary>A poll's answer. Null when it is the first miss after a good reading, or the first answer of all missing (still checking): keep showing what is shown.</summary>
    public ProxyView? Observe(SnowflakeReading? reading, DateTimeOffset now)
    {
        if (reading is null && _shownReading && _misses < 1)
        {
            _misses++;
            return null;
        }
        // The very first answer is allowed to be a miss: sharing starts a short while after Windows does, and the tray can start at sign-in, so one
        // reading that gets no answer is "still checking", not "not running". Not when Start was just pressed or nothing is set up: those already know.
        bool firstReading = !_observed;
        _observed = true;
        if (reading is null && firstReading && _startPressed == DateTimeOffset.MinValue && !_notInstalled)
        {
            return null;
        }
        _misses = 0;
        _shownReading = reading is not null;
        return Show(reading, now);
    }

    /// <summary>The view for a reading, with no tolerance for a miss.</summary>
    public ProxyView Show(SnowflakeReading? reading, DateTimeOffset now)
    {
        bool starting = reading is null && now - _startPressed < StartGrace;
        // Started, accepted, and still no answer once the grace is over: it did not stay on.
        bool gone = reading is null && !starting && _startPressed > DateTimeOffset.MinValue;
        if (reading is not null)
        {
            _startPressed = DateTimeOffset.MinValue;
            _notInstalled = false;
        }
        bool notSetUp = reading is null && _notInstalled;
        SnowflakeSummary summary = notSetUp ? SnowflakeSummary.NotSetUp
            : starting ? SnowflakeSummary.StartingUp
            : gone ? SnowflakeSummary.NotStaying
            : SnowflakeSummary.Of(reading, now);
        ControlAction action = notSetUp ? ControlAction.SetUp : starting ? ControlAction.None : SnowflakeServiceControl.ActionFor(reading);
        ProxyView view = new(reading, summary, action, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>
    /// What is shown before the first reading is in (the tray just started): it is checking, and nothing is offered, so it never says "not running" about a thing that
    /// has not been asked yet (#228). The first answer, or the second miss (the first is allowed: sharing may still be starting), replaces it.
    /// </summary>
    public ProxyView ShowLooking(DateTimeOffset now)
    {
        ProxyView view = new(null, SnowflakeSummary.Looking, ControlAction.None, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>Starting was accepted at this time.</summary>
    public void NoteStartAccepted(DateTimeOffset at)
    {
        _startPressed = at;
        _notInstalled = false;
    }

    /// <summary>Windows says there is no proxy on this PC: until a reading arrives, nothing is offered to start.</summary>
    public void NoteNotInstalled() => _notInstalled = true;
}
