// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests.Design;

/// <summary>One state of the new main window: every visible word of it (docs\design\puddle-jumper-design.md lists the same).</summary>
/// <param name="Name">What the state is called in the pictures and the tests.</param>
/// <param name="Level">The shape and colour.</param>
/// <param name="Headline">The state in a few words.</param>
/// <param name="Line">One short line, or empty.</param>
/// <param name="Action">The one button, or null for none.</param>
/// <param name="Figures">Whether the two figures show (not before the first Start, nor where there is no reading).</param>
/// <param name="Learn">What the closed "Learn more" holds.</param>
/// <param name="NoNumbers">Whether there are no numbers and no settings for this Windows account: no Settings, and no time it was last looked at.</param>
public sealed record MainMockState(string Name, SummaryLevel Level, string Headline, string Line, string? Action, bool Figures, string Learn, bool NoNumbers = false)
{
    private const string FirstLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>Installed, and nobody has pressed Start sharing on this Windows account yet: what a person agrees to is on show beside the button.</summary>
    public static MainMockState ReadyToStart { get; } = new("ready to start", SummaryLevel.Paused, "Ready to start", FirstLine, "Start sharing", false,
        "The Tor Project's servers see the address too, and so do two servers, run by Google and BlackBerry, that help find it.\r\n\r\nWhat people send through this PC is encrypted, and Puddle Jumper cannot read it. Sites they visit do not see your address. They cannot reach your files.\r\n\r\nSharing carries on after a restart, until you press Stop sharing. There is no data limit unless you set one in Settings.");

    /// <summary>Sharing is not there and only an administrator can put it there: no button for a standard account.</summary>
    public static MainMockState NeedsAdministrator { get; } = new("needs administrator", SummaryLevel.Paused, "Not sharing yet", "An administrator has to start sharing.", null, false,
        FirstLine + " " + SnowflakeSummary.AskAnAdministrator, NoNumbers: true);

    /// <summary>Another Windows account's view while sharing is on: whether it shares, and the button, and no numbers or settings.</summary>
    public static MainMockState SharingNoNumbers { get; } = new("sharing, no numbers", SummaryLevel.Good, "Sharing", "Numbers are not shown on this Windows account.", "Stop sharing", false,
        "Sharing is switched on. It can pause by itself, for example on battery or a limited-data connection.", NoNumbers: true);

    /// <summary>The same while a person has stopped it.</summary>
    public static MainMockState StoppedNoNumbers { get; } = new("stopped, no numbers", SummaryLevel.Paused, "Stopped", "It stays off until you start it.", "Start sharing", false,
        SnowflakeSummary.Stopped(null).More, NoNumbers: true);

    /// <summary>Part of sharing is missing or half replaced: the one button puts it right.</summary>
    public static MainMockState NeedsPuttingRight { get; } = new("needs putting right", SummaryLevel.Problem, "Not running", "Start sharing puts this right.", "Start sharing", false,
        "Part of sharing is missing from this PC. Windows asks for your permission first.", NoNumbers: true);

    /// <summary>Sharing is switched off in Windows.</summary>
    public static MainMockState SwitchedOff { get; } = new("switched off", SummaryLevel.Paused, "Switched off", "Sharing is switched off on this PC.", "Start sharing", false,
        "Windows asks for your permission first.");

    /// <summary>Sharing, and waiting for someone.</summary>
    public static MainMockState Ready { get; } = new("ready", SummaryLevel.Good, "Ready to share", "Waiting for someone to connect.", "Stop sharing", true,
        "Your network does not limit who can connect." + SnowflakeSummary.WorkingMore);

    /// <summary>Sharing, and waiting, on a network that limits who can connect: a calm note, never a warning.</summary>
    public static MainMockState Limited { get; } = new("limited", SummaryLevel.Good, "Ready to share", "Your network limits who you can help.", "Stop sharing", true,
        "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing." + SnowflakeSummary.WorkingMore);

    /// <summary>People connected now.</summary>
    public static MainMockState Helping { get; } = new("helping", SummaryLevel.Good, "Helping 3 people", SnowflakeSummary.HelpingLine, "Stop sharing", true,
        "Your network does not limit who can connect." + SnowflakeSummary.WorkingMore);

    /// <summary>Stopped by the person, two days ago.</summary>
    public static MainMockState Stopped { get; } = new("stopped", SummaryLevel.Paused, "Stopped", "Stopped since 30\u00A0Nov. It stays off until you start it.", "Start sharing", true,
        SnowflakeSummary.Stopped(null).More);

    /// <summary>Sharing, but a Tor Project server did not answer.</summary>
    public static MainMockState Warning { get; } = new("warning", SummaryLevel.Warning, "Server not answering", "New people cannot connect just now.", "Stop sharing", true,
        "A Tor Project server did not answer as expected. This usually clears by itself. If this lasts an hour, your network, your internet provider, a firewall or an antivirus may be blocking it.");

    /// <summary>It ran into an error and tries again by itself.</summary>
    public static MainMockState Problem { get; } = new("problem", SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.", "Save a log file", true,
        "If this keeps happening, press Save a log file, then give the file to whoever is helping you.");

    /// <summary>Windows says sharing is stopped, and starts it by itself shortly: the PC started only minutes ago.</summary>
    public static MainMockState StartingSoon { get; } = new("starting soon", SummaryLevel.Paused, "Starting soon", "Windows will start sharing soon.", "Start sharing now", false,
        "Windows starts sharing a minute or two after this PC starts. Start sharing now does not wait.");

