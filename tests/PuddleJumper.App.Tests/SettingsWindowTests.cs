// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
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

    /// <summary>The line a screen reader is told for the row of country counts: the same line the row shows.</summary>
    private static string CountryHeadline(SettingsWindow w) => w.CountryHeadline;

    private sealed class Probe
    {
        public List<IReadOnlyDictionary<string, JsonElement>> Saved { get; } = [];

        public int Removed { get; set; }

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

        /// <summary>What the save through the helper throws; null when it answers.</summary>
        public Exception? SaveThrows { get; set; }

        /// <summary>What a run of the helper that does not finish came to (null: the sentence "no", put back).</summary>
        public ElevatedResult? Failure { get; set; }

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
        public List<UninstallNotice> Told { get; } = [];

        /// <summary>Whether the person presses a notice's fix.</summary>
        public bool PressesFix { get; set; }

        /// <summary>The plans the removal of the app was started with.</summary>
        public List<AppUninstallPlan> Uninstalls { get; } = [];

        /// <summary>What starting the removal of the app comes to.</summary>
        public UninstallStart UninstallResult { get; set; } = UninstallStart.Started;

        public bool RemoveDone { get; set; } = true;

        public TaskCompletionSource? HoldRemove { get; set; }

        /// <summary>True when Windows' permission prompt is answered no, for every run of the helper.</summary>
        public bool Declined { get; set; }

        /// <summary>What says whether this copy was replaced by an upgrade (never, until a test says so).</summary>
        public FakeProgram Version { get; } = new();

        /// <summary>How many times the button for the new version was pressed.</summary>
        public int Opened { get; set; }

        /// <summary>What the look at the sharing program in use finds now (up to date, until a test says otherwise).</summary>
        public SharingProgramState Sharing { get; set; } = SharingProgramState.UpToDate;

        /// <summary>What the look finds once the helper has done the update.</summary>
        public SharingProgramState SharingAfter { get; set; } = SharingProgramState.UpToDate;

        /// <summary>How many times the sharing program was looked at.</summary>
        public int SharingReads { get; set; }

        /// <summary>What was asked of the helper through the window's one door for named operations: the operation and its arguments.</summary>
        public List<(string Operation, IReadOnlyDictionary<string, JsonElement> Args)> HelperRuns { get; } = [];

        public bool HelperDone { get; set; } = true;

        public TaskCompletionSource? HoldHelper { get; set; }
    }

    private static SettingsWindow Make(Probe p, SnowflakeSettings? settings = null, int? speed = 0, bool home = false, bool? signIn = false, bool checkReleases = true)
    {
        SettingsWindow w = new(settings ?? Now, speed, home, signIn, checkReleases)
        {
            WriteSignIn = on => { if (p.SignInThrows is { } e) { throw e; } if (p.SignInWritesBeforeRefusal is { } n && p.SignInWrites.Count >= n) { throw new UnauthorizedAccessException(); } p.SignInWrites.Add(on); },
            WriteReleaseChoice = on => { if (p.ReleasesThrows is { } e) { throw e; } if (p.ReleaseWritesBeforeRefusal is { } n && p.ReleaseWrites.Count >= n) { throw p.ReleaseRefusal ?? new UnauthorizedAccessException(); } p.ReleaseWrites.Add(on); },
            RunSave = c => { if (p.SaveThrows is { } thrown) { throw thrown; } p.Saved.Add(c); return Task.FromResult(Result(p, p.SaveDone)); },
            RunRemove = async () => { p.Removed++; if (p.HoldRemove is { } hold) { await hold.Task; } return Result(p, p.RemoveDone); },
            Tell = notice => { p.Told.Add(notice); return p.PressesFix && notice.Fix is not null; },
            ProgramCheck = p.Version,
            OpenNewVersion = () => p.Opened++,
            UserSid = () => "S-1-5-21-1-2-3-1001",
            ReadSharingProgram = _ => { p.SharingReads++; return Task.FromResult(p.Sharing); },
            RunHelper = async (operation, args) =>
            {
                p.HelperRuns.Add((operation, args));
                if (p.HoldHelper is { } hold) { await hold.Task; }
                if (p.HelperDone) { p.Sharing = p.SharingAfter; }
                return Result(p, p.HelperDone);
            },
            StartUninstall = plan => { p.Uninstalls.Add(plan); return p.UninstallResult; },
            Confirm = copy => { p.Asked.Add(copy); return p.Yes; },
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
                return Result(p, p.CountryDone);
            },
        };
        w.Closed += (_, _) => p.Closed = true;
        return w;
    }

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void RemoveButtonsAndNumberBoxesLineUp(int percent) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 13 #7, #119: the two removals were stacked at different widths, and every number box shares one left edge (section 4)
        using (TextScale.Force(percent))
        {
            SettingsWindow w = Make(new Probe());
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // the installed copy: both buttons
            Looks.ShowOutOfSight(w);
            w.ALimitMonth.IsChecked = true;
            Looks.Settle(w);
            Assert.Equal(Visibility.Visible, w.ARemoveAll.Visibility);
            double Left(FrameworkElement e) => e.TranslatePoint(new Point(0, 0), w).X;
            Assert.InRange(w.ARemove.ActualWidth - w.ARemoveAll.ActualWidth, -0.5, 0.5);
            Assert.InRange(Left(w.ARemove) - Left(w.ARemoveAll), -0.5, 0.5);
            Assert.True(w.ARemoveAll.TranslatePoint(new Point(0, 0), w).Y > w.ARemove.TranslatePoint(new Point(0, 0), w).Y, "one above the other");
            Assert.InRange(Left(w.ADay) - Left(w.AGB), -0.5, 0.5);
            Assert.InRange(Left(w.AGB) - Left(w.APeople), -0.5, 0.5);
            w.Close();
        }
    });

    [Fact]
    public void ItResizesAboveAMinimumAndNeverScrollsSideways() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 5: a long form can be resized, with a sensible minimum, and its content reflows rather than clipping
        SettingsWindow w = Make(new Probe());
        Assert.Equal(ResizeMode.CanResize, w.ResizeMode);
        Assert.True(w.MinWidth >= 380 && w.MinHeight >= 260, "Settings needs a minimum a person cannot shrink it below");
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
        Assert.Equal("That is about 1 GB a day. When that much is used, it stops until midnight.", w.ASpreadNote.Text);   // what it does at that point is said on show, not behind the "i"
        Assert.Contains("Unused data does not carry over", w.ASpreadInfoNote.Text, StringComparison.Ordinal);   // what happens to a day not used (the host keeps no carry-over: the day's share is counted from midnight)
        w.AGB.Text = "100";   // the figure follows what is typed
        Assert.Equal("That is about 3.3 GB a day. When that much is used, it stops until midnight.", w.ASpreadNote.Text);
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
        Assert.Equal("That is about 3.3 GB a day. When that much is used, it stops until midnight.", w.ASpreadNote.Text);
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
    public void KeptLogsMeanSwitchOnDeleteOffAndWhatStillWorks() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.True(w.AKeepLogs.IsChecked);
        Assert.False(w.ADeleteLogs.IsEnabled);   // logs being written are not deleted from under the proxy
        Assert.Equal(Visibility.Visible, w.ADeleteLogsNote.Visibility);   // and it says why on show
        Assert.Equal(SettingsWindow.DeleteLogsNoteText, w.ADeleteLogsNote.Text);
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.ADeleteLogsNote));
        Assert.Equal(SettingsWindow.LogsNoteText, w.ALogsNote.Text);
        Assert.Contains("still helps people", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("totals still add up", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("limits still work", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Contains("log file", w.ALogsNote.Text, StringComparison.Ordinal);
        Assert.Equal("Keep logs", Name(w.AKeepLogs));   // the name is the words on the switch
        Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetHelpText(w.AKeepLogs)));
        Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetHelpText(w.ADeleteLogs)));
        Assert.Equal(System.Windows.Automation.AutomationHeadingLevel.Level2, System.Windows.Automation.AutomationProperties.GetHeadingLevel(w.ALogsTitle));
        w.Close();
    });

    [Fact]
    public void WithNoLogsKeptTheDeleteButtonWorks() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), Now with { KeepLogs = false });
        Assert.False(w.AKeepLogs.IsChecked);
        Assert.True(w.ADeleteLogs.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.ADeleteLogsNote.Visibility);   // nothing to explain while the button works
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
        Assert.StartsWith("Lowering how many people can use it at once moves anyone using it now to another volunteer's computer.", p.Asked[0].Line, StringComparison.Ordinal);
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
    public void TheCountryRowNeverSaysOnOffOrSetting() => Sta.Run(() =>
    {
        // no On or Off, nothing called a setting, in any of the row's four states; the words are pinned here as they are shown
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        List<string> seen = [];
        void Look()
        {
            Assert.Equal(w.ACountryState.Text, CountryHeadline(w));
            string[] words = w.ACountryState.Text.TrimEnd('.', '…').Split(' ');
            Assert.DoesNotContain("on", words, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("off", words, StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain("setting", w.ACountryState.Text, StringComparison.OrdinalIgnoreCase);
            seen.Add(w.ACountryState.Text);
        }
        Look();   // checking
        Settle(Looked(w));
        Look();   // counting
        p.Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false);
        Settle(Looked(w));
        Look();   // not counting
        p.Report = null;
        Settle(Looked(w));
        Look();   // could not check
        Assert.Equal(["Checking the list of countries…", "Counting which countries people connect from.", "Not counting which countries people connect from.", "Could not check the list of countries."], seen);
        Assert.DoesNotContain("this setting", System.Windows.Automation.AutomationProperties.GetHelpText(w.ACountryInfo), StringComparison.OrdinalIgnoreCase);   // (it may name the Settings window: "reopen Settings")
        w.Close();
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
        Assert.Contains("moves anyone using it now to another volunteer's computer", p.Asked[0].Line, StringComparison.Ordinal);
        Assert.Equal(ConfirmWords.SaveDisconnects(p.Asked[0].Line, ConfirmWords.DoNotSave), p.Asked[0]);   // the warning is the line, whole, with the design's words around it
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
        SettingsWindow w = Make(p, Now with { Capacity = 10, CapGB = 50, CapSpread = true });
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
        Assert.True(w.ARemove.IsEnabled);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AThrowFromAButtonIsSaidNeverLeftUnhandled(bool throwsBeforeTheHelper) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe());
        if (throwsBeforeTheHelper) { w.UserSid = () => throw new InvalidOperationException(); }
        else { w.RunRemove = () => Task.FromException<ElevatedOutcome>(new InvalidOperationException()); }
        if (throwsBeforeTheHelper)
        {
            w.ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpdateReady);
            _ = w.CheckSharingAsync();
            Click(w.AUpdateNow);
        }
        else { Click(w.ARemove); }
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        ElevatedResult expected = throwsBeforeTheHelper
            ? new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true)
            : new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        Assert.Equal(ElevatedProgressModel.FailureLine(expected), w.AProblem.Text);
        Assert.False(w.Removed);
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
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal(AppUninstall.ListDidNotOpen, Assert.Single(p.Told));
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
        Assert.Equal("Remove sharing|Keep it", Assert.Single(p.Labels));   // not OK and Cancel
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
    public void TheRemoveQuestionSaysWhatGoesAndWhoIsMoved() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal(ConfirmWords.RemoveSharing, p.Asked[0]);
        string said = p.Asked[0].Question + " " + p.Asked[0].Line + " " + p.Asked[0].More;
        Assert.Contains("deleted", said, StringComparison.Ordinal);       // the totals live in its folder, which is removed whole
        Assert.Contains("Anyone using sharing moves to another volunteer's computer", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Chappa'ai", said, StringComparison.Ordinal);   // another app's name means nothing to most people here
        Assert.Contains("Windows asks for your permission next", said, StringComparison.Ordinal);
        w.Close();
    });

    /// <summary>Issue 277: with sharing paused or stopped there is nobody to move, so both removal questions say only what is deleted.</summary>
    [Fact]
    public void TheRemoveQuestionsLeaveOutWhoMovesWhenSharingHelpsNobody() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Yes = false };
        SettingsWindow w = Make(p);
        Assert.True(w.HelpingNow());   // a window nothing told says it, as before
        w.HelpingNow = () => false;
        w.UninstallPlan = Package;
        Click(w.ARemove);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Click(w.ARemoveAll);
        Assert.True(Sta.Until(() => p.Asked.Count == 2));
        Assert.Equal(ConfirmWords.RemoveSharingFor(false), p.Asked[0]);
        Assert.Equal(ConfirmWords.RemoveApp(Package.Kind, helping: false), p.Asked[1]);
        Assert.All(p.Asked, q => Assert.DoesNotContain("another volunteer", q.Line, StringComparison.Ordinal));
        Assert.Equal(0, p.Removed);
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
        Assert.Equal(ConfirmWords.RemoveApp(Package.Kind), p.Asked[0]);
        Assert.Equal(0, p.Removed);
        Assert.Empty(p.Uninstalls);
        Assert.False(w.Removed);
        Assert.False(p.Closed);
        w.Close();
    });

    [Fact]
    public void RemovingTheAppRemovesTheProxyFirst() => Sta.Run(() =>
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
    public void AFailedProxyRemovalKeepsTheApp() => Sta.Run(() =>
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
        Assert.True(Sta.Until(() => p.Closed));
        UninstallNotice said = Assert.Single(p.Told);
        Assert.Equal(result == UninstallStart.Failed ? AppUninstall.CouldNotStart : AppUninstall.PressUninstall, said);
        // the fix, pressed, opens Windows' list of installed apps; the list already open is not opened twice
        AppUninstallPlan[] started = pressesFix ? [plan, new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)] : [plan];
        Assert.Equal(started, p.Uninstalls.ToArray());
        Assert.True(w.Removed);   // the proxy is gone either way
    });

    [Fact]
    public void RemovingTheAppTooRunsOnlyOnce() => Sta.Run(() =>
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
    public void TheSpeedNoteSaysWhatIsLimitedAndNothingElse() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal(SettingsWindow.SpeedNoteText, w.ASpeedNote.Text);
        Assert.Equal("Only Puddle Jumper is limited, not the rest of your internet.", w.ASpeedNote.Text);   // no unit and no reason
        w.Close();
    });

    [Fact]
    public void TheMonthlyLimitSaysWhatItCounts() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.DoesNotContain("bytes", w.AMonthNote.Text, StringComparison.Ordinal);   // what 1 GB is stays in the README
        Assert.Contains("Counts data sent and received while sharing.", w.AMonthNote.Text, StringComparison.Ordinal);   // both sides of the relay count
        Assert.Contains("sent and received together", System.Windows.Automation.AutomationProperties.GetName(w.AGB), StringComparison.Ordinal);
        Assert.Equal("A whole number of gigabytes, from 1 up.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AGB));   // what it counts is in its name; the bytes are behind the "i" (what, not why)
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
    public void WhileCountingTheNoteDoesNotSayCountsAreHidden() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        Settle(w.LoadCountriesAsync());
        Assert.Equal(GeoIpReport.CountingLine, CountryHeadline(w));
        Assert.Equal(Visibility.Visible, w.ACountryNote.Visibility);
        Assert.Equal(SettingsWindow.CountsNotShown, w.ACountryNote.Text);
        Assert.DoesNotContain("does not show", w.ACountryNote.Text, StringComparison.Ordinal);   // the main window does show them: the two windows agree
        p.Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false);
        Settle(w.LoadCountriesAsync());
        Assert.Equal(GeoIpReport.NotCountingLine, CountryHeadline(w));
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
        Assert.Equal(SettingsWindow.CheckingCountries, CountryHeadline(w));
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ACountryText.Visibility);
        p.HoldRead.SetResult();
        Settle(looking);
        Assert.Equal(GeoIpReport.NotCountingLine, CountryHeadline(w));
        w.Close();
    });

    [Fact]
    public void WithNoListCountsAreOffWithAReasonAndNoButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();   // what a build that carries no pair finds
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Equal(GeoIpReport.NotCountingLine, CountryHeadline(w));
        Assert.Equal(Visibility.Visible, w.ACountryText.Visibility);
        Assert.Contains("works the same without one", w.ACountryText.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Visible, w.ACountryReason.Visibility);   // why it is off is on show, not only behind the "i"
        Assert.Equal("There is no list of countries on this PC.", w.ACountryReason.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // not an error
        w.Close();
    });

    [Fact]
    public void ACurrentListShowsItsDateAndNoButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.Equal(GeoIpReport.CountingLine, CountryHeadline(w));
        Assert.Equal("Puddle Jumper's list of countries is from 13 Nov 2026.", w.ACountryText.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryReason.Visibility);   // counts are on and the list is current: nothing to explain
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
        Assert.Equal("Add the list of countries…", a.ACountryButton.Content);
        a.Close();
        Probe update = new() { Report = new GeoIpReport(GeoIpState.UpdateAvailable, Made, Fixable: true) };
        SettingsWindow u = Make(update);
        Settle(Looked(u));
        Assert.Equal(GeoIpReport.CountingLine, CountryHeadline(u));
        Assert.Equal("Update the list of countries…", u.ACountryButton.Content);
        u.Close();
    });

    [Fact]
    public void UpdatingCountriesWarnsAndANoDoesNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.UpdateAvailable, Made, Fixable: true), Yes = false };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Click(w.ACountryButton);
        Assert.True(Sta.Until(() => p.Asked.Count == 1));
        Assert.Equal(ConfirmWords.UpdateCountries("Update the list of countries"), p.Asked[0]);   // the design's words, buttons included
        Assert.Equal("Update the list of countries?", p.Asked[0].Question);
        Assert.Contains("stops for a moment", p.Asked[0].Line, StringComparison.Ordinal);
        Assert.Contains("moves to another volunteer's computer", p.Asked[0].Line, StringComparison.Ordinal);   // the same restart as Update Snowflake
        Assert.Contains("If sharing was paused, it runs for up to 30 seconds first, then pauses again.", p.Asked[0].Line, StringComparison.Ordinal);   // on show, with who is moved
        Assert.Equal(0, p.CountryRuns);
        Assert.Single(p.Looked);   // nothing was looked at again
        w.Close();
    });

    [Fact]
    public void AYesUpdatesTheCountriesAndLooksAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Settle(Looked(w));
        Assert.False(p.Looked[0].GeoIP);
        p.Report = new GeoIpReport(GeoIpState.Current, Made, Fixable: false);   // what the next look finds
        Click(w.ACountryButton);
        Assert.True(Sta.Until(() => p.Looked.Count == 2 && CountryHeadline(w) == GeoIpReport.CountingLine));
        Assert.Equal(1, p.CountryRuns);
        Assert.True(p.Looked[1].GeoIP && p.Looked[1].GeoIPv6);
        Assert.Equal(Visibility.Collapsed, w.ACountryButton.Visibility);
        Assert.True(w.ASave.IsEnabled && w.ARemove.IsEnabled);
        Assert.False(p.Closed);   // the window stays: the person may have more to change
        w.Close();
    });

    [Fact]
    public void ACountryRunLocksButtonsAndAFailureLooksNoFurther() => Sta.Run(() =>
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
        Assert.Equal(GeoIpReport.NotCountingLine, CountryHeadline(w));
        w.Close();
    });

    [Fact]
    public void AnUncheckableCountryListOffersToCheckAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe nothing = new() { Report = null };
        SettingsWindow w = Make(nothing);
        Settle(Looked(w));
        Assert.Equal(SettingsWindow.CountriesNotChecked, CountryHeadline(w));
        Assert.Equal(SettingsWindow.CountriesNotCheckedNote, w.ACountryText.Text);   // what the list is for, behind the "i"
        Assert.Equal(Visibility.Collapsed, w.ACountryReason.Visibility);   // what to do is the button
        Assert.Equal(Visibility.Visible, w.ACountryButton.Visibility);
        Assert.Equal(SettingsWindow.CheckAgain, w.ACountryButton.Content);
        Assert.Equal(SettingsWindow.CheckAgainHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.ACountryButton));
        nothing.Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true);
        w.ACountryButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => CountryHeadline(w) == GeoIpReport.NotCountingLine));   // it looked again
        Assert.Empty(nothing.Asked);   // and asked nothing, and changed nothing
        Assert.Equal(0, nothing.CountryRuns);
        Assert.Equal(SettingsWindow.CountryButtonHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.ACountryButton));
        w.Close();
        Probe broken = new() { ReadThrows = new InvalidOperationException("boom") };
        SettingsWindow b = Make(broken);
        Settle(Looked(b));
        Assert.Equal(SettingsWindow.CountriesNotChecked, CountryHeadline(b));
        b.Close();
    });

    [Fact]
    public void ClosingWhileCheckingCountriesShowsNothing() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { HoldRead = new TaskCompletionSource(), Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        Task looking = Looked(w);
        w.Close();
        p.HoldRead.SetResult();
        Settle(looking);
        Assert.Equal(SettingsWindow.CheckingCountries, CountryHeadline(w));   // never shown once the window is closed
    });

    // ---- what the window finds as it opens is read with it, not announced as if it had changed

    [Fact]
    public void OpeningIsSilentAndACountryChangeIsAnnounced() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        // counts off or may be old, with each reason on show; and a look that could not be made: none is a change, so a screen reader is told nothing as the window opens
        foreach (Probe quiet in new[]
        {
            new Probe { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false) },
            new Probe { Report = new GeoIpReport(GeoIpState.Old, Made, Fixable: false) },
            new Probe { Report = new GeoIpReport(GeoIpState.Old, Made, Fixable: true) },
            new Probe { Report = new GeoIpReport(GeoIpState.Unreadable, null, Fixable: false) },
            new Probe { Report = new GeoIpReport(GeoIpState.Unreadable, null, Fixable: true) },
            new Probe { Report = null },
            new Probe { ReadThrows = new InvalidOperationException("boom") },
        })
        {
            SettingsWindow q = Make(quiet);
            List<UIElement> heard = [];
            using (LiveRegion.Watch(heard)) { Settle(Looked(q)); }
            Assert.Empty(heard);
            bool couldNotLook = quiet.Report is null || quiet.ReadThrows is not null;
            Assert.Equal(Visibility.Visible, couldNotLook ? q.ACountryButton.Visibility : q.ACountryReason.Visibility);   // the reason, or Check again when it could not look, still on show
            Assert.NotEqual(SettingsWindow.CheckingCountries, CountryHeadline(q));
            q.Close();
        }

        // a list can be added: opening is silent, adding it changes the row, and the change is announced, then why it may be old when that is new too
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Settle(Looked(w));
            Assert.Empty(said);
            Assert.Equal(GeoIpReport.NotCountingLine, w.ACountryState.Text);
            p.Report = new GeoIpReport(GeoIpState.Old, Made, Fixable: false);   // what the look after the update finds
            Click(w.ACountryButton);
            Assert.True(Sta.Until(() => p.Looked.Count == 2 && w.ACountryState.Text == GeoIpReport.CountingLine));
        }
        Assert.Contains(w.ACountryState, said);    // "Checking the list…" and then the line that it counts are changes the person made happen
        Assert.Contains(w.ACountryReason, said);   // and the reason it may be old appears with them
        w.Close();
    });

    // ---- the row of country counts shows one plain line, a fact and not a setting, and keeps the rest behind its "i"

    [Fact]
    public void TheCountryRowIsOneLineAndHelpOnlyWithAFix() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.UpdateAvailable, Made, Fixable: true) };
        SettingsWindow w = Make(p);
        Assert.Equal(SettingsWindow.CheckingCountries, w.ACountryState.Text);
        Settle(Looked(w));
        Assert.Equal(GeoIpReport.CountingLine, w.ACountryState.Text);
        Assert.Equal(GeoIpReport.CountingLine, CountryHeadline(w));        // what a screen reader is told
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.ACountryState));
        Assert.Equal(Visibility.Collapsed, w.ACountryNotes.Visibility);   // the sentence and the note are behind the "i"
        Assert.Equal(Visibility.Visible, w.ACountryHelp.Visibility);      // said once the "i" is pressed: what the button does and that Windows asks first
        Assert.Equal(Visibility.Visible, w.ACountryButton.Visibility);    // the fix itself is a button on the row
        w.ACountryInfo.IsChecked = true;
        Assert.Equal(Visibility.Visible, w.ACountryNotes.Visibility);
        Assert.Contains("Asks first, and Windows asks for your permission.", w.ACountryHelp.Text, StringComparison.Ordinal);
        p.Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: false);
        Settle(Looked(w));
        Assert.Equal(GeoIpReport.NotCountingLine, w.ACountryState.Text);
        Assert.Equal(Visibility.Collapsed, w.ACountryHelp.Visibility);    // nothing to add or update: nothing about a button
        p.Report = null;
        Settle(Looked(w));
        Assert.Equal(SettingsWindow.CountriesNotChecked, w.ACountryState.Text);
        w.Close();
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
        SettingsWindow w = Make(new Probe());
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
        SettingsWindow w = Make(new Probe());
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
            Assert.False(string.IsNullOrWhiteSpace(System.Windows.Automation.AutomationProperties.GetHelpText(glyph)));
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
            ("Remove", w => Click(w.ARemove), new Probe { Declined = true }),
            ("Remove Puddle Jumper", w => { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); Click(w.ARemoveAll); }, new Probe { Declined = true }),
            ("Delete logs", w => { w.AKeepLogs.IsChecked = false; Click(w.ADeleteLogs); }, new Probe { Declined = true }),
            ("Countries", w => Click(w.ACountryButton), new Probe { Declined = true, Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) }),
        ];
        foreach ((string name, Action<SettingsWindow> press, Probe p) in buttons)
        {
            SettingsWindow w = Make(p);
            Settle(Looked(w));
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
            Assert.False(w.Removed, name);
            w.Close();
        }
    });

    [Theory]
    [InlineData("Save")]
    [InlineData("Remove")]
    [InlineData("Remove Puddle Jumper")]
    public void AnUnfinishedRunSaysWhyAndTheNextTryClearsIt(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SaveDone = false, RemoveDone = false };
        SettingsWindow w = Make(p);
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
        void Press()
        {
            switch (which)
            {
                case "Save": w.APause.IsChecked = false; Click(w.ASave); break;
                case "Remove": Click(w.ARemove); break;
                default: Click(w.ARemoveAll); break;
            }
        }
        Press();
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal("no", w.AProblem.Text);   // the sentence the run ended with (the progress window said it too, and is gone once it is closed)
        Assert.Equal(SummaryLevel.Problem, w.AMark.Level);
        Assert.False(p.Closed);
        // the next try starts by taking the old words away
        p.HoldRemove = new TaskCompletionSource();
        p.SaveDone = true;
        p.RemoveDone = true;
        if (which == "Save") { Press(); Assert.True(Sta.Until(() => p.Closed)); }
        else
        {
            Press();
            Assert.True(Sta.Until(() => !w.ASave.IsEnabled));
            Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // while it works, nothing is said about the last try
            p.HoldRemove.SetResult();
            Assert.True(Sta.Until(() => p.Closed));
        }
    });

    [Theory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(225, false)]
    public void TheRemoveButtonsStayStackedAtAnyWidthWithAGap(int percent, bool wide) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        SettingsWindow w = Make(new Probe());
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
        if (wide) { w.Width = 1100; }   // room for both on one line, which they do not take: one above the other at every width, one width
        Looks.ShowOutOfSight(w);
        Rect keep = InClient(w.ARemove, w), all = InClient(w.ARemoveAll, w);
        Assert.True(all.Top >= keep.Bottom - 0.5, "one above the other");
        Assert.InRange(keep.Width - all.Width, -0.5, 0.5);
        double gap = all.Top - keep.Bottom;
        Assert.True(gap >= 8, $"the buttons are {gap} apart ({keep} and {all})");
        w.Close();
    });

    [Fact]
    public void RemoveIsAQuietDangerSectionAndSaveIsInTheFooter() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
        Looks.ShowOutOfSight(w);
        Style danger = (Style)w.FindResource("Brand.Style.Button.QuietDanger");
        Assert.Same(danger, w.ARemove.Style);
        Assert.Same(danger, w.ARemoveAll.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.ASave.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AClose.Style);
        Assert.True(InsideScroller(w.ARemove));        // reached by scrolling or Tab
        Assert.False(InsideScroller(w.ASave));         // always in view
        Assert.False(InsideScroller(w.AClose));
        Rect remove = InClient(w.ARemove, w), save = InClient(w.ASave, w);
        Assert.True(remove.Bottom <= save.Top + 0.5 || InsideScroller(w.ARemove));
        Assert.Contains(Looks.Walk(w).OfType<TextBlock>(), t => t.Text == "Remove" && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level2);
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
        SettingsWindow w = Make(new Probe());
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
    public void NumberBoxesShareAColumnAndGlyphsSitRightOfThem() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        Rect[] boxes = [.. new[] { w.APeople, w.AGB, w.ADay, w.ASpeed }.Select(b => InClient(b, w))];
        Assert.All(boxes, b => Assert.Equal(boxes[0].Left, b.Left, 0.5));      // one column
        Assert.All(boxes, b => Assert.Equal(boxes[0].Width, b.Width, 0.5));
        Rect[] glyphs = [.. new[] { w.APeopleInfo, w.AMonthInfo, w.ASpreadInfo, w.ASpeedInfo, w.AMeteredInfo, w.ALogsInfo, w.ACountryInfo }.Select(g => InClient(g, w))];
        Assert.All(glyphs, g => Assert.Equal(glyphs[0].Left, g.Left, 0.5));    // the "i" is the last column of every row
        Assert.All(glyphs, g => Assert.True(g.Left > boxes[0].Right));
        w.Close();
    });

    [Fact]
    public void TheRemoveButtonsLeftEdgeIsOnTheHeadingsColumn() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        TextBlock heading = Looks.Walk(w).OfType<TextBlock>().First(t => t.Text == "Remove" && System.Windows.Automation.AutomationProperties.GetHeadingLevel(t) == System.Windows.Automation.AutomationHeadingLevel.Level2);
        Assert.Equal(InClient(heading, w).Left, InClient(w.ARemove, w).Left, 0.5);   // the box's edge, not its words, is on the column
        w.Close();
    });

    /// <summary>Inside a card, the countries' fix button puts its words on the card's 20 px inset, under the words of the row's line (its own padding is 16, so its box starts 4 in), as Delete logs does.</summary>
    [Fact]
    public void TheCountriesButtonsWordsStandUnderTheWordsAboveIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Report = new GeoIpReport(GeoIpState.NotThere, null, Fixable: true) };
        SettingsWindow w = Make(p);
        w.MaxHeight = 5000;
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryButton.IsVisible));
        TextBlock words = Visuals(w.ACountryButton).OfType<TextBlock>().Single(t => t.Text.Length > 0);
        Assert.Equal(InClient(w.ACountryState, w).Left, InClient(words, w).Left, 0.6);
        w.Close();
    });
}
