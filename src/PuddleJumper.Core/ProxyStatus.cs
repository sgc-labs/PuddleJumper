// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>What the window and the tray both show for the proxy at one moment.</summary>
public sealed record ProxyView(SnowflakeReading? Reading, SnowflakeSummary Summary, ControlAction Action, DateTimeOffset Taken);

/// <summary>
/// Keeps what the app knows about the proxy between readings, so the window and the tray agree.
/// It covers a just-accepted Start, no proxy set up, one missed poll, and the first minutes after launch. Used from the UI thread.
/// </summary>
public sealed class ProxyStatus
{
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long after an accepted Start that no answer still means "starting up", while Windows says the service is starting or running.
    /// A service that was already starting (Windows started it itself, or Start got error 1056) can take longer than the normal grace to answer,
    /// and "Did not stay on" would then be wrong. If Windows says it is stopped, the normal grace applies at the next answer.
    /// The tray asks Windows whether the service exists or is up, and says it stopped only for one said to be up.
    /// It shares what the open window learned, so both wait the same. No button is offered while waiting, since nothing is known to be wrong yet.
    /// </summary>
    public static readonly TimeSpan StartPatience = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long after Puddle Jumper starts that no answer means "checking" and not "not running".
    /// The Sharing service can start a minute or two after Windows, and the app can start at sign-in. Measured by the clock, not by poll count, because the tray and window poll at different rates.
    /// </summary>
    public static readonly TimeSpan SignInGrace = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long an open window waits after launch before it stops saying "Checking" and offers Start sharing.
    /// Someone who opened the window by hand should not wait minutes with nothing to press; the tray keeps the longer grace.
    /// </summary>
    public static readonly TimeSpan WindowPatience = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Whether this Windows account can approve administrator actions. False only for a standard account, which gets no button that could only refuse.
    /// </summary>
    public bool AccountCanApprove { get; init; } = true;

    /// <summary>
    /// Whether Windows lets this account start and pause sharing. Asked only for a standard account, and only when such a button would be shown.
    /// Setup grants the right to one account, so another standard account has none.
    /// </summary>
    public Func<bool> MayControl { get; init; } = () => true;

    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private bool _pressing;
    private int _pressesWaiting;
    private ProxyView? _beforePress;
    private DateTimeOffset? _began;
    private bool _notInstalled;
    private bool _programMissing;
    private bool _leftBehind;   // the service is there, its folder is not
    private bool _noCopy;
    private bool _programBlocked;
    private bool _stopped;
    private bool _startsSoon;
    private bool _serviceUp;
    private bool _changing;   // up only in that it is not stopped: between states, so not yet (or no longer) on
    private bool _paused;     // up, and paused by a person
    private bool _byAnother;  // set up, under another Windows account: this one may not read its settings
    private bool _windowShowsWhatWindowsSaid;   // a stopped or a paused service, from Windows and not from a reading
    private bool _trayShowsWhatWindowsSaid;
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
    /// waiting for). A window that is open (<paramref name="forWindow"/>) is also told, after <see cref="WindowPatience"/>, that sharing is not ready yet, with Start
    /// sharing; that view is the window's alone (it is not <see cref="Current"/> and does not raise <see cref="Changed"/>), so the tray keeps its own "Checking" until the grace is over.
    /// While Windows says the service is up there is nothing to start, so it says to wait a minute and has no button.
    /// A "Not running" that was shown because Windows said the service is stopped does not stay once Windows says otherwise (a service set to start after Windows does reads as stopped
    /// until its delay is over): the grace's own view takes its place at the next answer.
    /// </summary>
    public ProxyView? Observe(SnowflakeReading? reading, DateTimeOffset now, bool forWindow = false)
    {
        _began ??= now;   // the first thing the app does is the start of the clock
        if (reading is null && _shownReading && _misses < 1)
        {
            _misses++;
            return null;
        }
        bool inGrace = now - _began.Value < SignInGrace;
        bool unpressed = _startPressed == DateTimeOffset.MinValue && !_notInstalled && !_byAnother && !_programMissing && !_leftBehind && !_programBlocked && !_pressing;
        if (reading is null && !_everRead && unpressed && !_stopped && !_paused && inGrace)
        {
            bool wasSaid = forWindow ? _windowShowsWhatWindowsSaid : _trayShowsWhatWindowsSaid;
            if (forWindow) { _windowShowsWhatWindowsSaid = false; } else { _trayShowsWhatWindowsSaid = false; }
            if (wasSaid && !forWindow) { return ShowLooking(now); }   // the tray's "Not running" or "Paused" was for a service that is so no longer
            if (forWindow && now - _began.Value >= WindowPatience)
            {
                // Windows says it is up: Start has nothing to do (and the tray offers none), so the window only asks for a minute.
                return _serviceUp
                    ? Offered(null, SnowflakeSummary.NotAnsweringYet.WithoutTheButtons(), ControlAction.None, now)
                    : Offered(null, SnowflakeSummary.NotAnsweringYet, ControlAction.Start, now);
            }
            return wasSaid ? new ProxyView(null, SnowflakeSummary.Looking, ControlAction.None, now) : null;
        }
        _misses = 0;
        _shownReading = reading is not null;
        _everRead |= reading is not null;
        // Windows says stopped and nothing was pressed: show "Not running". In the first minutes the text adds that sharing may still start by itself.
        bool stoppedView = reading is null && _stopped && unpressed;
        bool said = stoppedView || (reading is null && _paused);
        if (forWindow) { _windowShowsWhatWindowsSaid = said; } else { _trayShowsWhatWindowsSaid = said; }
        return ShowCore(reading, now, mayStartByItself: stoppedView && inGrace, startsSoon: stoppedView && _startsSoon);
    }

