// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What the window and tray show: a headline of at most five words (the tray tooltip is "Puddle Jumper - " plus the headline),
/// one line, aiming for eight words, saying what to do or what happens next, and a longer explanation kept behind Learn more.
/// Wording never says "the proxy". See docs\design\puddle-jumper-design.md, section 11.1.
/// </summary>
public sealed record SnowflakeSummary(SummaryLevel Level, string Headline, string Line)
{
    /// <summary>What a person reads when the headline asks for more: the reason and the detail, which the window keeps behind Learn more; empty when there is none.</summary>
    public string More { get; init; } = string.Empty;

    /// <summary>What Learn more is about, as a screen reader is told it: "Learn more about sharing".</summary>
    public string About { get; init; } = "sharing";

    /// <summary>True where there are no settings for this Windows account to see, and no numbers but the hourly ones: nothing is set up, or they are closed to it. The window then shows no time and no Settings.</summary>
    public bool HasNoSharingHere { get; init; }

    /// <summary>True where no account sees the numbers and settings yet and this one may: Settings is there, and Windows asks for permission before it opens.</summary>
    public bool SettingsAskFirst { get; init; }

    /// <summary>Whether the window and the tray offer Settings.</summary>
    public bool OffersSettings => !IsLooking && (!HasNoSharingHere || SettingsAskFirst);

    /// <summary>True where the state's words have to be read before sharing is started: Start is then offered in the window only, beside them, and not in the tray's menu.</summary>
    public bool StartsInWindow { get; init; }

    /// <summary>True until sharing is started here for the first time: there is nothing to count yet.</summary>
    public bool IsFirstStart { get; init; }

    private const string SupportMore = "If this keeps happening, save a log file from About.";

    private const string Problem = "the problem";

    private const string ServerDidNotAnswer = "A request to the Tor Project failed. This usually clears by itself.";

    /// <summary>A notice about this PC that does not hinder sharing, or null.</summary>
    public PcNotice? Notice { get; init; }

    /// <summary>
    /// Set where sharing is stopped or hindered by something that can be put right on this PC: the page of Windows' where that is done, or
    /// <see cref="NoticeAction.None"/> where this account cannot, or the place is not known. Null in every other state.
    /// </summary>
    public NoticeAction? Fix { get; init; }

    internal const string NoNewPeople = "New people cannot connect just now.";

    /// <summary>
    /// How many people matched with this PC in a row, none of whom could connect, before the window warns that nobody can reach it. With outbound UDP blocked every
    /// match fails (4 of 4 in the test machine, about one every minute and a half); a stricter home router alone sees some fail too (2 of 6 on one evening with UDP open), so
    /// a short run of them is not enough. The proxy clears the count when someone connects, so the warning goes then.
    /// </summary>
    internal const int UnreachableAfter = 6;

    /// <summary>The line when the people sent to this PC cannot reach it (aiming for eight words).</summary>
    internal const string UnreachableLine = "People cannot reach this PC just now.";

    /// <summary>A data limit is set, and the totals could not be saved for some minutes (<see cref="ProxyState.PausedUntilSaved"/>). Each reason is one the sharing program meets (state.go).</summary>
    internal const string PausedUntilSavedMore = "The data limit needs that count. The disk may be full, or another program may be using the file.";

    internal const string RaiseTheLimitLine = "Raise the data limit to go on sooner.";

    /// <summary>The PC's date was ahead when the month began, or is behind now. It cannot be told which.</summary>
    internal const string LaterMonthMore = "The month was counted from a date still to come. Check this PC's date.";

    /// <summary>A change of time zone moves a month's start by up to a day.</summary>
    private static bool IsStillToCome(DateTimeOffset? monthStart, DateTimeOffset now) => monthStart > now.AddDays(1);

