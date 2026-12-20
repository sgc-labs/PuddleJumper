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
/// <param name="Figures">Whether the two figures show (not before set-up).</param>
/// <param name="Learn">What the closed "Learn more" holds.</param>
public sealed record MainMockState(string Name, SummaryLevel Level, string Headline, string Line, string? Action, bool Figures, string Learn)
{
    /// <summary>What a person has to set up, before anything is shared.</summary>
    public static MainMockState NotSetUp { get; } = new("not set up", SummaryLevel.Paused, "Not set up yet", "Help people get past internet censorship.", "Set up", false,
        "Puddle Jumper lets people whose internet is censored connect through this PC. You are shown what it shares before anything starts.");

    /// <summary>The same in a standard account, which cannot set it up: no button.</summary>
    public static MainMockState NeedsAdministrator { get; } = new("needs administrator", SummaryLevel.Paused, "Not set up yet", "An administrator has to set up sharing.", null, false,
        "Puddle Jumper lets people whose internet is censored connect through this PC. " + SnowflakeSummary.AskAnAdministrator);

    /// <summary>Set up under another Windows account, whose settings this account may not read: no Settings, no figures; an administrator may remove it.</summary>
    public static MainMockState SetUpByAnother { get; } = new("set up by another", SummaryLevel.Paused, "Someone else set sharing up", "Use the Windows account that set up sharing.", "Remove sharing", false,
        SnowflakeSummary.SetUpByAnother.More);

    /// <summary>The same in a standard account, which cannot remove it: no button.</summary>
    public static MainMockState SetUpByAnotherStandard { get; } = new("set up by another, standard account", SummaryLevel.Paused, "Someone else set sharing up", "Use the Windows account that set up sharing.", null, false,
        SnowflakeSummary.SetUpByAnotherStandard.More);

    /// <summary>Set up and waiting for someone.</summary>
    public static MainMockState Ready { get; } = new("ready", SummaryLevel.Good, "Ready to share", "Waiting for someone to connect.", "Pause sharing", true,
        "Your network does not limit who can connect." + SnowflakeSummary.WorkingMore);

    /// <summary>Set up and waiting, on a network that limits who can connect: a calm note, never a warning.</summary>
    public static MainMockState Limited { get; } = new("limited", SummaryLevel.Good, "Ready to share", "Your network limits who you can help.", "Pause sharing", true,
        "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing." + SnowflakeSummary.WorkingMore);

    /// <summary>People connected now.</summary>
    public static MainMockState Helping { get; } = new("helping", SummaryLevel.Good, "Helping 3 people", SnowflakeSummary.HelpingLine, "Pause sharing", true,
        "Your network does not limit who can connect." + SnowflakeSummary.WorkingMore);

    /// <summary>Paused by the person.</summary>
    public static MainMockState Paused { get; } = new("paused", SummaryLevel.Paused, "Paused", "Start sharing when you are ready.", "Start sharing", true,
        "Anyone who was being helped was moved to another volunteer's computer. After you press Start sharing, it can take a few minutes to start again. If this PC restarts, sharing starts again by itself.");

    /// <summary>Sharing, but a Tor Project server did not answer.</summary>
    public static MainMockState Warning { get; } = new("warning", SummaryLevel.Warning, "Server not answering", "New people cannot connect just now.", "Pause sharing", true,
        "A Tor Project server did not answer as expected. This usually clears by itself. If this lasts an hour, your network, your internet provider, a firewall or an antivirus may be blocking it.");

    /// <summary>It ran into an error and tries again by itself.</summary>
    public static MainMockState Problem { get; } = new("problem", SummaryLevel.Problem, "Something went wrong", "It tries again every 5 minutes.", "Save a record for troubleshooting", true,
        "If this keeps happening, press Save a record for troubleshooting, then give the file to whoever is helping you.");

    /// <summary>Windows says sharing is stopped, and starts it by itself shortly: the PC started only minutes ago.</summary>
    public static MainMockState StartingSoon { get; } = new("starting soon", SummaryLevel.Paused, "Starting soon", "Windows will start sharing soon.", "Start sharing now", false,
        "Windows starts sharing a minute or two after this PC starts. Start sharing now does not wait.");

    /// <summary>The sharing program reports a state this version does not know: a newer version is what fixes it.</summary>
    public static MainMockState Update { get; } = new("update", SummaryLevel.Problem, "Needs an update", "Sharing may have stopped. Update Puddle Jumper.", "Open the download page", true,
        "This version does not know what Puddle Jumper reported.");

    /// <summary>The sharing program is gone, and the app's own copy can be put back.</summary>
    public static MainMockState ProgramMissing { get; } = new("program missing", SummaryLevel.Problem, "Snowflake is missing", "Put it back to share again.", "Put back Snowflake", false,
        "An antivirus may have removed it. Put back Snowflake brings it back. If it is removed again, allow it in your antivirus (Windows Security: Virus & threat protection, Protection history).");

    /// <summary>The sharing program is gone and so is the app's own copy.</summary>
    public static MainMockState ProgramAndCopyMissing { get; } = new("program and copy missing", SummaryLevel.Problem, "Snowflake is missing", "Install Puddle Jumper again.", "Open the download page", false,
        "An antivirus may have removed it. Allow it in your antivirus first (Windows Security: Virus & threat protection, Protection history). Then install again and press Put back Snowflake.");

