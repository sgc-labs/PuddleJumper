// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What the window and tray show: a headline of at most five words, one line of about eight, and a longer explanation behind Learn more.
/// The wording never says "the proxy". See docs\design\puddle-jumper-design.md, section 11.1.
/// </summary>
public sealed record SnowflakeSummary(SummaryLevel Level, string Headline, string Line)
{
    /// <summary>The reason and the detail, which the window keeps behind Learn more.</summary>
    public string More { get; init; } = string.Empty;

    /// <summary>For a screen reader: "Learn more about sharing".</summary>
    public string About { get; init; } = "sharing";

    /// <summary>
    /// Nothing is set up, or the settings and all but the hourly numbers are closed to this Windows account. The window then shows no time
    /// and no Settings.
    /// </summary>
    public bool HasNoSharingHere { get; init; }

    /// <summary>
    /// No account sees the numbers and settings yet and this one may: Settings is there, and Windows asks for permission before it opens.
    /// </summary>
    public bool SettingsAskFirst { get; init; }

    public bool OffersSettings => !IsLooking && (!HasNoSharingHere || SettingsAskFirst);

    /// <summary>
    /// The state's words have to be read before sharing is started, so Start is offered beside them in the window and not in the tray's
    /// menu.
    /// </summary>
    public bool StartsInWindow { get; init; }

    /// <summary>There is nothing to count until sharing is started here for the first time.</summary>
    public bool IsFirstStart { get; init; }

    private const string SupportMore = "If this keeps happening, save a log file from About.";

    private const string Problem = "the problem";

    private const string ServerDidNotAnswer = "A request to the Tor Project failed. This usually clears by itself.";

    /// <summary>A notice about this PC that does not hinder sharing, or null.</summary>
    public PcNotice? Notice { get; init; }

    /// <summary>
    /// The page of Windows' where something that stops or hinders sharing can be put right, or <see cref="NoticeAction.None"/> where this
    /// account cannot, or the place is not known. Null in every other state.
    /// </summary>
    public NoticeAction? Fix { get; init; }

    internal const string NoNewPeople = "New people cannot connect just now.";

    /// <summary>
    /// How many people in a row must fail to connect before the window warns that nobody can reach this PC. With outbound UDP blocked every
    /// match fails (4 of 4 in the test machine, about one every minute and a half), but a stricter home router alone sees some fail too (2
    /// of 6 on one evening), so a short run is not enough.
    /// </summary>
    internal const int UnreachableAfter = 6;

    internal const string UnreachableLine = "People cannot reach this PC just now.";

    /// <summary>For <see cref="ProxyState.PausedUntilSaved"/>. Each reason is one the sharing program meets (state.go).</summary>
    internal const string PausedUntilSavedMore = "The data limit needs that count. The disk may be full, or another program may be using the file.";

    internal const string RaiseTheLimitLine = "Raise the data limit to go on sooner.";

    /// <summary>The PC's date was ahead when the month began, or is behind now. It cannot be told which.</summary>
    internal const string LaterMonthMore = "The month was counted from a date still to come. Check this PC's date.";

    /// <summary>A change of time zone moves a month's start by up to a day.</summary>
    private static bool IsStillToCome(DateTimeOffset? monthStart, DateTimeOffset now) => monthStart > now.AddDays(1);

    /// <summary>
    /// The host reports one state for the month's limit and for the day's share of it, so the totals beside it decide, in the order of
    /// <c>CapHit</c> in snowflake\host\state.go. Neither holds when the totals are missing or a new day or month has just begun: then the
    /// words are true of both. After a change in Settings the host may report the old state beside the new limit for a moment, so the words
    /// can name the wrong one until the next reading.
    /// </summary>
    private static SnowflakeSummary PausedByCap(SnowflakeReading r, DateTimeOffset now)
    {
        const string headline = "Data limit reached", limit = "the data limit";
        if (IsStillToCome(r.PeriodStart, now))
        {
            return new(SummaryLevel.Paused, headline, RaiseTheLimitLine) { More = LaterMonthMore, About = limit };
        }
        long share = r.CapKB / 30;
        if (r.CapKB > 0 && r.PeriodKB >= r.CapKB) { return new(SummaryLevel.Paused, headline, "Sharing continues when the next month starts.") { More = "This month's data limit is used up.", About = limit }; }
        if (share > 0 && r.DayKB >= share) { return new(SummaryLevel.Paused, headline, "Sharing continues at midnight.") { More = "Today's share of the data limit is used.", About = limit }; }
        return new(SummaryLevel.Paused, headline, "Sharing continues at midnight, or when the next month starts.");
    }

