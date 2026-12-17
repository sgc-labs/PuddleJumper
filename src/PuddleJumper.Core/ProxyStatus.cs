// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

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
    /// How long after Start was accepted that no answer is still "starting up" when Windows says the service is up (starting or running) and not stopped: a service that was already
    /// starting (Windows started it itself, or the press found it so: Windows' 1056) can take longer than the grace to answer, and "Did not stay on" would then be false.
    /// A service that Windows says is stopped ends it at the grace, as before, as soon as the next answer from Windows is in. The tray asks Windows whether the service is there (sgc-labs/Chappaai#282) or up, and says it stopped only of one said to be up (by the tray, or by the open window); it shares what the open window learned, so with the window open it gets the same patience. While it waits no button is offered (nothing is known to be wrong yet).
    /// </summary>
    public static readonly TimeSpan StartPatience = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long after Puddle Jumper started that no answer is "still checking" and not "not running" (sgc-labs/Chappaai#228). Sharing is installed to start a short while after Windows does
    /// (Windows starts such a service a minute or two after the PC starts, sometimes longer on a slow PC), and Puddle Jumper can start when the person signs in, so for the first
    /// minutes no answer only means it is not up yet. Counted from the clock, not from the number of polls: the tray polls every 30 seconds and the window every 5.
    /// </summary>
    public static readonly TimeSpan SignInGrace = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long a window that is open waits, from when Puddle Jumper started, before it stops saying "Checking" and offers Start sharing (sgc-labs/Chappaai#274). The grace above is for the tray, which
    /// the person is not looking at; a person who opened the window by hand and sees nothing to press for minutes is stuck, so the window says what is true and offers the button.
    /// </summary>
    public static readonly TimeSpan WindowPatience = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Whether this Windows account can approve what needs an administrator (<see cref="Sgc.Core.WindowsElevation.CanApproveItself()"/>). False only for a standard
    /// account, which is offered no button that could only refuse (sgc-labs/PuddleJumper#201, sgc-labs/PuddleJumper#206).
    /// </summary>
    public bool AccountCanApprove { get; init; } = true;

    /// <summary>
    /// Whether Windows lets this account start and pause sharing (<see cref="SnowflakeServiceControl.MayControl"/>). Asked only for a standard account, and only when one of
    /// those buttons would be offered: set up gives the right to one account, so another standard account has none.
    /// </summary>
    public Func<bool> MayControl { get; init; } = () => true;

    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private bool _pressing;
    private int _pressesWaiting;
    private ProxyView? _beforePress;
    private DateTimeOffset? _began;
    private bool _notInstalled;
    private bool _programMissing;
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
    /// sharing; that view is the window's alone (it is not <see cref="Current"/> and does not raise <see cref="Changed"/>), so the tray keeps its own "Checking" until the grace is over (sgc-labs/Chappaai#274).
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
        bool unpressed = _startPressed == DateTimeOffset.MinValue && !_notInstalled && !_byAnother && !_programMissing && !_programBlocked && !_pressing;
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
        // Windows said the service is stopped and nothing was pressed: that is "Not running" now, and in the first minutes the words add that sharing may still start by itself.
        bool stoppedView = reading is null && _stopped && unpressed;
        bool said = stoppedView || (reading is null && _paused);
        if (forWindow) { _windowShowsWhatWindowsSaid = said; } else { _trayShowsWhatWindowsSaid = said; }
        return ShowCore(reading, now, mayStartByItself: stoppedView && inGrace, startsSoon: stoppedView && _startsSoon);
    }

    /// <summary>The view for a reading, with no tolerance for a miss.</summary>
    public ProxyView Show(SnowflakeReading? reading, DateTimeOffset now) => ShowCore(reading, now, mayStartByItself: false);

    private ProxyView ShowCore(SnowflakeReading? reading, DateTimeOffset now, bool mayStartByItself, bool startsSoon = false)
    {
        // Starting up for the grace after Start was accepted, and for longer while Windows says the service is up (starting or running) and so is only slow to answer (StartPatience).
        // A press that Windows has not answered yet is starting up too (sgc-labs/Chappaai#288): what Windows said before it is about a service nobody had asked to start.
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
        // Set up under another Windows account (its settings are closed to this one): nothing here can be read or changed, so that is what is said, before anything a press would say.
        bool byAnother = reading is null && _byAnother && !notSetUp;
        // The program the service runs is gone (#81): nothing can start until it is put back, so that is what is said and offered, before a press's own outcome.
        bool missing = reading is null && _programMissing && !notSetUp && !starting;
        // An antivirus would not let it run (#82): allowing it is the fix, offered until a reading, an accepted Start or the press that opens Windows Security. A program that is gone
        // outranks it: putting it back comes first.
        bool blocked = reading is null && _programBlocked && !notSetUp && !starting && !missing;
        // Windows says a person paused it: that is known without the page, and Continue is what it takes.
        bool paused = reading is null && _paused && !starting && !notSetUp && !missing && !blocked;
        // Windows says the service is up and the page still does not answer: neither "Not running" nor something Start would mend, and whether it shares cannot be told.
        bool silent = reading is null && _serviceUp && !_changing && !paused && !starting && !notSetUp && !missing && !blocked;
        SnowflakeSummary summary = notSetUp ? (AccountCanApprove ? SnowflakeSummary.NotSetUp : SnowflakeSummary.NeedsAdministrator)
            : byAnother ? SnowflakeSummary.SetUpByAnother
            : starting ? SnowflakeSummary.StartingUp
            : missing ? (_noCopy ? SnowflakeSummary.ProgramAndCopyMissing : SnowflakeSummary.ProgramMissing)
            : blocked ? SnowflakeSummary.ProgramBlocked
            : paused ? SnowflakeSummary.PausedByPerson
            : silent ? SnowflakeSummary.OnButSilent
            : gone ? SnowflakeSummary.NotStaying
            : reading is null && startsSoon ? SnowflakeSummary.StartingSoon
            : reading is null && mayStartByItself ? SnowflakeSummary.NotRunningYet
            : SnowflakeSummary.Of(reading, now);
        // A silent service may still be sharing, so Pause stays on offer: pausing it is never wrong, and it is the one way to be sure it is not sharing.
        ControlAction action = notSetUp ? (AccountCanApprove ? ControlAction.SetUp : ControlAction.None) : byAnother || starting ? ControlAction.None : silent ? ControlAction.Pause
            : missing ? (_noCopy ? ControlAction.GetUpdate : ControlAction.PutBack)
            : blocked ? ControlAction.OpenSecurity : paused ? ControlAction.Continue : SnowflakeServiceControl.ActionFor(reading);
        ProxyView view = Offered(reading, summary, action, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>
    /// The view as this account gets it: unchanged for one that can approve. A standard account is not offered what needs an administrator, nor Start, Pause or
    /// Continue without Windows' right to them, and the words say what happens instead.
    /// </summary>
    private ProxyView Offered(SnowflakeReading? reading, SnowflakeSummary summary, ControlAction action, DateTimeOffset now)
    {
        if (AccountCanApprove) { return new(reading, summary, action, now); }
        if (summary.More == SnowflakeSummary.PausedOnMeteredMore) { return new(reading, summary.NeedingAnAdministrator(), action, now); }
        if (action is ControlAction.SwitchOn or ControlAction.PutBack) { return new(reading, summary.NeedingAnAdministrator(), ControlAction.None, now); }
        if (action == ControlAction.GetUpdate) { return new(reading, summary.AfterInstallingAsStandard(), action, now); }
        if (action is ControlAction.Start or ControlAction.Pause or ControlAction.Continue && !MayControl())
        {
            return new(reading, summary.WithoutTheButtons(), ControlAction.None, now);
        }
        return new(reading, summary, action, now);
    }

    /// <summary>
    /// What is shown before the first reading is in (the tray just started): it is checking, and nothing is offered, so it never says "not running" about a thing that
    /// has not been asked yet (sgc-labs/Chappaai#228). The first answer replaces it, or the first miss once <see cref="SignInGrace"/> has passed (at once when Start was pressed or nothing is set up).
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
    /// Start was pressed and Windows has not answered the press yet (sgc-labs/Chappaai#288): "Starting up", with nothing offered, from the moment of the press, so neither the window nor
    /// the tray says "Not running" while Windows is already starting the service. <see cref="NoteStartAccepted"/> or <see cref="NoteStartNotAccepted"/> ends it.
    /// </summary>
    /// <param name="at">When it was pressed.</param>
    /// <returns>The view for now ("Starting up"), which is also <see cref="Current"/>.</returns>
    public ProxyView NoteStartPressed(DateTimeOffset at)
    {
        // A second press while the first is unanswered (the tray's and the open window's Start are separate buttons): the view from before the first is the one to put back, and
        // the second's "not taken" must not end the first's "Starting up" while the first is still waiting.
        _pressesWaiting++;
        if (_pressing) { return Current!; }
        _beforePress = Current;
        _pressing = true;
        return ShowCore(null, at, mayStartByItself: false);
    }

    /// <summary>
    /// Windows did not accept a Start press (it refused, or the press failed): once no other press is waiting for Windows' answer, what was shown before the presses is shown again, and
    /// <see cref="Changed"/> is raised with it. Does nothing when no press is under way, or when the proxy answered while it was (that answer is what is shown).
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
    }

    /// <summary>
    /// Windows says the service is there, and its settings are closed to this Windows account: another account set sharing up. Until a reading arrives or Windows says anything else,
    /// <see cref="SnowflakeSummary.SetUpByAnother"/> is shown at once, with nothing offered (nothing here can be read or changed).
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
    /// Whether the sharing program is gone while sharing is set up (#81): Windows could not find it to start, or a look at the folder found it missing with nothing beside it. While it is,
    /// and nothing answers, the summary is <see cref="SnowflakeSummary.ProgramMissing"/> with <see cref="ControlAction.PutBack"/>, at once (no grace: nothing can start by itself). A reading
    /// or an accepted Start clears it.
    /// </summary>
    /// <param name="missing">Whether it is gone.</param>
    /// <param name="noCopy">Whether the copy that comes with the app cannot be put there either (#192): installing again is then what is offered.</param>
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
    /// Whether an antivirus would not let the sharing program start (#82): Windows answered a Start with <see cref="ControlResult.ProgramBlocked"/>. While it is, and nothing answers, the
    /// summary is <see cref="SnowflakeSummary.ProgramBlocked"/> with <see cref="ControlAction.OpenSecurity"/>, unless the program is also gone (<see cref="NoteProgramMissing"/>), which
    /// comes first. A reading or an accepted Start clears it; so does the press that opens Windows Security (false), so Start is offered for once it is allowed.
    /// </summary>
    /// <param name="blocked">Whether it is blocked.</param>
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
    /// Windows says the service is there and stopped (<paramref name="stopped"/> true), or there and not stopped (starting or running). Stopped means nothing is answering now, so the
    /// grace ends and Start is offered at once; it does not mean nothing will come by itself, because a service set to start after Windows does reads as stopped until its delay is over,
    /// so in the first minutes the words say sharing may still start by itself (<see cref="SnowflakeSummary.NotRunningYet"/>). Not stopped puts the grace back (sharing is starting, which
    /// can take a minute or two), and after Start it keeps "starting up" for <see cref="StartPatience"/> instead of the shorter grace.
    /// </summary>
    /// <param name="stopped">Whether Windows says the service is stopped.</param>
    /// <param name="startsSoon">
    /// Whether Windows will start it by itself shortly (#159): it is set to start a short while after Windows does, and Windows started only minutes ago. A stopped service that does is
    /// "Starting soon", with Start sharing still offered, and not "Not running", whenever Puddle Jumper itself started.
    /// </param>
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
    /// Windows says the service is there and between states. It counts as not stopped (after Start the view keeps "starting up" for
    /// <see cref="StartPatience"/>), and it is not running either, so it is never said to be up with a status that cannot be read.
    /// </summary>
    public void NoteChanging()
    {
        NoteStopped(false);
        _changing = true;
    }

    /// <summary>
    /// Windows says the service is there and paused, which it is told only when a person pauses sharing: "Paused" with Continue sharing, at once (no grace: nothing changes by itself),
    /// until a reading, an accepted Start or another answer from Windows.
    /// </summary>
    public void NotePaused()
    {
        NoteStopped(false);
        _paused = true;
    }

    /// <summary>Windows accepted a Continue: what it said about a pause before that is out of date. Does nothing when Windows had not said it was paused.</summary>
    public void NoteContinueAccepted() => _paused = false;

    /// <summary>True while Windows has said the service is stopped and nothing has answered or been pressed since: the window asks again sooner then, so "Not running" does not outlast the stop.</summary>
    public bool IsStopped => _stopped;

    /// <summary>
    /// True while the window should ask Windows at every poll: it shows a stopped service, and Puddle Jumper started less than <see cref="SignInGrace"/> ago or Windows said the service
    /// starts by itself soon, when a service set to start after Windows may begin at any moment. After that a service that is still stopped is stopped for good, and the usual slower asking is
    /// enough (no process every few seconds for ever).
    /// </summary>
    public bool WatchesForStart(DateTimeOffset now) => _stopped && (_startsSoon || (_began is { } began && now - began < SignInGrace));
}
