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

// Settings once this copy was replaced, what a run that did not finish says, the facts a person needs on show
// and the names a voice control can say. Same probe and same way of making the window as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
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

    [Fact]
    public void WindowsUseTheProgramCheckByDefault() => Sta.Run(() =>
    {
        // Both windows take their check from ThisProgram.Check (what the tests' start-up replaces with a stand-in that never finds a replacement), and ThisProgram.Check is the real check
        // when nothing replaces it. Neither is asked of the real one here: that would count as reaching the PC.
        int reached = 0;
        NeverReplaced standIn = new();
        Assert.Same(standIn, ThisProgram.Choose(standIn, () => reached++));   // a stand-in is what a window gets, and nothing is counted
        Assert.Equal(0, reached);
        Assert.IsType<ReplacedProgramCheck>(ThisProgram.Choose(null, () => reached++));   // nothing replaces it: the real check, counted once
        Assert.Equal(1, reached);
        SettingsWindow w = new(Now, 0);
        Assert.Same(ThisProgram.TestCheck, w.ProgramCheck);   // the window asked ThisProgram.Check, which is the stand-in the tests set
        w.Close();
        MainWindow main = new();
        Assert.Same(ThisProgram.TestCheck, main.ProgramCheck);
        main.Close();
        string start = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs"));
        int remember = start.IndexOf("ThisProgram.Remember()", StringComparison.Ordinal);
        Assert.True(remember > 0, "the app does not note its program file when it starts");
        Assert.True(remember < start.IndexOf("base.OnStartup(e)", StringComparison.Ordinal), "it is noted after other things have started");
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
        Assert.Equal("A newer Puddle Jumper is installed. Open it to make changes.", w.AStaleText.Text);
        Assert.Contains(w.AStaleText, said);   // announced
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Assertive, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.AStaleText));
        Assert.Equal("Open the new version", AccessName(w.AOpenNew));   // the notice above it says why: no hint repeats it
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
    [InlineData("Remove Puddle Jumper")]
    [InlineData("Delete logs")]
    [InlineData("Countries")]
    public void NoButtonActsOnAReplacedCopyAndFocusGoesToTheFix(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Settle(Looked(w));
        Assert.True(Sta.Until(() => p.SharingReads >= 1));
        p.Version.Replaced = true;   // an upgrade ran while the window was open
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            switch (which)
            {
                case "Save": w.APause.IsChecked = false; Click(w.ASave); break;
                case "Remove Puddle Jumper": w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); Click(w.ARemoveAll); break;
                case "Delete logs": w.AKeepLogs.IsChecked = false; Click(w.ADeleteLogs); break;
                default: Click(w.ACountryButton); break;
            }
            Assert.True(Sta.Until(() => w.AStale.Visibility == Visibility.Visible));
            Assert.Contains(w.AStaleText, said);
        }
        Assert.Same(w.AOpenNew, Looks.Focused(w));
        Assert.Empty(p.Asked);                 // no question the person could not follow through on
        Assert.Empty(p.Saved);
        Assert.Empty(p.Uninstalls);
        Assert.Equal(0, p.CountryRuns);
        Assert.False(p.Closed);
        Assert.False(w.ASave.IsEnabled || w.ARemoveAll.IsEnabled);   // greyed out with the rest, not left busy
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
            w.ACheckReleases, w.ADeleteLogs, w.ACountryButton, w.ARemoveAll, w.ASave];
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
        RunningProgram program = RunningProgram.Remember(System.IO.Path.Join(System.IO.Path.GetTempPath(), "pj-test", "PuddleJumper.App.exe"), reader);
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

    // ---- a run that did not finish

    /// <summary>What a run that did not finish can come back with, and the line the progress window shows for it (the whole reason where it is thirteen words or fewer, or the short line that says what to do).</summary>
    public static TheoryData<string?, bool, ElevatedWhy, string> RunsThatDidNotFinish() => new()
    {
        { ElevatedRunner.NotAllPutBack, false, ElevatedWhy.None, "It may be only part done. Press the same button to try\u00A0again." },
        { ElevatedRunner.CouldNotGoAhead, true, ElevatedWhy.None, "Nothing was changed. Press the same button to try\u00A0again." },
        { ElevatedLauncher.LostTouch, false, ElevatedWhy.None, "It may be only part done. Check whether Puddle Jumper shows the change." },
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
    public void ASaveThatDidNotFinishShowsTheShortProgressLine(string? reason, bool undone, ElevatedWhy why, string line) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ElevatedResult failure = new(false, reason, undone, why);
        Probe p = new() { SaveDone = false, Failure = failure };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        w.APause.IsChecked = false;
        Click(w.ASave);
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
    [InlineData("Countries")]
    public void EveryHelperButtonSaysTheShortLineIfUnfinished(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, CountryDone = false, Failure = new ElevatedResult(false, ElevatedRunner.NotAllPutBack, Undone: false), Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryButton.Visibility == Visibility.Visible));
        switch (which)
        {
            case "Save": w.APause.IsChecked = false; Click(w.ASave); break;
            default: Click(w.ACountryButton); break;
        }
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("It may be only part done. Press the same button to try\u00A0again.", w.AProblem.Text);
        Assert.DoesNotContain("not every change could be put back", w.AProblem.Text, StringComparison.Ordinal);   // not the whole reason
        w.Close();
    });

    [Theory]
    [InlineData("Save", false)]
    [InlineData("Countries", true)]
    public void AWrongNumberTakesAwayTheWordsThatSayToPressSaveAgain(string which, bool stays) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, CountryDone = false, Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p, Now with { CapGB = 100 });
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryButton.Visibility == Visibility.Visible));
        if (which == "Save") { w.APause.IsChecked = false; }
        Click(which == "Save" ? w.ASave : w.ACountryButton);
        Assert.True(Sta.Until(() => !w.IsBusy && w.AProblem.Visibility == Visibility.Visible));
        w.AGB.Text = "200";
        Assert.True(w.AProblem.IsVisible);   // Save can still be pressed
        w.AGB.Text = "0";
        Assert.False(w.ASave.IsEnabled);
        Assert.Equal(stays, w.AProblem.IsVisible);
        w.Close();
    });

    /// <summary>The program may hold what the file no longer says after a save that was not wholly put back: Save then asks even with nothing changed.</summary>
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void SaveIsSentAgainAfterOneThatWasNotPutBack(bool undone, int sent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, Failure = new ElevatedResult(false, ElevatedRunner.NotAllPutBack, undone) };
        SettingsWindow w = Make(p, Now with { CapGB = 100 });
        Looks.ShowOutOfSight(w);
        w.AGB.Text = "200";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        w.AGB.Text = "100";
        Assert.False(w.HasUnsavedChanges);
        p.SaveDone = true;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(sent, p.Saved.Count);
        if (sent == 2) { Assert.Equal(100, Assert.Single(p.Saved[1]).Value.GetInt32()); }
    });

    [Fact]
    public void TheDefaultSharingLookIsTheCoresAndNeverThrows() => Sta.Run(() =>
    {
        SettingsWindow w = new(Now, 0);
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();
        SharingProgramState state = w.ReadSharingProgram(cancelled.Token).GetAwaiter().GetResult();
        Assert.Contains(state, new[] { SharingProgramState.Unknown, SharingProgramState.NotSetUp, SharingProgramState.UpToDate });   // cancelled: nothing is ever offered on it
        w.Close();
    });

    [Fact]
    public void ASaveAndTheCountryListsAreSentForTheAccountTheAppRunsAs()
    {
        // the helper refuses a change of settings or of the country lists without the account
        Dictionary<string, System.Text.Json.JsonElement> changes = new() { ["capacity"] = System.Text.Json.JsonSerializer.SerializeToElement(20) };
        Dictionary<string, System.Text.Json.JsonElement> sent = SettingsWindow.ForThePerson(changes, "S-1-5-21-1-2-3-1001");
        Assert.Equal(["capacity", "userSid"], sent.Keys.Order());
        Assert.Equal(20, sent["capacity"].GetInt32());
        Assert.Equal("S-1-5-21-1-2-3-1001", sent["userSid"].GetString());
        Assert.Equal(["capacity"], changes.Keys);   // the changes themselves, which name what the save says it does, are left as they were
        // only the text shows what is sent: the real run asks Windows for permission
        string code = AppSource.Of("SettingsWindow");
        Assert.Contains("SnowflakeSettingsChange.OperationName, ForThePerson(changes, UserSid())", code, StringComparison.Ordinal);
        Assert.Contains("SnowflakeGeoIpUpdate.OperationName, ForThePerson(new Dictionary<string, JsonElement>(), UserSid())", code, StringComparison.Ordinal);
        // removing is Windows' own list of apps, or the setup program: neither window asks the helper to remove anything
        string main = AppSource.Of("MainWindow");
        Assert.DoesNotContain("SnowflakeRemove", code + main, StringComparison.Ordinal);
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
        Assert.Contains("Your other changes are saved too.", more.Asked.Single().Line, StringComparison.Ordinal);   // on the line, not behind Learn more
        Assert.True(Sta.Until(() => more.Closed));
        Assert.Equal(["deleteLogs", "keepLogs", "pauseOnBattery"], more.Saved.Single().Keys.Order(StringComparer.Ordinal).ToList());   // and the other change is saved, as the question said

        Probe own = new();
        SettingsWindow c = Make(own, Now with { KeepLogs = false });
        c.ACheckReleases.IsChecked = c.ACheckReleases.IsChecked != true;   // a choice of the person's own, saved without the helper
        Click(c.ADeleteLogs);
        Assert.True(Sta.Until(() => own.Asked.Count == 1));
        Assert.Contains("Your other changes are saved too.", own.Asked.Single().Line, StringComparison.Ordinal);
        Assert.True(Sta.Until(() => own.Closed));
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
        Assert.Equal("This is only a guide.", w.ASpeedGuide.Text);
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
    public void TheCountryButtonSaysWindowsAsksAndItsQuestionThatSharingStops() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Equal(ConfirmWindow.AsksForPermissionHelp, HelpOf(w.ACountryButton));
        string question = ConfirmWords.UpdateCountries(p.Report.ButtonText).Line;   // always asked before anything is done
        Assert.Contains("stops for a moment", question, StringComparison.Ordinal);
        Assert.Contains("moves to another volunteer", question, StringComparison.Ordinal);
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
