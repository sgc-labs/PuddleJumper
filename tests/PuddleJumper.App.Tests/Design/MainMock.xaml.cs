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
/// <param name="NoNumbers">Whether this Windows account sees no settings, and no numbers but the hourly ones: no Settings, and no time it was last looked at.</param>
public sealed record MainMockState(string Name, SummaryLevel Level, string Headline, string Line, string? Action, bool Figures, string Learn, bool NoNumbers = false)
{
    private const string FirstLine = "People whose internet is censored will connect through this PC. They can see its internet address.";

    /// <summary>Installed, and nobody has pressed Start sharing on this Windows account yet: what a person agrees to is on show beside the button.</summary>
    public static MainMockState ReadyToStart { get; } = new("ready to start", SummaryLevel.Paused, "Ready to start", FirstLine, "Start sharing", false,
        SnowflakeSummary.FirstStartMore);

    /// <summary>Sharing is not there and only an administrator can put it there: no button for a standard account.</summary>
    public static MainMockState NeedsAdministrator { get; } = new("needs administrator", SummaryLevel.Paused, "Not sharing yet", "An administrator has to start sharing.", null, false,
        FirstLine + " " + SnowflakeSummary.AskAnAdministrator, NoNumbers: true);

    /// <summary>Another Windows account's view while sharing is on: whether it shares, the button and the hourly numbers, and no settings.</summary>
    public static MainMockState SharingHourly { get; } = new("sharing, hourly numbers", SummaryLevel.Paused, "Sharing is on", "It may be paused. Numbers up to 10:00 AM.", "Stop sharing", true,
        "Numbers here update every hour. Sharing can pause by itself, for example on battery.", NoNumbers: true);

    /// <summary>The same before the first hour is written: whether it shares, and the button.</summary>
    public static MainMockState SharingNoNumbers { get; } = new("sharing, no numbers", SummaryLevel.Paused, "Sharing is on", "It may be paused.", "Stop sharing", false,
        "Numbers here update every hour. Sharing can pause by itself, for example on battery.", NoNumbers: true);

    /// <summary>The same while a person has stopped it.</summary>
    public static MainMockState StoppedNoNumbers { get; } = new("stopped, no numbers", SummaryLevel.Paused, "Stopped", "It stays off until you start it.", "Start sharing", false,
        SnowflakeSummary.Stopped(null).More, NoNumbers: true);

    /// <summary>Part of sharing is missing or half replaced: the one button puts it right.</summary>
    public static MainMockState NeedsPuttingRight { get; } = new("needs putting right", SummaryLevel.Problem, "Not running", "Start sharing puts this right.", "Start sharing", false,
        string.Empty, NoNumbers: true);

    /// <summary>The settings could not be read back, so a data limit may be gone: sharing waits.</summary>
    public static MainMockState SettingsReset { get; } = new("settings reset", SummaryLevel.Warning, "Settings were reset", "Check them in Settings, then start sharing.", "Start sharing", false, string.Empty);

    /// <summary>How much of the data limit is used is not known any more: sharing waits.</summary>
    public static MainMockState TotalsLost { get; } = new("totals lost", SummaryLevel.Warning, "The data count was lost", "Start sharing to count again from zero.", "Start sharing", false,
        SnowflakeSummary.TotalsWereLost.More);

    /// <summary>Sharing is switched off in Windows.</summary>
    public static MainMockState SwitchedOff { get; } = new("switched off", SummaryLevel.Paused, "Switched off", "Sharing is switched off on this PC.", "Start sharing", false,
        string.Empty);

    /// <summary>Sharing, and waiting for someone.</summary>
    public static MainMockState Ready { get; } = new("ready", SummaryLevel.Good, "Sharing", "Waiting for someone to connect.", "Stop sharing", true,
        SnowflakeSummary.WorkingMore);

    /// <summary>Sharing, and waiting, on a network that limits who can connect: a calm note, never a warning.</summary>
    public static MainMockState Limited { get; } = new("limited", SummaryLevel.Good, "Sharing", "Your network limits who you can help.", "Stop sharing", true,
        "Most home routers do this. You can still help some people, and nothing needs changing.\r\n\r\n" + SnowflakeSummary.WorkingMore);

    /// <summary>People connected now.</summary>
    public static MainMockState Helping { get; } = new("helping", SummaryLevel.Good, "Helping 3 people", SnowflakeSummary.HelpingLine, "Stop sharing", true,
        SnowflakeSummary.WorkingMore);

    /// <summary>Stopped by the person, two days ago.</summary>
    public static MainMockState Stopped { get; } = new("stopped", SummaryLevel.Paused, "Stopped", "Stopped since 30\u00A0Nov. It stays off until you start it.", "Start sharing", true,
        SnowflakeSummary.Stopped(null).More);

    /// <summary>Sharing, but a Tor Project server did not answer.</summary>
    public static MainMockState Warning { get; } = new("warning", SummaryLevel.Warning, "Server not answering", "New people cannot connect just now.", "Stop sharing", true,
        "A request to the Tor Project failed. This usually clears by itself. If it lasts an hour, your network, internet provider, firewall or antivirus may be blocking it.");