    /// <summary>
    /// Windows marks mobile data as metered, and Wi-Fi only when a person turns it on for that network or the network says so. A phone's
    /// hotspot is Wi-Fi, so it is often not marked, and no text may promise it (Microsoft Support, "Metered connections in Windows").
    /// </summary>
    internal const string PausedOnMeteredMore = "It continues on a connection that is not limited. To share anyway, switch off Pause on a limited-data connection in Settings.";

    /// <summary>
    /// The Tor Project asks people not to share while connected to a VPN. Puddle Jumper does not look for one
    /// (<c>docs\for-it-departments.md</c>), so it never says it found one.
    /// </summary>
    public const string VpnMore = "Stop sharing while a VPN is connected. Press Start sharing afterwards.";

    /// <summary>
    /// Visitors connect over UDP. "Many" and not "all": the program also talks to Tor Project, Google and BlackBerry servers.
    /// </summary>
    public const string AddressesMore = "Your firewall may show addresses you do not know. Many are people you are helping.";

    /// <summary>Each is a choice in Settings, so it names Settings.</summary>
    public const string PausesMore = "Sharing pauses on battery, on limited data or at a limit, if Settings says so.";

    public const string WorkingMore = VpnMore + "\r\n\r\n" + PausesMore + "\r\n\r\n" + AddressesMore;

    /// <summary>
    /// For when a Tor Project server did not answer and nobody is connected. Any failed request to the server lands here
    /// (<c>docs\proxy-host-facts.md</c>): a web filter's name server gives this state with the internet working (seen in a VM), as does a
    /// firewall that blocks the sharing program, and an internet provider can block the servers too. With the time it tries again, the
    /// warning's Learn more is at its word budget.
    /// </summary>
    internal const string CheckConnection = "If it lasts an hour, your network, internet provider, firewall or antivirus may be blocking it.";

    /// <summary>
    /// For <see cref="SnowflakeReading.BrokerNameBlocked"/>. It says for whom, never by whom: a name server far away can do it too.
    /// </summary>
    internal const string NameBlockedHeadline = "Sharing is blocked here";

    internal const string NameBlockedMore = "The Tor Project's server is blocked for this PC. A web filter, an antivirus or your internet provider can do this.";

    /// <summary>Before the first reading is in, so it does not say that sharing is not running.</summary>
    public static SnowflakeSummary Looking { get; } = new(SummaryLevel.Paused, "Checking…", string.Empty);

    /// <summary>Nothing is known yet, so no Settings and no button are offered.</summary>
    public bool IsLooking => Equals(Looking);

    /// <summary>
    /// Nothing has answered for a few seconds and Windows has not said sharing is stopped: it may be starting or stuck, so Start sharing is
    /// offered beside it.
    /// </summary>
    public static SnowflakeSummary NotAnsweringYet { get; } = new(SummaryLevel.Paused, "Sharing is not ready yet", "Wait a minute, or press Start sharing.");

    /// <summary>
    /// "Not running" soon after Puddle Jumper started: a service set to start after Windows reads as stopped until its delay is over.
    /// </summary>
    public static SnowflakeSummary NotRunningYet { get; } = new(SummaryLevel.Problem, "Not running", "Press Start sharing.")
    {
        More = "If Windows has just started, sharing may start by itself soon.",
    };

    /// <summary>
    /// Sharing is stopped, but Windows will start it shortly (<see cref="ProxyStatus.NoteStopped"/>). Nothing is wrong, so it is not "Not
    /// running"; Start sharing is still offered for anyone who does not want to wait.
    /// </summary>
    public static SnowflakeSummary StartingSoon { get; } = new(SummaryLevel.Paused, "Starting soon", "You can also start it now.");

    /// <summary>The first moments after the person pressed Start.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up", "This can take a few minutes.");

    /// <summary>
    /// The service is up but its status page does not answer, for example because another program holds the port. Whether it shares is
    /// unknown, so the text claims neither.
    /// </summary>
    public static SnowflakeSummary OnButSilent { get; } = new(SummaryLevel.Warning, "Cannot check sharing", "It may still be on.") { More = SupportMore, About = Problem };