    /// <summary>
    /// A pause at a data limit. The host reports one state for the month's limit and for the day's share of it ("Spread it across the month"), so
    /// the totals beside it decide, in the order of <c>CapHit</c> in snowflake\host\state.go: the month first, then the day's thirtieth, rounded down.
    /// Neither holds when the totals are missing or a new day or month has just begun: then the words are true of both. After a change in Settings the
    /// host may report the old state beside the new limit for a moment, so the words can name the wrong one until the next reading.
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
    /// Learn more for a pause on a metered connection: when sharing continues, and where the choice is
    /// (the Pause on a limited-data connection setting). Windows marks mobile data as metered, and Wi-Fi only when a person turns it on for that
    /// network or the network says so: a phone's hotspot is Wi-Fi, so it is often not marked, and no text may promise it (Microsoft Support, "Metered connections in Windows").
    /// </summary>
    internal const string PausedOnMeteredMore = "It continues on a connection that is not limited. To share anyway, switch off Pause on a limited-data connection in Settings.";

    /// <summary>
    /// The advice for a PC that uses a VPN, said under Learn more while sharing works: the Tor Project asks people not to share while connected to one. Puddle Jumper
    /// does not look for a VPN (<c>docs\for-it-departments.md</c>), so it never says it found one.
    /// </summary>
    public const string VpnMore = "Stop sharing while a VPN is connected. Press Start sharing afterwards.";

    /// <summary>
    /// What a person may see in a firewall log: visitors connect over UDP. "Many" and not "all": the program also talks to Tor Project, Google and BlackBerry servers.
    /// Puddle Jumper shows and keeps only counts, never addresses.
    /// </summary>
    public const string AddressesMore = "Your firewall may show addresses you do not know. Many are people you are helping.";

    /// <summary>When sharing pauses by itself. Each is a choice in Settings, so it names Settings.</summary>
    public const string PausesMore = "Sharing pauses on battery, on limited data or at a limit, if Settings says so.";

    /// <summary>Learn more while sharing works, one paragraph per subject.</summary>
    public const string WorkingMore = VpnMore + "\r\n\r\n" + PausesMore + "\r\n\r\n" + AddressesMore;

    /// <summary>
    /// What to add when a Tor Project server did not answer and nobody is connected: it keeps trying by itself, and the person can check their connection and what may be blocking the servers.
    /// Any failed request to the Tor Project's server lands here (<c>docs\proxy-host-facts.md</c>), and the sharing program's name lookups go through Windows, so a
    /// filtering name server on the network (a web filter) gives this state with the internet working (seen in a VM), as does a firewall that blocks the sharing program. An internet provider
    /// can block or filter those servers too, so it is named. With the time it tries again, the warning's Learn more is at its word budget: another word is a change to that budget.
    /// </summary>
    internal const string CheckConnection = "If it lasts an hour, your network, internet provider, firewall or antivirus may be blocking it.";

    /// <summary>The headline when the server's name leads nowhere on this PC (<see cref="SnowflakeReading.BrokerNameBlocked"/>). It says for whom, never by whom: a name server far away can do it too.</summary>
    internal const string NameBlockedHeadline = "Sharing is blocked here";

    /// <summary>Learn more for <see cref="NameBlockedHeadline"/>.</summary>
    internal const string NameBlockedMore = "The Tor Project's server is blocked for this PC. A web filter, an antivirus or your internet provider can do this.";

    /// <summary>What to show before the first reading is in (the window just opened, the tray just started): it is looking, so it does not say it is not running.</summary>
    public static SnowflakeSummary Looking { get; } = new(SummaryLevel.Paused, "Checking…", string.Empty);

    /// <summary>True for <see cref="Looking"/>: nothing is known yet, so nothing is offered (no Settings, no button) until it is.</summary>
    public bool IsLooking => Equals(Looking);

    /// <summary>
    /// Shown when nothing has answered for a few seconds and Windows has not said sharing is stopped. It may be starting or stuck,
    /// so the Start sharing button is offered beside it.
    /// </summary>
    public static SnowflakeSummary NotAnsweringYet { get; } = new(SummaryLevel.Paused, "Sharing is not ready yet", "Wait a minute, or press Start sharing.");

