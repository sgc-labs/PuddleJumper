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

    /// <summary>True when the tray tooltip says the line as well as the headline: the pause a person made, whose line says how it ends (#252).</summary>
    public bool LineInTooltip { get; init; }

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
    /// The text says both: it restarts at midnight for a day's share, and when the next month starts for the month's limit.
    /// </summary>
    internal const string PausedByCapMore = "It continues by itself: at midnight if the limit is spread across the month, or when the next month starts.";

    /// <summary>
    /// Learn more for a pause on a metered connection: what Windows means by metered, in Windows' own word, and where the choice is
    /// (the Pause on a limited-data connection setting). Windows marks phone hotspots and mobile data as metered, and a person can mark any network
    /// (Microsoft Support, "Metered connections in Windows").
    /// </summary>
    internal const string PausedOnMeteredMore = "Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, switch off Pause on a limited-data connection in Settings.";

    /// <summary>
    /// The advice for a PC that uses a VPN, said under Learn more while sharing works, in the README's words and meaning (its "If this PC uses a VPN" point): the Tor Project asks people not to
    /// share while connected to one; the reason is our reading of it, not a quotation; the pause is what the app offers, and it ends when Windows restarts (<see cref="PausedMore"/>). Puddle Jumper
    /// does not look for a VPN (<c>docs\for-it-departments.md</c>), so it never says it found one.
    /// </summary>
    public const string VpnMore = "If this PC uses a VPN, pause sharing while the VPN is connected, as the Tor Project asks. A pause lasts until you press Start sharing or this PC restarts.";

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

    /// <summary>
    /// Learn more for a pause. A pause stops the proxy's run, so anyone using it moves to another volunteer's computer. It lasts until Continue;
    /// the host keeps it only in memory, so a Windows restart ends it and starts the proxy again.
    /// After Continue it waits at least 3 minutes before it helps again (<c>docs\proxy-host-facts.md</c>).
    /// </summary>
    internal const string PausedMore = "Anyone who was being helped was moved to another volunteer's computer. After you press Start sharing, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself.";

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

    /// <summary>
    /// A person paused sharing: the status page says so, or Windows does when the page does not answer.
    /// Windows is told of a pause only when a person asks for one, not for battery, a metered connection or the data limit.
    /// </summary>
    public static SnowflakeSummary PausedByPerson { get; } = new(SummaryLevel.Paused, "Paused", "A restart of this PC ends the pause.") { More = PausedMore, LineInTooltip = true };

    /// <summary>What to show when the person pressed Start, it was accepted, and it still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "Did not stay on", "Start it again.") { More = SupportMore };

    /// <summary>
    /// Sharing is set up but its program is gone, for example removed by an antivirus. Put back Snowflake copies the bundled one (<see cref="ControlAction.PutBack"/>).
    /// Allowing it again is done in Windows Security, Protection history (Microsoft Support, "Protection history in the Windows Security app").
    /// </summary>
    public static SnowflakeSummary ProgramMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Put it back to share again.")
    {
        More = "An antivirus may have removed it. Put back Snowflake brings it back. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history).",
    };

    /// <summary>
    /// The sharing program and the bundled copy are both gone. Installing again restores the copy, so the download page is offered
    /// (<see cref="ControlAction.GetUpdate"/>) and never Start.
    /// </summary>
    public static SnowflakeSummary ProgramAndCopyMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Its spare copy is gone too. Install again.")
    {
        More = "An antivirus may have removed Snowflake and Puddle Jumper's spare copy of it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). Then install again and press Put back Snowflake.",
    };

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
    /// The service is there but sharing's folder, program and settings are not: nothing can start, and Set up would find the service in the way.
    /// <see cref="ControlAction.RemoveLeftover"/> leads back to Set up.
    /// </summary>
    public static SnowflakeSummary LeftBehind { get; } = new(SummaryLevel.Problem, "Sharing is still in Windows", "Its program is gone. Remove it, then start sharing again.")
    {
        More = LeftBehindMore + " Remove what is left, then press Start sharing. Nothing else is deleted.",
    };

    private const string LeftBehindMore = "Windows still lists sharing, but its program, settings and totals are gone. Starting sharing for the first time, or removing it, may have stopped part way.";

    /// <summary>Whether this is <see cref="LeftBehind"/>, for any account.</summary>
    public bool IsLeftBehind => Headline == LeftBehind.Headline && Level == LeftBehind.Level;

    /// <summary>What to show when Windows says Puddle Jumper is not set up on this PC: nothing can be started, and the one thing to do is set it up.</summary>
    public static SnowflakeSummary NotSetUp { get; } = new(SummaryLevel.Paused, "Not sharing yet", "Help people get past internet censorship.")
    {
        More = "Puddle Jumper lets people whose internet is censored connect through this PC. You are shown what it shares before anything starts.",
    };

    /// <summary>
    /// How a standard account gets what needs an administrator. It gives no Windows steps because they differ and the app cannot tell which account is a standard one.
    /// </summary>
    public const string AskAnAdministrator = "Ask the person who looks after this PC, or sign in with an administrator account.";

    /// <summary>Not set up, and this account cannot approve it, so no Start sharing button is offered that could only fail.</summary>
    public static SnowflakeSummary NeedsAdministrator { get; } = new(SummaryLevel.Paused, "Not sharing yet", "An administrator has to start sharing.")
    {
        More = "Puddle Jumper lets people whose internet is censored connect through this PC. " + AskAnAdministrator,
    };

    /// <summary>
    /// Sharing was set up under another Windows account whose settings this account may not read. Nothing can be shown or changed;
    /// an administrator is offered Remove sharing (<see cref="ControlAction.RemoveSharing"/>). The line says the two things a person can do: use that account, or remove sharing.
    /// </summary>
    public static SnowflakeSummary SetUpByAnother { get; } = new(SummaryLevel.Paused, "Sharing belongs to another account", "Use their Windows account, or remove sharing.")
    {
        More = OnlyTheAccountThatSetItUp + " Remove sharing takes it off this PC, for every account. Then you can start sharing here.",
    };

    /// <summary>The same for a standard account, which cannot remove it: who can.</summary>
    public static SnowflakeSummary SetUpByAnotherStandard { get; } = SetUpByAnother with
    {
        Line = "Use their Windows account, or ask an administrator.",
        More = OnlyTheAccountThatSetItUp + " An administrator can remove sharing from this PC." + Environment.NewLine + Environment.NewLine + AskAnAdministrator,
    };

    private const string OnlyTheAccountThatSetItUp = "Only the Windows account that first started sharing can see how it is going and change its settings.";

    /// <summary>The metered pause for a standard account, whose switch is greyed: who can change it, not an order it cannot follow.</summary>
    internal const string PausedOnMeteredStandardMore = "Windows says the connection in use has limited data, such as a phone's hotspot. To share on it anyway, an administrator has to switch off Pause on a limited-data connection. " + AskAnAdministrator;

    /// <summary>The line where Windows gives this account no right to start or pause sharing: the words Windows' refusal comes to (<see cref="SnowflakeServiceControl.Sentence"/>).</summary>
    internal const string OtherAccountLine = "Use the Windows account that first started sharing.";

    private const string VpnMoreOtherAccount = "If this PC uses a VPN, the account that first started sharing should pause it while the VPN is connected, as the Tor Project asks.";

    private const string PausedMoreOtherAccount = "Anyone who was being helped was moved to another volunteer's computer. After sharing continues, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself.";

    /// <summary>
    /// The same state for a standard account when the fix needs an administrator (switched off, or the program gone), so no button is offered.
    /// Any other state is returned unchanged.
    /// </summary>
    internal SnowflakeSummary NeedingAnAdministrator()
    {
        if (Equals(ProgramMissing))
        {
            return this with
            {
                Line = "An administrator has to put it back.",
                More = "An antivirus may have removed it. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history)." + Environment.NewLine + Environment.NewLine + AskAnAdministrator,
            };
        }
        if (Equals(LeftBehind))
        {
            return this with { Line = "An administrator has to remove it.", More = LeftBehindMore + Environment.NewLine + Environment.NewLine + AskAnAdministrator };
        }
        if (Equals(SetUpByAnother)) { return SetUpByAnotherStandard; }
        if (More == PausedOnMeteredMore) { return this with { More = PausedOnMeteredStandardMore }; }
        return this == Of(new SnowflakeReading { State = ProxyState.Off }) ? this with { Line = "An administrator can start sharing.", More = AskAnAdministrator } : this;
    }

    /// <summary>The same state for a standard account when installing again is offered. Putting Snowflake back afterwards needs an administrator, so no button is named.</summary>
    internal SnowflakeSummary AfterInstallingAsStandard() => Equals(ProgramAndCopyMissing)
        ? this with { More = "An antivirus may have removed Snowflake and Puddle Jumper's spare copy of it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). After installing, an administrator has to put Snowflake back." + Environment.NewLine + Environment.NewLine + AskAnAdministrator }
        : this;

    /// <summary>
    /// The same state for an account Windows gives no right to start or pause sharing (another account set it up).
    /// No line or Learn more text points to a button that is not there.
    /// </summary>
    internal SnowflakeSummary WithoutTheButtons()
    {
        if (Equals(NotAnsweringYet)) { return this with { Line = "Wait a minute." }; }
        if (Equals(StartingSoon)) { return this with { More = "Windows starts sharing a minute or two after this PC starts." }; }
        if (Equals(NotRunningYet)) { return this with { Line = OtherAccountLine, More = "If Windows has only just started, sharing may start by itself in a few minutes." }; }
        if (Headline is "Not running" or "Did not stay on") { return this with { Line = OtherAccountLine }; }
        if (More == PausedMore) { return this with { Line = OtherAccountLine, More = PausedMoreOtherAccount }; }
        return this with { More = More.Replace(VpnMore, VpnMoreOtherAccount, StringComparison.Ordinal) };
    }

    /// <summary>Whether nothing is set up, whoever is looking: there is no time to show and no Settings.</summary>
    public bool IsNotSetUp => Equals(NotSetUp) || Equals(NeedsAdministrator);

    /// <summary>Whether there is no sharing this Windows account can see: nothing is set up, or another account set it up. There is no time to show and no Settings.</summary>
    public bool HasNoSharingHere => IsNotSetUp || Equals(SetUpByAnother) || Equals(SetUpByAnotherStandard);

    /// <summary>The summary for a reading, or for no reading when the status page did not answer.</summary>
    /// <param name="now">When the reading was taken, used for how far off a retry is; defaults to the clock.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading, DateTimeOffset? now = null)
    {
        if (reading is null) { return new(SummaryLevel.Problem, "Not running", "Start it to share again.") { More = SupportMore }; }
        return reading.State switch
        {
            ProxyState.Starting => StartingUp,
            ProxyState.Running => Running(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedByUser => PausedByPerson,
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused on battery", "It continues when this PC is plugged in."),
            ProxyState.PausedOnMetered => new(SummaryLevel.Paused, "Paused", "This is a limited-data connection. Sharing will continue when it is not.") { More = PausedOnMeteredMore },
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused for now", "The data limit is used up.") { More = PausedByCapMore },
            ProxyState.Off => new(SummaryLevel.Paused, "Switched off", "Start sharing to share again.") { More = "Windows asks for your permission first." },
            ProxyState.Error => new(SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.")
            {
                More = "If this keeps happening, press Save a log file, then give the file to whoever is helping you.",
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
        // The servers answer but nobody sent here could connect. Not "Ready to share", which would claim this PC can help.
        // The stricter-router sentence is left out: it says nothing needs changing, and a network that blocks these connections tests as strict anyway.
        if (r.UnopenedInARow >= UnreachableAfter) { return new(SummaryLevel.Warning, "Connections are failing", UnreachableLine) { More = Unreachable(r.UnopenedInARow) }; }
        return new(SummaryLevel.Good, "Ready to share", limited ? LimitLine : "Waiting for someone to connect.") { More = Network(r.Reach) + WorkingMore };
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