    /// <summary>For a stop that is on file: the sharing program keeps it through a restart (<c>snowflake\host\choice.go</c>).</summary>
    public const string StaysOff = "It stays off until you start it.";

    /// <summary>For a stop that is not on file: an earlier sharing program keeps it only while it runs.</summary>
    internal const string StopEnds = "Stopped until this PC restarts.";

    public static SnowflakeSummary StoppedUntilARestart { get; } = new(SummaryLevel.Paused, "Stopped", StopEnds);

    /// <summary>For an account that cannot tell how long the stop lasts: nothing is promised.</summary>
    public static SnowflakeSummary StoppedForNow { get; } = new(SummaryLevel.Paused, "Stopped", string.Empty);

    /// <summary>A person stopped sharing: never battery, a limited-data connection or the data limit.</summary>
    /// <param name="stop">What the stop's file says, or null when this account cannot tell.</param>
    /// <param name="lasts">As <see cref="ProxyStatus.StopLasts"/>: a stop on file lasts only with a program that reads it.</param>
    public static SnowflakeSummary Stopped(StopFound? stop, bool? lasts = true) => stop switch
    {
        { SettingsReset: true } => SettingsWereReset,
        { TotalsLost: true } => TotalsWereLost,
        { There: false } => StoppedUntilARestart,
        _ when lasts is false => StoppedUntilARestart,
        { Since: { } since } => new(SummaryLevel.Paused, "Stopped", SinceDay(since) + (lasts is true ? " " + StaysOff : string.Empty)),
        _ => lasts is true ? new(SummaryLevel.Paused, "Stopped", StaysOff) : StoppedForNow,
    };

