// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What the window and the tray both show for the proxy at one moment.</summary>
public sealed record ProxyView(SnowflakeReading? Reading, SnowflakeSummary Summary, ControlAction Action, DateTimeOffset Taken)
{
    /// <summary>This account has never started sharing: its Start belongs in the window, which asks about Tor first.</summary>
    public bool StartsInWindow { get; init; }

    /// <summary>The hourly numbers, where sharing is on and its folder is closed to this account; else null.</summary>
    public SharedNumbers? Shared { get; init; }

    public IReadOnlyList<SnowflakeSummary.Figure>? Figures => Reading is { } reading ? SnowflakeSummary.Figures(reading) : Shared is { } shared ? SnowflakeSummary.Figures(shared) : null;

    /// <summary>None before the first Start or after a lost count: the zeros would say that nobody had connected.</summary>
    public IReadOnlyList<SnowflakeSummary.Figure>? Counted => Summary.IsFirstStart || Summary.IsCountLost ? null : Figures;
}

/// <summary>What the app knows about the proxy between readings, so the window and the tray agree. Used from the UI thread.</summary>
public sealed class ProxyStatus
{
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long no answer still means "starting up" after an accepted Start, while Windows says the service is starting or running. One
    /// that was already starting (Windows started it itself, or Start got error 1056) can take longer than the normal grace, and "Did not
    /// stay on" would then be wrong. If Windows says it is stopped, the normal grace applies.
    /// </summary>
    public static readonly TimeSpan StartPatience = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long no answer means "checking" and not "not running" after Puddle Jumper starts: the service can start a minute or two after
    /// Windows, and the app at sign-in. By the clock, not by poll count, because the tray and window poll at different rates.
    /// </summary>
    public static readonly TimeSpan SignInGrace = TimeSpan.FromMinutes(3);

    /// <summary>The same for an open window: someone who opened it by hand should not wait minutes with nothing to press.</summary>
    public static readonly TimeSpan WindowPatience = TimeSpan.FromSeconds(15);

    /// <summary>False only for a standard account, which gets no button that could only refuse.</summary>
    public bool AccountCanApprove { get; init; } = true;

    /// <summary>
    /// Whether this account can become the one that sees the numbers and settings, where none does. Not under Windows' administrator
    /// protection, where the account that approves is another one.
    /// </summary>
    public bool AccountCanBeNamed { get; init; }

    /// <summary>
    /// Asked only when a Start or Stop button would be shown. The setup program lets everyone signed in at the PC; sharing an earlier
    /// version set up lets only the account that did, until it is updated.
    /// </summary>
    public Func<bool> MayControl { get; init; } = () => true;

    /// <summary>
    /// Whether this account has started or stopped sharing before. Until then a stop that says no time is
    /// <see cref="SnowflakeSummary.ReadyToStart"/>.
    /// </summary>
    public Func<bool> HasShared { get; init; } = () => true;

    /// <summary>
    /// Whether this account has started sharing before. Until then a Start asks about Tor first: an account that only stopped sharing has
    /// not been asked.
    /// </summary>
    public Func<bool> HasStarted { get => _hasStarted ?? HasShared; init => _hasStarted = value; }

    /// <summary>Called when Windows has taken this account's Start.</summary>
    public Action RememberStarted { get; init; } = () => { };

    /// <summary>Called when Windows has taken this account's Stop.</summary>
    public Action RememberStopped { get; init; } = () => { };

    /// <summary>For the notices about this PC while sharing is on; null for none.</summary>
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
    private bool _securityOpened;
    private bool _stopped;
    private bool _startsSoon;
    private bool _serviceUp;
    private bool _changing;   // between states: not stopped, but not yet (or no longer) on
    private bool _paused;     // up, and stopped: by a person, or until one looks at what was lost
    private bool _didNotStart;   // the sharing program did not take the last Start
    private bool _windowShowsWhatWindowsSaid;   // a stopped or a paused service, from Windows and not from a reading
    private bool _trayShowsWhatWindowsSaid;
    private bool _shownReading;
    private bool _everRead;
    private int _misses;

