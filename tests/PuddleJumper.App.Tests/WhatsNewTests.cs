// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What's new: the changelog built into the program, read for what a version added; the version last seen, kept in the person's part of the registry; the start
/// that decides whether the main window shows its note after an update; the note itself; and About's "What's new", which the note opens.
/// </summary>
public sealed class WhatsNewTests
{
    private static ReleaseVersion V(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private const string Sample = """
        # Changelog

        Newest first.

        ## [0.9.2] - 2027-01-10

        Press this first.

        ### Added

        - It says **what changed** after an update.
        - The `VersionSeen` value. See [the decisions](docs/decisions.md).

        ### Fixed

        - A line with one ** mark.

        ## [0.9.1] - 2026-12-22

        ### Added

        - Something older.

        ## [0.8.0 beta] - 2026-11-30

        ### Changed

        - The beta's line.

        ## [0.7.0-beta] - 2026-11-02

        ### Added

        - A thing.

        ## [0.7.0] - 2026-11-01

        ### Added

        """;

    // --- the changelog ---

    /// <summary>An entry with two lines added, for the tests of the windows: the running version may have added nothing.</summary>
    internal static WhatsNew SampleEntry => WhatsNew.For(Sample, V("0.9.2"))!;

    [Fact]
    public void OnlyWhatTheVersionAddedIsRead()
    {
        WhatsNew? entry = WhatsNew.For(Sample, V("0.9.2"));
        Assert.NotNull(entry);
        Assert.Equal(V("0.9.2"), entry.Version);
        // not the sentence before the first part, what was fixed or the next version's lines; code marks gone, a link's words kept
        Assert.Equal(["It says **what changed** after an update.", "The VersionSeen value. See the decisions."], entry.Added);
        Assert.Equal(["Something older."], WhatsNew.For(Sample, V("0.9.1"))!.Added);
    }

    [Fact]
    public void AVersionIsFoundByItsWholeName()
    {
        Assert.Equal(["A thing."], WhatsNew.For(Sample, V("0.7.0-beta"))!.Added);
        Assert.Null(WhatsNew.For(Sample, V("0.7.0")));   // another entry, with no line in its Added part
        Assert.NotNull(WhatsNew.For("## [0.8.0 beta] - 2026-11-30\n### Added\n- A line", V("0.8.0-beta")));   // the heading writes a label after a space
    }

    [Fact]
    public void NoEntryOrNothingAddedIsNothing()
    {
        Assert.Null(WhatsNew.For(Sample, V("0.9.3")));
        Assert.Null(WhatsNew.For(Sample, V("0.8.0-beta")));   // only changed
        Assert.Null(WhatsNew.For(string.Empty, V("0.9.2")));
    }

    [Fact]
    public void ALineIsCutIntoPlainAndBoldPieces()
    {
        Assert.Equal([("Press ", false), ("Update Snowflake…", true), (" first.", false)], WhatsNew.Spans("Press **Update Snowflake…** first."));
        Assert.Equal([("Bold", true), (" start", false)], WhatsNew.Spans("**Bold** start"));
        Assert.Equal([("A line with one ** mark.", false)], WhatsNew.Spans("A line with one ** mark."));   // no partner: as it is written
        Assert.Equal("Press Update Snowflake… first.", WhatsNew.Spoken("Press **Update Snowflake…** first."));
    }

    [Fact]
    public void TheProgramCarriesTheChangelogAndItsOwnEntry()
    {
        Assert.Equal(File.ReadAllText(Repo.File("CHANGELOG.md")), WhatsNew.Embedded());
        Assert.NotNull(ReleaseCheck.Running);
        if (WhatsNew.Running is not { } running) { return; }   // a version that added nothing
        Assert.Equal(ReleaseCheck.Running, running.Version);
        Assert.All(running.Added, line =>
        {
            Assert.DoesNotContain("`", line, StringComparison.Ordinal);
            Assert.DoesNotContain("](", line, StringComparison.Ordinal);
            Assert.True(line.Split("**").Length % 2 == 1, line);   // every bold mark has its partner, so nothing is shown with marks in it
        });
    }

    // --- the version last seen ---

    [Theory]
    [InlineData("0.9.1", "0.9.2", "Show")]        // updated
    [InlineData(null, "0.9.2", "Remember")]       // a new install, the same version installed again, or an update from 0.9.1 or older, which kept no value
    [InlineData("0.9.2", "0.9.2", "Nothing")]     // seen already
    [InlineData("0.9.3", "0.9.2", "Remember")]    // an older version put back: no note, and this one is remembered
    [InlineData("not a version", "0.9.2", "Remember")]
    [InlineData("", "0.9.2", "Remember")]
    [InlineData("0.8.0-beta", "0.9.2", "Show")]
    [InlineData("0.9.2-beta", "0.9.2", "Show")]
    public void TheStartDecidesFromTheVersionSeen(string? seen, string running, string expected)
    {
        Assert.Equal(Enum.Parse<UpdatedNote>(expected), VersionSeen.Decide(seen, V(running)));
    }

    [Fact]
    public void AnUpdateIsShownWhateverItAdded()
    {
        Assert.Equal(UpdatedNote.Show, VersionSeen.Decide("0.9.1", V("0.9.3")));   // no entry of its own in the sample
        Assert.Equal(UpdatedNote.Nothing, VersionSeen.Decide("0.9.1", null));   // a build of its own
    }

    [Fact]
    public void TheVersionSeenIsAStringInThePersonsKey()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.Null(VersionSeen.Read(user));
            Assert.True(VersionSeen.Write(user, V("0.9.2")));
            Assert.Equal("0.9.2", VersionSeen.Read(user));
            using (RegistryKey? key = user.OpenSubKey(VersionSeen.KeyPath))
            {
                Assert.NotNull(key);
                Assert.Equal(RegistryValueKind.String, key.GetValueKind(VersionSeen.ValueName));
            }
            Assert.True(VersionSeen.Write(user, V("1.0.0-beta.2")));
            Assert.Equal("1.0.0-beta.2", VersionSeen.Read(user));
            Assert.Equal(@"Software\SGC Labs\Puddle Jumper", VersionSeen.KeyPath);
            Assert.Equal("VersionSeen", VersionSeen.ValueName);
            using (RegistryKey own = user.OpenSubKey(VersionSeen.KeyPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions)!)
            {
                RegistrySecurity rights = own.GetAccessControl(AccessControlSections.Access);
                RegistryAccessRule refused = new(WindowsIdentity.GetCurrent().User!, RegistryRights.QueryValues, AccessControlType.Deny);
                rights.AddAccessRule(refused);
                own.SetAccessControl(rights);
                Assert.Throws<System.Security.SecurityException>(() => VersionSeen.Read(user));   // refused is told apart from no value
                Assert.True(rights.RemoveAccessRule(refused));
                own.SetAccessControl(rights);
            }
            Assert.Equal("1.0.0-beta.2", VersionSeen.Read(user));
            Assert.Contains(VersionSeen.ValueName, Assert.IsType<Sgc.Core.PersonalValues>(SnowflakeOperations.UninstallRemoval.Personal).Names);   // a removal takes it with the person's other values
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void TheStartShowsTheNoteOrRemembersAtOnce()
    {
        Func<string?>? read = VersionSeen.TestRead;
        Action<ReleaseVersion>? write = VersionSeen.TestWrite;
        try
        {
            ReleaseVersion running = V("0.9.2");
            WhatsNew entry = WhatsNew.For(Sample, running)!;
            List<ReleaseVersion> written = [];
            VersionSeen.TestWrite = written.Add;

            // a new install: remembered at once, no note
            VersionSeen.TestRead = () => null;
            ReleaseNews fresh = PjUpdates.None();
            VersionSeen.AtStart(fresh, true, running, entry);
            Assert.Null(fresh.Updated);
            Assert.Equal([running], written);

            // seen already: nothing
            written.Clear();
            VersionSeen.TestRead = () => running.Text;
            ReleaseNews same = PjUpdates.None();
            VersionSeen.AtStart(same, true, running, entry);
            Assert.Null(same.Updated);
            Assert.Empty(written);

            // an update: the note, and nothing remembered until it has been on screen
            written.Clear();
            VersionSeen.TestRead = () => "0.1.0";
            ReleaseNews updated = PjUpdates.None();
            VersionSeen.AtStart(updated, true, running, entry);
            Assert.Equal(running, updated.Updated);
            Assert.Same(entry, updated.Added);
            Assert.Empty(written);
            updated.UpdatedNoteSeen();
            Assert.Equal([running], written);

            // an update to a version that added nothing: the note says the update is in, with nothing to show under it
            written.Clear();
            ReleaseNews plain = PjUpdates.None();
            VersionSeen.AtStart(plain, true, V("0.8.0-beta"), WhatsNew.For(Sample, V("0.8.0-beta")));
            Assert.Equal(V("0.8.0-beta"), plain.Updated);
            Assert.Null(plain.Added);
            Assert.Empty(written);
            plain.UpdatedNoteSeen();
            Assert.Equal([V("0.8.0-beta")], written);

            // a copy that could not start again without administrator rights: the same note, and nothing written, now or once it is seen
            written.Clear();
            ReleaseNews elevated = PjUpdates.None();
            VersionSeen.AtStart(elevated, false, running, entry);
            Assert.Equal(running, elevated.Updated);
            Assert.Same(entry, elevated.Added);
            elevated.UpdatedNoteSeen();
            VersionSeen.TestRead = () => null;
            VersionSeen.AtStart(PjUpdates.None(), false, running, entry);
            Assert.Empty(written);

            // Windows refuses the read: no note and nothing written, so a note that is due is not lost
            foreach (Exception refusal in new Exception[] { new System.Security.SecurityException(), new UnauthorizedAccessException(), new IOException() })
            {
                VersionSeen.TestRead = () => throw refusal;
                ReleaseNews unread = PjUpdates.None();
                VersionSeen.AtStart(unread, true, running, entry);
                Assert.Null(unread.Updated);
                Assert.Empty(written);
            }

            // the real start reads the running version and its entry
            VersionSeen.TestRead = () => ReleaseCheck.Running?.Text;
            ReleaseNews real = new();
            VersionSeen.AtStart(real, true);
            Assert.Null(real.Updated);
        }
        finally
        {
            VersionSeen.TestRead = read;
            VersionSeen.TestWrite = write;
        }
    }

    // --- the main window's note ---

    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    private static readonly SnowflakeReading Sharing = new() { State = ProxyState.Running, NatType = "open", BrokerOk = true, BridgeOk = true };

    private static (PjWindow Window, List<ReleaseVersion> Written, Action Restore) Updated(bool show = true)
    {
        Action<ReleaseVersion>? write = VersionSeen.TestWrite;
        List<ReleaseVersion> written = [];
        VersionSeen.TestWrite = written.Add;
        ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = show ? V("0.9.2") : null, Added = WhatsNew.For(Sample, V("0.9.2")) };
        PjWindow w = new(new ProxyStatus(), news);
        return (w, written, () => { w.Close(); VersionSeen.TestWrite = write; });
    }