    /// <summary>It ran into an error and tries again by itself.</summary>
    public static MainMockState Problem { get; } = new("problem", SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.", "Stop sharing", true,
        "If this keeps happening, save a log file from About.");

    /// <summary>Windows says sharing is stopped, and starts it by itself shortly: the PC started only minutes ago.</summary>
    public static MainMockState StartingSoon { get; } = new("starting soon", SummaryLevel.Paused, "Starting soon", "Windows will start sharing soon.", "Start sharing now", false,
        string.Empty);

    /// <summary>The sharing program reports a state this version does not know: a newer version is what fixes it.</summary>
    public static MainMockState Update { get; } = new("update", SummaryLevel.Problem, "Needs an update", "Update Puddle Jumper to check on sharing.", "Open the download page", true,
        string.Empty);

    /// <summary>The sharing program is gone, and the app's own copy can be put back.</summary>
    public static MainMockState ProgramMissing { get; } = new("program missing", SummaryLevel.Problem, "Snowflake is missing", "Start sharing puts it back.", "Start sharing", false,
        "An antivirus may have removed it. If it goes again, allow it there (Windows Security: Virus & threat protection, then Protection history).");

    /// <summary>The sharing program is gone and so is the app's own copy.</summary>
    public static MainMockState ProgramAndCopyMissing { get; } = new("program and copy missing", SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.", "Open the download page", false,
        "An antivirus may have removed it. First allow it there (Windows Security: Virus & threat protection, then Protection history).");

    /// <summary>An antivirus would not let the sharing program start.</summary>
    public static MainMockState ProgramBlocked { get; } = new("program blocked", SummaryLevel.Problem, "Blocked by your antivirus", SnowflakeSummary.ProgramBlocked.Line, "Open Windows Security", false,
        "This is most likely a false alarm. In Windows Security, open Virus & threat protection, then Protection history, and allow it there. Then start sharing again.");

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
            status.NoteDetails(new ServiceDetails(Closed: true, Numbers: name == SharingHourly.Name ? hourly : null));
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
        else { return null; }
        return status;
    }

    /// <summary>The states the pictures show.</summary>
    public static IReadOnlyList<MainMockState> All { get; } = [ReadyToStart, NeedsAdministrator, SharingHourly, SharingNoNumbers, StoppedNoNumbers, StartingSoon, Ready, Limited, Helping, Stopped, Warning, Problem, Update, NeedsPuttingRight, SettingsReset, TotalsLost, SwitchedOff, ProgramMissing, ProgramAndCopyMissing, ProgramBlocked];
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
        ALearn.Visibility = state.Learn.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // as in the real window: nothing more to say, nothing to open
        ASettings.Visibility = state.NoNumbers ? Visibility.Collapsed : Visibility.Visible;
        AFigures.Visibility = state.Figures ? Visibility.Visible : Visibility.Collapsed;
        AToday.Header = "Connections today";
        bool none = state == MainMockState.Ready || state == MainMockState.Stopped;   // stopped before the month began, so nobody since
        AToday.Content = none ? "0" : state == MainMockState.Helping ? "8" : "5";
        AToday.Detail = none ? "0 KB data used" : "350 KB data used";
        ASince.Header = "Connections this month";
        ASince.Content = none ? "0" : state == MainMockState.Helping ? "44" : "41";
        ASince.Detail = none ? "0 KB data used" : "4.6 MB data used";
        AUpdated.Text = state.NoNumbers ? string.Empty : "Checked 10:42 AM";   // when it was last looked at, in every state this account may see more of (figures or not)
        AAction.Visibility = state.Action is null ? Visibility.Hidden : Visibility.Visible;   // hidden as in the real window: the footer keeps its height
        AFooter.Visibility = state.Action is null && AUpdated.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // and no bar at all when it has nothing in it
        ACheckAgain.Visibility = state.Action == PuddleJumper.App.MainWindow.OpenSecurityLabel ? Visibility.Visible : Visibility.Collapsed;
        AAction.Content = state.Action;
        if (state.Action is { } action) { AutomationProperties.SetHelpText(AAction, HelpFor(state, action)); }
    }

    /// <summary>The state shown.</summary>
    public MainMockState State { get; }

    private static string HelpFor(MainMockState state, string action) => action switch
    {
        "Stop sharing" => PuddleJumper.App.SwitchNotes.StopHelp,
        "Open the download page" => PuddleJumper.App.MainWindow.DownloadPageHelp,
        PuddleJumper.App.MainWindow.OpenSecurityLabel => string.Empty,
        _ => state == MainMockState.NeedsPuttingRight || state == MainMockState.SwitchedOff || state == MainMockState.ProgramMissing ? PuddleJumper.App.SwitchNotes.PutRightHelp : PuddleJumper.App.SwitchNotes.StartHelp,
    };
}
