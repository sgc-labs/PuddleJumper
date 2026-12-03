// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using Sgc.Core;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's settings window (issue #171): plain choices, only what changed is sent, a warning where people would be dropped, and removing the proxy.</summary>
public sealed class SettingsWindowTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static ElevatedOutcome Outcome(bool done) => new(new ElevatedResult(done, done ? null : "no", Undone: !done), Declined: false);

    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private sealed class Probe
    {
        public List<IReadOnlyDictionary<string, JsonElement>> Saved { get; } = [];

        public int Removed { get; set; }

        public List<string> Asked { get; } = [];

        /// <summary>The two button labels of each question, as "yes|no".</summary>
        public List<string> Labels { get; } = [];

        public bool Yes { get; set; } = true;

        public bool Closed { get; set; }

        public bool SaveDone { get; set; } = true;

        /// <summary>What the check of the country lists finds (null: it could not look).</summary>
        public GeoIpReport? Report { get; set; } = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false);

        public Exception? ReadThrows { get; set; }

        public TaskCompletionSource? HoldRead { get; set; }

        public TaskCompletionSource? HoldRun { get; set; }

        public List<SnowflakeSettings> Looked { get; } = [];

        public int CountryRuns { get; set; }

        public bool CountryDone { get; set; } = true;

        /// <summary>What each notice told the person.</summary>
        public List<string> Told { get; } = [];

        /// <summary>The plans the removal of the app was started with.</summary>
        public List<AppUninstallPlan> Uninstalls { get; } = [];

        /// <summary>What starting the removal of the app comes to.</summary>
        public UninstallStart UninstallResult { get; set; } = UninstallStart.Started;

        public bool RemoveDone { get; set; } = true;

        public TaskCompletionSource? HoldRemove { get; set; }
    }

    private static SettingsWindow Make(Probe p, SnowflakeSettings? settings = null)
    {
        SettingsWindow w = new(settings ?? Now)
        {
            RunSave = c => { p.Saved.Add(c); return Task.FromResult(Outcome(p.SaveDone)); },
            RunRemove = async () => { p.Removed++; if (p.HoldRemove is { } hold) { await hold.Task; } return Outcome(p.RemoveDone); },
            Tell = sentence => p.Told.Add(sentence),
            StartUninstall = plan => { p.Uninstalls.Add(plan); return p.UninstallResult; },
            Confirm = (sentence, yes, no) => { p.Asked.Add(sentence); p.Labels.Add(yes + "|" + no); return p.Yes; },
            ReadCountries = async (settings, _) =>
            {
                p.Looked.Add(settings);
                if (p.HoldRead is { } hold) { await hold.Task; }
                return p.ReadThrows is { } e ? throw e : p.Report;
            },
            RunCountries = async () =>
            {
                p.CountryRuns++;
                if (p.HoldRun is { } hold) { await hold.Task; }
                return Outcome(p.CountryDone);
            },
        };
        w.Closed += (_, _) => p.Closed = true;
        return w;
    }

    [Fact]
    public void ItShowsTheSettingsInUseAndTheNumberBoxesFollowTheirSwitches() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal((true, "10", false, "1", true), (w.ALimitPeople.IsChecked, w.APeople.Text, w.ALimitMonth.IsChecked, w.ADay.Text, w.APause.IsChecked));
        Assert.True(w.APeople.IsEnabled);
        Assert.False(w.AGB.IsEnabled);
        w.ALimitMonth.IsChecked = true;
        Click(w.ALimitMonth);
        Assert.True(w.AGB.IsEnabled);
        w.Close();
    });

    [Fact]
    public void SpreadingTheMonthIsOffAndGreyedOutUntilTheMonthlyLimitIsOnAndSavesOnlyThatChoice() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { CapGB = 30 });
        Assert.Equal(false, w.ASpread.IsChecked);
        Assert.True(w.ASpread.IsEnabled);
        Assert.Equal(System.Windows.Visibility.Collapsed, w.ASpreadNote.Visibility);   // nothing to say until it is ticked
        w.ASpread.IsChecked = true;
        Click(w.ASpread);
        Assert.Equal("That is about 1 GB a day. Once it has used that, it stops until midnight.", w.ASpreadNote.Text);
        w.AGB.Text = "100";   // the figure follows what is typed
        Assert.Equal("That is about 3.3 GB a day. Once it has used that, it stops until midnight.", w.ASpreadNote.Text);
        w.AGB.Text = "1x";    // half-way through typing: nothing is said, and nothing is wrong yet
        Assert.Equal(System.Windows.Visibility.Collapsed, w.ASpreadNote.Visibility);
        w.AGB.Text = "30";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["capSpread"], p.Saved.Single().Keys);
        Assert.True(p.Saved.Single()["capSpread"].GetBoolean());
    });

    [Fact]
    public void WithTheMonthlyLimitOffTheSpreadBoxIsGreyedOutAndSaysNothing() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());   // no monthly limit
        Assert.False(w.ASpread.IsEnabled);
        Assert.Equal(System.Windows.Visibility.Collapsed, w.ASpreadNote.Visibility);
        w.ALimitMonth.IsChecked = true;
        Click(w.ALimitMonth);
        Assert.True(w.ASpread.IsEnabled);
        w.Close();
    });

    [Fact]
    public void AProxyThatSpreadsItsLimitShowsTheBoxTickedAndSavingNothingChangedSendsNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { CapGB = 100, CapSpread = true });
        Assert.Equal(true, w.ASpread.IsChecked);
        Assert.Equal("That is about 3.3 GB a day. Once it has used that, it stops until midnight.", w.ASpreadNote.Text);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
    });

    [Fact]
    public void SavingWithNothingChangedJustClosesAndAsksForNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
    });

    [Fact]
    public void SavingSendsOnlyWhatChangedAndClosesWhenItWorked() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["pauseOnBattery"], p.Saved.Single().Keys);
        Assert.Empty(p.Asked);   // no warning for a change that drops nobody
    });

    // ---- logs (issue #202)

    [Fact]
    public void TheLogsRowIsOnWhenLogsAreKeptSaysWhatStillWorksAndOffersNoDeletionWhileTheyAreKept() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.True(w.AKeepLogs.IsChecked);
        Assert.False(w.ADeleteLogs.IsEnabled);   // logs being written are not deleted from under the proxy
        Assert.Equal(SettingsWindow.LogsNoteText, w.ALogsNote.Text);
        Assert.Contains("still helps people", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("totals still add up", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("limits still work", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("support report", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Equal("Keep logs to help fix problems", System.Windows.Automation.AutomationProperties.GetName(w.AKeepLogs));
        Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetHelpText(w.AKeepLogs)));
        Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetHelpText(w.ADeleteLogs)));
        Assert.Equal(System.Windows.Automation.AutomationHeadingLevel.Level2, System.Windows.Automation.AutomationProperties.GetHeadingLevel(w.ALogsTitle));
        w.Close();
    });

    [Fact]
    public void ALogsRowForAProxyThatKeepsNoneStartsUntickedAndOffersTheDeletion() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { KeepLogs = false });
        Assert.False(w.AKeepLogs.IsChecked);
        Assert.True(w.ADeleteLogs.IsEnabled);
        w.AKeepLogs.IsChecked = true;
        Click(w.AKeepLogs);
        Assert.False(w.ADeleteLogs.IsEnabled);
        w.Close();
    });

    [Fact]
    public void TurningLogsOffOffersToDeleteWhatIsKeptAndAYesSendsBothWordsInOneRequest() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.AKeepLogs.IsChecked = false;
        Click(w.AKeepLogs);
        Assert.True(w.ADeleteLogs.IsEnabled);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(SettingsWindow.DeleteLogsQuestion, p.Asked.Single());
        Assert.Equal("Delete them|Keep what is there", p.Labels.Single());
        IReadOnlyDictionary<string, JsonElement> sent = p.Saved.Single();
        Assert.Equal(["deleteLogs", "keepLogs"], sent.Keys.Order().ToList());
        Assert.False(sent["keepLogs"].GetBoolean());
        Assert.True(sent["deleteLogs"].GetBoolean());
    });

    [Fact]
    public void ANoToTheOfferKeepsWhatIsThereAndStillTurnsLogsOff() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.AKeepLogs.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        IReadOnlyDictionary<string, JsonElement> sent = p.Saved.Single();
        Assert.Equal(["keepLogs"], sent.Keys);   // nothing about deleting
        Assert.False(sent["keepLogs"].GetBoolean());
    });

    [Fact]
    public void TurningLogsOnAsksNothingAndSendsOnlyThat() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        w.AKeepLogs.IsChecked = true;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Asked);
        Assert.True(p.Saved.Single()["keepLogs"].GetBoolean());
        Assert.Single(p.Saved.Single());
    });

    [Fact]
    public void SavingOtherThingsWithLogsAlreadyOffDoesNotAskAboutLogsAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Asked);
        Assert.Equal(["pauseOnBattery"], p.Saved.Single().Keys);
    });

    [Fact]
    public void TheDeleteButtonAsksOnceAndWithAYesSavesLogsOffTogetherWithTheDeletionThatOnlyThatButtonCanDo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        Click(w.ADeleteLogs);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(SettingsWindow.DeleteLogsQuestion, p.Asked.Single());   // once, not again for the save
        Assert.Equal("Delete them|Keep them", p.Labels.Single());
        IReadOnlyDictionary<string, JsonElement> sent = p.Saved.Single();
        Assert.False(sent["keepLogs"].GetBoolean());
        Assert.True(sent["deleteLogs"].GetBoolean());
    });

    [Fact]
    public void ANoToTheDeleteButtonSavesAndDeletesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        Click(w.ADeleteLogs);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void AFailedDeletionLeavesTheWindowOpenAndTheButtonWorksAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false };
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        Click(w.ADeleteLogs);
        Assert.True(Sta.Until(() => p.Saved.Count == 1 && w.ASave.IsEnabled));
        Assert.False(p.Closed);
        Assert.True(w.ADeleteLogs.IsEnabled);   // the same button again finishes it
        w.Close();
    });

    [Fact]
    public void ChangingHowManyPeopleWarnsFirstAndANoSavesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.APeople.Text = "25";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Contains("disconnects anyone using it now", p.Asked[0], StringComparison.Ordinal);
        Assert.NotNull(ConfirmCopy.Known(p.Asked[0], "Do not save"));   // the dialog shows it in the design's words, whole
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void AnEditedSpeedIsSavedWithoutAWarning() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "6";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(6, p.Saved.Single()["rateMbit"].GetInt32());
        Assert.Empty(p.Asked);
    });

    [Fact]
    public void ChangingHowManyPeopleAfterAYesIsSaved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APeople.Text = "25";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(25, p.Saved.Single()["capacity"].GetInt32());
    });

    [Theory]
    [InlineData("0")]
    [InlineData("201")]
    [InlineData("many")]
    [InlineData("")]
    [InlineData("-3")]
    public void APeopleNumberThatIsNotOneIsSaidAndNothingIsSaved(string text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APeople.Text = text;
        Click(w.ASave);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Contains("1 and 200", w.AProblem.Text, StringComparison.Ordinal);
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void ANumberBehindASwitchThatIsOffIsNotAProblem() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { Capacity = 0 });
        w.APeople.Text = "nonsense";
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["pauseOnBattery"], p.Saved.Single().Keys);
    });

    [Fact]
    public void ASaveThatFailedLeavesTheWindowOpenAndTheButtonsBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false };
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Saved.Count == 1 && w.ASave.IsEnabled));
        Assert.False(p.Closed);
        Assert.True(w.ARemove.IsEnabled);
        w.Close();
    });

    [Fact]
    public void RemovingAsksFirstAndANoRemovesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal(0, p.Removed);
        Assert.False(w.Removed);
        w.Close();
    });

    [Fact]
    public void TheRemoveQuestionsButtonsSayWhatTheyDo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal("Remove sharing|Keep it", Assert.Single(p.Labels));   // not OK and Cancel (#196)
        w.Close();
    });

    [Fact]
    public void RemovingAfterAYesRemovesAndSaysSoAndCloses() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(1, p.Removed);
        Assert.True(w.Removed);
    });

    [Fact]
    public void RemovingSaysWhatGoesWhoElseIsAffectedAndThatWindowsAsksNext() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        string said = p.Asked[0];
        Assert.Equal(SettingsWindow.RemoveQuestion, said);
        Assert.Contains("its files and its totals are deleted", said, StringComparison.Ordinal);       // the totals live in its folder, which is removed whole
        Assert.Contains("anyone it is helping is disconnected", said, StringComparison.Ordinal);
        Assert.Contains("If the Midway app set up the sharing, it is removed for Midway too", said, StringComparison.Ordinal);   // one name, folder and marker
        Assert.Contains("Windows asks for your permission next", said, StringComparison.Ordinal);
        w.Close();
    });

    private static readonly AppUninstallPlan Package = new(UninstallKind.Package, "{11111111-2222-3333-4444-555555555555}");

    private static readonly AppUninstallPlan Page = new(UninstallKind.InstalledAppsPage, null);

    [Fact]
    public void TheButtonThatRemovesTheAppTooIsOnlyThereForTheInstalledCopy() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Null(w.UninstallPlan);   // these tests run from a build folder, which is not the installed copy
        Assert.Equal(Visibility.Collapsed, w.ARemoveAll.Visibility);
        w.UninstallPlan = Package;
        Assert.Equal(Visibility.Visible, w.ARemoveAll.Visibility);
        Assert.Equal("Remove Puddle Jumper…", System.Windows.Automation.AutomationProperties.GetName(w.ARemoveAll));
        Assert.NotEqual(w.ARemove, w.ARemoveAll);
        w.UninstallPlan = null;
        Assert.Equal(Visibility.Collapsed, w.ARemoveAll.Visibility);
        w.Close();
    });

    [Fact]
    public void RemovingTheAppTooAsksFirstAndANoChangesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal("Remove Puddle Jumper|Keep it", Assert.Single(p.Labels));
        Assert.Equal(AppUninstall.Question(Package), p.Asked[0]);
        Assert.Equal(0, p.Removed);
        Assert.Empty(p.Uninstalls);
        Assert.False(w.Removed);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void RemovingTheAppTooAfterAYesRemovesTheProxyThenStartsTheRemovalOfTheApp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(1, p.Removed);
        Assert.Equal(Package, Assert.Single(p.Uninstalls));
        Assert.True(w.Removed);
        Assert.Empty(p.Told);   // the installer's own window speaks next
    });

    [Fact]
    public void RemovingTheAppTooLeavesTheAppAloneWhenTheProxyCouldNotBeRemoved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { RemoveDone = false };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Removed == 1 && w.ARemoveAll.IsEnabled));
        Assert.Empty(p.Uninstalls);   // an app that still has a proxy to remove is not removed
        Assert.False(w.Removed);
        Assert.False(p.Closed);
        w.Close();
    });

    [Theory]
    [InlineData("OpenedInstalledApps", AppUninstall.PressUninstall)]
    [InlineData("Declined", AppUninstall.Declined)]
    [InlineData("Failed", AppUninstall.CouldNotStart)]
    public void RemovingTheAppTooSaysWhatIsLeftAndWhatToPressWhenTheAppCouldNotBeRemovedForThem(string resultName, string said) => Sta.Run(() =>
    {
        UninstallStart result = Enum.Parse<UninstallStart>(resultName);
        Sta.UseDispatcherContext();
        Probe p = new() { UninstallResult = result };
        SettingsWindow w = Make(p);
        w.UninstallPlan = result == UninstallStart.OpenedInstalledApps ? Page : Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(said, Assert.Single(p.Told));
        Assert.True(w.Removed);   // the proxy is gone either way
    });

    [Fact]
    public void RemovingTheAppTooIsNotStartedTwiceWhileOneIsRunning() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { HoldRemove = new TaskCompletionSource() };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Click(w.ARemoveAll);   // pressed again while the proxy is still being removed: the window is busy
        Click(w.ARemove);
        Assert.Equal(1, p.Removed);
        p.HoldRemove.SetResult();
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(1, p.Removed);
        Assert.Single(p.Uninstalls);
    });

    [Fact]
    public void TheSpeedNoteSaysWhatAMegabitIsAndPromisesNothingItDidNotMeasure() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal(SettingsWindow.SpeedNoteText, w.ASpeedNote.Text);
        Assert.Contains("A megabit a second is a million bits a second: 8 of them is about 1 megabyte a second.", w.ASpeedNote.Text, StringComparison.Ordinal);
        Assert.Contains("We have not yet measured whether it holds everything Puddle Jumper sends", w.ASpeedNote.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("gentle", w.ASpeedNote.Text, StringComparison.Ordinal);   // an opinion with no source
        Assert.DoesNotContain("never the rest", w.ASpeedNote.Text, StringComparison.Ordinal);   // a promise that was not measured
        w.Close();
    });

    [Fact]
    public void TheMonthlyLimitSaysWhatItCounts() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Contains("sent and received together", Looks.Walk(w).OfType<System.Windows.Controls.TextBlock>().Select(t => t.Text).First(t => t.StartsWith("GB each month", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("sent and received together", System.Windows.Automation.AutomationProperties.GetName(w.AGB), StringComparison.Ordinal);
        Assert.Contains("1 GB is 1,000,000,000 bytes", System.Windows.Automation.AutomationProperties.GetHelpText(w.AGB), StringComparison.Ordinal);   // KB is 1000 bytes in the host
        w.Close();
    });

    [Fact]
    public void AnUnreadableDayInAGreyedOutBoxDoesNotBlockSave() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        Assert.False(w.ADay.IsEnabled);          // no monthly limit: the box is greyed out
        w.ADay.Text = "x";                       // what is in it cannot be edited, but suppose it was left unreadable
        w.APause.IsChecked = false;              // a real change, so Save has something to send
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Saved.Count == 1 || p.Closed));
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Assert.Equal(["pauseOnBattery"], p.Saved[0].Keys.Order(StringComparer.Ordinal));
    });

    [Fact]
    public void TheWindowsWordForCountsIsHonestAboutWhereTheyCanBeSeen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        Settle(w.LoadCountriesAsync());
        Assert.Equal("Country counts are on", w.ACountryHeadline.Text);
        Assert.Equal(Visibility.Visible, w.ACountryNote.Visibility);
        Assert.Equal("Puddle Jumper does not show these counts yet.", w.ACountryNote.Text);
        p.Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false);
        Settle(w.LoadCountriesAsync());
        Assert.Equal("Country counts are off", w.ACountryHeadline.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryNote.Visibility);   // nothing to say about counts that are off
        w.Close();
    });

    // ---- the list of countries

    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static async Task Looked(SettingsWindow w) => await w.LoadCountriesAsync();

    private static void Settle(Task task) => Assert.True(Sta.Until(() => task.IsCompleted));

    [Fact]
    public void WhileItLooksTheWindowSaysSoAndOffersNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { HoldRead = new TaskCompletionSource() };
        SettingsWindow w = Make(p);
        Task looking = Looked(w);
        Assert.Equal("Checking country counts…", w.ACountryHeadline.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACountryText.Visibility);
        p.HoldRead.SetResult();
        Settle(looking);
        Assert.Equal("Country counts are off", w.ACountryHeadline.Text);
        w.Close();
    });

    [Fact]
    public void WithNoListAndNoneToGiveItSaysCountsAreOffAndNothingIsWrongAndThereIsNoButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();   // what a build that carries no pair finds
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Equal("Country counts are off", w.ACountryHeadline.Text);
        Assert.Equal(Visibility.Visible, w.ACountryText.Visibility);
        Assert.Contains("works the same without one", w.ACountryText.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // not an error
        w.Close();
    });

    [Fact]
    public void WithAListItSaysCountsAreOnAndWhenItWasMadeAndNoButtonWhenNothingIsNewer() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Equal("Country counts are on", w.ACountryHeadline.Text);
        Assert.Equal("Puddle Jumper's list of countries is from 13 Nov 2026.", w.ACountryText.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        w.Close();
    });

    [Fact]
    public void WhenANewerListCanBeHadTheButtonSaysAddOrUpdate() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe add = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow a = Make(add);
        Settle(Looked(a));
        Assert.Equal(Visibility.Visible, a.ACountryButton.Visibility);
        Assert.Equal("Add the list of countries", a.ACountryButton.Content);
        a.Close();
        Probe update = new() { Report = new GeoIpReport(GeoIpState.UpdateAvailable, Made, Fixable: true) };
        SettingsWindow u = Make(update);
        Settle(Looked(u));
        Assert.Equal("Country counts are on", u.ACountryHeadline.Text);
        Assert.Equal("Update the list of countries", u.ACountryButton.Content);
        u.Close();
    });

    [Fact]
    public void ThePressWarnsThatConnectedPeopleAreDroppedAndANoDoesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.UpdateAvailable, Made, Fixable: true), Yes = false };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Click(w.ACountryButton);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.StartsWith("Update the list of countries? ", p.Asked[0], StringComparison.Ordinal);
        Assert.Contains("stops for a moment and starts again", p.Asked[0], StringComparison.Ordinal);
        Assert.Contains("disconnected", p.Asked[0], StringComparison.Ordinal);
        Assert.Equal("Update the list of countries?", ConfirmCopy.Known(p.Asked[0], "Not now")?.Question);   // the dialog shows it in the design's words
        Assert.Equal(0, p.CountryRuns);
        Assert.Single(p.Looked);   // nothing was looked at again
        w.Close();
    });

    [Fact]
    public void AYesRunsItThroughTheHelperAndLooksAgainWithBothListsNamed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.False(p.Looked[0].GeoIP);
        p.Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false);   // what the next look finds
        Click(w.ACountryButton);
        Assert.True(Sta.Until(() => p.Looked.Count == 2 && w.ACountryHeadline.Text == "Country counts are on"));
        Assert.Equal(1, p.CountryRuns);
        Assert.True(p.Looked[1].GeoIP && p.Looked[1].GeoIPv6);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.True(w.ASave.IsEnabled && w.ARemove.IsEnabled);
        Assert.False(p.Closed);   // the window stays: the person may have more to change
        w.Close();
    });

    [Fact]
    public void WhileItRunsNoButtonCanBePressedAgainAndAFailedRunLooksNoFurtherAndLeavesTheButtonBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true), HoldRun = new TaskCompletionSource(), CountryDone = false };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Click(w.ACountryButton);
        Assert.True(Sta.Until(() => p.CountryRuns == 1));
        Assert.False(w.ACountryButton.IsEnabled);
        Assert.False(w.ASave.IsEnabled);
        Assert.False(w.ARemove.IsEnabled);
        Click(w.ACountryButton);   // a second press while it works
        p.HoldRun.SetResult();
        Assert.True(Sta.Until(() => w.ACountryButton.IsEnabled));
        Assert.Equal(1, p.CountryRuns);
        Assert.Single(p.Looked);                      // it did not work, so nothing changed and nothing is looked at again
        Assert.Equal(Visibility.Visible, w.ACountryButton.Visibility);
        Assert.Equal("Country counts are off", w.ACountryHeadline.Text);
        w.Close();
    });

    [Fact]
    public void WhenItCannotLookItSaysSoAndOffersNothingAndIsNotAnError() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe nothing = new() { Report = null };
        SettingsWindow w = Make(nothing);
        Settle(Looked(w));
        Assert.Equal("Country counts could not be checked just now", w.ACountryHeadline.Text);
        Assert.Equal("Close this window and open it again to try once more.", w.ACountryText.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        w.Close();
        Probe broken = new() { ReadThrows = new InvalidOperationException("boom") };
        SettingsWindow b = Make(broken);
        Settle(Looked(b));
        Assert.Equal("Country counts could not be checked just now", b.ACountryHeadline.Text);
        b.Close();
    });

    [Fact]
    public void ClosingTheWindowWhileItLooksIsQuietAndTouchesNothingAfterwards() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { HoldRead = new TaskCompletionSource(), Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Task looking = Looked(w);
        w.Close();
        p.HoldRead.SetResult();
        Settle(looking);
        Assert.Equal("Checking country counts…", w.ACountryHeadline.Text);   // never shown once the window is closed
    });
}