    private static string SinceDay(DateTimeOffset since) =>
        "Since " + since.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture).Replace(' ', (char)0xA0) + ".";

    /// <summary>Told before a person starts sharing for the first time.</summary>
    public const string FirstStartLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>The rest of what a person might refuse over. About answers more, under "Is it safe for me?".</summary>
    public const string FirstStartMore = "The Tor Project's servers see the address too. So do two run by Google and BlackBerry, which tell this PC its address.\r\n\r\n"
        + "What people send is encrypted: Puddle Jumper cannot read it. They cannot reach your files.\r\n\r\n"
        + "Sharing carries on after a restart. There is no data limit unless you set one.\r\n\r\n"
        + "Puddle Jumper opens at sign-in, unless that is turned off.";

    /// <summary>Nobody has started sharing from this Windows account yet.</summary>
    public static SnowflakeSummary ReadyToStart { get; } = new(SummaryLevel.Paused, "Ready to start", FirstStartLine) { More = FirstStartMore, StartsInWindow = true, IsFirstStart = true, About = "how sharing works" };

    /// <summary>
    /// The settings could not be read back and were set again, so a data limit may be gone: sharing waits until they are saved
    /// (<see cref="ProxyStop.SettingsReset"/>), and starts for nobody before that. The tray opens the window for it, where the line is.
    /// </summary>
    public static SnowflakeSummary SettingsWereReset { get; } = new(SummaryLevel.Warning, "Settings were reset", "Sharing waits until they are saved.")
    {
        More = "A data limit may be gone. If you had one, set it again before you save.",
        StartsInWindow = true,
        About = "the reset",
    };

    /// <summary>For a press of Start sharing that ends without starting it.</summary>
    public const string SettingsWereResetSentence = "Settings were reset. Check them in Settings first.";

    /// <summary>The zeros there are then are no figures.</summary>
    public bool IsCountLost => Headline == TotalsWereLost.Headline;

    /// <summary>
    /// A data limit is set and how much of it is used was lost, so sharing waits (<see cref="ProxyState.PausedForLostTotals"/>). A start
    /// counts again from zero, which can take the month over the limit, so the tray does not start sharing: it opens the window, where that
    /// is said.
    /// </summary>
    public static SnowflakeSummary TotalsWereLost { get; } = new(SummaryLevel.Warning, "The data count was lost", "Start sharing to count again from zero.")
    {
        More = "Sharing paused because a data limit was set, and it needs that count.\r\n\r\nData used earlier this month is no longer counted. If you have a data limit, this month can go over it.",
        StartsInWindow = true,
        About = "the lost count",
    };

    /// <summary>For a Windows account that may not open sharing's folder, while sharing is on.</summary>
    internal const string NoNumbersLine = "It may be paused.";

    /// <summary>
    /// For such an account: it sees the hourly numbers, once there are any (<see cref="SharedNumbers"/>), and never how many people are
    /// connected.
    /// </summary>
    internal const string HourlyMore = "How many people you help right now is not shown on this Windows account." + AlsoMore;

    /// <summary>For when the set-up or the update could not make a place for the hourly numbers, so none will come.</summary>
    internal const string NeverNumbersMore = "Numbers are not shown on this Windows account." + AlsoMore;

    /// <summary>For <see cref="SettingsAskFirst"/>.</summary>
    internal const string OpenSettingsMore = "Open Settings to see the numbers on this Windows account." + AlsoMore;

    private const string AlsoMore = "\r\n\r\n" + PausesMore + "\r\n\r\n" + VpnMore;

    /// <summary>The hourly numbers are of that time, not of now.</summary>
    internal static string NumbersUpTo(SharedNumbers numbers) => "Numbers up to " + TimeOf(numbers) + ".";

    public bool IsOnElsewhere => HasNoSharingHere && Headline == SharingWithoutNumbers.Headline;

    /// <summary>
    /// For an account that sees only the hourly numbers. A server that did not answer is said as it was then, never as it is now.
    /// </summary>
    public static SnowflakeSummary WithNumbers(SnowflakeSummary sharing, SharedNumbers numbers)
    {
        ArgumentNullException.ThrowIfNull(sharing);
        ArgumentNullException.ThrowIfNull(numbers);
        return numbers.ServersAnswered == false
            ? sharing with { Line = "The server was not answering at " + TimeOf(numbers) + "." }
            : sharing with { More = NumbersUpTo(numbers) + "\r\n\r\n" + sharing.More };
    }

    /// <summary>When the hourly numbers were written, as a person reads a time.</summary>
    internal static string TimeOf(SharedNumbers numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        return numbers.Written.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
    }

    /// <summary>
    /// Sharing is on, and its numbers are closed to this account. Windows does not say whether sharing paused itself, so the line says it
    /// may have, and nothing is green.
    /// </summary>
    public static SnowflakeSummary SharingWithoutNumbers { get; } = new(SummaryLevel.Paused, "Switched on", NoNumbersLine)
    {
        More = HourlyMore,
        HasNoSharingHere = true,
        About = "this account",
    };

    /// <summary>Start was pressed and accepted, and sharing still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "Did not stay on", "Press Start sharing to try again.") { More = SupportMore, About = Problem };

    /// <summary>
    /// For <see cref="ControlResult.DidNotStart"/>. Learn more is empty: the reason is not known, and the log file does not say it either.
    /// </summary>
    public static SnowflakeSummary DidNotStart { get; } = new(SummaryLevel.Problem, "Sharing did not start", "Puddle Jumper cannot tell why.");

    /// <summary>
    /// The sharing program is gone, for example removed by an antivirus. Start sharing puts it back (<see cref="ControlAction.PutRight"/>).
    /// Allowing it again is done in the antivirus (Microsoft Support, "Protection history in the Windows Security app"; other makers call
    /// it quarantine).
    /// </summary>
    public static SnowflakeSummary ProgramMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.")
    {
        More = RemovedMore,
        About = "the missing program",
    };

    private const string RemovedMore = "An antivirus may have removed it. If it goes again, allow it in your antivirus.";

    /// <summary>
    /// The app's own copy is gone too. Installing again restores it, so the download page is offered
    /// (<see cref="ControlAction.GetUpdate"/>) and never Start.
    /// </summary>
    public static SnowflakeSummary ProgramAndCopyMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.")
    {
        More = RemovedMore,
        About = "the missing program",
    };

    /// <summary>Part of sharing is missing or half replaced. Start sharing puts it right.</summary>
    public static SnowflakeSummary NeedsPuttingRight { get; } = new(SummaryLevel.Problem, "Not running", "Start sharing puts this right.");

    /// <summary>Switched off in Windows or in sharing's settings.</summary>
    public const string SwitchedOffLine = "Sharing is switched off on this PC.";

    /// <summary>As <see cref="SwitchedOffLine"/>. Start sharing switches it on.</summary>
    public static SnowflakeSummary SwitchedOff { get; } = new(SummaryLevel.Paused, "Switched off", "Nobody can connect through this PC.");

    /// <summary>
    /// Only the person can allow a program an antivirus blocked, so Open Windows Security is offered
    /// (<see cref="ControlAction.OpenSecurity"/>). It names another maker's antivirus and links to it (Microsoft Learn, "Use limited
    /// periodic scanning in Microsoft Defender Antivirus"), so the words fit whichever one there is.
    /// </summary>
    public static SnowflakeSummary ProgramBlocked { get; } = new(SummaryLevel.Problem, "Blocked by your antivirus", "Allow " + SnowflakeLayout.ExeName + " in your antivirus.")
    {
        More = SnowflakeLayout.ExeName + " is Puddle Jumper's sharing program. This is likely a false alarm. Windows Security shows which antivirus you have. Allow the file there, under history or quarantine. Then start sharing again.",
        Fix = NoticeAction.WindowsSecurity,
        About = "the antivirus block",
    };

    /// <summary>
    /// Once Windows Security was opened from here: the words say where in it, and Check again leads
    /// (<see cref="ControlAction.CheckAgain"/>).
    /// </summary>
    public static SnowflakeSummary ProgramBlockedOpened { get; } = ProgramBlocked with { Line = "Allow it under history or quarantine." };

    /// <summary>No Windows steps: they differ, and the app cannot tell which account is a standard one.</summary>
    public const string AskAnAdministrator = "Ask whoever set up this PC, or sign in with an administrator account.";

    /// <summary>For a standard account where only an administrator can start sharing.</summary>
    internal const string AdministratorLine = "An administrator of this PC has to start it.";

    /// <summary>For a standard account, whose switch is greyed: who can change it, not an order it cannot follow.</summary>
    internal const string PausedOnMeteredStandardMore = "It continues on a connection that is not limited. To share anyway, an administrator has to switch off Pause on a limited-data connection.";

    /// <summary>
    /// For an account Windows gives no right to start sharing: the words its refusal comes to
    /// (<see cref="SnowflakeServiceControl.Sentence"/>).
    /// </summary>
    internal const string NoRightLine = "Windows does not let this account start it.";

    /// <summary>Under a headline that does not name sharing.</summary>
    internal const string NoRightToShareLine = "Windows does not let this account start sharing.";

    /// <summary>
    /// For a standard account where sharing is missing, damaged or switched off, so no button is offered. Any other state is returned
    /// unchanged.
    /// </summary>
    internal SnowflakeSummary NeedingAnAdministrator()
    {
        if (More == PausedOnMeteredMore) { return this with { More = PausedOnMeteredStandardMore }; }
        if (Headline == ReadyToStart.Headline) { return this with { Headline = "Not sharing yet", Line = AdministratorLine, More = AskAnAdministrator, About = "who can start sharing" }; }
        if (Headline == SettingsWereReset.Headline)
        {
            return this with { Line = "An administrator has to check and save them.", More = "Sharing waits until then. A data limit may be gone.\r\n\r\n" + AskAnAdministrator };
        }
        if (Headline == ProgramMissing.Headline)
        {
            return this with { Line = AdministratorLine, More = RemovedMore + "\r\n\r\n" + AskAnAdministrator };
        }
        return Equals(NeedsPuttingRight) || Equals(SwitchedOff) ? this with { Line = AdministratorLine, More = AskAnAdministrator } : this;
    }

    /// <summary>For an account Windows gives no right to start or stop sharing: no text points to a button that is not there.</summary>
    internal SnowflakeSummary WithoutTheButtons()
    {
        if (Equals(NotAnsweringYet)) { return this with { Line = "Wait a minute." }; }
        if (Equals(NotRunningYet)) { return this with { Line = NoRightLine }; }
        if (Equals(StartingSoon)) { return this with { Line = "Windows will start sharing soon." }; }
        if (Headline is "Not running" or "Did not stay on" or "Stopped") { return this with { Line = NoRightLine, More = string.Empty }; }
        if (Headline == ReadyToStart.Headline) { return this with { Headline = "Not sharing yet", Line = NoRightLine }; }
        if (Headline == TotalsWereLost.Headline) { return this with { Line = NoRightToShareLine }; }
        if (Line == RaiseTheLimitLine) { return this with { Line = "An administrator has to raise the data limit." }; }
        return this with { More = string.Join("\r\n\r\n", More.Split("\r\n\r\n").Where(part => part != VpnMore)) };
    }

    /// <param name="reading">Null when the status page did not answer.</param>
    /// <param name="now">When the reading was taken, for how far off a retry is; defaults to the clock.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading, DateTimeOffset? now = null)
    {
        if (reading is null) { return new(SummaryLevel.Problem, "Not running", "Press Start sharing.") { More = SupportMore, About = Problem }; }
        return reading.State switch
        {
            ProxyState.Starting => StartingUp,
            ProxyState.Running => Running(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedByUser => Stopped(reading.Stop),
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused on battery", "It continues when this PC is plugged in."),
            ProxyState.PausedOnMetered => new(SummaryLevel.Paused, "Paused", "This is a limited-data connection.") { More = PausedOnMeteredMore },
            ProxyState.PausedByCap => PausedByCap(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedForLostTotals => TotalsWereLost,
            ProxyState.PausedUntilSaved => new(SummaryLevel.Warning, "Data count not saved", "Sharing continues once it can be saved.") { More = PausedUntilSavedMore, About = "the data count" },
            ProxyState.Off => SwitchedOff,
            ProxyState.Error => new(SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.") { More = SupportMore, About = Problem },
            _ => new(SummaryLevel.Warning, "Cannot check sharing", "It may still be on. Update Puddle Jumper to see."),
        };
    }

    /// <summary>A figure in the main window.</summary>
    /// <param name="Label">"Today", "This month" or "Since 5 Dec". It always carries the unit and time: at a large text size the line under
    /// it can scroll out of view, and the number must not read as people connected now. It says connections, not people: one person can
    /// make several.</param>
    /// <param name="Number">Connections that ended in that time, plus those open now.</param>
    /// <param name="Detail">Data this PC sent and received, such as "350 KB data used".</param>
    /// <param name="Spoken">What a screen reader says for the whole figure.</param>
    public sealed record Figure(string Label, string Number, string Detail, string Spoken)
    {
        public string Data { get; init; } = string.Empty;
    }

    /// <summary>
    /// Two figures: today, then since the current period started. The data includes connections still open
    /// (<c>docs\proxy-host-facts.md</c>), so it stands beside the count and never as "N finished, X". The proxy counts a connection when it
    /// ends, so the people connected now are added, or a first-time sharer sees "Helping 2 people" beside "0 connections". It reports at
    /// most 10 seconds after one ends, and until then the figures are one lower. The second figure says "this month" from the period's
    /// start, or "since" the later time the proxy's totals were first made. A proxy that gives no such time (the 0.8.0 beta's), or one
    /// later than now, keeps the period's start.
    /// </summary>
    public static IReadOnlyList<Figure> Figures(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        DateTimeOffset now = DateTimeOffset.Now;
        string since = "this month";
        string spoken = since;
        if (reading.PeriodStart is { } start && start <= now.AddDays(1))   // a later start is a clock that was ahead
        {
            // A totals time later than now means the clock was ahead then: it would say counting began after it did.
            bool later = reading.TotalsSince is { } made && made > start && made <= now;
            DateTimeOffset from = later ? reading.TotalsSince!.Value : start;
            string date = from.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
            // A date for the period's own start read as the day sharing began. The screen reader still says it.
            if (later) { since = "since " + date; spoken = since; }
            else { spoken = "this month, from " + date; }
        }
        long open = reading.State == ProxyState.Running ? Math.Max(0, reading.ClientsNow) : 0;
        return [Figure1("today", "today", Plus(reading.DayConnections, open), reading.DayKB), Figure1(since, spoken, Plus(reading.PeriodConnections, open), reading.PeriodKB)];
    }

    /// <summary>
    /// The same figures from the numbers every account may see. The month's has no date, for the screen reader too: when the totals were
    /// first made is not among them, and the period's own start may be earlier.
    /// </summary>
    public static IReadOnlyList<Figure> Figures(SharedNumbers numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        return [Figure1("today", "today", numbers.DayConnections, numbers.DayKB), Figure1("this month", "this month", numbers.MonthConnections, numbers.MonthKB)];
    }

    /// <summary>Keeps the date's day and month on one line at large text. What is spoken keeps plain spaces.</summary>
    internal static string Together(string when) => when.StartsWith("since ", StringComparison.Ordinal) ? "since " + when[6..].Replace(' ', (char)0xA0) : when;

    private static long Plus(long ended, long open) => ended > long.MaxValue - open ? long.MaxValue : ended + open;

    /// <param name="when">"today", "since 5 Dec" or "this month".</param>
    /// <param name="spoken">The same for a screen reader, which may add the date the label leaves out.</param>
    private static Figure Figure1(string when, string spoken, long connections, long kb)
    {
        int n = (int)Math.Min(connections, int.MaxValue);
        string data = Formats.FormatTotal(kb * 1000.0);
        string number = n < 0 ? "?" : n.ToString("N0", CultureInfo.CurrentCulture);
        string label = Together(when);
        return new Figure(char.ToUpperInvariant(label[0]) + label[1..], number, data + " data used", $"{Formats.FormatCount(n, "connection", "connections")} {spoken}, {data} data used") { Data = data };
    }

    private static SnowflakeSummary Running(SnowflakeReading r, DateTimeOffset now)
    {
        bool broker = r.BrokerOk == false;
        bool bridge = !broker && r.BridgeOk == false;
        string again = string.Empty;
        // The retry time is the host's estimate, and its waits run up to a day.
        if (bridge && r.BridgeRetryAt is { } at && at > now && at - now <= TimeSpan.FromHours(12))
        {
            again = " It tries again at about " + at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) + ".";
        }
        // The blocked name counts by itself: the last check may have failed, passed or not been made yet.
        bool problem = broker || bridge || r.BrokerNameBlocked;
        // A stricter router is a limit, not a fault: a calm note in the good state. With a server problem it is left out, since it says
        // nothing needs changing.
        bool limited = r.Reach == NetworkReach.FewerKinds;
        string working = limited ? LimitMore + "\r\n\r\n" + WorkingMore : WorkingMore;
        if (r.ClientsNow > 0)
        {
            string helping = "Helping " + Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people");
            return problem
                // people are connected, so this PC is online: no advice to check it
                ? new(SummaryLevel.Warning, "No new connections", helping + " now.") { More = r.BrokerNameBlocked ? NameBlockedMore : ServerDidNotAnswer + again, About = r.BrokerNameBlocked ? Block : Server }
                : new(SummaryLevel.Good, helping + " now", limited ? LimitLine : HelpingLine) { More = working, About = limited ? Limits : "sharing" };
        }
        if (r.BrokerNameBlocked) { return new(SummaryLevel.Warning, NameBlockedHeadline, NoNewPeople) { More = NameBlockedMore, Fix = NoticeAction.None, About = Block }; }
        if (problem) { return new(SummaryLevel.Warning, "Server not answering", NoNewPeople) { More = ServerDidNotAnswer + again + " " + CheckConnection, About = Server }; }
        // Not "Sharing", which would claim this PC can help. The stricter-router sentence is left out: a network that blocks these
        // connections tests as strict anyway.
        if (r.UnopenedInARow >= UnreachableAfter) { return new(SummaryLevel.Warning, "Connections are failing", UnreachableLine) { More = Unreachable(r.UnopenedInARow), About = "failed connections" }; }
        return new(SummaryLevel.Good, "Sharing", limited ? LimitLine : "Waiting for someone to connect.") { More = working, About = limited ? Limits : "sharing" };
    }

    private const string Server = "the server", Block = "the block", Limits = "your network's limits";

    /// <summary>Visitors reach this PC over UDP. The app cannot tell what blocks it, so it names what may.</summary>
    private static string Unreachable(long people) =>
        "The last " + Formats.FormatCount((int)Math.Min(people, int.MaxValue), "person", "people") + " could not connect. A firewall, an antivirus, a VPN or the network may be blocking them.";

    /// <summary>For a stricter network: there is nothing to fix.</summary>
    internal const string LimitLine = "Your network limits who you can help.";

    public const string HelpingLine = "Sharing is working.";

    /// <summary>
    /// A moderate or strict result of the network test means the router is stricter about outside connections, so the Tor Project sends it
    /// fewer kinds of people (docs\proxy-host-facts.md). It is not a fault. A network that limits nothing, or is not tested yet, gets no
    /// sentence.
    /// </summary>
    internal const string LimitMore = "Most home routers do this. You can still help some people, and nothing needs changing.";
}
