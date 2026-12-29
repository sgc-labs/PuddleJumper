// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>One state of the new main window: every visible word of it (docs\design\puddle-jumper-design.md lists the same).</summary>
/// <param name="Name">What the state is called in the pictures and the tests.</param>
/// <param name="Level">What the state counts as.</param>
/// <param name="Headline">The state in a few words.</param>
/// <param name="Line">One short line, or empty.</param>
/// <param name="Action">The button that puts right what the state says, or Start or Stop sharing; null for none.</param>
/// <param name="Today">Today's figure in the bar, or null (not before the first Start, nor where there is no reading).</param>
/// <param name="Learn">What the closed "Learn more" holds.</param>
/// <param name="Picture">What the picture shows.</param>
/// <param name="Second">The second button, or null.</param>
/// <param name="NoSettings">Whether this Windows account is offered no Settings.</param>
public sealed record MainMockState(string Name, SummaryLevel Level, string Headline, string Line, string? Action, string? Today, string Learn, RingState Picture = RingState.Off, string? Second = null, bool NoSettings = false)
{
    private const string FirstLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>Installed, and nobody has pressed Start sharing on this Windows account yet: what a person agrees to is on show beside the button.</summary>
    public static MainMockState ReadyToStart { get; } = new("ready to start", SummaryLevel.Paused, "Ready to start", FirstLine, "Start sharing", null, SnowflakeSummary.FirstStartMore);

    /// <summary>Sharing is not there and only an administrator can put it there: no button for a standard account.</summary>
    public static MainMockState NeedsAdministrator { get; } = new("needs administrator", SummaryLevel.Paused, "Not sharing yet", "An administrator of this PC has to start it.", null, null,
        SnowflakeSummary.AskAnAdministrator, NoSettings: true);

    /// <summary>Another Windows account's view while sharing is on: whether it shares, the button and the hourly numbers.</summary>
    public static MainMockState SharingHourly { get; } = new("sharing, hourly numbers", SummaryLevel.Paused, "Switched on", "It may be paused.", "Stop sharing", "5",
        "Numbers up to 10:00 AM.\r\n\r\n" + SnowflakeSummary.SharingWithoutNumbers.More, NoSettings: true);

    /// <summary>The same before the first hour is written: whether it shares, and the button.</summary>
    public static MainMockState SharingNoNumbers { get; } = new("sharing, no numbers", SummaryLevel.Paused, "Switched on", "It may be paused.", "Stop sharing", null,
        SnowflakeSummary.SharingWithoutNumbers.More, NoSettings: true);

    /// <summary>The same while a person has stopped it.</summary>
    public static MainMockState StoppedNoNumbers { get; } = new("stopped, no numbers", SummaryLevel.Paused, "Stopped", "It stays off until you start it.", "Start sharing", null, string.Empty, NoSettings: true);

    /// <summary>Part of sharing is missing or half replaced: the one button puts it right.</summary>
    public static MainMockState NeedsPuttingRight { get; } = new("needs putting right", SummaryLevel.Problem, "Not running", "Start sharing puts this right.", "Start sharing", null, string.Empty, NoSettings: true);

    /// <summary>The settings could not be read back, so a data limit may be gone: sharing waits until they are saved.</summary>
    public static MainMockState SettingsReset { get; } = new("settings reset", SummaryLevel.Warning, "Settings were reset", "Sharing waits until they are saved.", "Open Settings", null,
        "A data limit may be gone. If you had one, set it again before you save.");

    /// <summary>How much of the data limit is used is not known any more: sharing waits.</summary>
    public static MainMockState TotalsLost { get; } = new("totals lost", SummaryLevel.Warning, "The data count was lost", "Start sharing to count again from zero.", "Start sharing", null,
        SnowflakeSummary.TotalsWereLost.More);

    /// <summary>A data limit is set, and the count it needs cannot be saved: sharing waits, and goes on by itself.</summary>
    public static MainMockState CountNotSaved { get; } = new("count not saved", SummaryLevel.Warning, "Data count not saved", "Sharing continues once it can be saved.", "Stop sharing", "5",
        "The data limit needs that count. The disk may be full, or another program may be using the file.");

    /// <summary>Sharing is switched off in Windows.</summary>
    public static MainMockState SwitchedOff { get; } = new("switched off", SummaryLevel.Paused, "Switched off", "Nobody can connect through this PC.", "Start sharing", null, string.Empty);

    /// <summary>Sharing, and waiting for someone.</summary>
    public static MainMockState Ready { get; } = new("ready", SummaryLevel.Good, "Sharing", "Waiting for someone to connect.", "Stop sharing", "0", SnowflakeSummary.WorkingMore, RingState.Lit);