    /// <summary>An antivirus would not let the sharing program start.</summary>
    public static MainMockState ProgramBlocked { get; } = new("program blocked", SummaryLevel.Problem, "Blocked by your antivirus", SnowflakeSummary.ProgramBlocked.Line, "Open Windows Security", false,
        "This is most likely a false alarm. Allow it in Windows Security: Virus & threat protection, Protection history. If you use another antivirus, allow it there. Then start sharing again.");

    /// <summary>Windows still has sharing's service, stopped, and sharing's folder is gone: what is left is removed with one button.</summary>
    public static MainMockState LeftBehind { get; } = new("left behind", SummaryLevel.Problem, "Sharing is still in Windows", "Its program is gone. Remove it, then set up again.", "Remove what is left", false,
        "Windows still lists sharing, but its program, settings and totals are gone. Setting up or removing sharing may have stopped part way. Remove what is left, then press Set up. Nothing else is deleted.");

    /// <summary>What the app has been told when the sharing program cannot run in the state called <paramref name="name"/>; null for every other state.</summary>
    internal static ProxyStatus? WithoutProgram(string name)
    {
        ProxyStatus status = new();
        if (name == ProgramMissing.Name) { _ = status.NoteProgramMissing(true); }
        else if (name == ProgramAndCopyMissing.Name) { _ = status.NoteProgramMissing(true, noCopy: true); }
        else if (name == ProgramBlocked.Name) { _ = status.NoteProgramBlocked(true); }
        else if (name == LeftBehind.Name) { _ = status.NoteLeftBehind(true); }
        else { return null; }
        return status;
    }

    /// <summary>Nothing is set up yet, in either kind of account: no Settings, and no time it was last looked at.</summary>
    public bool IsNotSetUp => this == NotSetUp || this == NeedsAdministrator;

    /// <summary>Nothing set up here, or set up under another Windows account: no Settings, and no time it was last looked at.</summary>
    public bool HasNoSharingHere => IsNotSetUp || this == SetUpByAnother || this == SetUpByAnotherStandard;

    /// <summary>The sixteen states the pictures show.</summary>
    public static IReadOnlyList<MainMockState> All { get; } = [NotSetUp, NeedsAdministrator, SetUpByAnother, SetUpByAnotherStandard, StartingSoon, Ready, Limited, Helping, Paused, Warning, Problem, Update, ProgramMissing, ProgramAndCopyMissing, ProgramBlocked, LeftBehind];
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
        ASettings.Visibility = state.HasNoSharingHere ? Visibility.Collapsed : Visibility.Visible;
        AFigures.Visibility = state.Figures ? Visibility.Visible : Visibility.Collapsed;
        AToday.Header = "Connections today";
        AToday.Content = state == MainMockState.Ready ? "0" : state == MainMockState.Helping ? "8" : "5";
        AToday.Detail = state == MainMockState.Ready ? "0 KB data used" : "350 KB data used";
        ASince.Header = "Connections since 1" + (char)0xA0 + "Dec";   // the day and month kept on one line, as the real window does
        ASince.Content = state == MainMockState.Ready ? "0" : state == MainMockState.Helping ? "44" : "41";
        ASince.Detail = state == MainMockState.Ready ? "0 KB data used" : "4.6 MB data used";
        AUpdated.Text = state.HasNoSharingHere ? string.Empty : "Checked 10:42 AM";   // when it was last looked at, in every state once it is set up (figures or not)
        AAction.Visibility = state.Action is null ? Visibility.Hidden : Visibility.Visible;   // hidden as in the real window: the footer keeps its height
        AFooter.Visibility = state.Action is null && AUpdated.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // and no bar at all when it has nothing in it
        ACheckAgain.Visibility = state.Action == PuddleJumper.App.MainWindow.OpenSecurityLabel ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(ACheckAgain, PuddleJumper.App.MainWindow.CheckAgainHelp);
        AAction.Content = state.Action is { } asks && AsksFirst.Contains(asks) ? PuddleJumper.App.MainWindow.AsksFirst(asks) : state.Action;   // three dots on a button that asks a question before it acts
        if (state.Action is { } action) { AutomationProperties.SetHelpText(AAction, state == MainMockState.Paused ? PuddleJumper.App.PauseNotes.ContinueHelp : HelpFor(action)); }
    }

    /// <summary>The buttons that ask a question first, as the real window marks them.</summary>
    private static readonly string[] AsksFirst = ["Put back Snowflake", PuddleJumper.App.MainWindow.RemoveLeftoverLabel, PuddleJumper.App.MainWindow.RemoveSharingLabel];

    /// <summary>The state shown.</summary>
    public MainMockState State { get; }

    private static string HelpFor(string action) => action switch
    {
        "Set up" => "Shows what Puddle Jumper shares and with whom, then sets it up. Windows asks for your permission first.",
        "Save a record for troubleshooting" => PuddleJumper.App.SupportReportFile.WhatItIs,
        "Start sharing" or PuddleJumper.App.MainWindow.StartNowLabel => "Turns sharing on.",
        "Open the download page" => PuddleJumper.App.MainWindow.DownloadPageHelp,
        "Put back Snowflake" => PuddleJumper.App.MainWindow.PutBackHelp,
        PuddleJumper.App.MainWindow.OpenSecurityLabel => PuddleJumper.App.MainWindow.OpenSecurityHelp,
        PuddleJumper.App.MainWindow.RemoveLeftoverLabel => PuddleJumper.App.MainWindow.RemoveLeftoverHelp,
        PuddleJumper.App.MainWindow.RemoveSharingLabel => PuddleJumper.App.MainWindow.RemoveSharingHelp,
        _ => "Stops sharing until you continue or restart this PC. Anyone being helped is moved to another volunteer's computer.",
    };
}