    /// <summary>The view for a reading, with no tolerance for a miss.</summary>
    public ProxyView Show(SnowflakeReading? reading, DateTimeOffset now) => ShowCore(reading, now, mayStartByItself: false);

    private ProxyView ShowCore(SnowflakeReading? reading, DateTimeOffset now, bool mayStartByItself, bool startsSoon = false)
    {
        // Starting up during the grace after an accepted Start, and for StartPatience while Windows says the service is up.
        // A press Windows has not answered yet also counts: earlier answers were about a service nobody had asked to start.
        bool starting = reading is null
            && (_pressing || (!_paused && now - _startPressed < StartGrace) || (_startPressed > DateTimeOffset.MinValue && _serviceUp && !_paused && now - _startPressed < StartPatience));
        // Started, accepted, and still no answer once the grace is over: it did not stay on (unless Windows says it is up: "silent", below).
        bool gone = reading is null && !starting && _startPressed > DateTimeOffset.MinValue;
        if (reading is not null)
        {
            _startPressed = DateTimeOffset.MinValue;
            _pressing = false;   // it answered: what the press comes to no longer changes what is shown
            _pressesWaiting = 0;
            _beforePress = null;
            _notInstalled = false;
            _programMissing = false;
            _leftBehind = false;
            _programBlocked = false;
            _stopped = false;
            _startsSoon = false;
            _serviceUp = false;
            _paused = false;
            _byAnother = false;
            _windowShowsWhatWindowsSaid = false;
            _trayShowsWhatWindowsSaid = false;
        }
        bool notSetUp = reading is null && _notInstalled;
        // Set up under another Windows account: nothing can be read or changed here, so say that before any press outcome.
        bool byAnother = reading is null && _byAnother && !notSetUp;
        // The service is there with no folder: nothing can start or be put back, and Set up would find the service. Removing it comes first.
        bool leftBehind = reading is null && _leftBehind && !notSetUp && !byAnother && !starting;
        // The service's program is gone: nothing can start until it is put back, so say and offer that before a press outcome.
        bool missing = reading is null && _programMissing && !notSetUp && !starting && !leftBehind;
        // An antivirus would not let it run: allowing it is the fix, offered until a reading, an accepted Start or the press that opens Windows Security. A program that is gone
        // outranks it: putting it back comes first.
        bool blocked = reading is null && _programBlocked && !notSetUp && !starting && !leftBehind && !missing;
        // Windows says a person paused it: that is known without the page, and Continue is what it takes.
        bool paused = reading is null && _paused && !starting && !notSetUp && !leftBehind && !missing && !blocked;
        // The service is up but the page does not answer: not "Not running", and Start would not help. Whether it shares is unknown.
        bool silent = reading is null && _serviceUp && !_changing && !paused && !starting && !notSetUp && !leftBehind && !missing && !blocked;
        SnowflakeSummary summary = notSetUp ? (AccountCanApprove ? SnowflakeSummary.NotSetUp : SnowflakeSummary.NeedsAdministrator)
            : byAnother ? SnowflakeSummary.SetUpByAnother
            : starting ? SnowflakeSummary.StartingUp
            : leftBehind ? SnowflakeSummary.LeftBehind
            : missing ? (_noCopy ? SnowflakeSummary.ProgramAndCopyMissing : SnowflakeSummary.ProgramMissing)
            : blocked ? SnowflakeSummary.ProgramBlocked
            : paused ? SnowflakeSummary.PausedByPerson
            : silent ? SnowflakeSummary.OnButSilent
            : gone ? SnowflakeSummary.NotStaying
            : reading is null && startsSoon ? SnowflakeSummary.StartingSoon
            : reading is null && mayStartByItself ? SnowflakeSummary.NotRunningYet
            : SnowflakeSummary.Of(reading, now);
        // A silent service may still be sharing, so Pause stays on offer: pausing it is never wrong, and it is the one way to be sure it is not sharing.
        ControlAction action = notSetUp ? (AccountCanApprove ? ControlAction.SetUp : ControlAction.None) : byAnother ? ControlAction.RemoveSharing : starting ? ControlAction.None : silent ? ControlAction.Pause
            : leftBehind ? ControlAction.RemoveLeftover
            : missing ? (_noCopy ? ControlAction.GetUpdate : ControlAction.PutBack)
            : blocked ? ControlAction.OpenSecurity : paused ? ControlAction.Continue : SnowflakeServiceControl.ActionFor(reading);
        ProxyView view = Offered(reading, summary, action, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>
    /// The view as this account gets it. A standard account is not offered actions that need an administrator, or Start, Pause or Continue without Windows' right to them; the text says what happens instead.
    /// </summary>
    private ProxyView Offered(SnowflakeReading? reading, SnowflakeSummary summary, ControlAction action, DateTimeOffset now)
    {
        if (AccountCanApprove) { return new(reading, summary, action, now); }
        if (summary.More == SnowflakeSummary.PausedOnMeteredMore) { return new(reading, summary.NeedingAnAdministrator(), action, now); }
        if (action is ControlAction.SwitchOn or ControlAction.PutBack or ControlAction.RemoveLeftover or ControlAction.RemoveSharing) { return new(reading, summary.NeedingAnAdministrator(), ControlAction.None, now); }
        if (action == ControlAction.GetUpdate) { return new(reading, summary.AfterInstallingAsStandard(), action, now); }
        if (action is ControlAction.Start or ControlAction.Pause or ControlAction.Continue && !MayControl())
        {
            return new(reading, summary.WithoutTheButtons(), ControlAction.None, now);
        }
        return new(reading, summary, action, now);
    }

    /// <summary>
    /// The view before the first reading: "checking", with nothing offered, so the tray never says "not running" about something not yet asked.
    /// The first answer replaces it, or the first miss after <see cref="SignInGrace"/> (at once if Start was pressed or nothing is set up).
    /// </summary>
    public ProxyView ShowLooking(DateTimeOffset now)
    {
        _began ??= now;
        ProxyView view = new(null, SnowflakeSummary.Looking, ControlAction.None, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>
    /// Start was pressed and Windows has not answered yet: show "Starting up" with nothing offered, so neither window nor tray says "Not running".
    /// <see cref="NoteStartAccepted"/> or <see cref="NoteStartNotAccepted"/> ends it.
    /// </summary>
    /// <returns>The "Starting up" view, which is also <see cref="Current"/>.</returns>
    public ProxyView NoteStartPressed(DateTimeOffset at)
    {
        // The tray and the window have separate Start buttons, so two presses can overlap.
        // Keep the view from before the first press, and do not let the second's "not taken" end the first's "Starting up".
        _pressesWaiting++;
        if (_pressing) { return Current!; }
        _beforePress = Current;
        _pressing = true;
        return ShowCore(null, at, mayStartByItself: false);
    }

    /// <summary>
    /// Windows did not accept a Start press. Once no other press is waiting, the view from before the presses is shown again and <see cref="Changed"/> is raised.
    /// Does nothing if no press is under way or the proxy answered meanwhile.
    /// </summary>
    public void NoteStartNotAccepted()
    {
        if (!_pressing) { return; }
        if (--_pressesWaiting > 0) { return; }   // another press is still waiting: it is still "Starting up" until that one is answered
        _pressing = false;
        ProxyView? before = _beforePress;
        _beforePress = null;
        if (before is null) { return; }
        Current = before;
        Changed?.Invoke(before);
    }

    /// <summary>True while a Start press is waiting for Windows' answer (so it is "Starting up"), including another press when one was just turned away.</summary>
    public bool IsStartWaiting => _pressing;

    /// <summary>How many Start presses Windows has accepted: what was learned about the service before the latest one is out of date.</summary>
    public int StartsAccepted { get; private set; }

    /// <summary>True while Windows has said the service is up (starting, running or paused) and nothing has answered or been pressed since.</summary>
    public bool IsServiceUp => _serviceUp;

    /// <summary>Whether <paramref name="now"/> is still within <see cref="SignInGrace"/> of the first thing this was told or asked.</summary>
    public bool InSignInGrace(DateTimeOffset now) => _began is not { } began || now - began < SignInGrace;

    /// <summary>Starting was accepted at this time.</summary>
    public void NoteStartAccepted(DateTimeOffset at)
    {
        StartsAccepted++;
        _pressing = false;
        _pressesWaiting = 0;
        _beforePress = null;
        _startPressed = at;
        _notInstalled = false;
        _programMissing = false;   // Windows found the program to start
        _leftBehind = false;
        _programBlocked = false;   // and ran it
        _stopped = false;
        _startsSoon = false;
        _paused = false;
        _byAnother = false;
        _serviceUp = false;   // what Windows said before the press is no longer news: only an answer after it says whether the service is up
    }

    /// <summary>Windows says there is no proxy on this PC: until a reading arrives, nothing is offered to start.</summary>
    public void NoteNotInstalled()
    {
        _notInstalled = true;
        _byAnother = false;
        _leftBehind = false;   // nothing is there at all now
    }

    /// <summary>
    /// Windows says the service exists but its settings are closed to this account, so another account set it up.
    /// <see cref="SnowflakeSummary.SetUpByAnother"/> is shown until a reading or another answer from Windows. Only Remove sharing is offered, and only to an administrator.
    /// </summary>
    public void NoteSetUpByAnother()
    {
        _byAnother = true;
        _notInstalled = false;
        _stopped = false;
        _startsSoon = false;
        _serviceUp = false;
        _changing = false;
        _paused = false;
    }

    /// <summary>True once Windows has said sharing was set up under another Windows account, until a reading arrives or Windows says anything else.</summary>
    public bool IsSetUpByAnother => _byAnother;

    /// <summary>True once Windows has said there is no proxy on this PC, until a reading arrives or Start is accepted.</summary>
    public bool IsNotInstalled => _notInstalled;

    /// <summary>
    /// Records whether the sharing program is gone: Windows could not find it to start, or the folder was found empty.
    /// While nothing answers, the summary is <see cref="SnowflakeSummary.ProgramMissing"/> with <see cref="ControlAction.PutBack"/>, with no grace. A reading or accepted Start clears it.
    /// </summary>
    /// <param name="noCopy">True when the copy shipped with the app cannot be restored either; installing again is offered then.</param>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteProgramMissing(bool missing, bool noCopy = false)
    {
        bool changed = _programMissing != missing || _noCopy != noCopy;
        _programMissing = missing;
        _noCopy = noCopy;
        return changed;
    }

    /// <summary>True while the sharing program is known to be gone (<see cref="NoteProgramMissing"/>), until a reading arrives or Start is accepted.</summary>
    public bool IsProgramMissing => _programMissing;

    /// <summary>
    /// Records whether the service is there while sharing's folder is not. While nothing answers, the summary is <see cref="SnowflakeSummary.LeftBehind"/>, ahead of a
    /// missing program. A reading, an accepted Start, or Windows saying there is no service clears it.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteLeftBehind(bool left)
    {
        bool changed = _leftBehind != left;
        _leftBehind = left;
        return changed;
    }

    /// <summary>True while the service is known to be left without its folder (<see cref="NoteLeftBehind"/>).</summary>
    public bool IsLeftBehind => _leftBehind;

    /// <summary>
    /// Records whether an antivirus blocked the sharing program (Start answered <see cref="ControlResult.ProgramBlocked"/>).
    /// While nothing answers, the summary is <see cref="SnowflakeSummary.ProgramBlocked"/> with <see cref="ControlAction.OpenSecurity"/>, unless the program is also missing, which comes first.
    /// A reading or an accepted Start clears it. The press that opens Windows Security also clears it, so Start is offered once the program is allowed.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteProgramBlocked(bool blocked)
    {
        bool changed = _programBlocked != blocked;
        _programBlocked = blocked;
        return changed;
    }

    /// <summary>True while an antivirus is known to have stopped the sharing program (<see cref="NoteProgramBlocked"/>).</summary>
    public bool IsProgramBlocked => _programBlocked;

    /// <summary>
    /// Records what Windows says about the service: stopped, or not stopped (starting or running).
    /// Stopped ends the grace and offers Start at once. A service set to start after Windows reads as stopped until its delay ends, so in the first minutes the text says it may still start by itself.
    /// Not stopped restarts the grace, and after Start it keeps "starting up" for <see cref="StartPatience"/>.
    /// </summary>
    /// <param name="startsSoon">True when Windows will start the service by itself shortly; it is then shown as "Starting soon" with Start still offered.</param>
    public void NoteStopped(bool stopped, bool startsSoon = false)
    {
        _stopped = stopped;
        _startsSoon = stopped && startsSoon;
        _serviceUp = !stopped;
        _changing = false;
        _paused = false;
        _byAnother = false;
    }

    /// <summary>
    /// Windows says the service is between states. It counts as not stopped, but is not called running, so it is never reported up with an unreadable status.
    /// </summary>
    public void NoteChanging()
    {
        NoteStopped(false);
        _changing = true;
    }

    /// <summary>
    /// Windows says the service is paused, which happens only when a person pauses sharing.
    /// Shows "Paused" with Continue at once, until a reading, an accepted Start or another answer from Windows.
    /// </summary>
    public void NotePaused()
    {
        NoteStopped(false);
        _paused = true;
    }

    /// <summary>Windows accepted a Continue: what it said about a pause before that is out of date. Does nothing when Windows had not said it was paused.</summary>
    public void NoteContinueAccepted() => _paused = false;

    /// <summary>True after Windows said the service is stopped, until something answers or is pressed; the window polls faster then.</summary>
    public bool IsStopped => _stopped;

    /// <summary>
    /// True while the window should ask Windows at every poll: it shows a stopped service, and Puddle Jumper started less than <see cref="SignInGrace"/> ago or Windows said the service
    /// starts by itself soon, when a service set to start after Windows may begin at any moment. After that a service that is still stopped is stopped for good, and the usual slower asking is
    /// enough (no process every few seconds for ever).
    /// </summary>
    public bool WatchesForStart(DateTimeOffset now) => _stopped && (_startsSoon || (_began is { } began && now - began < SignInGrace));
}
