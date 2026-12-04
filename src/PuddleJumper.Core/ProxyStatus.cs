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
/// button that cannot work), that one missed poll after a good reading is not "not running", and that no answer in the first minutes after Puddle Jumper started is "checking". Used from the UI thread.
/// </summary>
public sealed class ProxyStatus
{
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long after Puddle Jumper started that no answer is "still checking" and not "not running" (#228). Sharing is installed to start a short while after Windows does
    /// (Windows starts such a service a minute or two after the PC starts, sometimes longer on a slow PC), and Puddle Jumper can start when the person signs in, so for the first
    /// minutes no answer only means it is not up yet. Counted from the clock, not from the number of polls: the tray polls every 30 seconds and the window every 5.
    /// </summary>
    public static readonly TimeSpan SignInGrace = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a window that is open waits, from when Puddle Jumper started, before it stops saying "Checking" and offers Start sharing (#274). The grace above is for the tray, which
    /// the person is not looking at; a person who opened the window by hand and sees nothing to press for minutes is stuck, so the window says what is true and offers the button.
    /// </summary>
    public static readonly TimeSpan WindowPatience = TimeSpan.FromSeconds(15);

    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private DateTimeOffset? _began;
    private bool _notInstalled;
    private bool _stopped;
    private bool _shownReading;
    private bool _everRead;
    private int _misses;

    /// <summary>Raised when a new view is worked out (by <see cref="Observe"/> or <see cref="Show"/>).</summary>
    public event Action<ProxyView>? Changed;

    /// <summary>The latest view, or null before the first.</summary>
    public ProxyView? Current { get; private set; }

    /// <summary>
    /// A poll's answer. Null when what is shown should stay: it is the first miss after a good reading, or nothing has answered yet and Puddle Jumper started less than
    /// <see cref="SignInGrace"/> ago (still checking, unless Start was pressed, nothing is set up, or Windows says the service is stopped: those already know what they are
    /// waiting for). A window that is open (<paramref name="forWindow"/>) is also told, after <see cref="WindowPatience"/>, that sharing is not answering yet, with Start
    /// sharing; that view is the window's alone (it is not <see cref="Current"/> and does not raise <see cref="Changed"/>), so the tray keeps its own "Checking" until the grace is over (#274).
    /// </summary>
    public ProxyView? Observe(SnowflakeReading? reading, DateTimeOffset now, bool forWindow = false)
    {
        _began ??= now;   // the first thing the app does is the start of the clock
        if (reading is null && _shownReading && _misses < 1)
        {
            _misses++;
            return null;
        }
        if (reading is null && !_everRead && _startPressed == DateTimeOffset.MinValue && !_notInstalled && !_stopped && now - _began.Value < SignInGrace)
        {
            return forWindow && now - _began.Value >= WindowPatience ? new ProxyView(null, SnowflakeSummary.NotAnsweringYet, ControlAction.Start, now) : null;
        }
        _misses = 0;
        _shownReading = reading is not null;
        _everRead |= reading is not null;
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
            _stopped = false;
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
    /// has not been asked yet (#228). The first answer replaces it, or the first miss once <see cref="SignInGrace"/> has passed (at once when Start was pressed or nothing is set up).
    /// </summary>
    public ProxyView ShowLooking(DateTimeOffset now)
    {
        _began ??= now;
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
        _stopped = false;
    }

    /// <summary>Windows says there is no proxy on this PC: until a reading arrives, nothing is offered to start.</summary>
    public void NoteNotInstalled() => _notInstalled = true;

    /// <summary>
    /// Windows says the service is there and stopped (<paramref name="stopped"/> true), or there and not stopped. Stopped means no answer is coming by itself, so the grace
    /// ends at once and Start is offered; not stopped puts the grace back (sharing is starting, which can take a minute or two).
    /// </summary>
    public void NoteStopped(bool stopped) => _stopped = stopped;
}
