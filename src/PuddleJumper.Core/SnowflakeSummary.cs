// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What Puddle Jumper is doing, in the three pieces the window and the tray show (docs\design\puddle-jumper-design.md, section 11.1): a headline of at most five
/// words (the tray's tooltip is "Puddle Jumper - " and the headline), one short line of at most eight words that says what to do or what happens next, and the
/// explanation that is kept behind the window's Learn more. The words never say "the proxy": Puddle Jumper is the thing that shares.
/// </summary>
/// <param name="Level">How much attention it asks for.</param>
/// <param name="Headline">The state in a few words.</param>
/// <param name="Line">One short line under the headline; empty when nothing needs saying.</param>
public sealed record SnowflakeSummary(SummaryLevel Level, string Headline, string Line)
{
    /// <summary>What a person reads when the headline asks for more: the reason and the detail, which the window keeps behind Learn more; empty when there is none.</summary>
    public string More { get; init; } = string.Empty;

    private const string StartingMore = "It can take a few minutes to find out whether it can help anyone.";

    private const string SupportMore = "If this keeps happening, open About and press Save a record for troubleshooting.";

    private const string ServerDidNotAnswer = "A Tor Project server did not answer as expected. This usually clears by itself.";

    private const string NoNewPeople = "New people cannot connect just now.";

    /// <summary>
    /// How many people matched with this PC in a row, none of whom could connect, before the window warns that nobody can reach it (#85). With outbound UDP blocked every
    /// match fails (4 of 4 in the test machine, about one every minute and a half); a stricter home router alone sees some fail too (2 of 6 on one evening with UDP open), so
    /// a short run of them is not enough. The proxy clears the count when someone connects, so the warning goes then.
    /// </summary>
    internal const int UnreachableAfter = 6;

    /// <summary>The line when the people sent to this PC cannot reach it (at most eight words).</summary>
    internal const string UnreachableLine = "People cannot reach this PC just now.";

    /// <summary>
    /// What a pause for the data limit comes to. The host reports the same state when the month's limit is used and when, with "Spread it across the month" on, only the day's share is, so
    /// the app cannot tell which (<c>docs\proxy-host-facts.md</c>) and says both: it starts again by itself at midnight for a day's share, and when a new period starts for the month's.
    /// </summary>
    internal const string PausedByCapMore = "It continues by itself: at midnight if the limit is spread across the month, or when a new period starts.";

    /// <summary>
    /// What a pause for a metered connection comes to (issue #23): what Windows means by it, in Windows' own word, and where the choice is. Windows marks a phone's hotspot and mobile data as
    /// metered, and a person can mark any network (Microsoft Support, "Metered connections in Windows").
    /// </summary>
    internal const string PausedOnMeteredMore = "Windows says the connection in use is metered, such as a phone's hotspot. To share on it anyway, switch off Pause on a metered connection in Settings.";

    /// <summary>
    /// The advice for a PC that uses a VPN, said under Learn more while sharing works (sgc-labs/Chappaai#295), in the README's words and meaning (its "If this PC uses a VPN" point): the Tor Project asks people not to
    /// share while connected to one; the reason is our reading of it, not a quotation; the pause is what the app offers, and it ends when Windows restarts (<see cref="PausedMore"/>). Puddle Jumper
    /// does not look for a VPN (<c>docs\for-it-departments.md</c>), so it never says it found one.
    /// </summary>
    public const string VpnMore = "If this PC uses a VPN, pause sharing while the VPN is connected, as the Tor Project asks. A pause lasts until you press Continue sharing or this PC restarts.";

    /// <summary>
    /// What a person who opens Resource Monitor or their firewall's log will see, said under Learn more while sharing works (sgc-labs/PuddleJumper#8). Every part is held to the code in
    /// <c>docs\release-notes-puddle-jumper-0.9.0.md</c> (the evidence rows for #8): visitors reach this PC over UDP at their own addresses, the program also talks to the Tor Project's servers and
    /// to Google's and BlackBerry's, it passes the people's data on without showing it, and it shows no address and keeps none in its totals (counts only). The README says the same in more words.
    /// </summary>
    public const string AddressesMore = "Resource Monitor or your firewall's log may show addresses you do not recognise. Many will be the people being helped and the servers that help people find you or pass their traffic on, which is normal for sharing like this. The sharing program does not browse or open your files. Puddle Jumper does not show who they are and does not save a list of them.";