    /// <summary>
    /// "Not running" soon after Puddle Jumper started. A service set to start after Windows reads as stopped until its delay is over,
    /// so Learn more says sharing may still start by itself.
    /// </summary>
    public static SnowflakeSummary NotRunningYet { get; } = new(SummaryLevel.Problem, "Not running", "Press Start sharing.")
    {
        More = "If Windows has just started, sharing may start by itself soon.",
    };

    /// <summary>
    /// Windows says sharing is stopped but will start it shortly (<see cref="ProxyStatus.NoteStopped"/>). Nothing is wrong,
    /// so it is not "Not running"; Start sharing is still offered for anyone who does not want to wait.
    /// </summary>
    public static SnowflakeSummary StartingSoon { get; } = new(SummaryLevel.Paused, "Starting soon", "You can also start it now.");

    /// <summary>What to show for the first moments after the person pressed Start, before it answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up", "This can take a few minutes.");

    /// <summary>
    /// The service is up but its status page does not answer, for example because another program holds the port.
    /// Whether it shares is unknown, so the text claims neither, and there is nothing to start.
    /// </summary>
    public static SnowflakeSummary OnButSilent { get; } = new(SummaryLevel.Warning, "Cannot check sharing", "It may still be on.") { More = SupportMore, About = Problem };

    /// <summary>What a stop that is on file says of itself: the sharing program keeps it through a restart (<c>snowflake\host\choice.go</c>).</summary>
    public const string StaysOff = "It stays off until you start it.";

    /// <summary>What a stop says that is not on file: an earlier sharing program keeps it only while it runs.</summary>
    internal const string StopEnds = "Stopped until this PC restarts.";

    /// <summary>Stopped, under a sharing program that keeps a stop only while it runs.</summary>
    public static SnowflakeSummary StoppedUntilARestart { get; } = new(SummaryLevel.Paused, "Stopped", StopEnds);

    /// <summary>Stopped, where this account cannot tell for how long: nothing is promised.</summary>
    public static SnowflakeSummary StoppedForNow { get; } = new(SummaryLevel.Paused, "Stopped", string.Empty);

