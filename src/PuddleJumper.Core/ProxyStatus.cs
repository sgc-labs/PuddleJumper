// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>What the window and the tray both show for the proxy at one moment.</summary>
public sealed record ProxyView(SnowflakeReading? Reading, SnowflakeSummary Summary, ControlAction Action, DateTimeOffset Taken)
{
    /// <summary>This account has never started sharing, so its Start belongs in the window, which asks about Tor first: the tray offers none.</summary>
    public bool StartsInWindow { get; init; }

    /// <summary>The hourly numbers, where sharing is on and its folder is closed to this account; otherwise null.</summary>
    public SharedNumbers? Shared { get; init; }

    /// <summary>The two figures to show, or null when nothing is known to show.</summary>
    public IReadOnlyList<SnowflakeSummary.Figure>? Figures => Reading is { } reading ? SnowflakeSummary.Figures(reading) : Shared is { } shared ? SnowflakeSummary.Figures(shared) : null;

    /// <summary>The same, but none before the first Start or after a lost count: the zeros would say that nobody had connected.</summary>
    public IReadOnlyList<SnowflakeSummary.Figure>? Counted => Summary.IsFirstStart || Summary.IsCountLost ? null : Figures;
}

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
    /// Whether this Windows account can become the one that sees the numbers and settings, where none does: an administrator who approves with this same account.
    /// Not under Windows' administrator protection, where the account that approves is another one.
    /// </summary>
    public bool AccountCanBeNamed { get; init; }

    /// <summary>
    /// Whether Windows lets this account start and stop sharing, asked only when such a button would be shown. The setup program lets everyone signed in at the PC;
    /// sharing an earlier version set up lets only the account that did, until it is updated.
    /// </summary>
    public Func<bool> MayControl { get; init; } = () => true;

    /// <summary>Whether this Windows account has started or stopped sharing before. Until then a stop that says no time is <see cref="SnowflakeSummary.ReadyToStart"/>.</summary>
    public Func<bool> HasShared { get; init; } = () => true;

    /// <summary>
    /// Whether this Windows account has started sharing before. Until then a Start asks about Tor first. An account that only stopped sharing has not been asked.
    /// </summary>
    public Func<bool> HasStarted { get => _hasStarted ?? HasShared; init => _hasStarted = value; }

    /// <summary>Remembers <see cref="HasStarted"/> for this Windows account: called when Windows has taken its Start.</summary>
    public Action RememberStarted { get; init; } = () => { };

    /// <summary>Remembers <see cref="HasShared"/> for this Windows account: called when Windows has taken its Stop.</summary>
    public Action RememberStopped { get; init; } = () => { };

    /// <summary>Looks at this PC while sharing is on, for the notices about it; null to say nothing of it.</summary>
    public PcWatch? Pc { get; init; }

    private readonly Func<bool>? _hasStarted;

    private DateTimeOffset _startPressed = DateTimeOffset.MinValue;
    private bool _pressing;
    private int _pressesWaiting;
    private ProxyView? _beforePress;
    private DateTimeOffset? _began;
    private bool _notInstalled;
    private SharingProgramState _program = SharingProgramState.Unknown;
    private ServiceDetails _details = ServiceDetails.None;
    private bool _programBlocked;
    private bool _securityOpened;   // Windows Security was opened from the app since then
    private bool _stopped;
    private bool _startsSoon;
    private bool _serviceUp;
    private bool _changing;   // up only in that it is not stopped: between states, so not yet (or no longer) on
    private bool _paused;     // up, and stopped: by a person, or until one looks at what was lost
    private bool _didNotStart;   // the sharing program did not take the last Start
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
        bool unpressed = _startPressed == DateTimeOffset.MinValue && !_notInstalled && !IsProgramMissing && !_programBlocked && !_pressing
            && !(_details.Closed && _serviceUp && !_changing);   // on, and no reading can come: that is all there is to know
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
        // A reading of the stop a press is ending is older than the press.
        bool before = _pressing && reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals };
        // Starting up during the grace after an accepted Start, and for StartPatience while Windows says the service is up.
        // A press Windows has not answered yet also counts: earlier answers were about a service nobody had asked to start.
        bool starting = before || (reading is null
            && (_pressing || (!_paused && now - _startPressed < StartGrace) || (_startPressed > DateTimeOffset.MinValue && _serviceUp && !_details.Closed && !_paused && now - _startPressed < StartPatience)));
        // Started, accepted, and still no answer once the grace is over: it did not stay on (unless Windows says it is up: "silent", below).
        bool gone = reading is null && !starting && _startPressed > DateTimeOffset.MinValue;
        if (reading is { State: not ProxyState.PausedByUser } && !before) { _didNotStart = false; }
        if (reading is not null && !before)
        {
            _startPressed = DateTimeOffset.MinValue;
            _pressing = false;   // it answered: what the press comes to no longer changes what is shown
            _pressesWaiting = 0;
            _beforePress = null;
            _notInstalled = false;
            if (IsProgramMissing || IsLeftBehind) { _program = SharingProgramState.Unknown; }   // it answers, so it is there
            _programBlocked = false;
            _stopped = false;
            _startsSoon = false;
            _serviceUp = false;
            _paused = false;
            _details = ServiceDetails.None;
            _windowShowsWhatWindowsSaid = false;
            _trayShowsWhatWindowsSaid = false;
        }
        bool notSetUp = reading is null && _notInstalled;
        // The service is there with no folder or no settings it can read, Windows put it back without its identity, or its program's replacement was cut short: it cannot run as it is.
        bool damaged = reading is null && (IsLeftBehind || (_stopped && (_details.SettingsDamaged || _details.NoIdentity || _program == SharingProgramState.NeedsRepair))) && !notSetUp && !starting;
        // The service's program is gone: nothing can start until it is put back, so say and offer that before a press outcome.
        bool missing = reading is null && IsProgramMissing && !notSetUp && !starting && !damaged;
        bool off = reading is null && _stopped && _details.SwitchedOff && !notSetUp && !starting && !damaged && !missing;
        // An antivirus would not let it run: allowing it is the fix, offered until a reading, an accepted Start or Check again. A program that is gone
        // outranks it: putting it back comes first.
        bool blocked = reading is null && _programBlocked && !notSetUp && !starting && !damaged && !missing && !off;
        // A person stopped it: Windows says so without the page, and a service that is not running yet has the stop on file.
        bool paused = reading is null && (_paused || (_stopped && _details.Stop is { There: true })) && !starting && !notSetUp && !damaged && !missing && !off && !blocked;
        // The service is up but the page does not answer: not "Not running", and Start would not help. Whether it shares is unknown.
        bool silent = reading is null && _serviceUp && !_changing && !paused && !starting && !notSetUp && !damaged && !missing && !blocked;
        // Windows starts it shortly, and whether it then shares cannot be seen from this account: nothing is claimed.
        bool unseen = reading is null && startsSoon && _details.Closed && !paused && !starting && !notSetUp && !damaged && !missing && !off && !blocked;
        // The sharing program did not take the last Start. Where the reason is known, the stop's own words say it.
        bool refused = _didNotStart && !starting && (paused || reading is { State: ProxyState.PausedByUser }) && (reading?.Stop ?? _details.Stop) is not { SettingsReset: true };
        SnowflakeSummary summary = notSetUp ? SnowflakeSummary.ReadyToStart
            : starting ? SnowflakeSummary.StartingUp
            : refused ? SnowflakeSummary.DidNotStart
            : damaged ? SnowflakeSummary.NeedsPuttingRight   // before a reset, which is said next: the button cannot start sharing then
            : missing ? (_program == SharingProgramState.NoCopy ? SnowflakeSummary.ProgramAndCopyMissing : SnowflakeSummary.ProgramMissing)
            : off ? SnowflakeSummary.SwitchedOff
            : blocked ? (_securityOpened ? SnowflakeSummary.ProgramBlockedOpened : SnowflakeSummary.ProgramBlocked)
            : paused ? StoppedOrNew(_details.Stop)
            : silent ? (_details.Closed ? SnowflakeSummary.SharingWithoutNumbers : SnowflakeSummary.OnButSilent)
            : unseen ? SnowflakeSummary.Looking
            : gone ? SnowflakeSummary.NotStaying
            : reading is null && startsSoon ? SnowflakeSummary.StartingSoon
            : reading is null && mayStartByItself ? SnowflakeSummary.NotRunningYet
            : reading is { State: ProxyState.PausedByUser } ? StoppedOrNew(reading.Stop)
            : reading is { State: ProxyState.PausedForLostTotals } ? StoppedOrNew(new StopFound(true, TotalsLost: true))
            : SnowflakeSummary.Of(reading, now);
        // After a settings reset nothing but a save lets sharing start again, whichever account asks.
        bool reset = summary.Headline == SnowflakeSummary.SettingsWereReset.Headline;
        // A silent service may still be sharing, so Stop stays on offer: it is never wrong, and it is the one way to be sure it is not sharing.
        ControlAction action = starting || unseen ? ControlAction.None
            : notSetUp || damaged || off ? ControlAction.PutRight
            : missing ? (_program == SharingProgramState.NoCopy ? ControlAction.GetUpdate : ControlAction.PutRight)
            : blocked ? (_securityOpened ? ControlAction.CheckAgain : ControlAction.OpenSecurity)
            : reset ? ControlAction.OpenSettings
            : paused ? ControlAction.Start
            : silent ? ControlAction.Stop
            : SnowflakeServiceControl.ActionFor(reading);
        ProxyView view = Offered(reading, summary, action, now);
        bool settingsAsk = AccountCanBeNamed && !_settingsRefused && _details is { Closed: true, NobodyNamed: true } && !notSetUp && !damaged && !missing && !off;   // where something has to be put right, Start sharing comes first
        // After a reset any administrator may open Settings and save, so it is there whoever is named for sharing.
        if (reading is null && (notSetUp || damaged || _details.Closed) && !unseen && view.Action != ControlAction.OpenSettings) { view = view with { Summary = view.Summary with { HasNoSharingHere = true, SettingsAskFirst = settingsAsk } }; }   // last: the words for this account are found by the state's own summary
        if (_details.NoPlaceForNumbers && view.Summary.More == SnowflakeSummary.HourlyMore) { view = view with { Summary = view.Summary with { More = SnowflakeSummary.NeverNumbersMore } }; }
        if (view.Summary is { SettingsAskFirst: true, More: SnowflakeSummary.HourlyMore or SnowflakeSummary.NeverNumbersMore }) { view = view with { Summary = view.Summary with { More = SnowflakeSummary.OpenSettingsMore } }; }
        // The hourly numbers, only while sharing is on: a stop would leave them standing for an hour or two and then take them away.
        if (silent && _details is { Closed: true, Numbers: { } numbers }) { view = view with { Shared = numbers, Summary = SnowflakeSummary.WithNumbers(view.Summary, numbers) }; }
        if (view.Action is ControlAction.Start or ControlAction.PutRight && !HasStarted()) { view = view with { StartsInWindow = true }; }
        bool sharing = !before && (reading is { State: ProxyState.Running } || (silent && _details.Closed));
        if (Pc is not null && sharing) { view = view with { Summary = PcNotices.Apply(view.Summary, reading, sharing, Pc.Look(PcNotices.Failing(reading) != FailingTraffic.None, now), AccountCanApprove) }; }
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>A stop as this account gets it: one that says no time, on an account that never shared, is the setup program's own, before the first Start.</summary>
    private SnowflakeSummary StoppedOrNew(StopFound? stop) =>
        stop is { SettingsReset: true } && !HasShared() ? SnowflakeSummary.SettingsWereReset with { More = SnowflakeSummary.SettingsWereReset.More + "\r\n\r\n" + SnowflakeSummary.FirstStartLine + "\r\n\r\n" + SnowflakeSummary.FirstStartMore } :   // nor is what sharing means left out
        stop is { TotalsLost: true } && !HasShared() ? SnowflakeSummary.TotalsWereLost with { More = SnowflakeSummary.TotalsWereLost.More + "\r\n\r\n" + SnowflakeSummary.FirstStartLine + "\r\n\r\n" + SnowflakeSummary.FirstStartMore } :
        stop is not { There: false } and not { Since: not null } and not { TimeNotKnown: true } && !HasShared() ? SnowflakeSummary.ReadyToStart
        : stop is not null || StopLasts is true ? SnowflakeSummary.Stopped(stop)
        : StopLasts is null ? SnowflakeSummary.StoppedForNow : SnowflakeSummary.StoppedUntilARestart;

    /// <summary>
    /// Whether the sharing program in use keeps a stop through a restart: no for an earlier version's, null where that is not known. Where a look
    /// cannot tell, an account that may start and stop sharing is taken to have the program that keeps a stop, since everyone signed in may only once that is in use; one that may not is
    /// told nothing about it. The account an earlier version was set up for may too, but it can read the folder, so a look tells it.
    /// </summary>
    private bool? StopLasts => _program switch
    {
        SharingProgramState.UpdateReady => false,
        SharingProgramState.Different => null,
        _ => MayControl() ? true : null,
    };

    /// <summary>
    /// The view as this account gets it. A standard account is not offered what needs an administrator, nor any account Start or Stop without Windows' right to them; the text says
    /// what happens instead. For an administrator Start becomes <see cref="ControlAction.PutRight"/> where a plain start would leave something as it should not stay: an earlier
    /// sharing program in place, its folder open to others, or no right for this account. That no account may read the numbers is no reason to ask: sharing works without them.
    /// </summary>
    private ProxyView Offered(SnowflakeReading? reading, SnowflakeSummary summary, ControlAction action, DateTimeOffset now)
    {
        if (AccountCanApprove)
        {
            bool old = _program is SharingProgramState.UpdateReady or SharingProgramState.NeedsRepair or SharingProgramState.Different or SharingProgramState.OpenToOthers
                || (_details.Closed && summary.Headline == SnowflakeSummary.NotStaying.Headline);   // nothing here can say that its settings are damaged, and the helper mends them
            if (action == ControlAction.Start && (old || !MayControl())) { action = ControlAction.PutRight; }
            else if (action == ControlAction.Stop && !MayControl()) { return new(reading, summary.WithoutTheButtons(), ControlAction.None, now); }
            return new(reading, summary, action, now);
        }
        if (summary.More == SnowflakeSummary.PausedOnMeteredMore) { summary = summary.NeedingAnAdministrator(); }
        if (action is ControlAction.PutRight or ControlAction.OpenSettings) { return new(reading, summary.NeedingAnAdministrator(), ControlAction.None, now); }
        if (action is ControlAction.Start or ControlAction.Stop && !MayControl()) { return new(reading, summary.WithoutTheButtons(), ControlAction.None, now); }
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
        _didNotStart = false;
        if (_pressing) { return Current!; }
        _beforePress = Current;
        _pressing = true;
        return ShowCore(Current?.Reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals } stopped ? stopped : null, at, mayStartByItself: false);   // the numbers of stopped sharing stay on show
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

    /// <summary>
    /// Windows took a Start press and the sharing program did not (<see cref="ControlResult.DidNotStart"/>): said until the next press, or until the service does something
    /// else. Call it after <see cref="NoteStartNotAccepted"/>. Nothing changes while another press is still waiting.
    /// </summary>
    /// <returns>What to show.</returns>
    public ProxyView? NoteDidNotStart(DateTimeOffset at)
    {
        if (_pressing) { return Current; }
        SnowflakeReading? stopped = Current?.Reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals } reading ? reading : null;
        if (stopped is null) { NotePaused(); }   // Windows said so last
        _didNotStart = true;
        return ShowCore(stopped, at, mayStartByItself: false);
    }

    /// <summary>True while a Start press is waiting for Windows' answer (so it is "Starting up"), including another press when one was just turned away.</summary>
    public bool IsStartWaiting => _pressing;

    /// <summary>How many Start presses Windows has accepted: what was learned about the service before the latest one is out of date.</summary>
    public int StartsAccepted { get; private set; }

    /// <summary>True while Windows has said the service is up (starting, running or paused) and nothing has answered or been pressed since.</summary>
    public bool IsServiceUp => _serviceUp;

    /// <summary>Whether the settings were reset and nobody has saved them since, as the last look found it: nothing is shared before that.</summary>
    public bool WaitsForSettings => _details.Stop is { SettingsReset: true };

    /// <summary>Whether <paramref name="now"/> is still within <see cref="SignInGrace"/> of the first thing this was told or asked.</summary>
    public bool InSignInGrace(DateTimeOffset now) => _began is not { } began || now - began < SignInGrace;

    /// <summary>Starting was accepted at this time.</summary>
    public void NoteStartAccepted(DateTimeOffset at)
    {
        RememberStarted();
        StartsAccepted++;
        _didNotStart = false;
        _pressing = false;
        _pressesWaiting = 0;
        _beforePress = null;
        _startPressed = at;
        _notInstalled = false;
        if (IsProgramMissing || IsLeftBehind) { _program = SharingProgramState.Unknown; }   // Windows found the program to start
        _programBlocked = false;   // and ran it
        _stopped = false;
        _startsSoon = false;
        _paused = false;
        _details = _details with { SwitchedOff = false, StartsSoon = false, Stop = null };
        _serviceUp = false;   // what Windows said before the press is no longer news: only an answer after it says whether the service is up
    }

    /// <summary>Windows says there is no proxy on this PC: until a reading arrives, nothing is offered to start.</summary>
    public void NoteNotInstalled()
    {
        _notInstalled = true;
        _didNotStart = false;
        _details = ServiceDetails.None;
    }

    /// <summary>
    /// What more is known of a service that is there (<see cref="SnowflakeServiceControl.DetailsAsync"/>), told before its state is (<see cref="NoteStopped"/>,
    /// <see cref="NotePaused"/>, <see cref="NoteChanging"/>). A reading ends it.
    /// </summary>
    public void NoteDetails(ServiceDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        _details = details;
        _notInstalled = false;
    }

    private bool _settingsRefused;

    /// <summary>
    /// The helper could not open the numbers and settings to this account. This account sees only the service's rules; the helper also reads the folder's, and
    /// they may name somebody. The same press would fail the same way, so it is not offered again until Puddle Jumper is opened again.
    /// </summary>
    public void NoteSettingsRefused() => _settingsRefused = true;

    /// <summary>True once Windows has said the numbers and settings are closed to this account, until a reading arrives.</summary>
    public bool IsClosed => _details.Closed;

    /// <summary>True once Windows has said there is no proxy on this PC, until a reading arrives or Start is accepted.</summary>
    public bool IsNotInstalled => _notInstalled;

    /// <summary>
    /// Records what a look at the sharing program found: gone, half replaced, an earlier one, or the one this version comes with. One that is gone is said while nothing answers, with
    /// no grace; an earlier one changes only what Start does. A look that could not tell changes nothing.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteProgram(SharingProgramState state)
    {
        if (state == SharingProgramState.Unknown || state == _program) { return false; }
        _program = state;
        return true;
    }

    /// <summary>True while the sharing program is known to be gone (<see cref="NoteProgram"/>), until a reading arrives or Start is accepted.</summary>
    public bool IsProgramMissing => _program is SharingProgramState.Missing or SharingProgramState.NoCopy;

    /// <summary>True while the service is known to be there, stopped, without its folder.</summary>
    public bool IsLeftBehind => _program == SharingProgramState.NotSetUp && _stopped && !_notInstalled;

    /// <summary>
    /// Records whether an antivirus blocked the sharing program (Start answered <see cref="ControlResult.ProgramBlocked"/>).
    /// While nothing answers, the summary is <see cref="SnowflakeSummary.ProgramBlocked"/> with <see cref="ControlAction.OpenSecurity"/>, unless the program is also missing, which comes first.
    /// A reading, an accepted Start or Check again clears it.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteProgramBlocked(bool blocked)
    {
        bool changed = _programBlocked != blocked || (blocked && _securityOpened);
        _programBlocked = blocked;
        _securityOpened = false;
        return changed;
    }

    /// <summary>
    /// Windows Security was opened from the app while an antivirus blocks the sharing program: from now on the words say where in it, and Check again leads. A look that finds the
    /// program allowed, or a Start that is blocked again, ends it.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteSecurityOpened()
    {
        if (!_programBlocked || _securityOpened) { return false; }
        return _securityOpened = true;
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
        _didNotStart = false;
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
    /// Windows says the service is paused: a person stopped sharing, or it waits until one looks at what was lost (<see cref="ServiceDetails.Stop"/> says which, where this
    /// account can tell). Shows that at once, until a reading, an accepted Start or another answer from Windows.
    /// </summary>
    public void NotePaused()
    {
        bool didNotStart = _didNotStart;
        NoteStopped(false);
        _paused = true;
        _didNotStart = didNotStart;   // still where that Start left it
    }

    /// <summary>Windows would not start it: the service is switched off.</summary>
    public void NoteSwitchedOff()
    {
        NoteStopped(true);
        _details = _details with { SwitchedOff = true, StartsSoon = false };
    }

    /// <summary>The person's Stop was done, now: what is known of the stop until the next look.</summary>
    public void NoteStopDone(DateTimeOffset at)
    {
        RememberStopped();
        NotePaused();
        _didNotStart = false;
        _details = _details with { Stop = _details.Closed || StopLasts is null ? null : StopLasts is true ? new StopFound(true, at) : new StopFound(false) };
    }

    /// <summary>True after Windows said the service is stopped, until something answers or is pressed; the window polls faster then.</summary>
    public bool IsStopped => _stopped;

    /// <summary>
    /// True while the window should ask Windows at every poll: it shows a stopped service, and Puddle Jumper started less than <see cref="SignInGrace"/> ago or Windows said the service
    /// starts by itself soon, when a service set to start after Windows may begin at any moment. After that a service that is still stopped is stopped for good, and the usual slower asking is
    /// enough (no process every few seconds for ever).
    /// </summary>
    public bool WatchesForStart(DateTimeOffset now) => _stopped && (_startsSoon || (_began is { } began && now - began < SignInGrace));
}