    /// <summary>What follows the network's sentence while sharing works: each subject in a paragraph of its own (sgc-labs/PuddleJumper#213).</summary>
    public const string WorkingMore = "\r\n\r\n" + VpnMore + "\r\n\r\n" + AddressesMore;

    /// <summary>
    /// What to add when a Tor Project server did not answer and nobody is connected: it keeps trying by itself, and the person can check their connection and what may be blocking the servers
    /// (sgc-labs/PuddleJumper#82). Any failed request to the Tor Project's server lands here (<c>docs\proxy-host-facts.md</c>), and the sharing program's name lookups go through Windows, so a
    /// filtering name server on the network (a web filter) gives this state with the internet working (seen in a VM), as does a firewall that blocks the sharing program. An internet provider
    /// can block or filter those servers too, so it is named. With the time it tries again, the warning's Learn more is at its word budget: another word is a change to that budget.
    /// </summary>
    internal const string CheckConnection = "If this lasts an hour, your network, internet provider or security software may be blocking it.";

    /// <summary>What a pause comes to, which the person should know after pressing Pause: it moves anyone using it to another volunteer (a pause stops the proxy's run, #126), it lasts until Continue (the host keeps it only in memory, so it ends when Windows restarts, which starts the proxy again), and it then waits at least 3 minutes before it helps again (see <c>docs\proxy-host-facts.md</c>).</summary>
    internal const string PausedMore = "Anyone who was being helped was moved to another volunteer. After you press Continue sharing, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself.";

    /// <summary>What to show before the first reading is in (the window just opened, the tray just started): it is looking, so it does not say it is not running.</summary>
    public static SnowflakeSummary Looking { get; } = new(SummaryLevel.Paused, "Checking…", "It will be a moment.");

    /// <summary>True for <see cref="Looking"/>: nothing is known yet, so nothing is offered (no Settings, no button) until it is.</summary>
    public bool IsLooking => Equals(Looking);

    /// <summary>
    /// What an open window says when nothing has answered for a few seconds and Windows has not said that sharing is stopped (sgc-labs/Chappaai#274): true whether sharing is still starting or stuck,
    /// with the Start sharing button beside it (where Windows says it is up, without the button and the words about it).
    /// </summary>
    public static SnowflakeSummary NotAnsweringYet { get; } = new(SummaryLevel.Paused, "Sharing is not ready yet", "Wait a minute, or press Start sharing.");

    /// <summary>
    /// "Not running" for a service Windows says is stopped in the first minutes after Puddle Jumper started: the same words, but Learn more says sharing may still start by itself, because
    /// a service set to start after Windows does reads as stopped until its delay is over, and says what the button does.
    /// </summary>
    public static SnowflakeSummary NotRunningYet { get; } = new(SummaryLevel.Problem, "Not running", "Start it to share again.")
    {
        More = "If Windows has only just started, sharing may start by itself in a few minutes. Start sharing starts it now.",
    };

    /// <summary>
    /// What to show while Windows says sharing is stopped but will start it by itself shortly (#159): the service is set to start a short while after Windows does, and Windows
    /// started only minutes ago (<see cref="ProxyStatus.NoteStopped"/>). Nothing is wrong, so it is not "Not running"; Start sharing is still offered for a person who does not want to wait.
    /// </summary>
    public static SnowflakeSummary StartingSoon { get; } = new(SummaryLevel.Paused, "Starting soon", "Sharing starts by itself shortly.")
    {
        More = "Windows starts sharing a minute or two after this PC starts. Start sharing starts it now.",
    };

