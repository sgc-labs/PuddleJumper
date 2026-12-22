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

    /// <summary>True when the tray tooltip says the line as well as the headline: a stop that ends by itself, whose line says when (#252).</summary>
    public bool LineInTooltip { get; init; }

    /// <summary>True where there are no numbers and no settings for this Windows account to see: nothing is set up, or they are closed to it. The window then shows no time and no Settings.</summary>
    public bool HasNoSharingHere { get; init; }

    /// <summary>True where no account sees the numbers and settings yet and this one may: Settings is there, and Windows asks for permission before it opens.</summary>
    public bool SettingsAskFirst { get; init; }

    /// <summary>Whether the window and the tray offer Settings.</summary>
    public bool OffersSettings => !IsLooking && (!HasNoSharingHere || SettingsAskFirst);

    /// <summary>True where the state's words have to be read before sharing is started: Start is then offered in the window only, beside them, and not in the tray's menu.</summary>
    public bool StartsInWindow { get; init; }

    private const string StartingMore = "It can take a few minutes to find out whether it can help anyone.";

    private const string SupportMore = "If this keeps happening, open About and press Save a log file.";

    private const string ServerDidNotAnswer = "A Tor Project server did not answer as expected. This usually clears by itself.";

    private const string NoNewPeople = "New people cannot connect just now.";

    /// <summary>
    /// How many people matched with this PC in a row, none of whom could connect, before the window warns that nobody can reach it. With outbound UDP blocked every
    /// match fails (4 of 4 in the test machine, about one every minute and a half); a stricter home router alone sees some fail too (2 of 6 on one evening with UDP open), so
    /// a short run of them is not enough. The proxy clears the count when someone connects, so the warning goes then.
    /// </summary>
    internal const int UnreachableAfter = 6;

    /// <summary>The line when the people sent to this PC cannot reach it (aiming for eight words).</summary>
    internal const string UnreachableLine = "People cannot reach this PC just now.";

    /// <summary>
    /// Learn more for a pause at the data limit. The host reports the same state when the month's limit is used and when, with
    /// "Spread it across the month" on, only the day's share is, so the app cannot tell which (<c>docs\proxy-host-facts.md</c>).
    /// The text names both and ties neither to that setting: with it on, the month's limit can still be the one that is used up.
    /// </summary>
    internal const string PausedByCapMore = "It continues at midnight, or when the next month starts.";

    /// <summary>
    /// Learn more for a pause on a metered connection: what Windows means by metered, in Windows' own word, and where the choice is
    /// (the Pause on a limited-data connection setting). Windows marks phone hotspots and mobile data as metered, and a person can mark any network
    /// (Microsoft Support, "Metered connections in Windows").
    /// </summary>
    internal const string PausedOnMeteredMore = "Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, switch off Pause on a limited-data connection in Settings.";

    /// <summary>
    /// The advice for a PC that uses a VPN, said under Learn more while sharing works: the Tor Project asks people not to share while connected to one. Puddle Jumper
    /// does not look for a VPN (<c>docs\for-it-departments.md</c>), so it never says it found one.
    /// </summary>
    public const string VpnMore = "Stop sharing while a VPN is connected. Press Start sharing afterwards.";

    /// <summary>
    /// What a person may see in Resource Monitor or a firewall log: visitors connect over UDP, the program also talks to Tor Project, Google and BlackBerry servers,
    /// and Puddle Jumper shows and keeps only counts, never addresses. The README says the same at more length.
    /// </summary>
    public const string AddressesMore = "Resource Monitor or your firewall's log may show addresses you do not recognise. Many will be the people being helped and the servers that help people find you or pass their traffic on, which is normal for sharing like this. The sharing program does not browse or open your files. Puddle Jumper does not show who they are and does not save a list of them.";

    /// <summary>Text added after the network sentence while sharing works, one paragraph per subject.</summary>
    public const string WorkingMore = "\r\n\r\n" + VpnMore + "\r\n\r\n" + AddressesMore;

    /// <summary>
    /// What to add when a Tor Project server did not answer and nobody is connected: it keeps trying by itself, and the person can check their connection and what may be blocking the servers.
    /// Any failed request to the Tor Project's server lands here (<c>docs\proxy-host-facts.md</c>), and the sharing program's name lookups go through Windows, so a
    /// filtering name server on the network (a web filter) gives this state with the internet working (seen in a VM), as does a firewall that blocks the sharing program. An internet provider
    /// can block or filter those servers too, so it is named. With the time it tries again, the warning's Learn more is at its word budget: another word is a change to that budget.
    /// </summary>
    internal const string CheckConnection = "If this lasts an hour, your network, your internet provider, a firewall or an antivirus may be blocking it.";

    /// <summary>What to show before the first reading is in (the window just opened, the tray just started): it is looking, so it does not say it is not running.</summary>
    public static SnowflakeSummary Looking { get; } = new(SummaryLevel.Paused, "Checking…", "It will be a moment.");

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
    public static SnowflakeSummary NotRunningYet { get; } = new(SummaryLevel.Problem, "Not running", "Start it to share again.")
    {
        More = "If Windows has only just started, sharing may start by itself in a few minutes. Start sharing starts it now.",
    };

    /// <summary>
    /// Windows says sharing is stopped but will start it shortly (<see cref="ProxyStatus.NoteStopped"/>). Nothing is wrong,
    /// so it is not "Not running"; Start sharing is still offered for anyone who does not want to wait.
    /// </summary>
    public static SnowflakeSummary StartingSoon { get; } = new(SummaryLevel.Paused, "Starting soon", "Windows will start sharing soon.")
    {
        More = "Windows starts sharing a minute or two after this PC starts. Start sharing now does not wait.",
    };

    /// <summary>What to show for the first moments after the person pressed Start, before it answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up", "This can take a few minutes.") { More = StartingMore };

    /// <summary>
    /// The service is up but its status page does not answer, for example because another program holds the port.
    /// Whether it shares is unknown, so the text claims neither, and there is nothing to start.
    /// </summary>
    public static SnowflakeSummary OnButSilent { get; } = new(SummaryLevel.Warning, "Cannot check sharing", "It may still be on.") { More = SupportMore };

    /// <summary>What a stop that is on file says of itself: the sharing program keeps it through a restart (<c>snowflake\host\choice.go</c>).</summary>
    public const string StaysOff = "It stays off until you start it.";

    /// <summary>What a stop says that is not on file: an earlier sharing program keeps it only while it runs.</summary>
    internal const string StopEnds = "Stopped until this PC restarts.";

    /// <summary>A person stopped sharing: the status page says so, or Windows does when the page does not answer. Never battery, a limited-data connection or the data limit.</summary>
    /// <param name="stop">What the stop's file says, or null when this account cannot tell.</param>
    public static SnowflakeSummary Stopped(StopFound? stop) => stop switch
    {
        { SettingsReset: true } => SettingsWereReset,
        { There: false } => new(SummaryLevel.Paused, "Stopped", StopEnds) { LineInTooltip = true },
        { Since: { } since } => new(SummaryLevel.Paused, "Stopped", "Stopped since " + since.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture).Replace(' ', (char)0xA0) + ". " + StaysOff),
        _ => new(SummaryLevel.Paused, "Stopped", StaysOff),
    };

    /// <summary>What a person is told before they start sharing for the first time: who connects, and what those people see.</summary>
    public const string FirstStartLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>The rest of what a person might refuse over, behind Learn more. About answers more questions, under "Is it safe for me?".</summary>
    public const string FirstStartMore = "The Tor Project's servers see the address too, and so do two run by Google and BlackBerry.\r\n\r\n"
        + "What people send is encrypted, and Puddle Jumper cannot read it. They cannot reach your files.\r\n\r\n"
        + "Sharing carries on after a restart. There is no data limit unless you set one in Settings.";

    /// <summary>Nobody has started sharing from this Windows account yet: the button starts it, and what that means is said beside it.</summary>
    public static SnowflakeSummary ReadyToStart { get; } = new(SummaryLevel.Paused, "Ready to start", FirstStartLine) { More = FirstStartMore, StartsInWindow = true };

    /// <summary>
    /// The settings could not be read back and were set again, so a data limit may be gone: sharing waits (<see cref="ProxyStop.SettingsReset"/>).
    /// The tray opens the window for it, where the line is, and does not start sharing.
    /// </summary>
    public static SnowflakeSummary SettingsWereReset { get; } = new(SummaryLevel.Warning, "Settings were reset", "Check them in Settings, then start sharing.") { StartsInWindow = true };

    /// <summary>The same, said where a press of Start sharing ends without starting it.</summary>
    public const string SettingsWereResetSentence = "Settings were reset. Check them in Settings first.";

    /// <summary>What a Windows account that may not read the numbers is told while sharing is on.</summary>
    internal const string NoNumbersLine = "Numbers are not shown on this Windows account.";

    /// <summary>The same where no account sees them yet and this one may (<see cref="SettingsAskFirst"/>).</summary>
    internal const string OpenSettingsLine = "Open Settings to see the numbers.";

    /// <summary>
    /// Sharing is on, and its numbers are closed to this Windows account. Windows says only that the service is on, so Learn more says that it may be paused by itself.
    /// </summary>
    public static SnowflakeSummary SharingWithoutNumbers { get; } = new(SummaryLevel.Good, "Sharing", NoNumbersLine)
    {
        More = "It can pause by itself, for example on battery.",
        HasNoSharingHere = true,
    };

    /// <summary>What to show when the person pressed Start, it was accepted, and it still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "Did not stay on", "Start it again.") { More = SupportMore };

    /// <summary>
    /// The sharing program is gone, for example removed by an antivirus. Start sharing puts it back (<see cref="ControlAction.PutRight"/>).
    /// Allowing it again is done in Windows Security, Protection history (Microsoft Support, "Protection history in the Windows Security app").
    /// </summary>
    public static SnowflakeSummary ProgramMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.")
    {
        More = "An antivirus may have removed it. If it goes again, " + AllowIt,
    };

    private const string AllowIt = "allow it in Windows Security: Virus & threat protection, then Protection history.";

    /// <summary>
    /// The sharing program and the app's own copy are both gone. Installing again restores the copy, so the download page is offered
    /// (<see cref="ControlAction.GetUpdate"/>) and never Start.
    /// </summary>
    public static SnowflakeSummary ProgramAndCopyMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.")
    {
        More = "An antivirus may have removed it. First " + AllowIt,
    };

    /// <summary>Part of sharing is missing or half replaced, so it cannot run as it is. Start sharing puts it right.</summary>
    public static SnowflakeSummary NeedsPuttingRight { get; } = new(SummaryLevel.Problem, "Not running", "Start sharing puts this right.");

    /// <summary>What sharing says that is switched off, in Windows or in its settings.</summary>
    public const string SwitchedOffLine = "Sharing is switched off on this PC.";

    /// <summary>Sharing is switched off, in Windows or in its settings. Start sharing switches it on.</summary>
    public static SnowflakeSummary SwitchedOff { get; } = new(SummaryLevel.Paused, "Switched off", SwitchedOffLine);

    /// <summary>
    /// An antivirus blocked the sharing program (<see cref="ControlResult.ProgramBlocked"/>). Only the person can allow it,
    /// so Open Windows Security is offered (<see cref="ControlAction.OpenSecurity"/>). "your antivirus." is held together by a no-break space, so the line
    /// never ends on one word alone at the window's designed width (sgc-labs/PuddleJumper#279).
    /// </summary>
    public static SnowflakeSummary ProgramBlocked { get; } = new(SummaryLevel.Problem, "Blocked by your antivirus", "Allow " + SnowflakeLayout.ExeName + ", Puddle Jumper's sharing program, in your\u00A0antivirus.")
    {
        More = "This is most likely a false alarm. Allow it in Windows Security: Virus & threat protection, Protection history. If you use another antivirus, allow it there. Then start sharing again.",
    };

    /// <summary>
    /// How a standard account gets what needs an administrator. It gives no Windows steps because they differ and the app cannot tell which account is a standard one.
    /// </summary>
    public const string AskAnAdministrator = "Ask the person who looks after this PC, or sign in with an administrator account.";

    /// <summary>What a standard account is told where only an administrator can start sharing.</summary>
    internal const string AdministratorLine = "An administrator has to start sharing.";

    /// <summary>The metered pause for a standard account, whose switch is greyed: who can change it, not an order it cannot follow.</summary>
    internal const string PausedOnMeteredStandardMore = "Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, an administrator has to switch off Pause on a limited-data connection. " + AskAnAdministrator;

    /// <summary>The line where Windows gives this account no right to start sharing: the words Windows' refusal comes to (<see cref="SnowflakeServiceControl.Sentence"/>).</summary>
    internal const string NoRightLine = "Windows does not let this account start it.";

    /// <summary>
    /// The same state for a standard account where starting sharing needs an administrator (it is missing, damaged or switched off), so no button is offered.
    /// Any other state is returned unchanged.
    /// </summary>
    internal SnowflakeSummary NeedingAnAdministrator()
    {
        if (More == PausedOnMeteredMore) { return this with { More = PausedOnMeteredStandardMore }; }
        if (Headline == ReadyToStart.Headline) { return this with { Headline = "Not sharing yet", Line = AdministratorLine, More = FirstStartLine + " " + AskAnAdministrator }; }
        if (Headline == ProgramMissing.Headline)
        {
            return this with { Line = AdministratorLine, More = "An antivirus may have removed it. If it goes again, " + AllowIt + Environment.NewLine + Environment.NewLine + AskAnAdministrator };
        }
        return Equals(NeedsPuttingRight) || Equals(SwitchedOff) ? this with { Line = AdministratorLine, More = AskAnAdministrator } : this;
    }

    /// <summary>The same state for an account Windows gives no right to start or stop sharing. No line or Learn more text points to a button that is not there.</summary>
    internal SnowflakeSummary WithoutTheButtons()
    {
        if (Equals(NotAnsweringYet)) { return this with { Line = "Wait a minute." }; }
        if (Equals(StartingSoon)) { return this with { More = "Windows starts sharing a minute or two after this PC starts." }; }
        if (Equals(NotRunningYet)) { return this with { Line = NoRightLine, More = "If Windows has only just started, sharing may start by itself in a few minutes." }; }
        if (Headline is "Not running" or "Did not stay on" or "Stopped") { return this with { Line = NoRightLine, More = string.Empty }; }
        if (Headline == ReadyToStart.Headline) { return this with { Headline = "Not sharing yet", Line = NoRightLine }; }
        return this with { More = More.Replace("\r\n\r\n" + VpnMore, string.Empty, StringComparison.Ordinal) };
    }

    /// <summary>The summary for a reading, or for no reading when the status page did not answer.</summary>
    /// <param name="now">When the reading was taken, used for how far off a retry is; defaults to the clock.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading, DateTimeOffset? now = null)
    {
        if (reading is null) { return new(SummaryLevel.Problem, "Not running", "Start it to share again.") { More = SupportMore }; }
        return reading.State switch
        {
            ProxyState.Starting => StartingUp,
            ProxyState.Running => Running(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedByUser => Stopped(reading.Stop),
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused on battery", "It continues when this PC is plugged in."),
            ProxyState.PausedOnMetered => new(SummaryLevel.Paused, "Paused", "This is a limited-data connection. Sharing will continue when it is not.") { More = PausedOnMeteredMore },
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused for now", "The data limit is used up.") { More = PausedByCapMore },
            ProxyState.Off => SwitchedOff,
            ProxyState.Error => new(SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.")
            {
                More = SupportMore,
            },
            _ => new(SummaryLevel.Problem, "Needs an update", "Update Puddle Jumper to check on sharing.") { More = "This version does not know what Puddle Jumper reported." },
        };
    }

    /// <summary>One of the two figures in the main window: a label, the count, and the data sent and received.</summary>
    /// <param name="Label">What the number counts and the time it covers: "Connections today", "Connections this month" (the period, from its start) or "Connections since 5 Dec" (when the proxy's totals were first made, later in the period),
    /// It always carries the unit and time, because at a large text size the line under it can scroll out of view,
    /// and the number must read as a count over that time, not as people connected now. It says connections, not people: one person can make several.</param>
    /// <param name="Number">Connections that ended in that time, plus those open now.</param>
    /// <param name="Detail">Data this PC sent and received, such as "350 KB data used".</param>
    /// <param name="Spoken">What a screen reader says for the whole figure.</param>
    public sealed record Figure(string Label, string Number, string Detail, string Spoken);

    /// <summary>
    /// The connections and data, as two figures (today, then since the current period started). The data is what this PC sent and received for those people, connections still open
    /// included, not only that of the connections that finished (see <c>docs\proxy-host-facts.md</c>), so it is a detail of its own beside the count, never "N finished, X".
    /// The count is the same: the proxy counts a connection when it ends, so the people connected now are added to it, and a figure never shows fewer than the headline's
    /// "Helping N people" (a first-time sharer saw "Helping 2 people" beside "0 connections" and took it to mean nothing worked). When a connection ends, the
    /// headline drops it at once and the proxy adds it to its totals at its next report, at most 10 seconds later, so for those seconds the figures are one lower.
    /// The second figure says "this month" from the period's start, or "since" the later time the proxy's totals were first made: a PC set up on the 5th says
    /// "Connections since 5 Dec", not "this month", which read as sharing since the 1st; "since 1 Dec" for the period itself read as a date sharing began. A proxy that does not say when its totals were made (one from before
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

    /// <summary>The card's words with the date's day and month kept on one line: at large text a card no longer splits "1 Dec" in two. What is spoken keeps plain spaces.</summary>
    internal static string Together(string when) => when.StartsWith("since ", StringComparison.Ordinal) ? "since " + when[6..].Replace(' ', (char)0xA0) : when;

    private static long Plus(long ended, long open) => ended > long.MaxValue - open ? long.MaxValue : ended + open;

    /// <param name="when">The time the figure covers, as it follows "Connections": "today", "since 5 Dec" or "this month".</param>
    /// <param name="spoken">The same time as a screen reader says it, which may add the date the label leaves out.</param>
    private static Figure Figure1(string when, string spoken, long connections, long kb)
    {
        int n = (int)Math.Min(connections, int.MaxValue);
        string data = Formats.FormatTotal(kb * 1000.0);
        string number = n < 0 ? "?" : n.ToString("N0", CultureInfo.CurrentCulture);
        return new Figure("Connections " + Together(when), number, data + " data used", $"{Formats.FormatCount(n, "connection", "connections")} {spoken}, {data} data used");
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
        bool problem = broker || bridge;
        // A stricter router is a limit, not a fault. Show a calm note in the good state, whether or not someone is connected, and never as a warning.
        bool limited = r.Reach == NetworkReach.FewerKinds;
        string limit = limited ? " " + Network(r.Reach) : string.Empty;
        if (r.ClientsNow > 0)
        {
            string helping = "Helping " + Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people");
            return problem
                ? new(SummaryLevel.Warning, helping, NoNewPeople) { More = ServerDidNotAnswer + again + limit }   // people are connected, so this PC is online: no advice to check it
                : new(SummaryLevel.Good, helping, limited ? LimitLine : HelpingLine) { More = Network(r.Reach) + WorkingMore };   // always a line, so the cards below stay where the other states put them
        }
        if (problem) { return new(SummaryLevel.Warning, "Server not answering", NoNewPeople) { More = ServerDidNotAnswer + again + " " + CheckConnection + limit }; }
        // The servers answer but nobody sent here could connect. Not "Sharing", which would claim this PC can help.
        // The stricter-router sentence is left out: it says nothing needs changing, and a network that blocks these connections tests as strict anyway.
        if (r.UnopenedInARow >= UnreachableAfter) { return new(SummaryLevel.Warning, "Connections are failing", UnreachableLine) { More = Unreachable(r.UnopenedInARow) }; }
        return new(SummaryLevel.Good, "Sharing", limited ? LimitLine : "Waiting for someone to connect.") { More = Network(r.Reach) + WorkingMore };
    }

    /// <summary>
    /// Learn more for <see cref="UnreachableLine"/>. Visitors reach this PC over UDP (<see cref="AddressesMore"/>); a firewall, antivirus, VPN or the network can block that.
    /// The app cannot tell which, so it names them all as possible causes.
    /// </summary>
    private static string Unreachable(long people) =>
        "The last " + Formats.FormatCount((int)Math.Min(people, int.MaxValue), "person", "people") + " the Tor Project sent to this PC could not connect to it. "
        + "A firewall, an antivirus or a VPN on this PC, or the network itself, may be blocking the connections sharing needs. Work, school and public networks often do. "
        + "Puddle Jumper keeps trying, and the warning goes once someone connects.";

    /// <summary>The one line a stricter network gets (aiming for eight words): what is limited, in plain words, with nothing to fix.</summary>
    internal const string LimitLine = "Your network limits who you can help.";

    /// <summary>The line under "Helping N people" on a network that limits nothing.</summary>
    public const string HelpingLine = "Sharing is working.";

    /// <summary>
    /// The network test result in plain words. A moderate or strict result means the router is stricter about outside connections, so the Tor Project
    /// sends it fewer kinds of people. It is not a fault (docs\proxy-host-facts.md).
    /// </summary>
    private static string Network(NetworkReach reach) => reach switch
    {
        NetworkReach.EveryKind => "Your network does not limit who can connect.",
        NetworkReach.FewerKinds => "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.",
        _ => "Puddle Jumper does not know yet what your network allows.",   // the type is unknown before the first test and again after one that failed: both are "not known yet"
    };
}
