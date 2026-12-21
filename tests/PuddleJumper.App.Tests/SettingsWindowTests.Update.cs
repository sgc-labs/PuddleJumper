// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// Settings while an update runs, the button that updates sharing, the facts a person needs on show
// and the names a voice control can say. Same probe and same way of making the window as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
    private static readonly string[] UpdateFacts = ["moves to another volunteer's computer after a short pause", "If sharing was paused, it runs for up to 30 seconds first, then pauses again", "Windows asks for your permission next"];

    private static string AccessName(UIElement e) => (System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(e) ?? throw new InvalidOperationException()).GetName();

    private static string HelpOf(DependencyObject e) => System.Windows.Automation.AutomationProperties.GetHelpText(e);

    // ---- this copy was replaced by an upgrade while it was open

    [Fact]
    public void AnUnreplacedCopyIsCheckedOffThreadAndSavesQuietly() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.Version.Asked >= 1 && p.SharingReads >= 1));   // looked at as it opened
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Single(p.Saved);
        Assert.Equal(Visibility.Collapsed, w.AStale.Visibility);
    });

    private static readonly string[] WindowsThatAskTheProgramCheck = ["SettingsWindow.xaml.cs", "MainWindow.xaml.cs"];

    [Fact]
    public void WindowsUseTheProgramCheckByDefault() => Sta.Run(() =>
    {
        // Both windows take their check from ThisProgram.Check (what the tests' start-up replaces with a stand-in that never finds a replacement), and ThisProgram.Check is the real check
        // when nothing replaces it. Neither is asked of the real one here: that would count as reaching the PC.
        foreach (string file in WindowsThatAskTheProgramCheck)
        {
            Assert.Contains("internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;", System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/" + file)), StringComparison.Ordinal);
        }
        int reached = 0;
        NeverReplaced standIn = new();
        Assert.Same(standIn, ThisProgram.Choose(standIn, () => reached++));   // a stand-in is what a window gets, and nothing is counted
        Assert.Equal(0, reached);
        Assert.IsType<ReplacedProgramCheck>(ThisProgram.Choose(null, () => reached++));   // nothing replaces it: the real check, counted once
        Assert.Equal(1, reached);
        SettingsWindow w = new(Now, 0);
        Assert.Same(ThisProgram.TestCheck, w.ProgramCheck);   // the window asked ThisProgram.Check, which is the stand-in the tests set
        w.Close();
        string start = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs"));
        int remember = start.IndexOf("ThisProgram.Remember()", StringComparison.Ordinal);
        Assert.True(remember > 0, "the app does not note its program file when it starts");
        Assert.True(remember < start.IndexOf("base.OnStartup(e)", StringComparison.Ordinal), "it is noted after other things have started");
    });

    [Fact]
    public void AReplacedCopyHidesTheSnowflakeUpdate() => Sta.Run(() =>
    {
        // both strips showed at once at the biggest text and a reader could not tell which fixes the warning; a press of Update Snowflake here only stops at the replaced notice
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady };
        p.Version.Replaced = true;
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads >= 1 && w.AStale.Visibility == Visibility.Visible));
        Settle(Looked(w));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.Equal(Visibility.Visible, w.AStale.Visibility);
        Assert.Equal(SettingsWindow.MeteredUnavailableText, w.AMeteredNote.Text);   // not "Update Snowflake first": that button is not there
        w.Close();
    });

    [Fact]
    public void AReplacedCopyIsAnnouncedWithOpenNewFocused() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        p.Version.Replaced = true;
        SettingsWindow w = Make(p);
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AStale.Visibility == Visibility.Visible));
        Assert.Equal("Puddle Jumper was updated while it was open. Open the new version to make changes.", w.AStaleText.Text);
        Assert.DoesNotContain("newer", w.AStaleText.Text, StringComparison.Ordinal);
        Assert.Contains(w.AStaleText, said);   // announced
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Assertive, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.AStaleText));
        Assert.Equal("Open the new version", AccessName(w.AOpenNew));
        Assert.False(string.IsNullOrWhiteSpace(HelpOf(w.AOpenNew)));
        Assert.False(InsideScroller(w.AStale));   // never out of sight
        Rect banner = InClient(w.AStale, w), choices = InClient(w.AScroll, w);   // the first thing in the window: at the top, above the choices that are all greyed
        Assert.True(banner.Top < choices.Top && banner.Bottom <= choices.Top + 0.5, "the notice is not above the choices: " + banner + " and " + choices);
        Assert.True(banner.Top < 40, "the notice is not at the top of the window: " + banner);
        Assert.False(w.ASave.IsEnabled);
        Assert.Same(w.AOpenNew, Looks.Focused(w));   // at the top, in view: Tab would take fourteen stops to get to a button below the choices
        Click(w.AOpenNew);
        Assert.Equal(1, p.Opened);
        w.Close();
    });

    [Theory]
    [InlineData("Save")]
    [InlineData("Remove")]
    [InlineData("Remove Puddle Jumper")]
    [InlineData("Delete logs")]
    [InlineData("Countries")]
    [InlineData("Update Snowflake")]
    public void NoButtonActsOnAReplacedCopyAndFocusGoesToTheFix(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true), Sharing = SharingProgramState.UpdateReady };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Settle(Looked(w));
        Assert.True(Sta.Until(() => p.SharingReads >= 1 && w.AUpdate.Visibility == Visibility.Visible));
        p.Version.Replaced = true;   // an upgrade ran while the window was open
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            switch (which)
            {
                case "Save": w.APause.IsChecked = false; Click(w.ASave); break;
                case "Remove": Click(w.ARemove); break;
                case "Remove Puddle Jumper": w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); Click(w.ARemoveAll); break;
                case "Delete logs": w.AKeepLogs.IsChecked = false; Click(w.ADeleteLogs); break;
                case "Update Snowflake": Click(w.AUpdateNow); break;
                default: Click(w.ACountryButton); break;
            }
            Assert.True(Sta.Until(() => w.AStale.Visibility == Visibility.Visible));
            Assert.Contains(w.AStaleText, said);
        }
        Assert.Same(w.AOpenNew, Looks.Focused(w));
        Assert.Empty(p.Asked);                 // no question the person could not follow through on
        Assert.Empty(p.Saved);
        Assert.Empty(p.HelperRuns);
        Assert.Equal(0, p.Removed);
        Assert.Equal(0, p.CountryRuns);
        Assert.False(p.Closed);
        Assert.False(w.ASave.IsEnabled || w.ARemove.IsEnabled);   // greyed out with the rest, not left busy
        Assert.True(w.AClose.IsEnabled && w.AOpenNew.IsEnabled);
        w.Close();
    });

    [Fact]
    public void AReplacedCopyGreysOutAllButCloseAndOpenNew() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpToDate };
        p.Version.Replaced = true;
        SettingsWindow w = Make(p, Now with { Capacity = 10 });
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads >= 1 && w.AStale.Visibility == Visibility.Visible));
        Settle(Looked(w));
        Control[] off = [w.ALimitPeople, w.APeople, w.ALimitMonth, w.ALimitSpeed, w.APause, w.AMetered, w.ASignIn, w.AKeepLogs,
            w.ACheckReleases, w.ADeleteLogs, w.ACountryButton, w.ARemove, w.ARemoveAll, w.ASave];
        Assert.All(off, c => Assert.False(c.IsEnabled, c.Name));   // nothing changed here could be saved
        Assert.True(w.AClose.IsEnabled && w.AOpenNew.IsEnabled);
        Assert.Same(w.AOpenNew, Looks.Focused(w));
        w.Close();
    });

    [Fact]
    public void ASaveWithNoChangesClosesEvenWhenReplaced() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        p.Version.Replaced = true;
        SettingsWindow w = Make(p);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
        Assert.Equal(Visibility.Collapsed, w.AStale.Visibility);
    });

    [Fact]
    public void TheReplacedCheckReadsTheFileOffThread() => Sta.Run(() =>
    {
        int ui = Environment.CurrentManagedThreadId;
        ReadsOnThread reader = new();
        RunningProgram program = RunningProgram.Remember(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pj-test", "PuddleJumper.App.exe"), reader);
        ReplacedProgramCheck check = new(program);
        Assert.Equal([ui], reader.Threads);   // noted at the start, on the thread that starts the app
        Assert.False(check.HasBeenReplacedAsync().GetAwaiter().GetResult());   // the file is as it was
        reader.Replaced = true;
        Assert.True(check.HasBeenReplacedAsync().GetAwaiter().GetResult());    // an upgrade changed it
        Assert.Equal(3, reader.Threads.Count);
        Assert.All(reader.Threads.Skip(1), t => Assert.NotEqual(ui, t));       // the looks at the file were not on the caller's thread
        reader.Throws = true;
        Assert.False(check.HasBeenReplacedAsync().GetAwaiter().GetResult());   // a file that cannot be looked at is never called replaced
    });

    /// <summary>A file reader that says the file was there at the start and then is gone (or changed), and notes the thread each look was on.</summary>
    private sealed class ReadsOnThread : IProgramFileReader
    {
        public bool Replaced { get; set; }

        public bool Throws { get; set; }

        public List<int> Threads { get; } = [];

        public ProgramFileFacts? Read(string path)
        {
            Threads.Add(Environment.CurrentManagedThreadId);
            if (Throws) { throw new System.IO.IOException("the disk went away"); }
            return Replaced ? new ProgramFileFacts(2, new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc), "2.0") : new ProgramFileFacts(1, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), "1.0");
        }
    }

    // ---- the button that updates sharing

    [Theory]
    [InlineData(SharingProgramState.UpToDate)]
    [InlineData(SharingProgramState.NotSetUp)]
    [InlineData(SharingProgramState.Unknown)]
    public void NoUpdateIsOfferedWhenNoneIsNeeded(SharingProgramState state) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = state };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads == 1));
        Settle(Looked(w));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.DoesNotContain(Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible), b => b.Content as string == "Update Snowflake…");
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, SettingsWindow.SharingUpdateText)]
    [InlineData(SharingProgramState.NeedsRepair, SettingsWindow.SharingRepairText)]
    public void UpdateOrRepairShowsOneQuietButton(SharingProgramState state, string text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = state };
        SettingsWindow w = Make(p);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Looks.ShowOutOfSight(w);
            Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
            Assert.Equal(text, w.AUpdateText.Text);
            Assert.DoesNotContain(w.AUpdateText, said);   // what the window opens with is read with it (issue #245's rule, as the country lists keep it), not announced over it
        }
        Assert.Equal("Update Snowflake…", w.AUpdateNow.Content);
        Assert.Equal("Update Snowflake", AccessName(w.AUpdateNow));
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.AUpdateText));
        string help = HelpOf(w.AUpdateNow);
        if (state == SharingProgramState.NeedsRepair)
        {
            // a repair is described as one (the same words as the main window's button), not as the newer program being put in
            Assert.Equal(PuddleJumper.App.MainWindow.SharingRepairHelp, help);
        }
        else
        {
            Assert.Equal(PuddleJumper.App.MainWindow.SharingUpdateHelp, help);
            Assert.Contains("moves to another volunteer's computer after a short pause", help, StringComparison.Ordinal);   // the cost; what a paused one does is on the line on show
        }
        Assert.Contains("Windows asks", help, StringComparison.Ordinal);
        Assert.True(w.AUpdate.IsDescendantOf(w.AScroll));   // first in the choices, under the title, away from the Remove buttons at the end; the main window says it outside its scrolling part
        Assert.Single(Looks.Walk(w).OfType<Button>(), b => b.IsVisible && b.Content as string == "Update Snowflake…");
        Assert.Contains("moves to another volunteer's computer after a short pause", SettingsWindow.SharingUpdateText, StringComparison.Ordinal);   // what the handover test showed
        Assert.DoesNotContain("minute", SettingsWindow.SharingUpdateText, StringComparison.Ordinal);   // how long the update takes was never measured
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpToDate, false, false, "Save")]
    [InlineData(SharingProgramState.UpdateReady, false, false, "Update Snowflake…")]
    [InlineData(SharingProgramState.NeedsRepair, false, false, "Update Snowflake…")]
    [InlineData(SharingProgramState.Different, false, false, "Replace Snowflake…")]
    [InlineData(SharingProgramState.UpdateReady, true, false, "Save")]   // a standard account is told, with no button: Save stays the main one
    [InlineData(SharingProgramState.UpdateReady, false, true, "Open the new version")]
    [InlineData(SharingProgramState.UpToDate, false, true, "Open the new version")]
    public void TheWindowHasOneMainButtonInEachState(SharingProgramState state, bool standard, bool replaced, string main) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 5: one primary button per window, the one the state asks for most; the rest give way to the secondary look
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = state };
        p.Version.Replaced = replaced;
        SettingsWindow w = Make(p);
        if (standard) { w.ForStandardAccount(); }
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads >= 1 && (!replaced || w.AStale.Visibility == Visibility.Visible)));
        Settle(Looked(w));
        Style primary = (Style)w.FindResource(ActionButton.MainStyleKey);
        Button[] mains = [.. Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible && ReferenceEquals(b.Style, primary))];
        Assert.Equal(main, Assert.Single(mains).Content as string);
        if (main != "Save") { Assert.Same(w.FindResource(ActionButton.GivesWayStyleKey), w.ASave.Style); }
        w.Close();
    });

    [Fact]
    public void UpdateAsksFirstAndANoDoesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, Yes = false };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        ConfirmCopy copy = p.Asked.Single();
        string asked = copy.Spoken + " " + copy.More;
        Assert.Equal(ConfirmWords.UpdateSharing, copy);
        Assert.Equal("Update Snowflake|Not now", p.Labels.Single());
        foreach (string fact in UpdateFacts)
        {
            Assert.Contains(fact, asked, StringComparison.Ordinal);
        }
        Assert.Equal("Update Snowflake?", copy.Question);
        Assert.Contains("moves to another volunteer's computer after a short pause", copy.Line, StringComparison.Ordinal);   // what the person must know before agreeing is on the line, not behind Learn more
        Assert.Contains("up to 30 seconds first", copy.Line, StringComparison.Ordinal);
        Assert.Contains("pauses again", copy.Line, StringComparison.Ordinal);
        Assert.Empty(p.HelperRuns);
        Assert.True(w.AUpdateNow.IsEnabled && w.ASave.IsEnabled);
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);   // still offered
        w.Close();
    });

    [Fact]
    public void AYesRunsTheUpdateAndTheButtonGoes() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, SharingAfter = SharingProgramState.UpToDate };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        _ = w.AUpdateNow.Focus();
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Collapsed));
        (string operation, IReadOnlyDictionary<string, JsonElement> args) = Assert.Single(p.HelperRuns);
        Assert.Equal("snowflake-update", operation);
        Assert.Equal(SnowflakeUpdate.OperationName, operation);
        Assert.Equal(["userSid"], args.Keys);
        Assert.Equal("S-1-5-21-1-2-3-1001", args["userSid"].GetString());
        Assert.Equal(2, p.SharingReads);   // looked at again, not assumed
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(SettingsWindow.SharingUpdated, w.AProblem.Text);   // it does not finish in silence: the progress window that said so is gone
        Assert.Equal(SummaryLevel.Paused, w.AMark.Level);       // a note, not a problem
        Assert.False(p.Closed);            // the window stays: the person may have more to change
        Assert.True(w.ASave.IsEnabled && w.ARemove.IsEnabled);
        Assert.NotNull(Looks.Focused(w));
        Assert.True(Sta.Until(() => Looks.Focused(w) is UIElement { IsVisible: true }));   // the button that had the keyboard is gone: it is not left nowhere
        w.Close();
    });

    [Fact]
    public void ADifferentVersionIsNotNewerAndIsReplacedAfterAsking() => Sta.Run(() =>
    {
        // a program no version of the app came with (a newer one, after an older app was put over a newer one) is not "a newer version"
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.Different, SharingAfter = SharingProgramState.UpToDate };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Assert.Equal(SettingsWindow.SharingDifferentText, w.AUpdateText.Text);
        Assert.DoesNotContain("newer", w.AUpdateText.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Replace Snowflake…", w.AUpdateNow.Content);
        Assert.Equal("Replace Snowflake", AccessName(w.AUpdateNow));
        Assert.Equal(PuddleJumper.App.MainWindow.SharingDifferentHelp, HelpOf(w.AUpdateNow));
        Assert.DoesNotContain("newer", HelpOf(w.AUpdateNow), StringComparison.OrdinalIgnoreCase);
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Collapsed));
        ConfirmCopy copy = p.Asked.Single();
        Assert.Equal(ConfirmWords.ReplaceSharing, copy);
        Assert.Equal("Replace Snowflake|Not now", p.Labels.Single());
        string asked = copy.Spoken + " " + copy.More;
        foreach (string fact in UpdateFacts)
        {
            Assert.Contains(fact, asked, StringComparison.Ordinal);   // the same operation, so the same consequences
        }
        Assert.Contains("may be older", copy.More, StringComparison.Ordinal);   // honest about which way it goes
        (string operation, _) = Assert.Single(p.HelperRuns);
        Assert.Equal(SnowflakeUpdate.OperationName, operation);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(PuddleJumper.App.MainWindow.SharingPutBack, w.AProblem.Text);   // not "up to date": the version that comes with the app may be older than the one it replaced
        w.Close();
    });

    [Fact]
    public void AnUpdateThatDidNotTakeKeepsTheButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, SharingAfter = SharingProgramState.UpdateReady };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => p.SharingReads == 2 && w.ASave.IsEnabled));
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);
        Assert.NotEqual(SettingsWindow.SharingUpdated, w.AProblem.Text);   // and it does not say it is up to date either
        w.Close();
    });

    [Fact]
    public void ARepairRunsTheUpdateOperation() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.NeedsRepair };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => p.HelperRuns.Count == 1));
        Assert.Equal("snowflake-update", p.HelperRuns[0].Operation);
        Assert.Equal(["userSid"], p.HelperRuns[0].Args.Keys);
        w.Close();
    });

    /// <summary>What a run that did not finish can come back with, and the line the progress window shows for it (the whole reason where it is thirteen words or fewer, or the short line that says what to do).</summary>
    public static TheoryData<string?, bool, ElevatedWhy, string> RunsThatDidNotFinish() => new()
    {
        { ElevatedRunner.NotAllPutBack, false, ElevatedWhy.None, "It may be only part done. Press the same button to try\u00A0again." },
        { ElevatedRunner.CouldNotGoAhead, true, ElevatedWhy.None, "Nothing was changed. Press the same button to try\u00A0again." },
        { ElevatedLauncher.LostTouch, false, ElevatedWhy.None, "It may be only part done. Check Puddle Jumper, then try\u00A0again." },
        { ElevatedLauncher.NeedsAdministrator, true, ElevatedWhy.None, "Nothing was changed. Sign in to an administrator account, then try\u00A0again." },
        { ElevatedLauncher.AdministratorProtection, true, ElevatedWhy.None, "Nothing was changed. This change cannot be made with Windows' Administrator protection on." },   // no prompt, nothing to try
        { ElevatedLauncher.UnsupportedAccount, true, ElevatedWhy.None, "Nothing was changed. Sign in to a local or Microsoft account." },   // refused before Windows asks
        { ElevatedLauncher.RefusedAfterApproval, true, ElevatedWhy.None, "Nothing was changed. The app could not make this change." },        // the same account would be refused again: no "try again"
        { ElevatedLauncher.DidNotStart, true, ElevatedWhy.None, "Nothing was changed. Press the same button to try\u00A0again." },
        { ElevatedReasons.Say(ElevatedWhy.Busy), true, ElevatedWhy.Busy, "Nothing was changed. Wait for the other change, then try\u00A0again." },
        { ElevatedReasons.Say(ElevatedWhy.FolderNotSafe), true, ElevatedWhy.FolderNotSafe, "Nothing was changed. Ask whoever looks after this PC to check the SGC Labs folder." },   // two past the budget: it names the folder
        { ElevatedLauncher.NotTheHelper, true, ElevatedWhy.None, "Windows' permission step went wrong. Press the same button to try\u00A0again." },   // its cause stays on show, never the calm line
        { "It did not work.", false, ElevatedWhy.None, "It did not work." },   // a reason that is a line is said as it is
        { "  ", false, ElevatedWhy.None, "It may be only part done." },       // no reason: what is true of the PC
        { null, true, ElevatedWhy.None, "Nothing was changed." },
    };

    [Theory]
    [MemberData(nameof(RunsThatDidNotFinish))]
    public void AFailedUpdateShowsTheShortProgressLine(string? reason, bool undone, ElevatedWhy why, string line) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ElevatedResult failure = new(false, reason, undone, why);
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, HelperDone = false, Failure = failure };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(line, w.AProblem.Text);
        if (!string.IsNullOrWhiteSpace(reason))
        {
            ElevatedProgressModel progress = new();
            progress.End(failure);
            Assert.Equal(progress.OnShow, w.AProblem.Text);   // the very line the progress window showed
        }
        Assert.InRange(ElevatedProgressModel.Words(w.AProblem.Text), 1, ElevatedReasons.AsksForTheFolder(why) ? ElevatedReasons.MostWordsAskingForTheFolder : ElevatedProgressModel.MostWordsOnShow);   // a short line
        Assert.Equal(Name(w.AProblem), w.AProblem.Text);
        w.Close();
    });

    [Theory]
    [InlineData("Save")]
    [InlineData("Remove")]
    [InlineData("Remove Puddle Jumper")]
    [InlineData("Countries")]
    public void EveryHelperButtonSaysTheShortLineIfUnfinished(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, RemoveDone = false, CountryDone = false, Failure = new ElevatedResult(false, ElevatedRunner.NotAllPutBack, Undone: false), Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryButton.Visibility == Visibility.Visible));
        switch (which)
        {
            case "Save": w.APause.IsChecked = false; Click(w.ASave); break;
            case "Remove": Click(w.ARemove); break;
            case "Countries": Click(w.ACountryButton); break;
            default: Click(w.ARemoveAll); break;
        }
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("It may be only part done. Press the same button to try\u00A0again.", w.AProblem.Text);
        Assert.DoesNotContain("not every change could be put back", w.AProblem.Text, StringComparison.Ordinal);   // not the whole reason
        w.Close();
    });

    [Fact]
    public void AnUpdateIsAnnouncedEachTimeItAppearsOrChanges() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpToDate };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => p.SharingReads >= 1));
        Looks.Settle(w);   // the look the window makes as it opens is finished and shown
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            void Look(SharingProgramState state)
            {
                p.Sharing = state;
                Task look = w.CheckSharingAsync();
                Assert.True(Sta.Until(() => look.IsCompleted));
            }
            Look(SharingProgramState.UpdateReady);          // newer sharing was found while the window was open: a change
            Assert.Equal(SettingsWindow.SharingUpdateText, w.AUpdateText.Text);
            Assert.Single(said);
            Look(SharingProgramState.UpdateReady);          // the same again: nothing new to say
            Assert.Single(said);
            Look(SharingProgramState.NeedsRepair);          // another thing to say
            Assert.Equal(SettingsWindow.SharingRepairText, w.AUpdateText.Text);
            Assert.Equal(2, said.Count);
            Look(SharingProgramState.UpToDate);             // gone
            Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
            Look(SharingProgramState.NeedsRepair);          // and back, in the very same words: still news
            Assert.Equal(3, said.Count);
            Assert.All(said, s => Assert.Same(w.AUpdateText, s));
        }
        w.Close();
    });

    [Fact]
    public void AnUnfinishedUpdateSaysWhyAndKeepsTheButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, HelperDone = false };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("no", w.AProblem.Text);
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);
        Assert.Equal(1, p.SharingReads);   // nothing changed, so nothing is looked at again
        Assert.True(w.AUpdateNow.IsEnabled);
        w.Close();
    });

    [Fact]
    public void ADeclinedPromptIsSaidInWordsForTheUpdate() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, Declined = true };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);
        w.Close();
    });

    [Fact]
    public void ASecondPressDuringTheUpdateRunsNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = SharingProgramState.UpdateReady, HoldHelper = new TaskCompletionSource() };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => p.HelperRuns.Count == 1));
        Assert.False(w.AUpdateNow.IsEnabled);
        Assert.False(w.ASave.IsEnabled);
        Click(w.AUpdateNow);
        Click(w.ARemove);
        p.HoldHelper.SetResult();
        Assert.True(Sta.Until(() => w.ASave.IsEnabled));
        Assert.Single(p.HelperRuns);
        Assert.Equal(0, p.Removed);
        w.Close();
    });

    [Fact]
    public void TheDefaultSharingLookIsTheCoresAndNeverThrows() => Sta.Run(() =>
    {
        SettingsWindow w = new(Now, 0);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        SharingProgramState state = w.ReadSharingProgram(cancelled.Token).GetAwaiter().GetResult();
        Assert.Contains(state, new[] { SharingProgramState.Unknown, SharingProgramState.NotSetUp, SharingProgramState.UpToDate });   // cancelled: nothing is ever offered on it
        Assert.Equal(["userSid"], SettingsWindow.SharingUpdateArguments("S-1-5-21-1-2-3-1001").Keys);
        w.Close();
    });

    [Fact]
    public void ASaveTheCountryListsAndARemovalAreSentForTheAccountTheAppRunsAs()
    {
        // the helper refuses a change of settings, of the country lists or a removal without the account, and checks it is the one that set sharing up
        Dictionary<string, System.Text.Json.JsonElement> changes = new() { ["capacity"] = System.Text.Json.JsonSerializer.SerializeToElement(20) };
        Dictionary<string, System.Text.Json.JsonElement> sent = SettingsWindow.ForThePerson(changes, "S-1-5-21-1-2-3-1001");
        Assert.Equal(["capacity", "userSid"], sent.Keys.Order());
        Assert.Equal(20, sent["capacity"].GetInt32());
        Assert.Equal("S-1-5-21-1-2-3-1001", sent["userSid"].GetString());
        Assert.Equal(["capacity"], changes.Keys);   // the changes themselves, which name what the save says it does, are left as they were
        string code = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml.cs"));
        Assert.Contains("SnowflakeSettingsChange.OperationName, ForThePerson(changes, UserSid())", code, StringComparison.Ordinal);
        Assert.Contains("SnowflakeGeoIpUpdate.OperationName, ForThePerson(new Dictionary<string, JsonElement>(), UserSid())", code, StringComparison.Ordinal);
        foreach (SnowflakeRemoveMode mode in new[] { SnowflakeRemoveMode.PersonRemovingTheirOwn, SnowflakeRemoveMode.AdministratorRemovingForEveryone })
        {
            Dictionary<string, System.Text.Json.JsonElement> removal = SettingsWindow.RemoveArguments(mode, "S-1-5-21-1-2-3-1001");
            Assert.Equal([SnowflakeRemove.ModeKey, "userSid"], removal.Keys.Order());
            Assert.Equal(mode.ToString(), removal[SnowflakeRemove.ModeKey].GetString());
        }
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SettingsWindow.RemoveArguments(SnowflakeRemoveMode.InstallerRemovingTheApp, "S-1-5-21-1-2-3-1001"));   // never sent on the pipe
        Assert.Contains("SnowflakeRemove.OperationName, RemoveArguments(SnowflakeRemoveMode.PersonRemovingTheirOwn, UserSid())", code, StringComparison.Ordinal);
        string main = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs"));
        Assert.Contains("SnowflakeRemove.OperationName, SettingsWindow.RemoveArguments(mode, RealPc.UserSid())", main, StringComparison.Ordinal);
        // the removal for every account is asked for by one button only, the main window's Remove sharing; Settings never asks for it
        Assert.DoesNotContain(code.Split('\n'), l => l.Contains("OperationName", StringComparison.Ordinal) && l.Contains(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone), StringComparison.Ordinal));
        string[] forEveryone = [.. main.Split('\n').Where(l => l.Contains(nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone), StringComparison.Ordinal))];
        string only = Assert.Single(forEveryone);
        Assert.Contains("ControlAction.RemoveSharing", only, StringComparison.Ordinal);
        Assert.Contains("ConfirmWords.RemoveOthersSharingFor(", only, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(SnowflakeRemoveMode.InstallerRemovingTheApp), main, StringComparison.Ordinal);
        Assert.DoesNotContain("SnowflakeRemove.OperationName, new Dictionary", code + main, StringComparison.Ordinal);
    }

    // ---- the question for deleting the logs says what else is saved

    [Fact]
    public void DeleteLogsMentionsOtherChangesOnlyWhenAny() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe plain = new();
        SettingsWindow a = Make(plain, Now with { KeepLogs = false });
        Click(a.ADeleteLogs);
        Assert.True(Sta.Until(() => plain.Closed));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem), plain.Asked.Single());
        Assert.DoesNotContain("other changes", plain.Asked.Single().Line, StringComparison.Ordinal);

        Probe more = new();
        SettingsWindow b = Make(more, Now with { KeepLogs = false });
        b.APause.IsChecked = false;   // another change in the window (one that drops nobody, so no other question is asked)
        Click(b.ADeleteLogs);
        Assert.True(Sta.Until(() => more.Asked.Count == 1));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: true), more.Asked.Single());
        Assert.Contains("Your other changes in this window are saved with it.", more.Asked.Single().Line, StringComparison.Ordinal);   // on the line, not behind Learn more
        Assert.True(Sta.Until(() => more.Closed));
        Assert.Equal(["deleteLogs", "keepLogs", "pauseOnBattery"], more.Saved.Single().Keys.Order(StringComparer.Ordinal).ToList());   // and the other change is saved, as the question said
    });

    [Fact]
    public void JustTurningLogsOffIsNotAnOtherChange() => Sta.Run(() =>
    {
        // Delete logs is only reachable once the switch is off, so for a person who had logs on and has just turned them off, that change is why the button is there:
        // the question must not tell them "your other changes are saved with it" when there are none
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);   // logs were on
        w.AKeepLogs.IsChecked = false;
        Click(w.ADeleteLogs);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem), p.Asked.Single());
        Assert.Equal(["deleteLogs", "keepLogs"], p.Saved.Single().Keys.Order(StringComparer.Ordinal).ToList());
    });

    [Fact]
    public void ALateReplacedNoticeTakesFocusFromTheGreyedBox() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        TaskCompletionSource<bool> look = new();
        p.Version.Hold = look;   // a slow look: the person is typing before it finishes
        SettingsWindow w = Make(p, Now with { Capacity = 10 });
        Looks.ShowOutOfSight(w);
        _ = w.APeople.Focus();
        Assert.Same(w.APeople, Looks.Focused(w));
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            look.SetResult(true);
            Assert.True(Sta.Until(() => w.AStale.Visibility == Visibility.Visible));
            Assert.Contains(w.AStaleText, said);        // it is announced
        }
        Assert.False(w.APeople.IsEnabled);              // the box is off: what is typed there could not be saved
        Assert.Same(w.AOpenNew, Looks.Focused(w));      // so the keyboard goes to the one button that helps
        Assert.True(w.AOpenNew.IsEnabled && w.AOpenNew.IsVisible);
        w.Close();
    });

    [Fact]
    public void LogsOffThenSaveAsksTheShortQuestion() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.AKeepLogs.IsChecked = false;
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true), p.Asked.Single());
    });

    [Fact]
    public void OnlySaveSaysLogsOffIsSavedEitherWay() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe viaSave = new() { Yes = false };   // "Keep what is there": the logs are kept and the save still goes ahead
        SettingsWindow a = Make(viaSave);
        a.AKeepLogs.IsChecked = false;
        Click(a.ASave);
        Assert.True(Sta.Until(() => viaSave.Closed));
        Assert.Contains("Turning logs off is saved either way.", viaSave.Asked.Single().Line, StringComparison.Ordinal);
        Assert.False(viaSave.Saved.Single()["keepLogs"].GetBoolean());       // and it was: the keepLogs setting went in, though the logs were kept
        Assert.False(viaSave.Saved.Single().ContainsKey("deleteLogs"));

        Probe viaButton = new() { Yes = false };   // "Keep the logs": nothing is saved at all, so the sentence would be false here
        SettingsWindow b = Make(viaButton);
        b.AKeepLogs.IsChecked = false;
        Click(b.ADeleteLogs);
        Assert.True(Sta.Until(() => viaButton.Asked.Count == 1));
        Assert.DoesNotContain("either way", viaButton.Asked.Single().Line, StringComparison.Ordinal);
        Assert.Empty(viaButton.Saved);
        b.Close();
    });

    // ---- facts a person needs are on show, not only behind an "i"

    [Fact]
    public void TheSpeedGuideShowsOnlyWhileTheLimitIsOn() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), null, speed: 20);
        Looks.ShowOutOfSight(w);
        Assert.Equal(true, w.ALimitSpeed.IsChecked);
        Assert.Equal(Visibility.Visible, w.ASpeedGuide.Visibility);
        Assert.True(w.ASpeedGuide.IsVisible);
        Assert.Contains("guide", w.ASpeedGuide.Text, StringComparison.Ordinal);
        Assert.Contains("Treat this limit", w.ASpeedGuide.Text, StringComparison.Ordinal);
        w.ALimitSpeed.IsChecked = false;
        Assert.Equal(Visibility.Collapsed, w.ASpeedGuide.Visibility);
        w.ALimitSpeed.IsChecked = true;
        Assert.Equal(Visibility.Visible, w.ASpeedGuide.Visibility);
        w.Close();
    });

    [Fact]
    public void TheSpreadNoteSaysSharingStopsUntilMidnight() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { CapGB = 60 });
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASpreadNote.IsVisible);
        w.ASpread.IsChecked = true;
        w.UpdateLayout();
        Assert.True(w.ASpreadNote.IsVisible);
        Assert.Contains("stops until midnight", w.ASpreadNote.Text, StringComparison.Ordinal);
        Assert.Contains("about 2 GB a day", w.ASpreadNote.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Collapsed, w.ASpreadInfoNote.Visibility);   // the "i" says more; the consequence is not left to it
        w.ALimitMonth.IsChecked = false;
        Assert.False(w.ASpreadNote.IsVisible);   // with the monthly limit off, spreading does nothing and says nothing
        w.Close();
    });

    [Theory]
    [InlineData(GeoIpState.NotThere, false, "There is no list of countries on this PC.")]
    [InlineData(GeoIpState.NotThere, true, "")]    // a button adds it, and says so
    [InlineData(GeoIpState.Unreadable, false, "The list of countries could not be read.")]
    [InlineData(GeoIpState.Unreadable, true, "The list of countries could not be read.")]
    [InlineData(GeoIpState.Old, false, "The list of countries may be out of date.")]
    [InlineData(GeoIpState.UpdateAvailable, true, "")]
    [InlineData(GeoIpState.Current, false, "")]
    public void WhyCountsAreOffIsShownUnderTheRow(GeoIpState state, bool fixable, string reason) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(state, state is GeoIpState.NotThere or GeoIpState.Unreadable ? null : Made, fixable) };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Settle(Looked(w));
        Assert.Equal(reason, w.ACountryReason.Visibility == Visibility.Visible ? w.ACountryReason.Text : string.Empty);
        Assert.Equal(reason.Length > 0, w.ACountryReason.IsVisible);
        Assert.Equal(Visibility.Collapsed, w.ACountryNotes.Visibility);   // the long sentence is still behind the "i"
        w.Close();
    });

    [Fact]
    public void TheCountryButtonSaysSharingStopsForAMoment() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Contains("stops for a moment", HelpOf(w.ACountryButton), StringComparison.Ordinal);
        Assert.Contains("moves to another volunteer's computer", HelpOf(w.ACountryButton), StringComparison.Ordinal);   // the same restart as Update Snowflake
        Assert.Contains("stops for a moment", w.ACountryHelp.Text, StringComparison.Ordinal);
        Assert.Contains("moves to another volunteer's computer", w.ACountryHelp.Text, StringComparison.Ordinal);
        w.Close();
    });

    // ---- the words a voice control says are in the names (Label in Name)

    [Fact]
    public void AccessNamesStartWithTheWordsOnScreen() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        (TextBox Box, string Label)[] boxes =
        [
            (w.APeople, "Limit people at once"), (w.AGB, "Limit data each month"), (w.ADay, w.ADayLabel.Text), (w.ASpeed, "Limit speed"),
        ];
        foreach ((TextBox box, string label) in boxes)
        {
            Assert.StartsWith(label, AccessName(box), StringComparison.Ordinal);
        }
        Assert.Equal("Count months from day", w.ADayLabel.Text);
        Assert.Same(w.ADayLabel, System.Windows.Automation.AutomationProperties.GetLabeledBy(w.ADay));
        // and a switch or a button is named by the words on it, whatever else its name says
        foreach (ContentControl control in Looks.Walk(w).OfType<ContentControl>().Where(c => c is CheckBox or Button && c.Content is string))
        {
            Assert.Contains(((string)control.Content).TrimEnd('…'), AccessName(control), StringComparison.Ordinal);   // the words, not the "…" that says a question follows: a name is a label
        }
        w.Close();
    });

    // ---- the sentence about a permission that was not given goes when something else is edited

    private static readonly (string Name, Action<SettingsWindow> Edit)[] Edits =
    [
        ("people box", w => w.APeople.Text = "31"),
        ("month box", w => w.AGB.Text = "777"),
        ("day box", w => w.ADay.Text = "9"),
        ("speed box", w => w.ASpeed.Text = "40"),
        ("people switch", w => w.ALimitPeople.IsChecked = w.ALimitPeople.IsChecked != true),
        ("month switch", w => w.ALimitMonth.IsChecked = w.ALimitMonth.IsChecked != true),
        ("spread switch", w => w.ASpread.IsChecked = w.ASpread.IsChecked != true),
        ("speed switch", w => w.ALimitSpeed.IsChecked = w.ALimitSpeed.IsChecked != true),
        ("battery switch", w => w.APause.IsChecked = w.APause.IsChecked != true),
        ("metered switch", w => w.AMetered.IsChecked = w.AMetered.IsChecked != true),
        ("logs switch", w => w.AKeepLogs.IsChecked = w.AKeepLogs.IsChecked != true),
    ];

    public static TheoryData<string> EditNames() => [.. Edits.Select(e => e.Name)];

    private static SettingsWindow DeclinedSave(Probe p, DateTimeOffset[] now)
    {
        SettingsWindow w = Make(p);
        w.Clock = () => now[0];
        Looks.ShowOutOfSight(w);
        Settle(Looked(w));
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);
        return w;
    }

    [Theory]
    [MemberData(nameof(EditNames))]
    public void ThePermissionSentenceGoesWhenAnythingElseInTheWindowIsEditedOnceItHasBeenAnnounced(string name) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset[] now = [new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)];
        SettingsWindow w = DeclinedSave(new Probe { Declined = true }, now);
        now[0] += SettingsWindow.PermissionSentenceHold + TimeSpan.FromMilliseconds(1);   // a screen reader has had its time
        Edits.Single(e => e.Name == name).Edit(w);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Assert.Equal(string.Empty, w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void ThePermissionLineStaysThroughTheHoldThenAnEditClears() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset[] now = [new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)];
        SettingsWindow w = DeclinedSave(new Probe { Declined = true }, now);
        w.APeople.Text = "31";   // straight away: it was only just said
        Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        now[0] += SettingsWindow.PermissionSentenceHold;
        w.APeople.Text = "32";   // the first edit after it was announced
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        w.Close();
    });

    [Fact]
    public void AnEditInTheHoldClearsTheLineWhenItEnds() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset[] now = [new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)];
        SettingsWindow w = DeclinedSave(new Probe { Declined = true }, now);
        now[0] += SettingsWindow.PermissionSentenceHold - TimeSpan.FromMilliseconds(100);   // a moment of the hold is left
        w.APeople.Text = "31";                                                              // the one edit, and then the person stops
        Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);                   // not taken away while it is being read
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Collapsed), "it is not left up for good");
        Assert.Equal(string.Empty, w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void AReplacingLineOutlivesTheOldLinesWait() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset[] now = [new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)];
        SettingsWindow w = DeclinedSave(new Probe { Declined = true }, now);
        now[0] += SettingsWindow.PermissionSentenceHold - TimeSpan.FromMilliseconds(100);
        w.APeople.Text = "31";                                   // the wait begins
        w.Say("Something else is wrong.", isProblem: true);
        Assert.False(Sta.Until(() => w.AProblem.Text != "Something else is wrong.", TimeSpan.FromMilliseconds(600)));
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        w.Close();
    });

    [Fact]
    public void AnEditLeavesANewerProblemLineAlone() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset[] now = [new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero)];
        SettingsWindow w = DeclinedSave(new Probe { Declined = true }, now);
        w.Say("Something else is wrong.", isProblem: true);   // a newer line replaces it
        now[0] += TimeSpan.FromMinutes(1);
        w.APeople.Text = "31";
        Assert.Equal("Something else is wrong.", w.AProblem.Text);   // an edit does not clear what it was not said about
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        w.Close();
    });}