    /// <summary>What to show for the first moments after the person pressed Start, before it answers.</summary>
    public static SnowflakeSummary StartingUp { get; } = new(SummaryLevel.Paused, "Starting up", "This can take a few minutes.") { More = StartingMore };

    /// <summary>
    /// What to show when Windows says sharing's service is up and its status page does not answer (another program has the page's port, say): whether it
    /// shares cannot be told, so neither that it is on nor that it is stopped is said, and there is nothing to start.
    /// </summary>
    public static SnowflakeSummary OnButSilent { get; } = new(SummaryLevel.Warning, "Sharing's status cannot be read", "Sharing may still be on.") { More = SupportMore };

    /// <summary>
    /// What to show when a person paused sharing: its status page says so, or Windows does when the page does not answer (Windows is told of a pause only when a person asks for it, not
    /// for a battery, a metered connection or the data limit).
    /// </summary>
    public static SnowflakeSummary PausedByPerson { get; } = new(SummaryLevel.Paused, "Paused", "Continue when you are ready.") { More = PausedMore };

    /// <summary>What to show when the person pressed Start, it was accepted, and it still does not answer.</summary>
    public static SnowflakeSummary NotStaying { get; } = new(SummaryLevel.Problem, "Did not stay on", "Start it again.") { More = SupportMore };

    /// <summary>
    /// What to show when sharing is set up but its program is gone (#81), for example because an antivirus removed it: it cannot start until the program is back, and Put back Snowflake
    /// copies the one that comes with the app (<see cref="ControlAction.PutBack"/>). Where a person allows it again in Windows' own antivirus is Microsoft's: Windows Security, Virus &amp;
    /// threat protection, Protection history (Microsoft Support, "Protection history in the Windows Security app").
    /// </summary>
    public static SnowflakeSummary ProgramMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Put it back to share again.")
    {
        More = "An antivirus may have removed it. Put back Snowflake copies it again from Puddle Jumper's folder. If it goes again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history).",
    };