    /// <summary>A person stopped sharing: the status page says so, or Windows does when the page does not answer. Never battery, a limited-data connection or the data limit.</summary>
    /// <param name="stop">What the stop's file says, or null when this account cannot tell.</param>
    public static SnowflakeSummary Stopped(StopFound? stop) => stop switch
    {
        { SettingsReset: true } => SettingsWereReset,
        { TotalsLost: true } => TotalsWereLost,
        { There: false } => StoppedUntilARestart,
        { Since: { } since } => new(SummaryLevel.Paused, "Stopped", "Since " + since.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture).Replace(' ', (char)0xA0) + ". " + StaysOff),
        _ => new(SummaryLevel.Paused, "Stopped", StaysOff),
    };

    /// <summary>What a person is told before they start sharing for the first time: who connects, and what those people see.</summary>
    public const string FirstStartLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>The rest of what a person might refuse over, behind Learn more. About answers more questions, under "Is it safe for me?".</summary>
    public const string FirstStartMore = "The Tor Project's servers see the address too, and so do two run by Google and BlackBerry.\r\n\r\n"
        + "What people send is encrypted, and Puddle Jumper cannot read it. They cannot reach your files.\r\n\r\n"
        + "Sharing carries on after a restart. There is no data limit unless one is set in Settings.\r\n\r\n"
        + "Puddle Jumper opens when you sign in, unless that is turned off.";

    /// <summary>Nobody has started sharing from this Windows account yet: the button starts it, and what that means is said beside it.</summary>
    public static SnowflakeSummary ReadyToStart { get; } = new(SummaryLevel.Paused, "Ready to start", FirstStartLine) { More = FirstStartMore, StartsInWindow = true, IsFirstStart = true, About = "how sharing works" };

    /// <summary>
    /// The settings could not be read back and were set again, so a data limit may be gone: sharing waits until they are saved (<see cref="ProxyStop.SettingsReset"/>),
    /// and the sharing program starts for nobody before that. The one button opens Settings. The tray opens the window for it, where the line is.
    /// </summary>
    public static SnowflakeSummary SettingsWereReset { get; } = new(SummaryLevel.Warning, "Settings were reset", "Sharing waits until they are saved.")
    {
        More = "A data limit may be gone. If you had one, set it again before you save.",
        StartsInWindow = true,
        About = "the reset",
    };

    /// <summary>The same, said where a press of Start sharing ends without starting it.</summary>
    public const string SettingsWereResetSentence = "Settings were reset. Check them in Settings first.";

    /// <summary>Whether this says that the count was lost: the zeros there are then are no figures.</summary>
    public bool IsCountLost => Headline == TotalsWereLost.Headline;

    /// <summary>
    /// A data limit is set and how much of it is used was lost, so sharing waits (<see cref="ProxyState.PausedForLostTotals"/>). A start counts again from zero,
    /// which can take the month over the limit: the tray opens the window for it, where that is said, and does not start sharing.
    /// </summary>
    public static SnowflakeSummary TotalsWereLost { get; } = new(SummaryLevel.Warning, "The data count was lost", "Start sharing to count again from zero.")
    {
        More = "Sharing paused because a data limit was set, and it needs that count.\r\n\r\nData used earlier this month is no longer counted. If you have a data limit, this month can go over it.",
        StartsInWindow = true,
        About = "the lost count",
    };

    /// <summary>What a Windows account that may not open the sharing's folder is told while sharing is on.</summary>
    internal const string NoNumbersLine = "It may be paused.";

    /// <summary>Learn more on such an account: it sees the hourly numbers, once there are any (<see cref="SharedNumbers"/>), and never how many people are connected.</summary>
    internal const string HourlyMore = "How many people you help right now is not shown on this Windows account." + AlsoMore;

    /// <summary>The same where there is no place for them, so none will come: the set-up or the update could not make it.</summary>
    internal const string NeverNumbersMore = "Numbers are not shown on this Windows account." + AlsoMore;

    /// <summary>The same where no account sees them yet and this one may (<see cref="SettingsAskFirst"/>): the line has a link of its own for it.</summary>
    internal const string OpenSettingsMore = "Open Settings to see the numbers on this Windows account." + AlsoMore;

    private const string AlsoMore = "\r\n\r\n" + PausesMore + "\r\n\r\n" + VpnMore;

    /// <summary>The first words of Learn more once the hourly numbers are there: they are of that time, not of now.</summary>
    internal static string NumbersUpTo(SharedNumbers numbers) => "Numbers up to " + TimeOf(numbers) + ".";

    /// <summary>Whether sharing is on, on an account that is told no more of it than the hourly numbers.</summary>
    public bool IsOnElsewhere => HasNoSharingHere && Headline == SharingWithoutNumbers.Headline;

    /// <summary>
    /// Sharing that is on, with the hourly numbers of an account that sees no others. A server that did not answer is said as it was then, never as it is now.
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
    /// Sharing is on, and its numbers are closed to this Windows account. Windows says only that the service is on, not whether sharing paused itself: the line says so, and nothing is green.
    /// </summary>
    public static SnowflakeSummary SharingWithoutNumbers { get; } = new(SummaryLevel.Paused, "Switched on", NoNumbersLine)
    {
        More = HourlyMore,
        HasNoSharingHere = true,
        About = "this account",
    };

    /// <summary>What to show when the person pressed Start, it was accepted, and it still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "Did not stay on", "Press Start sharing to try again.") { More = SupportMore, About = Problem };

    /// <summary>
    /// The sharing program did not take a Start (<see cref="ControlResult.DidNotStart"/>), and why is not known. Learn more is empty: the log file does not say it either.
    /// It stays until the next press or until the service does something else.
    /// </summary>
    public static SnowflakeSummary DidNotStart { get; } = new(SummaryLevel.Problem, "Sharing did not start", "Puddle Jumper cannot tell why.");

    /// <summary>
    /// The sharing program is gone, for example removed by an antivirus. Start sharing puts it back (<see cref="ControlAction.PutRight"/>).
    /// Allowing it again is done in the antivirus (Microsoft Support, "Protection history in the Windows Security app"; other makers call it quarantine).
    /// </summary>
    public static SnowflakeSummary ProgramMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.")
    {
        More = RemovedMore,
        About = "the missing program",
    };

    private const string RemovedMore = "An antivirus may have removed it. If it goes again, allow it in your antivirus.";

    /// <summary>
    /// The sharing program and the app's own copy are both gone. Installing again restores the copy, so the download page is offered
    /// (<see cref="ControlAction.GetUpdate"/>) and never Start.
    /// </summary>
    public static SnowflakeSummary ProgramAndCopyMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.")
    {
        More = RemovedMore,
        About = "the missing program",
    };

    /// <summary>Part of sharing is missing or half replaced, so it cannot run as it is. Start sharing puts it right.</summary>
    public static SnowflakeSummary NeedsPuttingRight { get; } = new(SummaryLevel.Problem, "Not running", "Start sharing puts this right.");

    /// <summary>What a press comes to while sharing is switched off, in Windows or in its settings.</summary>
    public const string SwitchedOffLine = "Sharing is switched off on this PC.";

    /// <summary>Sharing is switched off, in Windows or in its settings. Start sharing switches it on.</summary>
    public static SnowflakeSummary SwitchedOff { get; } = new(SummaryLevel.Paused, "Switched off", "Nobody can connect through this PC.");

    /// <summary>
    /// An antivirus blocked the sharing program (<see cref="ControlResult.ProgramBlocked"/>). Only the person can allow it,
    /// so Open Windows Security is offered (<see cref="ControlAction.OpenSecurity"/>). It names another maker's antivirus and links to it
    /// (Microsoft Learn, "Use limited periodic scanning in Microsoft Defender Antivirus"), so the words fit whichever one there is.
    /// </summary>
    public static SnowflakeSummary ProgramBlocked { get; } = new(SummaryLevel.Problem, "Blocked by your antivirus", "Allow " + SnowflakeLayout.ExeName + " in your antivirus.")
    {
        More = SnowflakeLayout.ExeName + " is Puddle Jumper's sharing program. This is likely a false alarm. Windows Security shows which antivirus you have. Allow the file there, under history or quarantine. Then start sharing again.",
        Fix = NoticeAction.WindowsSecurity,
        About = "the antivirus block",
    };

    /// <summary>The same once Windows Security was opened from here: where in it, and Check again leads (<see cref="ControlAction.CheckAgain"/>).</summary>
    public static SnowflakeSummary ProgramBlockedOpened { get; } = ProgramBlocked with { Line = "Allow it under history or quarantine." };

    /// <summary>
    /// How a standard account gets what needs an administrator. It gives no Windows steps because they differ and the app cannot tell which account is a standard one.
    /// </summary>
    public const string AskAnAdministrator = "Ask whoever set up this PC, or sign in with an administrator account.";

    /// <summary>What a standard account is told where only an administrator can start sharing.</summary>
    internal const string AdministratorLine = "An administrator of this PC has to start it.";

    /// <summary>The metered pause for a standard account, whose switch is greyed: who can change it, not an order it cannot follow.</summary>
    internal const string PausedOnMeteredStandardMore = "It continues on a connection that is not limited. To share anyway, an administrator has to switch off Pause on a limited-data connection.";

    /// <summary>The line where Windows gives this account no right to start sharing: the words Windows' refusal comes to (<see cref="SnowflakeServiceControl.Sentence"/>).</summary>
    internal const string NoRightLine = "Windows does not let this account start it.";

    /// <summary>The same, under a headline that does not name sharing.</summary>
    internal const string NoRightToShareLine = "Windows does not let this account start sharing.";

    /// <summary>
    /// The same state for a standard account where starting sharing needs an administrator (it is missing, damaged or switched off), so no button is offered.
    /// Any other state is returned unchanged.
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

    /// <summary>The same state for an account Windows gives no right to start or stop sharing. No line or Learn more text points to a button that is not there.</summary>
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

    /// <summary>The summary for a reading, or for no reading when the status page did not answer.</summary>
    /// <param name="now">When the reading was taken, used for how far off a retry is; defaults to the clock.</param>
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

    /// <summary>One of the two figures in the main window: a label, the count, and the data sent and received.</summary>
    /// <param name="Label">The time the number covers: "Today", "This month" (the period, from its start) or "Since 5 Dec" (when the proxy's totals were first made, later in the period),
    /// It always carries the unit and time, because at a large text size the line under it can scroll out of view,
    /// and the number must read as a count over that time, not as people connected now. It says connections, not people: one person can make several.</param>
    /// <param name="Number">Connections that ended in that time, plus those open now.</param>
    /// <param name="Detail">Data this PC sent and received, such as "350 KB data used".</param>
    /// <param name="Spoken">What a screen reader says for the whole figure.</param>
    public sealed record Figure(string Label, string Number, string Detail, string Spoken)
    {
        /// <summary>The data alone, such as "350 KB".</summary>
        public string Data { get; init; } = string.Empty;
    }

    /// <summary>
    /// The connections and data, as two figures (today, then since the current period started). The data is what this PC sent and received for those people, connections still open
    /// included, not only that of the connections that finished (see <c>docs\proxy-host-facts.md</c>), so it is a detail of its own beside the count, never "N finished, X".
    /// The count is the same: the proxy counts a connection when it ends, so the people connected now are added to it, and a figure never shows fewer than the headline's
    /// "Helping N people now" (a first-time sharer saw "Helping 2 people" beside "0 connections" and took it to mean nothing worked). When a connection ends, the
    /// headline drops it at once and the proxy adds it to its totals at its next report, at most 10 seconds later, so for those seconds the figures are one lower.
    /// The second figure says "this month" from the period's start, or "since" the later time the proxy's totals were first made: a PC set up on the 5th says
    /// "Since 5 Dec", not "This month", which read as sharing since the 1st; "since 1 Dec" for the period itself read as a date sharing began. A proxy that does not say when its totals were made (one from before
    /// it, such as the 0.8.0 beta's, or totals such a proxy made) keeps the period's start, and so does a time later than now (a clock that was ahead).
    /// </summary>
    /// <param name="reading">A reading.</param>
    public static IReadOnlyList<Figure> Figures(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        DateTimeOffset now = DateTimeOffset.Now;
        string since = "this month";
        string spoken = since;
        if (reading.PeriodStart is { } start && start <= now.AddDays(1))   // a period start in the future is a clock that was ahead: not shown
        {
            // A totals time later than now means the clock was ahead then. Never use it: it would say counting began after it did.
            // The proxy also drops such a time.
            bool later = reading.TotalsSince is { } made && made > start && made <= now;
            DateTimeOffset from = later ? reading.TotalsSince!.Value : start;
            string date = from.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
            // Counting from the period's own start is "this month": a date there read as the day sharing began. The screen reader still says the date.
            if (later) { since = "since " + date; spoken = since; }
            else { spoken = "this month, from " + date; }
        }
        long open = reading.State == ProxyState.Running ? Math.Max(0, reading.ClientsNow) : 0;   // the headline counts people only while it runs
        return [Figure1("today", "today", Plus(reading.DayConnections, open), reading.DayKB), Figure1(since, spoken, Plus(reading.PeriodConnections, open), reading.PeriodKB)];
    }

    /// <summary>
    /// The same two figures from the numbers every account may see: the connections that ended, and the data. The month's says "this month" with no date, for the screen
    /// reader too: when the totals were first made is not among them, and the period's own start may be earlier.
    /// </summary>
    public static IReadOnlyList<Figure> Figures(SharedNumbers numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        return [Figure1("today", "today", numbers.DayConnections, numbers.DayKB), Figure1("this month", "this month", numbers.MonthConnections, numbers.MonthKB)];
    }

    /// <summary>The card's words with the date's day and month kept on one line: at large text a card no longer splits "1 Dec" in two. What is spoken keeps plain spaces.</summary>
    internal static string Together(string when) => when.StartsWith("since ", StringComparison.Ordinal) ? "since " + when[6..].Replace(' ', (char)0xA0) : when;

    private static long Plus(long ended, long open) => ended > long.MaxValue - open ? long.MaxValue : ended + open;

    /// <param name="when">The time the figure covers: "today", "since 5 Dec" or "this month".</param>
    /// <param name="spoken">The same time as a screen reader says it, which may add the date the label leaves out.</param>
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
        // The retry time is the host's estimate, and its waits run up to a day: only a time still ahead, and near, is worth saying.
        if (bridge && r.BridgeRetryAt is { } at && at > now && at - now <= TimeSpan.FromHours(12))
        {
            again = " It tries again at about " + at.ToLocalTime().ToString("t", CultureInfo.CurrentCulture) + ".";
        }
        // The blocked name counts by itself: the last check may have failed, passed or not been made yet.
        bool problem = broker || bridge || r.BrokerNameBlocked;
        // A stricter router is a limit, not a fault. Show a calm note in the good state, whether or not someone is connected, and never as a warning:
        // with a server problem it is left out, since it says nothing needs changing.
        bool limited = r.Reach == NetworkReach.FewerKinds;
        string working = limited ? LimitMore + "\r\n\r\n" + WorkingMore : WorkingMore;
        if (r.ClientsNow > 0)
        {
            string helping = "Helping " + Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people");
            return problem
                ? new(SummaryLevel.Warning, "No new connections", helping + " now.") { More = r.BrokerNameBlocked ? NameBlockedMore : ServerDidNotAnswer + again, About = r.BrokerNameBlocked ? Block : Server }   // people are connected, so this PC is online: no advice to check it
                : new(SummaryLevel.Good, helping + " now", limited ? LimitLine : HelpingLine) { More = working, About = limited ? Limits : "sharing" };
        }
        if (r.BrokerNameBlocked) { return new(SummaryLevel.Warning, NameBlockedHeadline, NoNewPeople) { More = NameBlockedMore, Fix = NoticeAction.None, About = Block }; }
        if (problem) { return new(SummaryLevel.Warning, "Server not answering", NoNewPeople) { More = ServerDidNotAnswer + again + " " + CheckConnection, About = Server }; }
        // The servers answer but nobody sent here could connect. Not "Sharing", which would claim this PC can help.
        // The stricter-router sentence is left out: it says nothing needs changing, and a network that blocks these connections tests as strict anyway.
        if (r.UnopenedInARow >= UnreachableAfter) { return new(SummaryLevel.Warning, "Connections are failing", UnreachableLine) { More = Unreachable(r.UnopenedInARow), About = "failed connections" }; }
        return new(SummaryLevel.Good, "Sharing", limited ? LimitLine : "Waiting for someone to connect.") { More = working, About = limited ? Limits : "sharing" };
    }

    private const string Server = "the server", Block = "the block", Limits = "your network's limits";

    /// <summary>
    /// Learn more for <see cref="UnreachableLine"/>. Visitors reach this PC over UDP; a firewall, antivirus, VPN or the network can block that.
    /// The app cannot tell which, so it names them all as possible causes.
    /// </summary>
    private static string Unreachable(long people) =>
        "The last " + Formats.FormatCount((int)Math.Min(people, int.MaxValue), "person", "people") + " could not connect. A firewall, an antivirus, a VPN or the network may be blocking them.";

    /// <summary>The one line a stricter network gets (aiming for eight words): what is limited, in plain words, with nothing to fix.</summary>
    internal const string LimitLine = "Your network limits who you can help.";

    /// <summary>The line under "Helping N people now" on a network that limits nothing.</summary>
    public const string HelpingLine = "Sharing is working.";

    /// <summary>
    /// Learn more under <see cref="LimitLine"/>. A moderate or strict result of the network test means the router is stricter about outside connections, so the Tor Project
    /// sends it fewer kinds of people. It is not a fault (docs\proxy-host-facts.md). A network that limits nothing, or is not tested yet, gets no sentence.
    /// </summary>
    internal const string LimitMore = "Most home routers do this. You can still help some people, and nothing needs changing.";
}