    /// <summary>Raised when a new view is worked out.</summary>
    public event Action<ProxyView>? Changed;

    public ProxyView? Current { get; private set; }

    /// <summary>
    /// A poll's answer. Null when what is shown should stay: the first miss after a good reading, or no answer yet within
    /// <see cref="SignInGrace"/> of the start. After <see cref="WindowPatience"/> an open window (<paramref name="forWindow"/>) is told
    /// that sharing is not ready yet, with Start sharing; that view is the window's alone (it is not <see cref="Current"/> and does not
    /// raise <see cref="Changed"/>), so the tray keeps its "Checking". A "Not running" that Windows' "stopped" gave does not stay once
    /// Windows says otherwise: a service set to start after Windows reads as stopped until its delay is over.
    /// </summary>
    public ProxyView? Observe(SnowflakeReading? reading, DateTimeOffset now, bool forWindow = false)
    {
        _began ??= now;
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
            // the tray's "Not running" or "Paused" was for a service that is so no longer
            if (wasSaid && !forWindow) { return ShowLooking(now); }
            if (forWindow && now - _began.Value >= WindowPatience)
            {
                // Windows says it is up, so there is nothing to start: the window only asks for a minute.
                return _serviceUp
                    ? Offered(null, SnowflakeSummary.NotAnsweringYet.WithoutTheButtons(), ControlAction.None, now)
                    : Offered(null, SnowflakeSummary.NotAnsweringYet, ControlAction.Start, now);
            }
            return wasSaid ? new ProxyView(null, SnowflakeSummary.Looking, ControlAction.None, now) : null;
        }
        _misses = 0;
        _shownReading = reading is not null;
        _everRead |= reading is not null;
        // In the first minutes the text adds that sharing may still start by itself.
        bool stoppedView = reading is null && _stopped && unpressed;
        bool said = stoppedView || (reading is null && _paused);
        if (forWindow) { _windowShowsWhatWindowsSaid = said; } else { _trayShowsWhatWindowsSaid = said; }
        return ShowCore(reading, now, mayStartByItself: stoppedView && inGrace, startsSoon: stoppedView && _startsSoon);
    }

    /// <summary>The view for a reading, with no tolerance for a miss.</summary>
    public ProxyView Show(SnowflakeReading? reading, DateTimeOffset now) => ShowCore(reading, now, mayStartByItself: false);

    private ProxyView ShowCore(SnowflakeReading? reading, DateTimeOffset now, bool mayStartByItself, bool startsSoon = false)
    {
        // Older than the press.
        bool before = _pressing && reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals };
        // A press Windows has not answered yet also counts: earlier answers were about a service nobody had asked to start.
        bool starting = before || (reading is null
            && (_pressing || (!_paused && now - _startPressed < StartGrace) || (_startPressed > DateTimeOffset.MinValue && _serviceUp && !_details.Closed && !_paused && now - _startPressed < StartPatience)));
        // Unless Windows says it is up: "silent", below.
        bool gone = reading is null && !starting && _startPressed > DateTimeOffset.MinValue;
        if (reading is { State: not ProxyState.PausedByUser } && !before) { _didNotStart = false; }
        if (reading is not null && !before)
        {
            _startPressed = DateTimeOffset.MinValue;
            _pressing = false;   // what the press comes to no longer changes what is shown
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
        // No folder or no settings the service can read, put back by Windows without its identity, or its program's replacement cut short:
        // it cannot run as it is.
        bool damaged = reading is null && (IsLeftBehind || (_stopped && (_details.SettingsDamaged || _details.NoIdentity || _program == SharingProgramState.NeedsRepair))) && !notSetUp && !starting;
        // Nothing can start until the program is put back, so this comes before a press outcome.
        bool missing = reading is null && IsProgramMissing && !notSetUp && !starting && !damaged;
        bool off = reading is null && _stopped && _details.SwitchedOff && !notSetUp && !starting && !damaged && !missing;
        // Offered until a reading, an accepted Start or Check again. A program that is gone comes first: it has to be put back.
        bool blocked = reading is null && _programBlocked && !notSetUp && !starting && !damaged && !missing && !off;
        // Windows says so without the page, and a service that is not running yet has the stop on file.
        bool paused = reading is null && (_paused || (_stopped && _details.Stop is { There: true })) && !starting && !notSetUp && !damaged && !missing && !off && !blocked;
        // Not "Not running", and Start would not help. Whether it shares is unknown.
        bool silent = reading is null && _serviceUp && !_changing && !paused && !starting && !notSetUp && !damaged && !missing && !blocked;
        // Whether it then shares cannot be seen from this account: nothing is claimed.
        bool unseen = reading is null && startsSoon && _details.Closed && !paused && !starting && !notSetUp && !damaged && !missing && !off && !blocked;
        // Where the reason is known, the stop's own words say it.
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
        // A silent service may still be sharing. Stop is never wrong, and the one way to be sure that it is not.
        ControlAction action = starting || unseen ? ControlAction.None
            : notSetUp || damaged || off ? ControlAction.PutRight
            : missing ? (_program == SharingProgramState.NoCopy ? ControlAction.GetUpdate : ControlAction.PutRight)
            : blocked ? (_securityOpened ? ControlAction.CheckAgain : ControlAction.OpenSecurity)
            : reset ? ControlAction.OpenSettings
            : paused ? ControlAction.Start
            : silent ? ControlAction.Stop
            : SnowflakeServiceControl.ActionFor(reading);
        ProxyView view = Offered(reading, summary, action, now);
        // where something has to be put right, Start sharing comes first
        bool settingsAsk = AccountCanBeNamed && !_settingsRefused && _details is { Closed: true, NobodyNamed: true } && !notSetUp && !damaged && !missing && !off;
        // After a reset any administrator may open Settings and save, whoever is named for sharing.
        // This comes last: the words for this account are found by the state's own summary.
        if (reading is null && (notSetUp || damaged || _details.Closed) && !unseen && view.Action != ControlAction.OpenSettings) { view = view with { Summary = view.Summary with { HasNoSharingHere = true, SettingsAskFirst = settingsAsk } }; }
        if (_details.NoPlaceForNumbers && view.Summary.More == SnowflakeSummary.HourlyMore) { view = view with { Summary = view.Summary with { More = SnowflakeSummary.NeverNumbersMore } }; }
        if (view.Summary is { SettingsAskFirst: true, More: SnowflakeSummary.HourlyMore or SnowflakeSummary.NeverNumbersMore }) { view = view with { Summary = view.Summary with { More = SnowflakeSummary.OpenSettingsMore } }; }
        // Only while sharing is on: a stop would leave them standing for an hour or two and then take them away.
        if (silent && _details is { Closed: true, Numbers: { } numbers }) { view = view with { Shared = numbers, Summary = SnowflakeSummary.WithNumbers(view.Summary, numbers) }; }
        if (view.Action is ControlAction.Start or ControlAction.PutRight && !HasStarted()) { view = view with { StartsInWindow = true }; }
        bool sharing = !before && (reading is { State: ProxyState.Running } || (silent && _details.Closed));
        if (Pc is not null && sharing) { view = view with { Summary = PcNotices.Apply(view.Summary, reading, sharing, Pc.Look(PcNotices.Failing(reading) != FailingTraffic.None, now), AccountCanApprove) }; }
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>A stop that says no time, on an account that never shared, is the setup program's own, before the first Start.</summary>
    private SnowflakeSummary StoppedOrNew(StopFound? stop) =>
        // nor is what sharing means left out
        stop is { SettingsReset: true } && !HasShared() ? SnowflakeSummary.SettingsWereReset with { More = SnowflakeSummary.SettingsWereReset.More + "\r\n\r\n" + SnowflakeSummary.FirstStartLine + "\r\n\r\n" + SnowflakeSummary.FirstStartMore } :
        stop is { TotalsLost: true } && !HasShared() ? SnowflakeSummary.TotalsWereLost with { More = SnowflakeSummary.TotalsWereLost.More + "\r\n\r\n" + SnowflakeSummary.FirstStartLine + "\r\n\r\n" + SnowflakeSummary.FirstStartMore } :
        stop is not { There: false } and not { Since: not null } and not { TimeNotKnown: true } && !HasShared() ? SnowflakeSummary.ReadyToStart
        : stop is not null || StopLasts is true ? SnowflakeSummary.Stopped(stop)
        : StopLasts is null ? SnowflakeSummary.StoppedForNow : SnowflakeSummary.StoppedUntilARestart;

    /// <summary>
    /// Whether the sharing program in use keeps a stop through a restart: no for an earlier version's, null where that is not known. Where
    /// a look cannot tell, an account that may start and stop sharing is taken to have the program that keeps it, since everyone signed in
    /// may only once that is in use. The account an earlier version was set up for may too, but it can read the folder, so a look tells it.
    /// </summary>
    private bool? StopLasts => _program switch
    {
        SharingProgramState.UpdateReady => false,
        SharingProgramState.Different => null,
        _ => MayControl() ? true : null,
    };

    /// <summary>Sharing goes on with a program an earlier version came with, and this account can have it replaced.</summary>
    public bool RunsEarlierProgram =>
        AccountCanApprove && _program == SharingProgramState.UpdateReady && Current is { Action: ControlAction.Stop };

    /// <summary>
    /// The view as this account gets it: nothing that needs an administrator for a standard one, no Start or Stop without Windows' right to
    /// them. For an administrator Start becomes <see cref="ControlAction.PutRight"/> where a plain start would leave an earlier sharing
    /// program or damaged settings in place, or no right for this account.
    /// </summary>
    private ProxyView Offered(SnowflakeReading? reading, SnowflakeSummary summary, ControlAction action, DateTimeOffset now)
    {
        if (AccountCanApprove)
        {
            bool old = _settingsDamaged
                || _program is SharingProgramState.UpdateReady or SharingProgramState.NeedsRepair or SharingProgramState.Different
                // nothing here can say that its settings are damaged, and the helper mends them
                || (_details.Closed && summary.Headline == SnowflakeSummary.NotStaying.Headline);
            if (action == ControlAction.Start && (old || !MayControl())) { action = ControlAction.PutRight; }
            else if (action == ControlAction.Stop && !MayControl()) { return new(reading, summary.WithoutTheButtons(), ControlAction.None, now); }
            return new(reading, summary, action, now);
        }
        if (summary.More == SnowflakeSummary.PausedOnMeteredMore) { summary = summary.NeedingAnAdministrator(); }
        if (action is ControlAction.PutRight or ControlAction.OpenSettings) { return new(reading, summary.NeedingAnAdministrator(), ControlAction.None, now); }
        if (action is ControlAction.Start or ControlAction.Stop && !MayControl()) { return new(reading, summary.WithoutTheButtons(), ControlAction.None, now); }
        return new(reading, summary, action, now);
    }

    /// <summary>"Checking", with nothing offered, so the tray never says "not running" about something not yet asked.</summary>
    public ProxyView ShowLooking(DateTimeOffset now)
    {
        _began ??= now;
        ProxyView view = new(null, SnowflakeSummary.Looking, ControlAction.None, now);
        Current = view;
        Changed?.Invoke(view);
        return view;
    }

    /// <summary>
    /// "Starting up", with nothing offered, until <see cref="NoteStartAccepted"/> or <see cref="NoteStartNotAccepted"/>: neither window nor
    /// tray says "Not running" meanwhile.
    /// </summary>
    public ProxyView NoteStartPressed(DateTimeOffset at)
    {
        // The tray and the window have separate Start buttons, so two presses can overlap: the second's "not taken" must not end the
        // first's "Starting up".
        _pressesWaiting++;
        _didNotStart = false;
        if (_pressing) { return Current!; }
        _beforePress = Current;
        _pressing = true;
        // the numbers of stopped sharing stay on show
        return ShowCore(Current?.Reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals } stopped ? stopped : null, at, mayStartByItself: false);
    }

    /// <summary>
    /// Once no other press is waiting, the view from before the presses is shown again. Nothing happens if no press is under way or the
    /// proxy answered meanwhile.
    /// </summary>
    public void NoteStartNotAccepted()
    {
        if (!_pressing) { return; }
        if (--_pressesWaiting > 0) { return; }
        _pressing = false;
        ProxyView? before = _beforePress;
        _beforePress = null;
        if (before is null) { return; }
        Current = before;
        Changed?.Invoke(before);
    }

    /// <summary>
    /// Windows took the press and the sharing program did not (<see cref="ControlResult.DidNotStart"/>). Said until the next press, or
    /// until the service does something else. Call it after <see cref="NoteStartNotAccepted"/>. Nothing changes while another press is
    /// still waiting.
    /// </summary>
    public ProxyView? NoteDidNotStart(DateTimeOffset at)
    {
        if (_pressing) { return Current; }
        SnowflakeReading? stopped = Current?.Reading is { State: ProxyState.PausedByUser or ProxyState.PausedForLostTotals } reading ? reading : null;
        if (stopped is null) { NotePaused(); }   // Windows said so last
        _didNotStart = true;
        return ShowCore(stopped, at, mayStartByItself: false);
    }

    /// <summary>Also for another press when one was just turned away.</summary>
    public bool IsStartWaiting => _pressing;

    /// <summary>What was learned about the service before the latest accepted Start is out of date.</summary>
    public int StartsAccepted { get; private set; }

    /// <summary>Windows has said the service is up (starting, running or paused) and nothing has answered or been pressed since.</summary>
    public bool IsServiceUp => _serviceUp;

    /// <summary>
    /// The settings were reset and nobody has saved them since, as the last look found it: nothing is shared before that.
    /// </summary>
    public bool WaitsForSettings => _details.Stop is { SettingsReset: true };

    /// <summary>Within <see cref="SignInGrace"/> of the first thing this was told or asked.</summary>
    public bool InSignInGrace(DateTimeOffset now) => _began is not { } began || now - began < SignInGrace;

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
        _serviceUp = false;   // only an answer after the press says whether the service is up
    }

    /// <summary>Until a reading arrives or Start is accepted.</summary>
    public void NoteNotInstalled()
    {
        _notInstalled = true;
        _didNotStart = false;
        _details = ServiceDetails.None;
    }

    /// <summary>
    /// What more is known of a service that is there (<see cref="SnowflakeServiceControl.DetailsAsync"/>). Call it before the service's
    /// state is noted. A reading ends it.
    /// </summary>
    public void NoteDetails(ServiceDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        _details = details;
        _notInstalled = false;
    }

    private bool _settingsRefused;

    /// <summary>
    /// The helper could not open the numbers and settings to this account: it also reads the folder's rules, which this account cannot see
    /// and which may name somebody. The same press would fail the same way, so it is not offered again until Puddle Jumper is opened again.
    /// </summary>
    public void NoteSettingsRefused() => _settingsRefused = true;

    private bool _settingsDamaged;

    /// <summary>
    /// What a helper run said of the saved settings. Damaged ones are written again by Start sharing, whatever the service does meanwhile:
    /// a program that read them before they were damaged goes on, and only the helper can tell.
    /// </summary>
    public void NoteSettings(ElevatedResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Why == ElevatedWhy.SettingsNotUsable) { _settingsDamaged = true; }
        else if (result.Done) { _settingsDamaged = false; }
    }

    /// <summary>Windows has said the numbers and settings are closed to this account, until a reading arrives.</summary>
    public bool IsClosed => _details.Closed;

    /// <summary>Windows has said there is no proxy on this PC, until a reading arrives or Start is accepted.</summary>
    public bool IsNotInstalled => _notInstalled;

    /// <summary>
    /// What a look at the sharing program found. One that is gone is said while nothing answers, with no grace; an earlier one changes only
    /// what Start does. A look that could not tell changes nothing.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteProgram(SharingProgramState state)
    {
        if (state == SharingProgramState.Unknown || state == _program) { return false; }
        _program = state;
        return true;
    }

    /// <summary>Until a reading arrives or Start is accepted.</summary>
    public bool IsProgramMissing => _program is SharingProgramState.Missing or SharingProgramState.NoCopy;

    /// <summary>No folder or no program: the service cannot start by itself, so the first minutes have nothing to wait for.</summary>
    public bool HasNothingToStart => _program is SharingProgramState.NotSetUp or SharingProgramState.NeedsRepair;

    /// <summary>The service is there, stopped, without its folder.</summary>
    public bool IsLeftBehind => _program == SharingProgramState.NotSetUp && _stopped && !_notInstalled;

    /// <summary>
    /// Whether an antivirus blocked the sharing program (Start answered <see cref="ControlResult.ProgramBlocked"/>), until a reading, an
    /// accepted Start or Check again. A program that is also missing is said first.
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
    /// Windows Security was opened from the app: from now on the words say where in it, and Check again leads. A look that finds the
    /// program allowed, or a Start that is blocked again, ends it.
    /// </summary>
    /// <returns>True when this changed what was known.</returns>
    public bool NoteSecurityOpened()
    {
        if (!_programBlocked || _securityOpened) { return false; }
        return _securityOpened = true;
    }

    public bool IsProgramBlocked => _programBlocked;

    /// <summary>
    /// What Windows says about the service. Stopped ends the grace and offers Start at once; in the first minutes the text says sharing may
    /// still start by itself, since a service set to start after Windows reads as stopped until its delay ends. Not stopped restarts the
    /// grace, and after Start keeps "starting up" for <see cref="StartPatience"/>.
    /// </summary>
    /// <param name="startsSoon">Windows will start the service by itself shortly: "Starting soon", with Start still offered.</param>
    public void NoteStopped(bool stopped, bool startsSoon = false)
    {
        _stopped = stopped;
        _startsSoon = stopped && startsSoon;
        _serviceUp = !stopped;
        _changing = false;
        _paused = false;
        _didNotStart = false;
    }

    /// <summary>Between states: not stopped, but not called running either, so it is never reported up with an unreadable status.</summary>
    public void NoteChanging()
    {
        NoteStopped(false);
        _changing = true;
    }

    /// <summary>
    /// A person stopped sharing, or it waits until one looks at what was lost (<see cref="ServiceDetails.Stop"/> says which, where this
    /// account can tell). Shown until a reading, an accepted Start or another answer from Windows.
    /// </summary>
    public void NotePaused()
    {
        bool didNotStart = _didNotStart;
        NoteStopped(false);
        _paused = true;
        _didNotStart = didNotStart;   // still where that Start left it
    }

    /// <summary>Windows would not start the service.</summary>
    public void NoteSwitchedOff()
    {
        NoteStopped(true);
        _details = _details with { SwitchedOff = true, StartsSoon = false };
    }

    /// <summary>What is known of the person's stop until the next look.</summary>
    public void NoteStopDone(DateTimeOffset at)
    {
        RememberStopped();
        NotePaused();
        _didNotStart = false;
        _details = _details with { Stop = _details.Closed || StopLasts is null ? null : StopLasts is true ? new StopFound(true, at) : new StopFound(false) };
    }

    /// <summary>Until something answers or is pressed; the window polls faster then.</summary>
    public bool IsStopped => _stopped;

    /// <summary>
    /// Whether the window should ask Windows at every poll: a stopped service set to start after Windows may begin at any moment, within
    /// <see cref="SignInGrace"/> or once Windows said it starts soon. After that it is stopped for good, and the usual slower asking is
    /// enough.
    /// </summary>
    public bool WatchesForStart(DateTimeOffset now) => _stopped && (_startsSoon || (_began is { } began && now - began < SignInGrace));
}
