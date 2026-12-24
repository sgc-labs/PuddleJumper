// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The About window and the progress window the way a person gets them, not only as mock-ups: held to the design's word budget, to the mock-up's
/// own words, and drawn in the three colour sets. With <c>PJ_DESIGN_OUT</c> set the pictures are written as PNGs (the gallery's way), so what the real
/// windows look like can be put beside <c>docs\design\dialogs-*.png</c>.
/// </summary>
public sealed class RealAboutProgressTests
{
    private static void Settle(Window w)
    {
        Looks.ShowOutOfSight(w);
        w.UpdateLayout();
    }

    /// <summary>The window's contents laid out and counted (the words a person can read as it opens).</summary>
    private static int Shown(Window w)
    {
        Settle(w);
        return WordBudgetTests.Words((FrameworkElement)w.Content);
    }

    private static AboutWindow About() => new(_ => null, Path.GetTempPath(), () => true);

    // ---- About ----

    [Fact]
    public void AboutStaysInBudgetWithSmallPrintClosed() => Sta.Run(() =>
    {
        AboutWindow w = About();
        w.ShowChanges(WhatsNewTests.SampleEntry);   // a version that only fixes things has none, and two words fewer
        int shown = Shown(w);
        Assert.True(shown <= 45, $"{shown} words on show in the real About window, budget 45");   // "Report a problem" is 3 of them (#308), the closed "What's new" is 2 of them (#266)
        Assert.True(shown >= 44, $"{shown} words is more than one under the budget of 45: set the budget to the true number");
        Assert.False(w.ANews.IsExpanded || w.ANewsLines.IsVisible);           // there, and closed too
        Assert.False(w.ASmallPrint.IsExpanded);                               // closed until a person opens it
        Assert.False(w.ALegal.IsVisible || w.ASnowflake.IsVisible || w.ANotAffiliated.IsVisible);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        int all = WordBudgetTests.Words((FrameworkElement)w.Content);
        Assert.InRange(all - shown, 50, 170);                                  // the small print is all still there (with what Snowflake is), and not an essay
        Assert.True(w.ALegal.IsVisible && w.ASnowflake.IsVisible && w.ANotAffiliated.IsVisible);
        w.Close();
    });

    [Fact]
    public void RealAboutTextButtonsAndSmallPrintMatchTheMockUp() => Sta.Run(() =>
    {
        AboutWindow w = About();
        AboutMock mock = new();
        Assert.Equal(mock.AWhat.Text, w.AWhat.Text);
        foreach ((Button real, Button drawn) in new[] { (w.ALicence, mock.ALicence), (w.ASource, mock.ASource), (w.ANotices, mock.ANotices), (w.AReport, mock.AReport), (w.AReportProblem, mock.AReportProblem), (w.ACheckNew, mock.ACheckNew), (w.AClose, mock.AClose) })
        {
            Assert.Equal(drawn.Content, real.Content);
            Assert.Equal(System.Windows.Automation.AutomationProperties.GetName(drawn), System.Windows.Automation.AutomationProperties.GetName(real));
            Assert.Equal(System.Windows.Automation.AutomationProperties.GetHelpText(drawn), System.Windows.Automation.AutomationProperties.GetHelpText(real));
        }
        Assert.Equal(mock.ASmallPrint.Header, w.ASmallPrint.Header);
        Assert.Equal("Licence and legal", w.ASmallPrint.Header);
        // the three paragraphs of the mock-up's small print, word for word, in the real window's
        string[] drawnPrint = [.. ((StackPanel)mock.ASmallPrint.Content).Children.OfType<TextBlock>().Select(t => t.Text)];
        string[] realPrint = [w.ALegal.Text, w.ASnowflake.Text, w.ANotAffiliated.Text];
        Assert.Equal(AboutWindow.LegalText, drawnPrint[0]);
        Assert.Equal(AboutWindow.SnowflakeText, drawnPrint[1]);
        Assert.Equal(drawnPrint, realPrint);
        // and the answers behind "Is it safe for me?", with the legal FAQ's button in the same place
        Assert.Equal(mock.ASafe.Header, w.ASafe.Header);
        Assert.Equal(SafetyAnswers.Header, w.ASafe.Header);
        Assert.Equal(w.Answers, mock.AAnswers.Children.OfType<TextBlock>().Select(t => t.Text).Chunk(2).Select(pair => string.Join(' ', pair)));
        Assert.Equal(mock.AAnswers.Children.IndexOf(mock.ALegalFaq), w.AAnswers.Children.IndexOf(w.ALegalFaq));
        Assert.Equal(mock.ALegalFaq.Content, w.ALegalFaq.Content);
        Assert.Equal(System.Windows.Automation.AutomationProperties.GetHelpText(mock.ALegalFaq), System.Windows.Automation.AutomationProperties.GetHelpText(w.ALegalFaq));
        w.Close();
    });