    /// <summary>The sharing program reports a state this version does not know: a newer version is what fixes it.</summary>
    public static MainMockState Update { get; } = new("update", SummaryLevel.Problem, "Needs an update", "Update Puddle Jumper to check on sharing.", "Open the download page", true,
        "This version does not know what Puddle Jumper reported.");

    /// <summary>The sharing program is gone, and the app's own copy can be put back.</summary>
    public static MainMockState ProgramMissing { get; } = new("program missing", SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.", "Start sharing", false,
        "An antivirus may have removed it. Windows asks for your permission first. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history).");

    /// <summary>The sharing program is gone and so is the app's own copy.</summary>
    public static MainMockState ProgramAndCopyMissing { get; } = new("program and copy missing", SummaryLevel.Problem, "Snowflake is missing", "Its spare copy is gone too. Install again.", "Open the download page", false,
        "An antivirus may have removed Snowflake and Puddle Jumper's spare copy of it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). Then install again and press Start sharing.");

    /// <summary>An antivirus would not let the sharing program start.</summary>
    public static MainMockState ProgramBlocked { get; } = new("program blocked", SummaryLevel.Problem, "Blocked by your antivirus", SnowflakeSummary.ProgramBlocked.Line, "Open Windows Security", false,
        "This is most likely a false alarm. Allow it in Windows Security: Virus & threat protection, Protection history. If you use another antivirus, allow it there. Then start sharing again.");

    /// <summary>What the app has been told, in each state that is known without a reading; null for every other state.</summary>
    internal static ProxyStatus? WithoutReading(string name)
    {
        ProxyStatus status = new() { HasShared = () => name != ReadyToStart.Name, AccountCanApprove = name != NeedsAdministrator.Name && name != SharingNoNumbers.Name && name != StoppedNoNumbers.Name };
        if (name == ReadyToStart.Name)
        {
            status.NoteDetails(new ServiceDetails(Stop: new StopFound(true)));   // the installer's own stop, which says no time
            status.NotePaused();
        }
        else if (name == NeedsAdministrator.Name) { status.NoteNotInstalled(); }
        else if (name == SharingNoNumbers.Name || name == StoppedNoNumbers.Name)
        {
            status.NoteDetails(new ServiceDetails(Closed: true));
            if (name == SharingNoNumbers.Name) { status.NoteStopped(false); } else { status.NotePaused(); }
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
        else { return null; }
        return status;
    }

    /// <summary>The states the pictures show.</summary>
    public static IReadOnlyList<MainMockState> All { get; } = [ReadyToStart, NeedsAdministrator, SharingNoNumbers, StoppedNoNumbers, StartingSoon, Ready, Limited, Helping, Stopped, Warning, Problem, Update, NeedsPuttingRight, SwitchedOff, ProgramMissing, ProgramAndCopyMissing, ProgramBlocked];
}

/// <summary>The new main window as a mock-up (gallery only), assembled from the design system's components.</summary>
public partial class MainMock : UserControl
{
    /// <summary>Makes the mock-up in one state.</summary>
    /// <param name="state">The state.</param>
    public MainMock(MainMockState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        InitializeComponent();
        State = state;
        AHeader.Mark = Scenes.Mark();
        AHero.Level = state.Level;
        AHero.Headline = state.Headline;
        AHero.Line = state.Line;
        AutomationProperties.SetName(ALearn, "Learn more");
        ALearnText.Text = state.Learn;
        ASettings.Visibility = state.NoNumbers ? Visibility.Collapsed : Visibility.Visible;
        AFigures.Visibility = state.Figures ? Visibility.Visible : Visibility.Collapsed;
        AToday.Header = "Connections today";
        AToday.Content = state == MainMockState.Ready ? "0" : state == MainMockState.Helping ? "8" : "5";
        AToday.Detail = state == MainMockState.Ready ? "0 KB data used" : "350 KB data used";
        ASince.Header = "Connections this month";
        ASince.Content = state == MainMockState.Ready ? "0" : state == MainMockState.Helping ? "44" : "41";
        ASince.Detail = state == MainMockState.Ready ? "0 KB data used" : "4.6 MB data used";
        AUpdated.Text = state.NoNumbers ? string.Empty : "Checked 10:42 AM";   // when it was last looked at, in every state this account may see more of (figures or not)
        AAction.Visibility = state.Action is null ? Visibility.Hidden : Visibility.Visible;   // hidden as in the real window: the footer keeps its height
        AFooter.Visibility = state.Action is null && AUpdated.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // and no bar at all when it has nothing in it
        ACheckAgain.Visibility = state.Action == PuddleJumper.App.MainWindow.OpenSecurityLabel ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(ACheckAgain, PuddleJumper.App.MainWindow.CheckAgainHelp);
        AAction.Content = state.Action;
        if (state.Action is { } action) { AutomationProperties.SetHelpText(AAction, HelpFor(state, action)); }
    }

    /// <summary>The state shown.</summary>
    public MainMockState State { get; }

    private static string HelpFor(MainMockState state, string action) => action switch
    {
        "Save a log file" => PuddleJumper.App.SupportReportFile.WhatItIs,
        "Stop sharing" => PuddleJumper.App.SwitchNotes.StopHelp,
        "Open the download page" => PuddleJumper.App.MainWindow.DownloadPageHelp,
        PuddleJumper.App.MainWindow.OpenSecurityLabel => PuddleJumper.App.MainWindow.OpenSecurityHelp,
        _ => state == MainMockState.NeedsPuttingRight || state == MainMockState.SwitchedOff || state == MainMockState.ProgramMissing ? PuddleJumper.App.SwitchNotes.PutRightHelp : PuddleJumper.App.SwitchNotes.StartHelp,
    };
}