    /// <summary>Sharing, and waiting, on a network that limits who can connect: a calm note, never a warning.</summary>
    public static MainMockState Limited { get; } = new("limited", SummaryLevel.Good, "Sharing", "Your network limits who you can help.", "Stop sharing", "5",
        "Most home routers do this. You can still help some people, and nothing needs changing.\r\n\r\n" + SnowflakeSummary.WorkingMore, RingState.Lit);

    /// <summary>People connected now.</summary>
    public static MainMockState Helping { get; } = new("helping", SummaryLevel.Good, "Helping 3 people now", "Sharing is working.", "Stop sharing", "8", SnowflakeSummary.WorkingMore, RingState.On);

    /// <summary>Stopped by the person, two days ago.</summary>
    public static MainMockState Stopped { get; } = new("stopped", SummaryLevel.Paused, "Stopped", "Since 30\u00A0Nov. It stays off until you start it.", "Start sharing", "0", string.Empty);

    /// <summary>Sharing, but a Tor Project server did not answer.</summary>
    public static MainMockState Warning { get; } = new("warning", SummaryLevel.Warning, "Server not answering", "New people cannot connect just now.", "Stop sharing", "5",
        "A request to the Tor Project failed. This usually clears by itself. If it lasts an hour, your network, internet provider, firewall or antivirus may be blocking it.");

    /// <summary>It ran into an error and tries again by itself.</summary>
    public static MainMockState Problem { get; } = new("problem", SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.", "Stop sharing", "5",
        "If this keeps happening, save a log file from About.");

    /// <summary>Windows says sharing is stopped, and starts it by itself shortly: the PC started only minutes ago.</summary>
    public static MainMockState StartingSoon { get; } = new("starting soon", SummaryLevel.Paused, "Starting soon", "You can also start it now.", "Start sharing", null, string.Empty);

    /// <summary>The sharing program reports a state this version does not know: a newer version is what fixes it.</summary>
    public static MainMockState Update { get; } = new("update", SummaryLevel.Warning, "Cannot check sharing", "It may still be on. Update Puddle Jumper to see.", "Open the download page", "5", string.Empty);

    /// <summary>The sharing program is gone, and the app's own copy can be put back.</summary>
    public static MainMockState ProgramMissing { get; } = new("program missing", SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.", "Start sharing", null,
        "An antivirus may have removed it. If it goes again, allow it in your antivirus.");

    /// <summary>The sharing program is gone and so is the app's own copy.</summary>
    public static MainMockState ProgramAndCopyMissing { get; } = new("program and copy missing", SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.", "Open the download page", null,
        "An antivirus may have removed it. If it goes again, allow it in your antivirus.");

    /// <summary>An antivirus would not let the sharing program start.</summary>
    public static MainMockState ProgramBlocked { get; } = new("program blocked", SummaryLevel.Problem, "Blocked by your antivirus", "Allow sgc-snowflake.exe in your antivirus.", "Open Windows Security", null,
        "sgc-snowflake.exe is Puddle Jumper's sharing program. This is likely a false alarm. Windows Security shows which antivirus you have. Allow the file there, under history or quarantine. Then start sharing again.", Second: "Check again");

    /// <summary>Start sharing was pressed, and Windows has not answered yet.</summary>
    public static MainMockState StartingUp { get; } =
        new("starting up", SummaryLevel.Paused, "Starting up", "This can take a few minutes.", null, null, string.Empty, RingState.Filling);

    /// <summary>Nothing has answered for a few seconds, and Windows has not said that sharing is stopped.</summary>
    public static MainMockState NotReadyYet { get; } =
        new("not ready yet", SummaryLevel.Paused, "Sharing is not ready yet", "Wait a minute, or press Start sharing.",
            "Start sharing", null, string.Empty);

    /// <summary>The data limit is reached, and which of the two it was is not known: the longest line.</summary>
    public static MainMockState LimitReached { get; } =
        new("data limit reached", SummaryLevel.Paused, "Data limit reached",
            "Sharing continues at midnight, or when the next month starts.", "Stop sharing", "5", string.Empty);

    /// <summary>A laptop that is not plugged in.</summary>
    public static MainMockState OnBattery { get; } =
        new("paused on battery", SummaryLevel.Paused, "Paused on battery", "It continues when this PC is plugged in.",
            "Stop sharing", "5", string.Empty);

    /// <summary>Start was pressed and accepted, and nothing answers.</summary>
    public static MainMockState DidNotStay { get; } =
        new("did not stay on", SummaryLevel.Problem, "Did not stay on", "Press Start sharing to try again.", "Start sharing", null,
            "If this keeps happening, save a log file from About.");