    [Fact]
    public void TheSentenceOnShowIsTheDesignsAndItIsNotTheLongerAccountTheSetupNoticeKeeps() => Sta.Run(() =>
    {
        AboutWindow w = About();
        Assert.Equal(AboutWindow.Sentence, w.AWhat.Text.Replace('\u00A0', ' '));
        Assert.EndsWith(" censored connect\u00A0through\u00A0this\u00A0PC.", w.AWhat.Text, StringComparison.Ordinal);   // two lines of about the same length, not one word on the second
        Assert.Equal("Lets people whose internet is censored connect through this PC.", System.Windows.Automation.AutomationProperties.GetName(w.AWhat));   // heard with plain spaces
        Assert.True(AboutWindow.Sentence.Split(' ').Length <= 14);
        Assert.DoesNotContain("proxy", w.AWhat.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stargate", w.AWhat.Text, StringComparison.OrdinalIgnoreCase);
        w.Close();
    });

    // ---- Progress ----

    /// <summary>The window still waiting for Windows' answer after the wait has gone on long enough: the line under it says where Windows' question is.</summary>
    private static ProgressWindow WaitedLong()
    {
        ProgressWindow w = new("Puddle Jumper") { Clock = new AtOnce() };
        Looks.ShowOutOfSight(w);   // shown: the wait starts, and this clock ends it at once
        Looks.Settle(w);           // the hint goes on show on the window's own thread
        Assert.Equal(Visibility.Visible, w.AHint.Visibility);
        return w;
    }

    /// <summary>A clock whose every wait is already over, so a picture shows what a long wait shows without waiting.</summary>
    private sealed class AtOnce : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            callback(state);
            return new Spent();
        }

        private sealed class Spent : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static ProgressWindow Working() => Working(RefusalFixes.Saved);

    /// <summary>The window part way through a job, which ends with that job's <paramref name="headlines"/> (a save of the speed limit, unless a test names another).</summary>
    private static ProgressWindow Working(ProgressHeadlines headlines)
    {
        ProgressWindow w = new("Puddle Jumper") { Headlines = headlines };
        w.Step(new ElevatedProgress(3, 6, "Setting the speed limit"));
        return w;
    }

    private static ProgressWindow Done() => Done(RefusalFixes.Saved);

    private static ProgressWindow Done(ProgressHeadlines headlines)
    {
        ProgressWindow w = Working(headlines);
        w.End(new ElevatedResult(true, null, Undone: false));
        return w;
    }

