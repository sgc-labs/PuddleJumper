// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's settings window: plain choices, only what changed is sent, a warning where people would be dropped, and removing the proxy.</summary>
public sealed partial class SettingsWindowTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static ElevatedOutcome Outcome(bool done) => new(new ElevatedResult(done, done ? null : "no", Undone: !done), Declined: false);

    /// <summary>What a run of the helper came to: done, not done (the helper's sentence is "no"), or, when the probe says the person declined Windows' permission prompt, declined.</summary>
    private static ElevatedOutcome Result(Probe p, bool done) =>
        p.Declined ? new ElevatedOutcome(new ElevatedResult(false, ElevatedLauncher.NothingChanged, Undone: true), Declined: true)
        : !done && p.Failure is { } failure ? new ElevatedOutcome(failure, Declined: false) : Outcome(done);

    /// <summary>A stand-in for the upgrade detector: says the program was replaced when told to, counts the times it was asked and on which thread.</summary>
    private sealed class FakeProgram : IProgramReplaced
    {
        public bool Replaced { get; set; }

        /// <summary>When set, the look does not finish until the test says what it found.</summary>
        public TaskCompletionSource<bool>? Hold { get; set; }

        public int Asked { get; private set; }

        public List<int> Threads { get; } = [];

        public Task<bool> HasBeenReplacedAsync()
        {
            Asked++;
            Threads.Add(Environment.CurrentManagedThreadId);
            return Hold is { } hold ? hold.Task : Task.FromResult(Replaced);
        }
    }

    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    /// <summary>What a screen reader calls a control.</summary>
    private static string Name(UIElement e) => (System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(e) ?? throw new InvalidOperationException()).GetName();

    private sealed class Probe
    {
        public List<IReadOnlyDictionary<string, JsonElement>> Saved { get; } = [];

        /// <summary>Each question as the window handed it to the dialog: its words and its two buttons.</summary>
        public List<ConfirmCopy> Asked { get; } = [];

        /// <summary>The two button labels of each question, as "yes|no".</summary>
        public List<string> Labels => [.. Asked.Select(c => c.Yes + "|" + c.No)];

        public bool Yes { get; set; } = true;

        public bool Closed { get; set; }

        /// <summary>Each value Save wrote to the sign-in entry.</summary>
        public List<bool> SignInWrites { get; } = [];

        /// <summary>What writing the sign-in entry throws; null when it works.</summary>
        public Exception? SignInThrows { get; set; }

        /// <summary>When set, writing the sign-in entry works this many times and then throws an access refusal (Windows refusing to put it back).</summary>
        public int? SignInWritesBeforeRefusal { get; set; }

        /// <summary>Each value Save wrote to the choice to check for new versions.</summary>
        public List<bool> ReleaseWrites { get; } = [];

        /// <summary>What writing that choice throws; null when it works.</summary>
        public Exception? ReleasesThrows { get; set; }

        /// <summary>When set, writing that choice works this many times and then throws an access refusal (or <see cref="ReleaseRefusal"/>).</summary>
        public int? ReleaseWritesBeforeRefusal { get; set; }

        /// <summary>What writing that choice throws once <see cref="ReleaseWritesBeforeRefusal"/> is reached, when not an access refusal.</summary>
        public Exception? ReleaseRefusal { get; set; }

        /// <summary>Each theme Save wrote.</summary>
        public List<ThemeChoice> ThemeWrites { get; } = [];

        /// <summary>What writing the theme throws; null when it works.</summary>
        public Exception? ThemeThrows { get; set; }

        /// <summary>Each value Save wrote to "Keep on top of other windows".</summary>
        public List<bool> OnTopWrites { get; } = [];

        /// <summary>What writing that choice throws; null when it works.</summary>
        public Exception? OnTopThrows { get; set; }

        /// <summary>What the save through the helper throws; null when it answers.</summary>
        public Exception? SaveThrows { get; set; }

        /// <summary>What a run of the helper that does not finish came to (null: the sentence "no", put back).</summary>
        public ElevatedResult? Failure { get; set; }

        public bool SaveDone { get; set; } = true;

        /// <summary>What each notice told the person.</summary>
        public List<UninstallNotice> Told { get; } = [];

        /// <summary>Whether the person presses a notice's fix.</summary>
        public bool PressesFix { get; set; }

        /// <summary>The plans the removal of the app was started with.</summary>
        public List<AppUninstallPlan> Uninstalls { get; } = [];

        /// <summary>What starting the removal of the app comes to.</summary>
        public UninstallStart UninstallResult { get; set; } = UninstallStart.Started;

        /// <summary>True when Windows' permission prompt is answered no, for every run of the helper.</summary>
        public bool Declined { get; set; }

        /// <summary>What says whether this copy was replaced by an upgrade (never, until a test says so).</summary>
        public FakeProgram Version { get; } = new();

        /// <summary>How many times the button for the new version was pressed.</summary>
        public int Opened { get; set; }

        /// <summary>What the look at the sharing program in use finds now (up to date, until a test says otherwise).</summary>
        public SharingProgramState Sharing { get; set; } = SharingProgramState.UpToDate;

        /// <summary>How many times the sharing program was looked at.</summary>
        public int SharingReads { get; set; }
    }

    private static SettingsWindow Make(Probe p, SnowflakeSettings? settings = null, int? speed = 0, bool? signIn = false, bool checkReleases = true)
    {
        SettingsWindow w = new(settings ?? Now, speed, signIn, checkReleases, ThemeChoice.SameAsWindows, onTop: false)
        {
            WriteTheme = theme => { if (p.ThemeThrows is { } e) { throw e; } p.ThemeWrites.Add(theme); },
            WriteOnTop = on => { if (p.OnTopThrows is { } e) { throw e; } p.OnTopWrites.Add(on); },
            WriteSignIn = on => { if (p.SignInThrows is { } e) { throw e; } if (p.SignInWritesBeforeRefusal is { } n && p.SignInWrites.Count >= n) { throw new UnauthorizedAccessException(); } p.SignInWrites.Add(on); },
            WriteReleaseChoice = on => { if (p.ReleasesThrows is { } e) { throw e; } if (p.ReleaseWritesBeforeRefusal is { } n && p.ReleaseWrites.Count >= n) { throw p.ReleaseRefusal ?? new UnauthorizedAccessException(); } p.ReleaseWrites.Add(on); },
            RunSave = c => { if (p.SaveThrows is { } thrown) { throw thrown; } p.Saved.Add(c); return Task.FromResult(Result(p, p.SaveDone)); },
            Tell = notice => { p.Told.Add(notice); return p.PressesFix && notice.Fix is not null; },
            ProgramCheck = p.Version,
            OpenNewVersion = () => p.Opened++,
            UserSid = () => "S-1-5-21-1-2-3-1001",
            ReadSharingProgram = _ => { p.SharingReads++; return Task.FromResult(p.Sharing); },
            StartUninstall = plan => { p.Uninstalls.Add(plan); return p.UninstallResult; },
            Confirm = copy => { p.Asked.Add(copy); return p.Yes; },
        };
        w.Closed += (_, _) => p.Closed = true;
        return w;
    }

    /// <summary>The main window hears how each run ended, a refused one too.</summary>
    [Fact]
    public void EachRunOfTheHelperIsToldToTheMainWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ElevatedOutcome refused = new(new ElevatedResult(false, "x", Undone: true, ElevatedWhy.SettingsNotUsable), Declined: false);
        List<ElevatedWhy> told = [];
        SettingsWindow w = Make(new Probe());
        (w.HelperEnded, w.RunSave) = (r => told.Add(r.Why), _ => Task.FromResult(refused));
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        w.APeople.Text = "25";
        Click(w.ASave);
        Assert.True(Sta.Until(() => told.Count == 1));
        Assert.Equal([ElevatedWhy.SettingsNotUsable], told);
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void TheLargestNumberFitsInItsBox(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        (w.ALimitPeople.IsChecked, w.ALimitMonth.IsChecked, w.ALimitSpeed.IsChecked) = (true, true, true);
        foreach ((TextBox box, string most) in new[] { (w.APeople, "200"), (w.AGB, "999999"), (w.ADay, "28"), (w.ASpeed, "10000") })
        {
            box.Text = most;
            Looks.Settle(w);
            Assert.True(box.ViewportWidth > 0 && box.ExtentWidth <= box.ViewportWidth, $"{box.Name}: {most} takes {box.ExtentWidth:0.#} of {box.ViewportWidth:0.#}");
        }
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void NumberBoxesLineUp(int percent) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 4: every number box shares one left edge
        using (TextScale.Force(percent))
        {
            SettingsWindow w = Make(new Probe());
            Looks.ShowOutOfSight(w);
            w.ALimitMonth.IsChecked = true;
            Looks.Settle(w);
            double Left(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), w).X;
            Assert.InRange(Left(w.ADay) - Left(w.AGB), -0.7, 0.7);   // one pixel at 150% scaling
            Assert.InRange(Left(w.AGB) - Left(w.APeople), -0.7, 0.7);
            w.Close();
        }
    });

    [Fact]
    public void ItIsOneSizeWithTheFamilysBarAndNeverScrollsSideways() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Assert.Equal(ResizeMode.CanMinimize, w.ResizeMode);
        Assert.Equal(512, w.ActualWidth, 0.5);
        Assert.Equal(662, w.ActualHeight, 0.5);
        Assert.NotNull(w.GetValue(Sgc.Shell.Design.WindowBar.BarProperty));
        Assert.True(Sgc.Shell.WindowSnap.GetSnaps(w));
        Assert.Equal(ScrollBarVisibility.Disabled, w.AScroll.HorizontalScrollBarVisibility);   // narrower reflows, never scrolls sideways
        w.Close();
    });

    [Fact]
    public void ShowsSettingsInUseAndBoxesFollowSwitches() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal((true, "10", false, "1", true), (w.ALimitPeople.IsChecked, w.APeople.Text, w.ALimitMonth.IsChecked, w.ADay.Text, w.APause.IsChecked));
        Assert.True(w.APeople.IsEnabled);
        Assert.False(w.AGB.IsEnabled);
        w.ALimitMonth.IsChecked = true;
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
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            w.ASpread.IsChecked = true;
            Assert.Contains(w.ASpreadNote, said);   // a screen reader is told what ticking it does
        }
        Assert.Equal("That is about 1 GB a day, then it stops until midnight.", w.ASpreadNote.Text);   // what it does at that point is said on show, not behind the "i"
        Assert.Contains("Unused data does not carry over", w.ASpreadInfoNote.Text, StringComparison.Ordinal);   // what happens to a day not used (the host keeps no carry-over: the day's share is counted from midnight)
        w.AGB.Text = "100";   // the figure follows what is typed
        Assert.Equal("That is about 3.3 GB a day, then it stops until midnight.", w.ASpreadNote.Text);
        w.AGB.Text = "1x";    // half-way through typing: no figure, but what happens is still said
        Assert.Equal(System.Windows.Visibility.Visible, w.ASpreadNote.Visibility);
        Assert.Equal(SettingsWindow.SpreadWithoutAmount, w.ASpreadNote.Text);
        w.AGB.Text = "30";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(["capSpread"], p.Saved.Single().Keys);
        Assert.True(p.Saved.Single()["capSpread"].GetBoolean());
    });

    [Fact]
    public void SpreadIsGreyedOutWithoutAMonthlyLimit() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());   // no monthly limit
        Assert.False(w.ASpread.IsEnabled);
        Assert.Equal(System.Windows.Visibility.Collapsed, w.ASpreadNote.Visibility);
        w.ALimitMonth.IsChecked = true;
        Assert.True(w.ASpread.IsEnabled);
        w.Close();
    });

    [Fact]
    public void ASpreadLimitShowsTickedAndSavesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { CapGB = 100, CapSpread = true });
        Assert.Equal(true, w.ASpread.IsChecked);
        Assert.Equal("That is about 3.3 GB a day, then it stops until midnight.", w.ASpreadNote.Text);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.Saved);
    });

    [Fact]
    public void SavingNothingChangedJustCloses() => Sta.Run(() =>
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

    // ---- logs

    [Fact]
    public void KeptLogsMeanSwitchOnDeleteOffAndWhatLogsAreFor() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.True(w.AKeepLogs.IsChecked);
        Assert.False(w.ADeleteLogs.IsEnabled);   // logs being written are not deleted from under the proxy
        Assert.Equal(Visibility.Visible, w.ADeleteLogsNote.Visibility);   // and it says why on show
        Assert.Equal(SettingsWindow.DeleteLogsNoteText, w.ADeleteLogsNote.Text);
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.ADeleteLogsNote));
        Assert.Equal(SettingsWindow.LogsNoteText, w.ALogsNote.Text);
        Assert.Contains("what went wrong", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("stay on this PC", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Equal("Keep logs", Name(w.AKeepLogs));   // the name is the words on the switch
        Assert.Equal("Asks first.", System.Windows.Automation.AutomationProperties.GetHelpText(w.ADeleteLogs));
        Assert.Equal(System.Windows.Automation.AutomationHeadingLevel.Level1, System.Windows.Automation.AutomationProperties.GetHeadingLevel(w.ALogsTitle));
        w.Close();
    });

    [Fact]
    public void WithNoLogsKeptTheDeleteButtonWorks() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { KeepLogs = false });
        Assert.False(w.AKeepLogs.IsChecked);
        Assert.True(w.ADeleteLogs.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.ADeleteLogsNote.Visibility);   // nothing to explain while the button works
        Assert.Equal(Visibility.Visible, w.ADeleteLogsWords.Visibility);   // the row is never the button alone
        w.AKeepLogs.IsChecked = true;
        Assert.False(w.ADeleteLogs.IsEnabled);
        Assert.Equal(Visibility.Visible, w.ADeleteLogsNote.Visibility);
        w.Close();
    });

    [Fact]
    public void TurningLogsOffOffersToDeleteThemToo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.AKeepLogs.IsChecked = false;
        Assert.True(w.ADeleteLogs.IsEnabled);
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true), p.Asked.Single());   // Save goes on to save either way, and the question says that turning logs off is saved
        Assert.Contains("Turning logs off is saved either way.", p.Asked.Single().Line, StringComparison.Ordinal);
        Assert.Equal("Delete logs|Keep what is there", p.Labels.Single());   // what the window asks is what is on screen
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
    public void LoweringPeopleIsAskedBeforeTheLogsWhenBothAreSaved() => Sta.Run(() =>
    {
        // the logs question says turning logs off is saved either way, so no later question may stop the save
        Sta.UseDispatcherContext();
        Probe yes = new();
        SettingsWindow w = Make(yes);
        w.AKeepLogs.IsChecked = false;
        w.APeople.Text = "5";
        Click(w.ASave);
        Assert.True(Sta.Until(() => yes.Closed));
        Assert.Equal(["Lower how many people at once?", "Delete the logs?"], yes.Asked.Select(c => c.Question));   // each once, the logs last
        Assert.Contains("Turning logs off is saved either way.", yes.Asked[1].Line, StringComparison.Ordinal);
        Assert.False(yes.Saved.Single()["keepLogs"].GetBoolean());

        Probe no = new() { Yes = false };
        w = Make(no);
        w.AKeepLogs.IsChecked = false;
        w.APeople.Text = "5";
        Click(w.ASave);
        Assert.True(Sta.Until(() => no.Asked.Count >= 1));
        Assert.Equal("Lower how many people at once?", no.Asked.Single().Question);   // a no ends it there: the logs are not asked about
        Assert.Empty(no.Saved);
        Assert.False(no.Closed);
        w.Close();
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
    public void LogsAlreadyOffAreNotAskedAboutAgain() => Sta.Run(() =>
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
    public void TheDeleteButtonAsksOnceThenDeletes() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { KeepLogs = false });
        Click(w.ADeleteLogs);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem), p.Asked.Single());   // once, not again for the save
        Assert.Equal("Delete logs|Keep the logs", p.Labels.Single());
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
    public void AFailedDeletionKeepsTheWindowOpen() => Sta.Run(() =>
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
    public void RaisingHowManyPeopleAsksNothing() => Sta.Run(() =>
    {
        // a higher limit waits for the first moment nobody is connected, so nobody is dropped for it
        Sta.UseDispatcherContext();
        foreach ((bool limit, string people) in new[] { (true, "25"), (false, "10") })
        {
            Probe p = new() { Yes = false };
            SettingsWindow w = Make(p);   // saved: 10 people at once
            w.ALimitPeople.IsChecked = limit;
            w.APeople.Text = people;
            Click(w.ASave);
            Assert.True(Sta.Until(() => p.Saved.Count == 1 || p.Closed));
            Assert.Empty(p.Asked);
            Assert.Equal(limit ? 25 : 0, p.Saved[0]["capacity"].GetInt32());
            w.Close();
        }
    });

    [Fact]
    public void ANewPeopleLimitWarnsButARaiseDoesNot() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p, Now with { Capacity = 0 });   // saved: no limit on people
        w.ALimitPeople.IsChecked = true;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.StartsWith("Anyone you are helping moves to another volunteer.", p.Asked[0].Line, StringComparison.Ordinal);
        Assert.Empty(p.Saved);
        w.Close();
        // a raise with another change in the same save: still nothing to ask, both are saved
        Probe q = new() { Yes = false };
        SettingsWindow u = Make(q);   // saved: 10
        u.APeople.Text = "20";
        u.ALimitMonth.IsChecked = true;   // the monthly limit applies at once and drops nobody
        Click(u.ASave);
        Assert.True(Sta.Until(() => q.Saved.Count == 1 || q.Closed));
        Assert.Empty(q.Asked);
        Assert.Equal(20, q.Saved[0]["capacity"].GetInt32());
        Assert.True(q.Saved[0].ContainsKey("capGB"));
        u.Close();
    });

    [Fact]
    public void LoweringHowManyPeopleWarnsFirstAndANoSavesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.APeople.Text = "5";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Contains("Anyone you are helping moves to another volunteer.", p.Asked[0].Line, StringComparison.Ordinal);
        Assert.Equal(ConfirmWords.SaveDisconnects(p.Asked[0].Line), p.Asked[0]);   // the warning is the line, whole, with the design's words around it
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void AnEditedSpeedIsSavedWithoutAWarning() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = SharingRead(Make(p));
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "6";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(6, p.Saved.Single()["rateMbit"].GetInt32());
        Assert.Empty(p.Asked);
    });

    [Fact]
    public void LoweringHowManyPeopleAfterAYesIsSaved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.APeople.Text = "5";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Single(p.Asked);
        Assert.Equal(5, p.Saved.Single()["capacity"].GetInt32());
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
        Assert.Equal(Visibility.Visible, w.APeopleError.Visibility);   // said as it is typed, directly under the box
        Assert.Contains("1 to 200", w.APeopleErrorText.Text, StringComparison.Ordinal);
        Assert.False(w.ASave.IsEnabled);
        Click(w.ASave);   // a press that still gets through (a shortcut) is refused the same way
        Assert.Empty(p.Saved);
        Assert.False(p.Closed);
        w.Close();
    });

    private static readonly string[] NumberBoxes = ["APeople", "AGB", "ADay", "ASpeed"];

    /// <summary>
    /// A number that cannot be used is said directly under its own box, which alone gets the error edge, and Save is off until it is mended.
    /// The other three numbers, and the strip above the footer, are untouched.
    /// </summary>
    [Theory]
    [InlineData("APeople", "many", "1 to 200")]
    [InlineData("AGB", "0", "999999")]
    [InlineData("ADay", "31", "1 to 28")]
    [InlineData("ASpeed", "x", "1 to 10000")]
    public void AWrongNumberIsSaidUnderItsBoxWithTheErrorEdgeAndSaveIsOff(string box, string text, string said) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = SharingRead(Make(p, Now with { Capacity = 10, CapGB = 50, CapSpread = true }));
        w.ALimitSpeed.IsChecked = true;
        Looks.ShowOutOfSight(w);
        System.Windows.Controls.TextBox field = (System.Windows.Controls.TextBox)w.FindName(box);
        FrameworkElement row = (FrameworkElement)w.FindName(box + "Error");
        System.Windows.Controls.TextBlock sentence = (System.Windows.Controls.TextBlock)w.FindName(box + "ErrorText");
        Assert.True(w.ASave.IsEnabled);
        Assert.All(NumberBoxes.Select(n => n + "Error"), n => Assert.Equal(Visibility.Collapsed, ((FrameworkElement)w.FindName(n)).Visibility));

        field.Text = text;
        w.UpdateLayout();
        Assert.Equal(Visibility.Visible, row.Visibility);
        Assert.Contains(said, sentence.Text, StringComparison.Ordinal);
        Assert.True(Sgc.Shell.Design.InputError.GetHasError(field));
        foreach (string other in NumberBoxes.Where(n => n != box))
        {
            Assert.False(Sgc.Shell.Design.InputError.GetHasError((System.Windows.Controls.TextBox)w.FindName(other)), other + " has the error edge");
            Assert.Equal(Visibility.Collapsed, ((FrameworkElement)w.FindName(other + "Error")).Visibility);
        }
        Assert.False(w.ASave.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // not also in the strip above the footer

        // directly under its box: below the box, above whatever follows
        Rect boxAt = InClient(field, w), rowAt = InClient(row, w);
        Assert.True(rowAt.Top >= boxAt.Bottom - 0.5 && rowAt.Top - boxAt.Bottom <= 40, "the message is not directly under its box: " + rowAt + " under " + boxAt);
        Assert.True(rowAt.Height >= sentence.FontSize, "the message has no room");

        field.Text = box switch { "APeople" => "12", "AGB" => "100", "ADay" => "5", _ => "50" };   // mended
        Assert.Equal(Visibility.Collapsed, row.Visibility);
        Assert.False(Sgc.Shell.Design.InputError.GetHasError(field));
        Assert.True(w.ASave.IsEnabled);
        w.Close();
    });

    [Fact]
    public void TurningALimitOffTakesItsWrongNumberAndSavesOffWithIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe(), Now with { Capacity = 10 });
        Looks.ShowOutOfSight(w);
        w.APeople.Text = "many";
        Assert.False(w.ASave.IsEnabled);
        w.ALimitPeople.IsChecked = false;   // a number behind a switch that is off is not a problem
        Assert.Equal(Visibility.Collapsed, w.APeopleError.Visibility);
        Assert.False(Sgc.Shell.Design.InputError.GetHasError(w.APeople));
        Assert.True(w.ASave.IsEnabled);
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
    public void AFailedSaveLeavesItOpenWithTheButtonsBack() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false };
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Saved.Count == 1 && w.ASave.IsEnabled));
        Assert.False(p.Closed);
        Assert.True(w.ARemoveAll.IsEnabled);
        w.Close();
    });

    [Fact]
    public void AThrowFromAButtonIsSaidNeverLeftUnhandled() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe());
        w.RunSave = _ => Task.FromException<ElevatedOutcome>(new InvalidOperationException());
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(ElevatedProgressModel.FailureLine(new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false)), w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void AnUnopenableListIsNotOfferedAsTheFix() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { PressesFix = true };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Page;
        w.StartUninstall = _ => throw new InvalidOperationException();
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Told.Count == 1));
        Assert.Equal(AppUninstall.ListDidNotOpen, Assert.Single(p.Told));
        w.Close();
    });

    /// <summary>Issue 277: with sharing stopped there is nobody to move, so the removal question says only what is deleted.</summary>
    [Fact]
    public void TheRemoveQuestionLeavesOutWhoMovesWhenSharingHelpsNobody() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Assert.True(w.HelpingNow());   // a window nothing told says it
        w.HelpingNow = () => false;
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal(ConfirmWords.RemoveApp(helping: false), p.Asked[0]);
        Assert.DoesNotContain("another volunteer", p.Asked[0].Line, StringComparison.Ordinal);
        Assert.Empty(p.Uninstalls);
        w.Close();
    });

    private static readonly AppUninstallPlan Package = new(UninstallKind.Package, @"C:\ProgramData\Package Cache\{11111111-2222-3333-4444-555555555555}\PuddleJumperSetup-0.9.0.exe");

    private static readonly AppUninstallPlan Page = new(UninstallKind.InstalledAppsPage, null);

    [Fact]
    public void RemoveAppButtonIsOnlyForTheInstalledCopy() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Null(w.UninstallPlan);   // these tests run from a build folder, which is not the installed copy
        Assert.Equal(Visibility.Collapsed, w.ARemoveAll.Visibility);
        w.UninstallPlan = Package;
        Assert.Equal(Visibility.Visible, w.ARemoveAll.Visibility);
        Assert.Equal("Remove Puddle Jumper", System.Windows.Automation.AutomationProperties.GetName(w.ARemoveAll));   // a name is a label: the "…" on the button says a question follows, and a reader would say it as a stop
        w.UninstallPlan = null;
        Assert.Equal(Visibility.Collapsed, w.ARemoveAll.Visibility);
        w.Close();
    });

    [Fact]
    public void RemovingAsksFirstAndANoChangesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal("Remove Puddle Jumper|Keep it", Assert.Single(p.Labels));
        Assert.Equal(ConfirmWords.RemoveApp(), p.Asked[0]);
        Assert.Empty(p.Uninstalls);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void AYesStartsTheOneRemovalAndNoHelperRun() => Sta.Run(() =>
    {
        // the setup program removes sharing with the app, behind one permission prompt: the app asks the helper for nothing
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Uninstalls.Count == 1));
        Assert.Single(p.Asked);
        Assert.Equal(Package, Assert.Single(p.Uninstalls));
        Assert.Empty(p.Saved);
        Assert.Empty(p.Told);   // the setup's own window speaks next
        w.Close();
    });

    [Fact]
    public void WindowsOwnListAsksForItselfSoTheAppDoesNot() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { UninstallResult = UninstallStart.OpenedInstalledApps };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Page;
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Uninstalls.Count == 1));
        Assert.Empty(p.Asked);
        w.Close();
    });

    [Theory]
    [InlineData("OpenedInstalledApps", false)]
    [InlineData("Failed", false)]
    [InlineData("Failed", true)]
    public void AnAppNotRemovedForThemSaysWhatToPress(string resultName, bool pressesFix) => Sta.Run(() =>
    {
        UninstallStart result = Enum.Parse<UninstallStart>(resultName);
        Sta.UseDispatcherContext();
        Probe p = new() { UninstallResult = result, PressesFix = pressesFix };
        SettingsWindow w = Make(p);
        AppUninstallPlan plan = result == UninstallStart.OpenedInstalledApps ? Page : Package;
        w.UninstallPlan = plan;
        Click(w.ARemoveAll);
        // a list that does not open from the fix either is said too
        UninstallNotice[] told = result != UninstallStart.Failed ? [AppUninstall.PressUninstall]
            : pressesFix ? [AppUninstall.CouldNotStart, AppUninstall.ListDidNotOpen] : [AppUninstall.CouldNotStart];
        Assert.True(Sta.Until(() => p.Told.Count == told.Length));
        Assert.Equal(told, p.Told);
        // the fix, pressed, opens Windows' list of installed apps; the list already open is not opened twice
        AppUninstallPlan[] started = pressesFix ? [plan, new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)] : [plan];
        Assert.Equal(started, p.Uninstalls.ToArray());
        w.Close();
    });

    [Fact]
    public void NothingMoreIsSaidOnceTheFixOpensTheList() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { PressesFix = true };
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        w.StartUninstall = plan =>
        {
            p.Uninstalls.Add(plan);
            return plan == Page ? UninstallStart.OpenedInstalledApps : UninstallStart.Failed;
        };
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Uninstalls.Count == 2));
        Assert.Equal(AppUninstall.CouldNotStart, Assert.Single(p.Told));
        w.Close();
    });

    [Fact]
    public void RemovingPressedTwiceStartsOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        TaskCompletionSource<bool> look = new();
        p.Version.Hold = look;
        SettingsWindow w = Make(p);
        w.UninstallPlan = Package;
        Click(w.ARemoveAll);
        Click(w.ARemoveAll);   // pressed again while it looks whether this copy was replaced: the window is busy
        look.SetResult(false);
        Assert.True(Sta.Until(() => p.Uninstalls.Count == 1));
        Assert.Single(p.Asked);
        Assert.Single(p.Uninstalls);
        w.Close();
    });

    [Fact]
    public void TheSpeedNoteSaysWhatIsLimitedAndNothingElse() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal(SettingsWindow.SpeedNoteText, w.ASpeedNote.Text);
        Assert.Equal("Limits what Puddle Jumper sends and receives.", w.ASpeedNote.Text);   // no unit and no reason
        w.Close();
    });

    [Fact]
    public void TheMonthlyLimitSaysWhatItCounts() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.DoesNotContain("bytes", w.AMonthNote.Text, StringComparison.Ordinal);   // what 1 GB is stays in the README
        Assert.Contains("Data passed on, both ways. Your provider counts more.", w.AMonthNote.Text, StringComparison.Ordinal);   // both sides of the relay count
        Assert.Equal("Limit data each month, in gigabytes", System.Windows.Automation.AutomationProperties.GetName(w.AGB));
        Assert.Equal("A whole number of gigabytes, from 1 to 999999.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AGB));   // what it counts and the bytes are behind the "i" (what, not why)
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
    public void AnUnreadableSpeedIsSaidAndItsSwitchGreyedOut() => Sta.Run(() =>
    {
        SettingsWindow readable = Make(new Probe());
        Assert.Equal(Visibility.Collapsed, readable.ASpeedUnknown.Visibility);
        readable.Close();
        SettingsWindow w = new(Now, speedMbit: null);
        Assert.False(w.ALimitSpeed.IsEnabled);
        Assert.False(w.ASpeed.IsEnabled);
        Assert.Equal(Visibility.Visible, w.ASpeedUnknown.Visibility);
        Assert.Equal("Could not read the speed limit. Close and reopen Settings.", w.ASpeedUnknown.Text);
        Assert.Equal(Visibility.Collapsed, w.ASpeedGuide.Visibility);   // no limit is on, so there is no guide to say
        Assert.Equal(SettingsWindow.SpeedNoteText, w.ASpeedNote.Text);
        w.Close();
    });

    // ---- the switches are toggles, and what needs the eye is in view and announced

    [Fact]
    public void AScreenReaderCanToggleEverySwitch() => Sta.Run(() =>
    {
        SettingsWindow w = SharingRead(Make(new Probe()));
        (CheckBox Switch, Func<bool> Follows)[] cases =
        [
            (w.ALimitPeople, () => w.APeople.IsEnabled),
            (w.ALimitMonth, () => w.AGB.IsEnabled && w.ADay.IsEnabled && w.ASpread.IsEnabled),
            (w.ALimitSpeed, () => w.ASpeed.IsEnabled),
            (w.AKeepLogs, () => !w.ADeleteLogs.IsEnabled),   // while logs are kept there is nothing to delete
        ];
        foreach ((CheckBox sw, Func<bool> follows) in cases)
        {
            System.Windows.Automation.Peers.ToggleButtonAutomationPeer peer = Assert.IsAssignableFrom<System.Windows.Automation.Peers.ToggleButtonAutomationPeer>(
                System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(sw));
            System.Windows.Automation.Provider.IToggleProvider toggle = (System.Windows.Automation.Provider.IToggleProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)!;
            System.Windows.Automation.ToggleState before = toggle.ToggleState;
            Assert.Equal(sw.IsChecked == true ? System.Windows.Automation.ToggleState.On : System.Windows.Automation.ToggleState.Off, before);
            bool followedBefore = follows();
            toggle.Toggle();   // what a screen reader or voice control does: no mouse, no Click
            Assert.NotEqual(before, toggle.ToggleState);
            Assert.NotEqual(followedBefore, follows());   // the box (or button) beside it changed with it
            Assert.Equal(sw.IsChecked == true, toggle.ToggleState == System.Windows.Automation.ToggleState.On);
            toggle.Toggle();
            Assert.Equal(before, toggle.ToggleState);
            Assert.Equal(followedBefore, follows());
        }
        w.Close();
    });

    [Fact]
    public void SpreadFollowsTheMonthlySwitchForAScreenReader() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        System.Windows.Automation.Peers.AutomationPeer month = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.ALimitMonth)!;
        System.Windows.Automation.Peers.AutomationPeer spread = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.ASpread)!;
        Assert.Equal(System.Windows.Automation.Peers.AutomationControlType.CheckBox, month.GetAutomationControlType());
        Assert.Equal("Limit data each month", month.GetName());
        Assert.False(spread.IsEnabled());   // greyed out while the monthly limit is off
        ((System.Windows.Automation.Provider.IToggleProvider)month.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)!).Toggle();
        Assert.True(spread.IsEnabled());
        w.Close();
    });

    /// <summary>Presses and lets go of a key on an element, as the keyboard does (the events WPF raises for a real key), in a window that is shown.</summary>
    private static void PressKey(Window w, UIElement target, System.Windows.Input.Key key)
    {
        PresentationSource source = PresentationSource.FromVisual(w) ?? throw new InvalidOperationException("the window is not shown");
        foreach (RoutedEvent kind in new[] { System.Windows.Input.Keyboard.PreviewKeyDownEvent, System.Windows.Input.Keyboard.KeyDownEvent })
        {
            target.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = kind });
        }
        foreach (RoutedEvent kind in new[] { System.Windows.Input.Keyboard.PreviewKeyUpEvent, System.Windows.Input.Keyboard.KeyUpEvent })
        {
            target.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = kind });
        }
    }

    [Fact]
    public void TheSpaceKeyFlipsASwitchAndItsBox() => Sta.Run(() =>
    {
        SettingsWindow w = SharingRead(Make(new Probe()));
        Looks.ShowOutOfSight(w);
        (CheckBox Switch, Func<bool> Follows)[] cases =
        [
            (w.ALimitPeople, () => w.APeople.IsEnabled),
            (w.ALimitMonth, () => w.AGB.IsEnabled),
            (w.ALimitSpeed, () => w.ASpeed.IsEnabled),
        ];
        foreach ((CheckBox sw, Func<bool> follows) in cases)
        {
            bool checkedBefore = sw.IsChecked == true, followedBefore = follows();
            PressKey(w, sw, System.Windows.Input.Key.Space);
            Assert.NotEqual(checkedBefore, sw.IsChecked == true);   // the key changed it
            Assert.NotEqual(followedBefore, follows());             // and the box beside it followed
        }
        w.Close();
    });

    [Fact]
    public void TheGlyphsExpandAndCollapseTheirNotes() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        (System.Windows.Controls.Primitives.ToggleButton Glyph, UIElement Note)[] pairs =
        [
            (w.APeopleInfo, w.APeopleNote), (w.AMonthInfo, w.AMonthNote), (w.ASpreadInfo, w.ASpreadInfoNote), (w.ASpeedInfo, w.ASpeedNote), (w.AMeteredInfo, w.AMeteredAbout), (w.ALogsInfo, w.ALogsNote),
        ];
        foreach ((System.Windows.Controls.Primitives.ToggleButton glyph, UIElement note) in pairs)
        {
            Assert.Equal(Visibility.Collapsed, note.Visibility);   // nothing on show until it is asked for
            Assert.False(string.IsNullOrWhiteSpace(Name(glyph)));
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(note));
            System.Windows.Automation.Peers.AutomationPeer peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(glyph)!;
            Assert.Null(peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle));   // it expands and collapses: it is not an "on" and "off" switch
            System.Windows.Automation.Provider.IExpandCollapseProvider note1 = (System.Windows.Automation.Provider.IExpandCollapseProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.ExpandCollapse)!;
            Assert.Equal(System.Windows.Automation.ExpandCollapseState.Collapsed, note1.ExpandCollapseState);
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                note1.Expand();
                Assert.Equal(Visibility.Visible, note.Visibility);
                Assert.Equal(System.Windows.Automation.ExpandCollapseState.Expanded, note1.ExpandCollapseState);
                Assert.Same(note, Assert.Single(said));   // the note appears out of the reader's sight, so it is read out
            }
            note1.Collapse();
            Assert.Equal(Visibility.Collapsed, note.Visibility);
            Assert.Equal(System.Windows.Automation.ExpandCollapseState.Collapsed, note1.ExpandCollapseState);
            PressKey(w, glyph, System.Windows.Input.Key.Space);   // and the keyboard does the same
            Assert.Equal(Visibility.Visible, note.Visibility);
            PressKey(w, glyph, System.Windows.Input.Key.Space);
            Assert.Equal(Visibility.Collapsed, note.Visibility);
        }
        w.Close();
    });

    private static Rect InClient(FrameworkElement e, Window w) => e.TransformToAncestor((FrameworkElement)w.Content).TransformBounds(new Rect(e.RenderSize));

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = System.Windows.Media.VisualTreeHelper.GetParent(e); p is not null; p = System.Windows.Media.VisualTreeHelper.GetParent(p))
        {
            if (p is System.Windows.Controls.ScrollViewer { Name: "AScroll" }) { return true; }   // the choices; the messages scroll inside a part of their own, only when they are too tall for it
        }
        return false;
    }

    [Theory]
    [InlineData(100, 400)]
    [InlineData(225, 600)]
    public void AWrongNumberIsSaidInViewUnderItsBox(int percent, int screenHeight) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        Probe p = new();
        SettingsWindow w = Make(p);
        w.MaxHeight = screenHeight;   // a small screen: the choices scroll
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0, "the choices should not fit, or this proves nothing");
        w.AScroll.ScrollToVerticalOffset(w.AScroll.ScrollableHeight);   // the person is at the bottom, looking at Remove
        w.UpdateLayout();
        _ = w.APeople.Focus();   // the person is in the box they are typing in
        w.APeople.Text = "many";
        w.UpdateLayout();   // the message was drawn when the layout caught up
        Assert.True(w.APeopleError.IsVisible);
        Assert.True(InsideScroller(w.APeopleError), "the message sits with its box");
        Rect view = InClient(w.AScroll, w);
        Rect said = InClient(w.APeopleError, w), box = InClient(w.APeople, w);
        Assert.True(said.Top >= view.Top - 0.5 && said.Bottom <= view.Bottom + 0.5, "the message is out of sight in the choices: " + said + " in " + view);
        Assert.True(box.Top >= view.Top - 0.5 && box.Bottom <= view.Bottom + 0.5, "the box is out of sight in the choices: " + box + " in " + view);
        Assert.True(said.Top - box.Bottom <= 40, "the message is not directly under its box: " + said + " under " + box);
        Assert.Equal(w.APeopleErrorText.Text, w.APeopleErrorText.Text.Trim());
        Assert.Contains("1 to 200", w.APeopleErrorText.Text, StringComparison.Ordinal);
        Assert.False(w.ASave.IsEnabled);   // off until the number is mended
        w.Close();
    });

    [Fact]
    public void AWrongNumberGetsFocusAndAFixClearsTheMessage() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        w.APeople.Text = "many";
        Click(w.ASave);
        Assert.Same(w.APeople, Looks.Focused(w));
        Assert.Equal("many", w.APeople.SelectedText);
        Assert.Equal(Visibility.Visible, w.APeopleError.Visibility);
        w.APeople.Text = "12";
        Assert.Equal(Visibility.Collapsed, w.APeopleError.Visibility);
        Assert.False(Sgc.Shell.Design.InputError.GetHasError(w.APeople));
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Assert.Equal(string.Empty, w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void ADeclinedPermissionPromptIsSaidForEveryButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (string Name, Action<SettingsWindow> Press, Probe Probe)[] buttons =
        [
            ("Save", w => { w.APause.IsChecked = false; Click(w.ASave); }, new Probe { Declined = true }),
            ("Delete logs", w => { w.AKeepLogs.IsChecked = false; Click(w.ADeleteLogs); }, new Probe { Declined = true }),
        ];
        foreach ((string name, Action<SettingsWindow> press, Probe p) in buttons)
        {
            SettingsWindow w = Make(p);
            List<UIElement> said = [];
            using (LiveRegion.Watch(said))
            {
                press(w);
                Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled), name + ": nothing was said");
                Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text);
                Assert.Equal(SettingsWindow.PermissionNotGiven, Name(w.AProblem));   // what a screen reader is told, not only what is drawn
                Assert.Same(w.AProblem, said.Last());   // announced, not only drawn
            }
            Assert.Contains("nothing was changed", w.AProblem.Text, StringComparison.Ordinal);
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Assertive, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.AProblem));
            Assert.Equal(SummaryLevel.Paused, w.AMark.Level);          // not a fault: a ring, and not the diamond of a problem
            Assert.False(p.Closed, name + ": the window closed as if it had worked");
            w.Close();
        }
    });

    [Fact]
    public void AnUnfinishedRunSaysWhyAndTheNextTryClearsIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false };
        SettingsWindow w = Make(p);
        w.APause.IsChecked = false;
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("no", w.AProblem.Text);   // the sentence the run ended with (the progress window said it too, and is gone once it is closed)
        Assert.Equal(SummaryLevel.Problem, w.AMark.Level);
        Assert.False(p.Closed);
        // the next try starts by taking the old words away
        TaskCompletionSource<ElevatedOutcome> held = new();
        w.RunSave = _ => held.Task;
        Click(w.ASave);
        Assert.True(Sta.Until(() => !w.ASave.IsEnabled));
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // while it works, nothing is said about the last try
        held.SetResult(Result(p, done: true));
        Assert.True(Sta.Until(() => p.Closed));
    });

    [Fact]
    public void RemoveIsAQuietDangerSectionAndSaveIsInTheFooter() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
        Looks.ShowOutOfSight(w);
        Style danger = (Style)w.FindResource("Brand.Style.Button.QuietDanger");
        Assert.Same(danger, w.ARemoveAll.Style);
        Assert.Same(danger, w.ADeleteLogs.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.ASave.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AClose.Style);
        Assert.True(InsideScroller(w.ARemoveAll));     // reached by scrolling or Tab
        Assert.False(InsideScroller(w.ASave));         // always in view
        Assert.False(InsideScroller(w.AClose));
        Rect remove = InClient(w.ARemoveAll, w), save = InClient(w.ASave, w);
        Assert.True(remove.Bottom <= save.Top + 0.5 || InsideScroller(w.ARemoveAll));
        Assert.Contains(Looks.Walk(w).OfType<TextBlock>(), t => t.Text == "Remove" && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level1);
        w.Close();
    });

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(System.Windows.Media.VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    [Fact]
    public void NumberBoxesHaveNoClearButtonOverTheText() => Sta.Run(() =>
    {
        SettingsWindow w = SharingRead(Make(new Probe()));
        Looks.UseFluent(w, Looks.Theme.Light);   // the theme the app has: its text boxes carry a clear button when focused
        Looks.ShowOutOfSight(w);
        w.ALimitSpeed.IsChecked = true;
        w.ASpeed.Text = "abc";
        _ = w.ASpeed.Focus();
        w.UpdateLayout();
        foreach (TextBox box in new[] { w.APeople, w.AGB, w.ADay, w.ASpeed })
        {
            Assert.Empty(Visuals(box).OfType<System.Windows.Controls.Primitives.ButtonBase>());
        }
        // all three letters are inside the box, to the right of its left edge and left of its right edge
        Rect first = w.ASpeed.GetRectFromCharacterIndex(0), last = w.ASpeed.GetRectFromCharacterIndex(2, trailingEdge: true);
        Assert.True(first.Left >= 0 && last.Right <= w.ASpeed.ActualWidth - w.ASpeed.Padding.Right, $"'abc' is {first.Left} to {last.Right} in a box {w.ASpeed.ActualWidth} wide");
        Assert.Equal(TextAlignment.Right, w.ASpeed.TextAlignment);   // numbers line up on the right
        w.Close();
    });

    [Fact]
    public void NumberBoxesShareAColumnAndGlyphsStandRightAfterTheirWords() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Rect[] boxes = [.. new[] { w.APeople, w.AGB, w.ADay, w.ASpeed }.Select(b => InClient(b, w))];
        Assert.All(boxes, b => Assert.Equal(boxes[0].Left, b.Left, 0.5));      // one column
        Assert.All(boxes, b => Assert.Equal(boxes[0].Width, b.Width, 0.5));
        foreach ((TextBlock words, FrameworkElement glyph) in new (TextBlock, FrameworkElement)[]
        {
            (w.APeopleWords, w.APeopleInfo), (w.AMonthWords, w.AMonthInfo), (w.ASpreadWords, w.ASpreadInfo), (w.ASpeedWords, w.ASpeedInfo),
            (w.AMeteredWords, w.AMeteredInfo), (w.ALogsWords, w.ALogsInfo), (w.AReleasesWords, w.AReleasesInfo),
        })
        {
            Assert.Equal(InClient(words, w).Right, InClient(glyph, w).Left, 0.5);
        }
        Assert.All(new[] { w.APeopleInfo, w.AMonthInfo, w.ASpeedInfo }, g => Assert.True(InClient(g, w).Right <= boxes[0].Left - 12 + 0.5, g.Name + " reaches the number boxes"));
        Switch[] switches = [w.ALimitPeople, w.ALimitMonth, w.ASpread, w.ALimitSpeed, w.APause, w.AMetered, w.AOnTop, w.AKeepLogs, w.ACheckReleases];
        Assert.All(switches.Where(s => s.IsVisible), s => Assert.Equal(InClient(w.ALimitPeople, w).Right, InClient(s, w).Right, 0.5));
        w.Close();
    });

    [Fact]
    public void TheRemoveButtonIsOnTheHeadingsColumn() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.UninstallPlan = Page;
        Looks.ShowOutOfSight(w);
        TextBlock heading = Looks.Walk(w).OfType<TextBlock>().First(t => t.Text == "Remove" && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level1);
        Assert.Equal(InClient(heading, w).Left, InClient(w.ARemoveAll, w).Left, 0.5);   // the box's edge, not its words, is on the column
        w.Close();
    });
}