    /// <summary>Windows took the press and the sharing program did not.</summary>
    public static MainMockState DidNotStart { get; } =
        new("did not start", SummaryLevel.Problem, "Sharing did not start", "Puddle Jumper cannot tell why.",
            "Start sharing", null, string.Empty);

    /// <summary>The last people who were sent here could not connect.</summary>
    public static MainMockState Failing { get; } =
        new("connections failing", SummaryLevel.Warning, "Connections are failing", "People cannot reach this PC just now.",
            "Stop sharing", "5",
            "The last 6 people could not connect. A firewall, an antivirus, a VPN or the network may be blocking them.");

    /// <summary>People are connected, and a Tor Project server did not answer.</summary>
    public static MainMockState NoNewConnections { get; } =
        new("no new connections", SummaryLevel.Warning, "No new connections", "Helping 3 people now.", "Stop sharing", "8",
            "A request to the Tor Project failed. This usually clears by itself.", RingState.On);

    /// <summary>Stopped, with an earlier sharing program, which keeps a stop only while it runs.</summary>
    public static MainMockState StoppedUntilARestart { get; } =
        new("stopped until a restart", SummaryLevel.Paused, "Stopped", "Stopped until this PC restarts.",
            "Start sharing", "0", string.Empty);

    /// <summary>What the app has been told, in each state that is known without a reading; null for every other state.</summary>
    internal static ProxyStatus? WithoutReading(string name)
    {
        ProxyStatus status = new() { HasShared = () => name != ReadyToStart.Name, AccountCanApprove = name != NeedsAdministrator.Name && name != SharingHourly.Name && name != SharingNoNumbers.Name && name != StoppedNoNumbers.Name };
        if (name == ReadyToStart.Name)
        {
            status.NoteDetails(new ServiceDetails(Stop: new StopFound(true)));   // the installer's own stop, which says no time
            status.NotePaused();
        }
        else if (name == SettingsReset.Name)
        {
            status.NoteDetails(new ServiceDetails(Stop: new StopFound(true, null, SettingsReset: true)));
            status.NotePaused();
        }
        else if (name == TotalsLost.Name)
        {
            status.NoteDetails(new ServiceDetails(Stop: new StopFound(true, null, TotalsLost: true)));
            status.NotePaused();
        }
        else if (name == NeedsAdministrator.Name) { status.NoteNotInstalled(); }
        else if (name == SharingHourly.Name || name == SharingNoNumbers.Name || name == StoppedNoNumbers.Name)
        {
            SharedNumbers hourly = new(new DateTimeOffset(new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Local)), 5, 350, new DateOnly(2026, 12, 1), 41, 4600);
            status.NoteDetails(new ServiceDetails(Closed: true, Numbers: name == SharingHourly.Name ? hourly : null, KeepsStops: true));
            if (name != StoppedNoNumbers.Name) { status.NoteStopped(false); } else { status.NotePaused(); }
        }
        else if (name == NeedsPuttingRight.Name)
        {
            status.NoteStopped(true);
            _ = status.NoteProgram(SharingProgramState.NeedsRepair);
        }
        else if (name == SwitchedOff.Name) { status.NoteSwitchedOff(); }
        else if (name == ProgramMissing.Name) { _ = status.NoteProgram(SharingProgramState.Missing); }
        else if (name == ProgramAndCopyMissing.Name) { _ = status.NoteProgram(SharingProgramState.NoCopy); }
        else if (name == ProgramBlocked.Name) { _ = status.NoteProgramBlocked(true); }
        else if (name == StartingUp.Name) { _ = status.NoteStartPressed(DateTimeOffset.UnixEpoch); }
        else if (name == DidNotStay.Name) { status.NoteStartAccepted(DateTimeOffset.UnixEpoch); }
        else if (name == DidNotStart.Name) { _ = status.NoteDidNotStart(DateTimeOffset.UnixEpoch); }
        else { return null; }
        return status;
    }

    /// <summary>The states the pictures show.</summary>
    public static IReadOnlyList<MainMockState> All { get; } = [ReadyToStart, NeedsAdministrator, SharingHourly, SharingNoNumbers, StoppedNoNumbers, StartingSoon, Ready, Limited, Helping, Stopped, Warning, Problem, Update, NeedsPuttingRight, SettingsReset, TotalsLost, CountNotSaved, SwitchedOff, ProgramMissing, ProgramAndCopyMissing, ProgramBlocked,
        StartingUp, NotReadyYet, LimitReached, OnBattery, DidNotStay, DidNotStart, Failing, NoNewConnections, StoppedUntilARestart];
}