    private static ProgressWindow Failed(ElevatedFix? fix = null, ProgressHeadlines? headlines = null)
    {
        ProgressWindow w = Working(headlines ?? RefusalFixes.Saved);
        if (fix is null) { w.End(new ElevatedResult(false, ElevatedRunner.PutBack, Undone: true)); }
        else
        {
            // a fix goes only with the refusal it fixes (ElevatedLauncher.RunAsync): the download page with a program that is not as it was built, which only installing again mends
            w.End(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.ProgramNotAsBuilt), Undone: true, ElevatedWhy.ProgramNotAsBuilt), fix, _ => { });
        }
        return w;
    }

    [Fact]
    public void ProgressStaysInBudgetInEveryStage() => Sta.Run(() =>
    {
        List<(string, Func<ProgressWindow>, int)> stages = [("working", Working, 8)];
        foreach (ProgressHeadlines job in RefusalFixes.AllHeadlines)   // every job's own words: the longest is the one held to the budget
        {
            stages.Add(("done: " + job.Done, () => Done(job), DoneBudget));
            stages.Add(("failed: " + job.Failed, () => Failed(headlines: job), FailedBudget));
        }
        foreach ((string stage, Func<ProgressWindow> make, int budget) in stages)
        {
            ProgressWindow w = make();
            int words = Shown(w);
            Assert.True(words <= budget, $"{stage}: {words} words in the real window, budget {budget}");
            Assert.True(words >= 1, stage);
            w.Close();
        }
    });

    /// <summary>
    /// The words a failed run may show (design, section 10): the job's headline (at most 7), a line of at most <see cref="ElevatedProgressModel.MostWordsOnShow"/> (13, or 15 for a line that asks for the SGC Labs folder to be checked),
    /// Learn more (2), Close and a fix of up to four words, where the reason comes with one. Raised from 20 on purpose
    /// when the line on show was given the next step, and from 24 when the headline was made to name the job.
    /// </summary>
    private const int FailedBudget = 27;

    /// <summary>
    /// The words a finished run may show (design, section 10): the job's headline, at most six words ("The list of countries is updated"), and Close.
    /// Raised from 4 on purpose when the headline was made to name the job instead of the plain "Done".
    /// </summary>
    private const int DoneBudget = 7;

    /// <summary>Every sentence the app can give a person as the reason a run did not finish: the helper's refusals, what the runner says of a run that went wrong, what the launcher says when it could not even start, and what the progress flow says of a run that threw.</summary>
    private static List<string> EveryReason()
    {
        List<string> all = [.. ElevatedReasons.All.Where(w => !w.ToString().StartsWith("Relay", StringComparison.Ordinal)).Select(ElevatedReasons.Say), ElevatedFlow.DidNotFinish];   // the ones about a Tor relay are another app's
        foreach (Type holder in (Type[])[typeof(ElevatedRunner), typeof(ElevatedLauncher)])
        {
            all.AddRange(holder.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!));
        }
        return all;
    }

    /// <summary>Every step sentence the helper announces (the list the support log keeps whole, so a new step cannot be left out of it), and the one before the first.</summary>
    private static List<string> EveryStep()
    {
        System.Reflection.PropertyInfo known = typeof(SupportVocabulary).GetProperty("KnownStepSentences", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        string[] relays = [.. Enum.GetValues<SupportStep>().Where(s => s.ToString().Contains("Relay", StringComparison.Ordinal)).Select(SupportVocabulary.SentenceOf)];   // a Tor relay's are another app's: no plan here has them
        return [.. ((IEnumerable<string>)known.GetValue(null)!).Except(relays), "Waiting for Windows' approval"];
    }

    /// <summary>Whether a run that ends with this reason has put everything back (false: it may be part done).</summary>
    private static bool AllPutBack(string reason) =>
        reason != ElevatedRunner.NotAllPutBack && reason != ElevatedRunner.StoppedNotAllPutBack && reason != ElevatedRunner.CouldNotFinish && reason != ElevatedLauncher.LostTouch && reason != ElevatedFlow.DidNotFinish;

    /// <summary>The refusal on the list a sentence is, as the helper's result carries it (None for the runner's, the launcher's and the flow's own).</summary>
    private static ElevatedWhy WhyOf(string reason) => ElevatedReasons.All.FirstOrDefault(w => ElevatedReasons.Say(w) == reason);

    /// <summary>The words that tell a person what to do.</summary>
    private static readonly string[] NextSteps = ["try again", "press ", "install", "open ", "ask ", "sign in", "stop sharing if", "remove sharing", "check ", "wait", "look at"];

    private static bool SaysWhatToDo(string text) => NextSteps.Any(s => text.Replace('\u00A0', ' ').Contains(s, StringComparison.OrdinalIgnoreCase));   // "try again." keeps a no-break space (sgc-shared#202)

    [Fact]
    public void EveryFailureReasonFitsOrIsBehindLearnMore() => Sta.Run(() =>
    {
        List<string> reasons = EveryReason();
        Assert.True(reasons.Count >= 25, $"{reasons.Count} reasons: the list is not the list it was meant to be");
        int behind = 0;
        ElevatedFix?[] fixes = [null, new(ElevatedFixKind.OpenInstalledCopy, "C:\\x\\y.exe"), new(ElevatedFixKind.GetInstaller, "https://example.test/"), ElevatedFix.FirewallSettings];
        foreach (string reason in reasons)
        {
            foreach (ElevatedFix? fix in fixes)
            {
                if (fix is not null && reason == ElevatedLauncher.NotTheHelper) { continue; }   // the launcher gives it with no button (a fix goes only with a folder that is not safe or a refusal on the list)
                ProgressWindow w = new("Puddle Jumper");
                w.Step(new ElevatedProgress(2, 4, "Setting the speed limit"));
                w.End(new ElevatedResult(false, reason, AllPutBack(reason), WhyOf(reason)), fix, fix is null ? null : _ => { });
                int words = Shown(w);
                Assert.True(words <= FailedBudget, $"{words} words on show for: {reason}");
                Assert.False(w.AMore.IsExpanded);                                              // closed until a person opens it
                // nothing is lost: the whole reason is on show or behind Learn more, and what is on show is the truth about the PC and what to do next
                if (w.AMore.IsVisible)
                {
                    Assert.Equal(reason, w.AWhy.Text);
                    Assert.False(w.AWhy.IsVisible);
                    // the line on show is the statement's own line, and a screen reader hears the whole reason
                    string line = w.AHero.Line;
                    Assert.False(w.ASay.IsVisible);
                    Assert.Equal(reason, w.AHero.SpokenLine);
                    if (reason == ElevatedLauncher.NotTheHelper) { Assert.Equal(ElevatedProgressModel.NotTheHelperLine, line); }   // another program answered: the cause stays on show, never the calm line
                    else if (WhyOf(reason) != ElevatedWhy.None) { Assert.Equal(ElevatedReasons.OnShow(WhyOf(reason)), line); }   // a refusal on the list always has its own line, however short its reason
                    else { Assert.StartsWith(AllPutBack(reason) ? ElevatedProgressModel.NothingChangedLine : ElevatedProgressModel.PartDoneLine, line, StringComparison.Ordinal); }
                    // the three lines that ask for the SGC Labs folder to be checked may use two more words (ElevatedReasons.MostWordsAskingForTheFolder)
                    int most = ElevatedReasons.AsksForTheFolder(WhyOf(reason)) ? ElevatedReasons.MostWordsAskingForTheFolder : ElevatedProgressModel.MostWordsOnShow;
                    Assert.True(ElevatedProgressModel.Words(line) <= most, line);
                    if (SaysWhatToDo(reason) && WhyOf(reason) is not (ElevatedWhy.NameInUse or ElevatedWhy.OtherProxy)) { Assert.True(SaysWhatToDo(line), $"the line on show, \"{line}\", does not say what to do, which \"{reason}\" does"); }
                    Assert.True(WhyOf(reason) == ElevatedWhy.None ? ElevatedProgressModel.Words(reason) > ElevatedProgressModel.MostWordsOnShow : ElevatedReasons.SaysMoreThanItsLine(WhyOf(reason)), reason);   // never a Learn more that repeats the line
                    w.AMore.IsExpanded = true;
                    w.UpdateLayout();
                    Assert.True(w.AWhy.IsVisible);
                    if (fix is null) { behind++; }
                }
                else
                {
                    ElevatedWhy why = WhyOf(reason);
                    Assert.False(ElevatedReasons.SaysMoreThanItsLine(why) && why != ElevatedWhy.None, reason);
                    Assert.Equal(why == ElevatedWhy.None ? reason : ElevatedReasons.OnShow(why), w.AHero.Line);
                    Assert.False(w.ASay.IsVisible);
                    Assert.True(ElevatedProgressModel.Words(w.AHero.Line) <= ElevatedProgressModel.MostWordsOnShow);
                }
                w.Close();
            }
        }
        Assert.True(behind >= 10, $"{behind} reasons are behind Learn more: the long ones are really being tested");
    });

    [Fact]
    public void EveryRealStepFitsTheWorkingBudget() => Sta.Run(() =>
    {
        List<string> steps = EveryStep();
        Assert.True(steps.Count >= 25, $"{steps.Count} steps: the list is not the list it was meant to be");
        foreach (string step in steps)
        {
            ProgressWindow w = new("Puddle Jumper");
            w.Step(new ElevatedProgress(2, 4, step));
            int words = Shown(w);
            Assert.True(words <= 8, $"{words} words on show for the step: {step}");
            Assert.Equal(ProgressLine.Ongoing(step), w.ASay.Text);   // the family's progress line ends in an ellipsis
            Assert.False(w.AMore.IsVisible);
            w.Close();
        }
    });

    [Fact]
    public void RealProgressMatchesTheMockUpInEveryStage() => Sta.Run(() =>
    {
        foreach ((ProgressStage stage, Func<ProgressWindow> make) in new (ProgressStage, Func<ProgressWindow>)[] { (ProgressStage.Working, Working), (ProgressStage.Done, Done), (ProgressStage.Failed, () => Failed()) })
        {
            ProgressWindow w = make();
            ProgressMock mock = new(stage);
            Settle(w);
            Assert.Equal(mock.AHero.Visibility, w.AHero.Visibility);
            Assert.Equal(mock.AHero.Headline, w.AHero.Headline);
            Assert.Equal(mock.AHero.Level, w.AHero.Level);
            Assert.Equal(mock.AButtons.Visibility, w.AFooter.Visibility);
            Assert.Equal(mock.ABar.Visibility, w.ABar.Visibility);
            Assert.Equal(mock.ASay.Visibility, w.ASay.Visibility);
            Assert.Equal(mock.AHero.Line, w.AHero.Line);
            if (stage != ProgressStage.Done) { Assert.Equal(mock.ASay.Text, w.ASay.Text); }
            w.Close();
        }
    });

    // ---- the pictures ----

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>
    /// The window as it is drawn for a person, in one set and at one scale (the real theme of high contrast cannot be switched on from a test, so its colours are stood in):
    /// held to the height of a 1366x768 laptop screen with every scroll area at its top, or (<paramref name="whole"/>) as tall as it wants to be, to compare sizes.
    /// </summary>
    private static BitmapSource Shot(BrandMode mode, Func<Window> make, Action<Window>? then = null, double scale = 1, bool whole = false) => Take(mode, make, then, scale, whole, bottom: false)!;

    /// <summary>The same window held to a laptop screen and scrolled to its end; null when nothing in it scrolls.</summary>
    private static BitmapSource? ShotBottom(BrandMode mode, Func<Window> make, Action<Window>? then = null, double scale = 1) => Take(mode, make, then, scale, whole: false, bottom: true);

    private static BitmapSource? Take(BrandMode mode, Func<Window> make, Action<Window>? then, double scale, bool whole, bool bottom)
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        Window w = make();
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        then?.Invoke(w);
        Settle(w);
        PictureChecks.AssertOneMainButton(w, $"{w.GetType().Name} {mode}");
        BitmapSource? picture = w is AboutWindow   // it has the family's own title bar, which is part of the window: the whole of it is drawn
            ? whole ? Looks.Picture(w, scale, Scenes.Backdrop(mode)) : Scenes.LaptopPicture(w, scale, Scenes.Backdrop(mode), bottom)
            : whole ? Scenes.ShotOf(w, scale) : Scenes.LaptopShot(w, scale, bottom);
        w.Close();
        return picture;
    }

    /// <summary>About's own picture as a cell of a sheet, with no frame drawn round it.</summary>
    private static Border AboutCell(BitmapSource shot) => new()
    {
        Child = new Image { Source = shot, Stretch = Stretch.None, SnapsToDevicePixels = true },
        Margin = new Thickness(0, 0, 28, 28),
        VerticalAlignment = VerticalAlignment.Top,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealAboutWindowDrawsClosedAndOpen(BrandMode mode) => Sta.Run(() =>
    {
        Assert.True(Shot(mode, About, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true, whole: true).PixelHeight > Shot(mode, About, whole: true).PixelHeight, "opening the small print makes room for it");
        Assert.True(Shot(mode, About, w => ((AboutWindow)w).ASafe.IsExpanded = true, whole: true).PixelHeight > Shot(mode, About, whole: true).PixelHeight, "opening the answers makes room for them");
        Scenes.Sheet(mode, "real-about", s =>
        [
            AboutCell(Shot(mode, About, scale: s)),
            AboutCell(Shot(mode, About, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true, s)),
            AboutCell(Shot(mode, About, w => ((AboutWindow)w).ASafe.IsExpanded = true, s)),   // the answers, #89
        ]);
        // the same windows scrolled to their end: what a laptop screen hides below the fold
        Scenes.Sheet(mode, "real-about-bottom", s => AboutBottoms(mode, s));
    });

    /// <summary>About, closed, with its small print open and with its answers open, at the biggest text size (225%): the window with the most words to read.</summary>
    [Fact]
    public void TheRealAboutWindowDrawsAtTheBiggestText() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        Scenes.Sheet(BrandMode.Light, "real-about-225", s =>
        [
            AboutCell(Shot(BrandMode.Light, About, scale: s)),
            AboutCell(Shot(BrandMode.Light, About, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true, s)),
            AboutCell(Shot(BrandMode.Light, About, w => ((AboutWindow)w).ASafe.IsExpanded = true, s)),
        ], width: 3600);
        Scenes.Sheet(BrandMode.Light, "real-about-225-bottom", s => AboutBottoms(BrandMode.Light, s), width: 3600);
    });

    /// <summary>The About window closed, with the small print open and with the answers open, each scrolled to its end: the cells that scroll at this scale.</summary>
    private static IEnumerable<Border> AboutBottoms(BrandMode mode, double scale)
    {
        Action<Window>?[] opens = [null, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true, w => ((AboutWindow)w).ASafe.IsExpanded = true];
        foreach (Action<Window>? open in opens)
        {
            if (ShotBottom(mode, About, open, scale) is { } shot) { yield return AboutCell(shot); }
        }
    }

    /// <summary>What a press in About came to: a log file saved, a page that did not open, and at large text the second.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutAfterAPressIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        static AboutWindow NoBrowser() => new(_ => throw new System.ComponentModel.Win32Exception(1155), Path.GetTempPath(), () => true);
        static void Press(Window w) => ((AboutWindow)w).OnReportProblem(w, new RoutedEventArgs());
        Scenes.Sheet(mode, "real-about-after", s =>
        [
            AboutCell(Shot(mode, NoBrowser, Press, s)),
            AboutCell(Shot(mode, About, w => ((AboutWindow)w).ShowReportState(SupportReportFile.Saved), s)),
        ]);
        using IDisposable size = TextScale.Force(225);
        Scenes.Sheet(mode, "real-about-after-225", s => [AboutCell(ShotBottom(mode, NoBrowser, Press, s)!)]);
    });

    /// <summary>
    /// The kept pictures <c>docs\design\dialogs-*.png</c>: the same six cells in the same order as the gallery's mock-up sheet, but each is the
    /// real window, with made-up data only. Set <c>PJ_DESIGN_OUT</c> to write them.
    /// </summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealDialogsSheetDrawsEveryOtherWindow(BrandMode mode) => Sta.Run(() =>
    {
        Scenes.Sheet(mode, "dialogs", s =>
        [
            AboutCell(Shot(mode, About, scale: s)),
            Scenes.Cell(mode, "Puddle Jumper", Shot(mode, () => new ConfirmWindow(PuddleJumper.App.MainWindow.AppName, ConfirmWords.RemoveApp()), scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper", Shot(mode, Working, scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper: Settings are saved", Shot(mode, Done, scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper: Settings were not saved", Shot(mode, () => Failed(), scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            AboutCell(Shot(mode, About, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true, s)),
        ]);
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void RealProgressSheetShowsWorkingDoneFailedAndFix(BrandMode mode) => Sta.Run(() =>
    {
        ElevatedFix fix = RefusalFixes.InstallAgain;
        Scenes.Sheet(mode, "real-progress", s =>
        [
            Scenes.Cell(mode, "Puddle Jumper", Shot(mode, WaitedLong, scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper", Shot(mode, Working, scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper: Settings are saved", Shot(mode, Done, scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper: Settings were not saved", Shot(mode, () => Failed(), scale: s), hideTitle: false, resize: ResizeMode.NoResize),
            Scenes.Cell(mode, "Puddle Jumper: Settings were not saved", Shot(mode, () => Failed(fix), scale: s), hideTitle: false, resize: ResizeMode.NoResize),
        ]);
    });

    private static ProgressWindow FirewallStopped()
    {
        ProgressWindow w = Working(RefusalFixes.StartSharing);
        w.End(new ElevatedResult(false, ElevatedReasons.Say(ElevatedWhy.FirewallServiceStopped), Undone: true, ElevatedWhy.FirewallServiceStopped));
        return w;
    }

    /// <summary>Start sharing refused because Windows Firewall is not running: closed, and with Learn more open.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void AFirewallThatIsNotRunningIsDrawn(BrandMode mode) => Sta.Run(() => Scenes.Sheet(mode, "real-progress-firewall", s => FirewallCells(mode, s)));

    /// <summary>The same at the biggest text size.</summary>
    [Fact]
    public void AFirewallThatIsNotRunningIsDrawnAtTheBiggestText() => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(225);
        Scenes.Sheet(BrandMode.Light, "real-progress-firewall-225", s => FirewallCells(BrandMode.Light, s), width: 3600);
    });

    private static Border[] FirewallCells(BrandMode mode, double scale) =>
    [
        Scenes.Cell(mode, "Puddle Jumper: Sharing did not start", Shot(mode, FirewallStopped, scale: scale), hideTitle: false, resize: ResizeMode.NoResize),
        Scenes.Cell(mode, "Puddle Jumper: Sharing did not start", Shot(mode, FirewallStopped, w => ((ProgressWindow)w).AMore.IsExpanded = true, scale), hideTitle: false, resize: ResizeMode.NoResize),
    ];
}