    [Fact]
    public void TheNoteIsThereOnlyAfterAnUpdate() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (PjWindow w, List<ReleaseVersion> written, Action restore) = Updated(show: false);
        try
        {
            w.Apply(Sharing, Now);
            Looks.ShowOutOfSight(w);
            Assert.Empty(w.Notice());
            Assert.Empty(written);
        }
        finally
        {
            restore();
        }
    });

    [Fact]
    public void TheNoteSaysTheVersionAndIsRememberedOnceShown() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<UIElement> said = [];
        using IDisposable listening = LiveRegion.Watch(said);
        (PjWindow w, List<ReleaseVersion> written, Action restore) = Updated();
        try
        {
            w.Apply(Sharing, Now);
            Assert.Equal("Updated to 0.9.2.", w.Notice());
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AStrip.Line.Text));
            Assert.Empty(written);   // made, not yet on screen (a start in the tray)
            Assert.DoesNotContain(w.AStrip.Line.Text, said);   // nothing on screen yet to say it from
            Looks.ShowOutOfSight(w);
            Assert.Equal([V("0.9.2")], written);
            Assert.True(Sta.Until(() => said.Contains(w.AStrip.Line.Text)), "the note was not said to a screen reader once the window was on screen");
            w.Hide();
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.Single(written);   // once
            Assert.Single(said, e => ReferenceEquals(e, w.AStrip.Line.Text));   // and said once
            Assert.Equal("Hide", w.AStrip.Line.Second.Content);
            Assert.Equal("Hide, version 0.9.2", AutomationProperties.GetName(w.AStrip.Line.Second));
            Assert.Equal("What's new", w.AStrip.Line.First.Content);
            Assert.Equal("What's new, version 0.9.2", AutomationProperties.GetName(w.AStrip.Line.First));
            Assert.Same(w.FindResource("Brand.Style.Button.Small"), w.AStrip.Line.First.Style);   // it never leads: the window's button stays the main one
            Assert.Same(w.FindResource("Brand.Style.Button.Small"), w.AStrip.Line.Second.Style);
        }
        finally
        {
            restore();
        }
    });

    [Fact]
    public void HidePutsTheNoteAwayForGood() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (PjWindow w, List<ReleaseVersion> written, Action restore) = Updated();
        try
        {
            w.Apply(Sharing, Now);
            Looks.ShowOutOfSight(w);
            Assert.True(w.AStrip.Line.Second.Focus());
            Click(w.AStrip.Line.Second);
            Assert.Empty(w.Notice());
            Assert.Same(w.AAction, Looks.Focused(w));   // a key still held down on Hide does not press it (HeldEnterTests)
            Assert.False(w.News.UpdatedNoteWanted);
            Assert.Equal([V("0.9.2")], written);
            PjWindow again = new(new ProxyStatus(), w.News);   // a window made again while the app runs: the note stays away
            again.Apply(Sharing, Now);
            Assert.Empty(again.Notice());
            again.Close();
        }
        finally
        {
            restore();
        }
    });

    [Fact]
    public void WhatsNewOpensAboutAtWhatChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (PjWindow w, List<ReleaseVersion> written, Action restore) = Updated();
        try
        {
            PjAbout? shown = null;
            using IDisposable shows = SecondWindow.UseShow(window => { shown = (PjAbout)window; window.Close(); return true; });
            w.Apply(Sharing, Now);
            Looks.ShowOutOfSight(w);   // About is owned by the main window, which must have been shown
            Assert.True(w.AStrip.Line.First.Focus());
            Click(w.AStrip.Line.First);
            Assert.NotNull(shown);
            Assert.True(shown.OpensWhatsNew);
            Assert.Empty(w.Notice());
            Looks.Settle(w);
            Assert.Same(w.AAbout, Looks.Focused(w));   // the note is gone: where What's new still is, not on Stop sharing
            Assert.Equal([V("0.9.2")], written);
        }
        finally
        {
            restore();
        }
    });

    /// <summary>
    /// A problem is read first and alone, and before the first answer nobody knows if there is one: on a window already on screen the note waits, is not
    /// taken as seen and is not said, and comes when sharing is known to have no problem.
    /// </summary>
    [Fact]
    public void TheNoteWaitsUntilSharingIsKnownToHaveNoProblem() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<UIElement> said = [];
        using IDisposable listening = LiveRegion.Watch(said);
        (PjWindow w, List<ReleaseVersion> written, Action restore) = Updated();
        try
        {
            void Waits(string when)
            {
                Looks.Settle(w);
                Assert.True(w.Notice().Length == 0, when);
                Assert.Empty(written);
                Assert.DoesNotContain(w.AStrip.Line.Text, said);
            }
            Looks.ShowOutOfSight(w);
            Waits("still checking");
            w.ApplyView(Design.MainMockState.WithoutReading(Design.MainMockState.ProgramBlocked.Name)!.Show(null, Now));
            Assert.True(w.ASecond.IsVisible);
            Waits("a problem");
            w.Apply(Sharing, Now);
            Assert.True(w.ShowsUpdated());
            Assert.Equal([V("0.9.2")], written);
            Assert.True(Sta.Until(() => said.Contains(w.AStrip.Line.Text)), "the note was not said when it came");
        }
        finally
        {
            restore();
        }
    });

    [Fact]
    public void AProblemWithTheKeyboardOnTheNoteKeepsTheKeyboardInTheWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (PjWindow w, _, Action restore) = Updated();
        try
        {
            w.Apply(Sharing, Now);
            Looks.ShowOutOfSight(w);
            Assert.True(w.AStrip.Line.First.Focus());
            w.ApplyView(Design.MainMockState.WithoutReading(Design.MainMockState.ProgramBlocked.Name)!.Show(null, Now));
            Assert.Empty(w.Notice());
            Assert.Same(w.AAction, Looks.Focused(w));

            w.Apply(Sharing, Now);   // the problem has gone: the note is back
            Assert.True(w.AStrip.Line.Second.Focus());
            w.AAction.IsEnabled = false;   // as while a press is being carried out
            Click(w.AStrip.Line.Second);
            Assert.Same(w.AHero.Statement, Looks.Focused(w));   // not nowhere
        }
        finally
        {
            restore();
        }
    });

    /// <summary>In a state with no button the note is there too, and the keyboard goes from it to the statement.</summary>
    [Fact]
    public void WhereThereIsNoButtonTheKeyboardGoesFromTheNoteToTheStatement() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Action<ReleaseVersion>? write = VersionSeen.TestWrite;
        VersionSeen.TestWrite = _ => { };
        PjWindow w = Design.RealMainPicturesTests.Built(Design.MainMockState.NeedsAdministrator, new ReleaseNews(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = V("0.9.2"), Added = SampleEntry });
        try
        {
            Looks.ShowOutOfSight(w);
            Assert.True(w.ShowsUpdated() && !w.AAction.IsVisible);
            Assert.True(w.AStrip.Line.Second.Focus());
            Click(w.AStrip.Line.Second);
            Assert.Empty(w.Notice());
            Assert.Same(w.AHero.Statement, Looks.Focused(w));
        }
        finally
        {
            w.Close();
            VersionSeen.TestWrite = write;
        }
    });

    // --- About ---

    [Fact]
    public void AboutListsWhatWasAddedThenLinksToEveryChange() => Sta.Run(() =>
    {
        List<string> opened = [];
        PjAbout w = new(start => { opened.Add(start.FileName); return null; }, Path.GetTempPath(), () => true);
        try
        {
            w.ShowChanges(SampleEntry);
            Assert.Equal(Visibility.Visible, w.ANews.Visibility);
            Assert.Equal("What's new", w.ANews.Content);
            Assert.Equal("What's new", AutomationProperties.GetName(w.ANews));
            Assert.False(w.ANews.IsChecked);   // closed: About's words on show stay few
            Assert.Equal(["It says what changed after an update.", "The VersionSeen value. See the decisions."], w.Changes);
            TextBlock line = w.ANewsLines.Children.OfType<TextBlock>().First();
            Assert.Same(w.FindResource("Brand.Style.Text.Secondary"), line.Style);
            Run[] runs = [.. line.Inlines.OfType<Run>()];
            Assert.Equal(["It says ", "what changed", " after an update."], runs.Select(r => r.Text));
            Assert.Equal([FontWeights.Normal, FontWeights.SemiBold, FontWeights.Normal], runs.Select(r => r.FontWeight));
            // beside "Is it safe for me?", above the legal lines
            ButtonRow row = (ButtonRow)w.ANews.Parent;
            Assert.Equal(new UIElement[] { w.ASafe, w.ANews }, row.Children.Cast<UIElement>());
            StackPanel body = (StackPanel)row.Parent;
            Assert.True(body.Children.IndexOf(row) < body.Children.IndexOf(w.ANewsPart));
            Assert.True(body.Children.IndexOf(w.ANewsPart) < body.Children.IndexOf(w.ALegal));

            Assert.Equal("All changes", w.AAllChanges.Content);
            Assert.Equal("Opens the list of every change, in every version, in your browser.", AutomationProperties.GetHelpText(w.AAllChanges));
            Click(w.AAllChanges);
            Assert.Equal(["https://github.com/sgc-labs/PuddleJumper/blob/main/CHANGELOG.md"], opened);

            w.ShowChanges(null);   // a build of its own, or a version that added nothing: not there
            Assert.Equal(Visibility.Collapsed, w.ANews.Visibility);
            Assert.Empty(w.Changes);
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void AboutShowsTheFirstFourLinesAndAllChangesHasTheRest() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        w.ShowChanges(WhatsNew.For("## [0.9.2] - 2027-01-10\n### Added\n- One.\n- Two.\n- Three.\n- Four.\n- Five.", V("0.9.2")));
        Assert.Equal(["One.", "Two.", "Three.", "Four."], w.Changes);
        Assert.Equal("All changes", w.AAllChanges.Content);
        w.Close();
    });

    [Fact]
    public void AboutHasWhatTheRunningVersionAdded() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        try
        {
            Assert.Equal(WhatsNew.Running is null ? Visibility.Collapsed : Visibility.Visible, w.ANews.Visibility);
            Assert.Equal(WhatsNew.Running?.Added.Take(PjAbout.MostNews).Select(WhatsNew.Spoken) ?? [], w.Changes);
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void OpenedFromTheNoteAboutShowsWhatChangedWithTheKeyboardOnIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(225);   // large text on a laptop's screen: the list is far below the top, so where it opens matters
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 1366, 720));
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true) { OpensWhatsNew = true };
        try
        {
            w.ShowChanges(SampleEntry);
            w.MaxHeight = 720;
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Assert.True(w.ANews.IsChecked);
            Assert.Same(w.ANews, Looks.Focused(w));
            Assert.True(w.AScroll.ScrollableHeight > 1, "nothing to scroll, so the test would not be about where it opens");
            Rect view = Looks.Viewport(w.AScroll), head = Looks.Placed(w.ANews, w.AScroll), lines = Looks.Placed(w.ANewsPart, w.AScroll);
            Assert.True(head.Top >= view.Top - 0.5 && lines.Top + 24 <= view.Bottom + 0.5, $"the heading {head}, the lines {lines}, in view {view}");
        }
        finally
        {
            w.Close();
        }
    });
}