    /// <summary>
    /// What to show when the sharing program is gone and the copy that comes with the app cannot replace it (#192): installing Puddle Jumper again brings that copy
    /// back, so the download page is offered (<see cref="ControlAction.GetUpdate"/>) and never Start.
    /// </summary>
    public static SnowflakeSummary ProgramAndCopyMissing { get; } = new(SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.")
    {
        More = "An antivirus may have removed it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). After installing, press Put back Snowflake.",
    };

    /// <summary>
    /// What to show when an antivirus would not let the sharing program start (#82, <see cref="ControlResult.ProgramBlocked"/>): allowing it is the fix, and only the person can do it, so
    /// Open Windows Security is offered (<see cref="ControlAction.OpenSecurity"/>), the place Microsoft documents for it (Protection history).
    /// </summary>
    public static SnowflakeSummary ProgramBlocked { get; } = new(SummaryLevel.Problem, "Blocked by your antivirus", "Allow Snowflake to share again.")
    {
        More = "Allow it in Windows Security: Virus & threat protection, Protection history. If you use another antivirus, allow it there. Then start sharing again.",
    };

    /// <summary>What to show when Windows says Puddle Jumper is not set up on this PC: nothing can be started, and the one thing to do is set it up.</summary>
    public static SnowflakeSummary NotSetUp { get; } = new(SummaryLevel.Paused, "Not set up yet", "Help people get past internet censorship.")
    {
        More = "Puddle Jumper lets people whose internet is censored connect through this PC. You are shown what it shares before anything starts.",
    };

    /// <summary>How a standard account gets what needs an administrator (sgc-labs/PuddleJumper#212): under Learn more where the line says an administrator is needed, and in Settings. No Windows steps: they differ, and the app cannot tell which account is one.</summary>
    public const string AskAnAdministrator = "Ask the person who looks after this PC, or sign in with an administrator account.";

    /// <summary>Nothing is set up, and this Windows account cannot approve it: said instead of offering a Set up that could only refuse (sgc-labs/PuddleJumper#201).</summary>
    public static SnowflakeSummary NeedsAdministrator { get; } = new(SummaryLevel.Paused, "Not set up yet", "An administrator has to set up sharing.")
    {
        More = "Puddle Jumper lets people whose internet is censored connect through this PC. " + AskAnAdministrator,
    };

    /// <summary>
    /// What to show when sharing was set up under another Windows account, whose settings this account may not read: nothing here can be told or changed, so nothing is offered and
    /// there are no figures. The line is the one Windows' refusal comes to (<see cref="OtherAccountLine"/>).
    /// </summary>
    public static SnowflakeSummary SetUpByAnother { get; } = new(SummaryLevel.Paused, "Someone else set sharing up", OtherAccountLine)
    {
        More = "Only the Windows account that set up sharing can see how it is going and change its settings.",
    };
    /// <summary>The metered pause for a standard account, whose switch is greyed: who can change it, not an order it cannot follow.</summary>
    internal const string PausedOnMeteredStandardMore = "Windows says the connection in use is metered, such as a phone's hotspot. To share on it anyway, an administrator has to switch off Pause on a metered connection. " + AskAnAdministrator;

    /// <summary>The line where Windows gives this account no right to start or pause sharing: the words Windows' refusal comes to (<see cref="SnowflakeServiceControl.Sentence"/>).</summary>
    internal const string OtherAccountLine = "Use the Windows account that set up sharing.";

    private const string VpnMoreOtherAccount = "If this PC uses a VPN, the account that set up sharing should pause it while the VPN is connected, as the Tor Project asks.";

    private const string PausedMoreOtherAccount = "Anyone who was being helped was moved to another volunteer. After sharing continues, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself.";

    /// <summary>
    /// The same state for a standard account where the fix needs an administrator, so no button is offered (sgc-labs/PuddleJumper#206): switched off, or the program gone.
    /// Any other state is returned as it is.
    /// </summary>
    internal SnowflakeSummary NeedingAnAdministrator()
    {
        if (Equals(ProgramMissing))
        {
            return this with
            {
                Line = "An administrator has to put it back.",
                More = "An antivirus may have removed it. If it goes again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history)." + Environment.NewLine + Environment.NewLine + AskAnAdministrator,
            };
        }
        if (More == PausedOnMeteredMore) { return this with { More = PausedOnMeteredStandardMore }; }
        return this == Of(new SnowflakeReading { State = ProxyState.Off }) ? this with { Line = "An administrator can switch sharing on.", More = AskAnAdministrator } : this;
    }

    /// <summary>The same state for a standard account where installing again is offered: putting Snowflake back afterwards is an administrator's, so no button is named.</summary>
    internal SnowflakeSummary AfterInstallingAsStandard() => Equals(ProgramAndCopyMissing)
        ? this with { More = "An antivirus may have removed it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). After installing, an administrator has to put Snowflake back." + Environment.NewLine + Environment.NewLine + AskAnAdministrator }
        : this;

    /// <summary>
    /// The same state for a standard account Windows gives no right to start or pause sharing (another account set it up): no line and nothing under Learn more asks for a
    /// button that is not there.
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
    public bool HasNoSharingHere => IsNotSetUp || Equals(SetUpByAnother);

    /// <summary>The summary for a reading, or for no reading at all (<paramref name="reading"/> null: it did not answer).</summary>
    /// <param name="reading">The latest reading, or null.</param>
    /// <param name="now">The time the reading was taken (for how far off a retry is); the clock when omitted.</param>
    public static SnowflakeSummary Of(SnowflakeReading? reading, DateTimeOffset? now = null)
    {
        if (reading is null) { return new(SummaryLevel.Problem, "Not running", "Start it to share again.") { More = SupportMore }; }
        return reading.State switch
        {
            ProxyState.Starting => StartingUp,
            ProxyState.Running => Running(reading, now ?? DateTimeOffset.Now),
            ProxyState.PausedByUser => PausedByPerson,
            ProxyState.PausedOnBattery => new(SummaryLevel.Paused, "Paused on battery", "It continues when this PC is plugged in."),
            ProxyState.PausedOnMetered => new(SummaryLevel.Paused, "Paused", "This connection is metered. Sharing will continue when it is not.") { More = PausedOnMeteredMore },
            ProxyState.PausedByCap => new(SummaryLevel.Paused, "Paused for now", "The data limit is used up.") { More = PausedByCapMore },
            ProxyState.Off => new(SummaryLevel.Paused, "Switched off", "Switch it on to share again.") { More = "Windows asks for your permission first." },
            ProxyState.Error => new(SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.")
            {
                More = "If this keeps happening, press Save a record for troubleshooting, then give the file to whoever is helping you.",
            },
            _ => new(SummaryLevel.Problem, "Needs an update", "Update Puddle Jumper.") { More = "This version does not know what Puddle Jumper reported." },
        };
    }

    /// <summary>One of the two figures a main window shows: what it counts (the label), the number, and the data sent and received.</summary>
    /// <param name="Label">"Connections today", or "Connections since 1 Dec" (the date the period started, or the later date the proxy's totals were first made), or
    /// "Connections this period" when there is none. The label names what the number counts and the time it covers, so the number is never shown without its unit (at a large
    /// text size the line under it can be scrolled out of view) and reads as a count over that time, never as people connected now beside a headline that says nobody can
    /// connect (#88). It says connections, not people: one person can make several, and the proxy counts connections.</param>
    /// <param name="Number">The connections, large: those that ended in the time the label names, and those open now.</param>
    /// <param name="Detail">The data this PC sent and received: "350 KB data used".</param>
    /// <param name="Spoken">What a screen reader says for the whole figure: "5 connections today, 350 KB data used".</param>
    public sealed record Figure(string Label, string Number, string Detail, string Spoken);

    /// <summary>
    /// The connections and data, as two figures (today, then since the current period started). The data is what this PC sent and received for those people, connections still open
    /// included, not only that of the connections that finished (see <c>docs\proxy-host-facts.md</c>), so it is a detail of its own beside the count, never "N finished, X".
    /// The count is the same: the proxy counts a connection when it ends, so the people connected now are added to it, and a figure never shows fewer than the headline's
    /// "Helping N people" (issue #47: a first-time sharer saw "Helping 2 people" beside "0 connections" and took it to mean nothing worked). When a connection ends, the
    /// headline drops it at once and the proxy adds it to its totals at its next report, at most 10 seconds later, so for those seconds the figures are one lower.
    /// The second figure is "Since" the later of the period's start and the time the proxy's totals were first made (issue #55): a PC set up on the 5th says
    /// "Connections since 5 Dec", not the period's "Connections since 1 Dec", which read as sharing since the 1st. A proxy that does not say when its totals were made (one from before
    /// it, such as the 0.8.0 beta's, or totals such a proxy made) keeps the period's start, and so does a time later than now (a clock that was ahead).
    /// </summary>
    /// <param name="reading">A reading.</param>
    public static IReadOnlyList<Figure> Figures(SnowflakeReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        DateTimeOffset now = DateTimeOffset.Now;
        string since = "this period";
        if (reading.PeriodStart is { } start && start <= now.AddDays(1))   // a period start in the future is a clock that was ahead: not shown
        {
            // a time the totals were made that is later than now is a clock that was ahead then: never named, as it would say counting began on a day
            // after it did (the proxy also drops it once it sees the clock before it)
            DateTimeOffset from = reading.TotalsSince is { } made && made > start && made <= now ? made : start;
            since = "since " + from.ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture);
        }
        long open = reading.State == ProxyState.Running ? Math.Max(0, reading.ClientsNow) : 0;   // the headline counts people only while it runs
        return [Figure1("today", Plus(reading.DayConnections, open), reading.DayKB), Figure1(since, Plus(reading.PeriodConnections, open), reading.PeriodKB)];
    }

    private static long Plus(long ended, long open) => ended > long.MaxValue - open ? long.MaxValue : ended + open;

    /// <param name="when">The time the figure covers, as it follows "Connections": "today", "since 1 Dec" or "this period".</param>
    private static Figure Figure1(string when, long connections, long kb)
    {
        int n = (int)Math.Min(connections, int.MaxValue);
        string data = Formats.FormatTotal(kb * 1000.0);
        string number = n < 0 ? "?" : n.ToString("N0", CultureInfo.CurrentCulture);
        return new Figure("Connections " + when, number, data + " data used", $"{Formats.FormatCount(n, "connection", "connections")} {when}, {data} data used");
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
        // A stricter router is a limit, not a fault: a calm note in the line, in the good state, whether or not someone is connected (it used to be said only while
        // nobody was, so it vanished the moment the first person connected). It is never a warning.
        bool limited = r.Reach == NetworkReach.FewerKinds;
        string limit = limited ? " " + Network(r.Reach) : string.Empty;
        if (r.ClientsNow > 0)
        {
            string helping = "Helping " + Formats.FormatCount((int)Math.Min(r.ClientsNow, int.MaxValue), "person", "people");
            return problem
                ? new(SummaryLevel.Warning, helping, NoNewPeople) { More = ServerDidNotAnswer + again + limit }   // people are connected, so this PC is online: no advice to check it
                : new(SummaryLevel.Good, helping, limited ? LimitLine : string.Empty) { More = Network(r.Reach) + WorkingMore };
        }
        if (problem) { return new(SummaryLevel.Warning, "Sharing, with a warning", NoNewPeople) { More = ServerDidNotAnswer + again + " " + CheckConnection + limit }; }
        // The servers answer, but nobody sent here could connect (#85): what a network or a program on this PC that blocks the connections sharing needs looks like.
        // It is not "Ready to share", which would say this PC can help people when it can help no one. The stricter-router sentence is left out: it ends "Nothing is
        // wrong, and nothing needs changing", which this warning is not, and a network that blocks these connections is itself tested as strict.
        if (r.UnopenedInARow >= UnreachableAfter) { return new(SummaryLevel.Warning, "Sharing, with a warning", UnreachableLine) { More = Unreachable(r.UnopenedInARow) }; }
        return new(SummaryLevel.Good, "Ready to share", limited ? LimitLine : "Waiting for someone to connect.") { More = Network(r.Reach) + WorkingMore };
    }

    /// <summary>
    /// Learn more for <see cref="UnreachableLine"/>: what happened, what may cause it, and what happens next. Visitors reach this PC over UDP (<see cref="AddressesMore"/>), and a firewall,
    /// an antivirus, a VPN or the network can block it; work, school and public networks often do. The app cannot tell which, so it names them as what may be blocking it.
    /// </summary>
    private static string Unreachable(long people) =>
        "The last " + Formats.FormatCount((int)Math.Min(people, int.MaxValue), "person", "people") + " the Tor Project sent to this PC could not connect to it. "
        + "A firewall, an antivirus or a VPN on this PC, or the network itself, may be blocking the connections sharing needs. Work, school and public networks often do. "
        + "Puddle Jumper keeps trying, and the warning goes once someone connects.";

    /// <summary>The one line a stricter network gets (at most eight words): what is limited, in plain words, with nothing to fix.</summary>
    internal const string LimitLine = "Your network limits who you can help.";

    /// <summary>
    /// What the network test found, in plain words. A moderate or strict answer means the router is stricter about connections from outside, so the Tor Project can send
    /// it only people whose own connection is easier to reach: it still helps people, just fewer, and it is not a fault (<c>docs\proxy-host-facts.md</c>).
    /// </summary>
    private static string Network(NetworkReach reach) => reach switch
    {
        NetworkReach.EveryKind => "Your network does not limit who can connect.",
        NetworkReach.FewerKinds => "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.",
        _ => "Puddle Jumper does not know yet what your network allows.",   // the type is unknown before the first test and again after one that failed: both are "not known yet"
    };
}
