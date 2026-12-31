// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using Sgc.Setup;
using Sgc.TestSupport;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Puddle Jumper's setup window: its words are the app's where the app says the same thing, keep to the budgets of docs\design\puddle-jumper-design.md
/// ("Setup window"), use none of the words the family's voice forbids, and every source file compiled into the setup program carries the GPLv3 section 7 permission
/// its link to WiX's MS-RL library needs.
/// </summary>
[Collection("TextScale")]
public sealed partial class PjSetupWordingTests
{
    private static SetupWords W => PjSetup.SetupWording.Words;

    /// <summary>Every set of words the setup can show: sharing as it started, and as a page opens.</summary>
    private static IEnumerable<SetupWords> EveryWords() =>
        from before in Enum.GetValues<PjSetup.SharingOnThisPc>() from now in Enum.GetValues<PjSetup.SharingOnThisPc>()
        from left in new[] { null, OneLeft, BothLeft } select PjSetup.SetupWording.WordsFor(before, now, left);

    private const string LeftFolder = @"C:\ProgramData\SGC Labs\Snowflake", LeftKept = LeftFolder + ".kept";
    private static readonly string[] OneLeft = [LeftFolder], BothLeft = [LeftFolder, LeftKept];

    private static IEnumerable<SetupPage> PagesOf(SetupWords w) =>
        new[] { w.Checking, w.Install, w.Update, w.Repair, w.Remove, w.Cancelled, w.RemoveCancelled, w.NewerInstalled, w.WindowsUpdates, w.WindowsTooOld, w.RestartFirst, w.WindowFailed, w.FrameworkNeeded }
            .Concat(w.Working.Values).Concat(w.Done.Values).Concat(w.Failed.Values).Concat(w.CancelledMidJob.Values).Concat(w.FailedMidJob.Values).Concat(w.Blocked.Values).Concat(w.Busy.Values).Concat(w.RestartNeeded.Values).Concat(w.FilesLost.Values);

    /// <summary>Every screen the window can show, with its budget of words on show as it opens (the band's name and the buttons included).</summary>
    public static TheoryData<SetupStep, SetupJob, SetupRefusal, int> Screens() => new()
    {
        { SetupStep.Checking, SetupJob.Install, SetupRefusal.None, 6 },
        { SetupStep.Ready, SetupJob.Install, SetupRefusal.None, 28 },
        { SetupStep.Ready, SetupJob.Update, SetupRefusal.None, 15 },
        { SetupStep.Ready, SetupJob.Repair, SetupRefusal.None, 19 },
        { SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, 25 },
        { SetupStep.Working, SetupJob.Install, SetupRefusal.None, 12 },   // the line says sharing is got ready too (+2, #278)
        { SetupStep.Working, SetupJob.Update, SetupRefusal.None, 14 },   // the line says how long it can take
        { SetupStep.Working, SetupJob.Repair, SetupRefusal.None, 11 },
        { SetupStep.Working, SetupJob.Remove, SetupRefusal.None, 14 },
        { SetupStep.Done, SetupJob.Install, SetupRefusal.None, 20 },
        { SetupStep.Done, SetupJob.Update, SetupRefusal.None, 22 },
        { SetupStep.Done, SetupJob.Repair, SetupRefusal.None, 20 },
        { SetupStep.Done, SetupJob.Remove, SetupRefusal.None, 14 },
        { SetupStep.Failed, SetupJob.Install, SetupRefusal.None, 26 },   // the reason line says the job was stopped before it finished (+3, #279)
        { SetupStep.Failed, SetupJob.Update, SetupRefusal.None, 27 },
        { SetupStep.Failed, SetupJob.Repair, SetupRefusal.None, 24 },
        { SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, 30 },   // says that settings and totals may be deleted (+5, #278)
        { SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, 8 },
        { SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, 8 },   // before its package began: nothing was changed
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled, 12 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, 19 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.RestartFirst, 12 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsTooOld, 22 },   // names the oldest Windows 10 it runs on (version 1607): an older Windows 10 is Windows 10
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryScreenKeepsToItsBudgetOfWordsOnShow(SetupStep step, SetupJob job, SetupRefusal refusal, int budget) => Sta.Run(() =>
    {
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Offer([true, true]);   // the "Options" link, on show wherever the window offers it, closed
            w.Present(SetupScreens.For(step, job, refusal, W, 1603));
            if (step == SetupStep.Working) { w.Progress(40); w.Step(W.Working[job].Line); }
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            int shown = Design.WordBudgetTests.Words((FrameworkElement)w.Content);
            Assert.True(shown <= budget, $"{step} {job} {refusal}: {shown} words on show, budget {budget}");
        }
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>The pages for an update or a repair stopped once Windows began (sgc-shared#72), with the program there to open: each keeps to its budget of words on show.</summary>
    public static TheoryData<SetupStep, SetupJob, int> MidJobScreens() => new()
    {
        { SetupStep.Cancelled, SetupJob.Update, 18 },
        { SetupStep.Cancelled, SetupJob.Repair, 18 },
        { SetupStep.Failed, SetupJob.Update, 28 },   // the reason line says the job was stopped before it finished (+3, #279)
        { SetupStep.Failed, SetupJob.Repair, 28 },
        { SetupStep.Cancelled, SetupJob.Remove, 20 },   // says that settings and totals may be deleted (+1, and +5 below, #278)
        { SetupStep.Failed, SetupJob.Remove, 33 },
    };

    [Theory]
    [MemberData(nameof(MidJobScreens))]
    public void AStoppedUpdateOrRepairKeepsToItsWordBudget(SetupStep step, SetupJob job, int budget) => Sta.Run(() =>
    {
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Present(SetupScreens.For(step, job, SetupRefusal.None, W, 1603, begun: true, programThere: true));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            int shown = Design.WordBudgetTests.Words((FrameworkElement)w.Content);
            Assert.True(shown <= budget, $"{step} {job}: {shown} words on show, budget {budget}");
        }
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>
    /// An update says what it does to sharing: a moment's stop for anyone using it, set up again where it was removed, and every account may start and stop it.
    /// The last page never says that nothing about sharing changed.
    /// </summary>
    [Fact]
    public void AnUpdateSaysWhatItDoesToSharing()
    {
        Assert.Equal(
            [
                "If sharing is on, it stops for a moment. Its settings and totals are kept.",
                "If sharing was removed, it is set up again and left stopped.",
                "Every account on this PC can start and stop sharing.",
            ], W.Update.LearnMore);
        Assert.Contains(W.Update.LearnMore[2], W.Install.LearnMore);   // said the same way
        Assert.Equal("Sharing is on only if it was before.", W.Done[SetupJob.Update].Line);
    }

    /// <summary>The mid-job pages say what is true: the app may have been closed, Windows put things back, and Open is the way on; neither says nothing was changed.</summary>
    [Fact]
    public void AStoppedUpdateOrRepairNeverSaysNothingChanged()
    {
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            foreach (SetupPage p in new[] { W.CancelledMidJob[job], W.FailedMidJob[job] })
            {
                Assert.Equal("Puddle Jumper may have been closed.", p.Line);
                Assert.Equal("Open Puddle Jumper", p.Primary);
                Assert.DoesNotContain("Nothing", p.Headline + p.Line, StringComparison.Ordinal);
                Assert.Contains("Windows put back what was there before.", p.LearnMore);
            }
        }
        Assert.Equal("The update was stopped", W.CancelledMidJob[SetupJob.Update].Headline);
        Assert.Equal("The repair was stopped", W.CancelledMidJob[SetupJob.Repair].Headline);
        Assert.Equal("Puddle Jumper was not updated", W.FailedMidJob[SetupJob.Update].Headline);
        Assert.Equal("Puddle Jumper was not repaired", W.FailedMidJob[SetupJob.Repair].Headline);
    }

    [Fact]
    public void WindowsBusyWithAnotherInstallationSaysToLetItFinish()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair })
        {
            SetupPage page = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, SetupFlow.InstallerBusy).Page;
            Assert.Equal((W.Failed[job].Headline, "Let the other installation finish, then try again."), (page.Headline, page.Line));
            Assert.Equal(["Windows is busy with another installation (error 1618)."], page.Facts);
        }
    }

    /// <summary>
    /// Every account signed in at the PC may start and stop sharing, so the install's page says the same to each: nothing is shared until someone presses Start sharing,
    /// said only where nothing is shared now, and opening Puddle Jumper is the way to it. No page sends anyone to an administrator for it.
    /// </summary>
    [Fact]
    public void TheInstallSaysTheSameToEveryAccount()
    {
        foreach (PjSetup.SharingOnThisPc sharing in Enum.GetValues<PjSetup.SharingOnThisPc>())
        {
            SetupPage install = PjSetup.SetupWording.WordsFor(sharing, sharing).Install;
            bool nothingShared = sharing is PjSetup.SharingOnThisPc.None or PjSetup.SharingOnThisPc.Stopped;
            Assert.Equal(nothingShared ? W.Install.LearnMore : W.Install.LearnMore.Skip(1), install.LearnMore);
            Assert.Equal(W.Install with { LearnMore = install.LearnMore }, install);
        }
        Assert.Equal("Open it to start sharing.", W.Done[SetupJob.Install].Line);
        Assert.Equal(PjSetup.SetupWording.NothingYet, W.Install.LearnMore[0]);
        Assert.Contains("Every account on this PC can start and stop sharing.", W.Install.LearnMore[1], StringComparison.Ordinal);
        Assert.Contains("SetupWording.FactsFor(SharingService.Read(), SharingService.Read, SharingLeftovers.Read)", File.ReadAllText(Repo.File("src/PuddleJumper.Setup/Program.cs")), StringComparison.Ordinal);
        Assert.Contains("AccountCanApprove = WindowsElevation.CanApproveItself() || WindowsElevation.AdministratorProtectionOn()",
            File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs")), StringComparison.Ordinal);   // the app still asks, for what only an administrator can approve
    }

    /// <summary>While it works, the line covers the last step too: getting sharing ready, or bringing it up to date, is part of the job and not a second one.</summary>
    [Fact]
    public void TheWorkingLinesCoverSharingToo()
    {
        Assert.Equal("Copying files and getting sharing ready", W.Working[SetupJob.Install].Line);
        Assert.Equal("Updating sharing. This can take a few minutes", W.Working[SetupJob.Update].Line);
        Assert.Equal("Removing sharing. This can take a few minutes", W.Working[SetupJob.Remove].Line);
        Assert.Equal("Putting back Puddle Jumper's files", W.Working[SetupJob.Repair].Line);   // a repair leaves sharing alone (installer\Package.wxs)
    }

    /// <summary>
    /// The two messages Windows' own box shows before the window can (the window failed; .NET Framework 4.8 is missing) keep to a budget of words, headline and
    /// line together, the buttons being Windows'. Where 4.8 is missing the line asks the one question the message's Yes and No answer.
    /// </summary>
    [Fact]
    public void TheMessagesWindowsShowsForTheSetupKeepToTheirBudget()
    {
        foreach ((SetupPage page, int budget) in new[] { (W.WindowFailed, 11), (W.FrameworkNeeded, 18) })
        {
            int words = (page.Headline + " " + page.Line).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.True(words <= budget, $"\"{page.Headline}\": {words} words, budget {budget}");
            Assert.Empty(page.Facts);
            Assert.Empty(page.LearnMore);
            Assert.Equal(string.Empty, page.Primary);
        }
        Assert.EndsWith("?", W.FrameworkNeeded.Line, StringComparison.Ordinal);
        Assert.Contains(".NET Framework 4.8", W.FrameworkNeeded.Headline, StringComparison.Ordinal);
        // only the setup window runs on 4.8; the app carries its own .NET, so the message says whose need it is, as WindowFailed does
        Assert.StartsWith("Puddle Jumper's setup ", W.FrameworkNeeded.Headline, StringComparison.Ordinal);
    }

    /// <summary>
    /// What a first install offers under "Options": the app's own two choices, under the names Settings gives them or says they do, and the desktop shortcut
    /// the MSI makes. Each choice names the value the app reads in the person's part of the registry and the arguments the app takes when the setup starts it as them.
    /// </summary>
    [Fact]
    public void TheOptionsAreTheAppsOwnChoicesAndTheMsisShortcut()
    {
        SetupOptions options = PjSetup.SetupWording.Facts.Options!;
        Assert.Equal("Options", options.Button);
        string settings = File.ReadAllText(Repo.File("src/PuddleJumper.App/SettingsWindow.xaml"));
        Assert.Equal(2, options.Choices.Count);
        SetupChoice versions = options.Choices[0], signIn = options.Choices[1];

        Assert.Equal("Let Puddle Jumper check for new versions", versions.Label);   // who
        Assert.StartsWith("Once installed.", versions.Line, StringComparison.Ordinal);   // when: setup itself asks nobody
        Assert.Equal(ReleaseChoice.KeyPath, versions.Key);
        Assert.Equal(ReleaseChoice.ValueName, versions.Value);
        Assert.Equal(ReleaseChoice.OnArgument, versions.OnArguments);
        Assert.Equal(ReleaseChoice.OffArgument, versions.OffArguments);
        Assert.False(versions.DoneByProgram);   // no value is on, so a setup running as the person need not start anything for it
        Assert.Contains("GitHub", versions.Line, StringComparison.Ordinal);   // to whom
        Assert.Contains("internet address", versions.Line, StringComparison.Ordinal);   // what, as PRIVACY.md says it
        Assert.DoesNotMatch("(?i)daily|day|24 hours", versions.Line);   // the app asks after each start too

        Assert.Equal("Open Puddle Jumper when I sign in to Windows", signIn.Label);
        Assert.Equal(ReleaseChoice.KeyPath, signIn.Key);
        Assert.Equal(SignInStart.ValueName, signIn.Value);
        Assert.Equal(SignInStart.OnArgument, signIn.OnArguments);
        Assert.Equal(SignInStart.OffArgument, signIn.OffArguments);
        Assert.True(signIn.DoneByProgram);   // only the app can write the entry that starts it
        Assert.Equal(PuddleJumper.Core.SnowflakeOperations.StartEntryName, signIn.RunValue);   // and that entry is how setup knows it did

        // where to set each when setup could not: Settings, under the name it has there
        Assert.Equal("In Settings, choose whether it checks for new versions.", versions.NotSaved);
        Assert.Equal("In Settings, choose whether it opens at sign-in.", signIn.NotSaved);   // the name with "Set" and "in Settings" is over eight words
        foreach ((SetupChoice choice, string inSettings) in new[] { (versions, "Check for new versions"), (signIn, "Open Puddle Jumper when I sign in to Windows") })
        {
            Assert.Contains("Text=\"" + inSettings + "\"", settings, StringComparison.Ordinal);
            Assert.True(choice.Line.Split(' ').Length <= 8, choice.Line);
        }

        SetupAddition shortcut = Assert.Single(options.Additions);
        Assert.Equal("Add a desktop shortcut", shortcut.Label);
        Assert.Contains("<Variable Name=\"" + shortcut.Variable + "\"", File.ReadAllText(Repo.File("installer/Bundle.wxs")), StringComparison.Ordinal);
        Assert.Contains("<MsiProperty Name=\"DESKTOPSHORTCUT\" Value=\"[" + shortcut.Variable + "]\"", File.ReadAllText(Repo.File("installer/Bundle.wxs")), StringComparison.Ordinal);

        // the policy the page links to is the one in this repository
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md", PjSetup.SetupWording.Facts.PrivacyPage);
        Assert.True(File.Exists(Repo.File("PRIVACY.md")));
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/blob/main/LICENSE", PjSetup.SetupWording.Facts.LicencePage);
        Assert.True(File.Exists(Repo.File("LICENSE")));
    }

    /// <summary>
    /// The last page says what became of sharing, looked at again as it opens: the job ends well for Windows even when its last step could not get sharing ready, and an update that
    /// found sharing on may have failed to start it again.
    /// </summary>
    [Theory]
    [InlineData("None", "None", "Sharing is not ready yet.", true, "Sharing is not ready yet.", true)]
    [InlineData("None", "Stopped", "Open it to start sharing.", false, "Sharing is on only if it was before.", false)]
    [InlineData("Stopped", "Stopped", "Open it to start sharing.", false, "Sharing is on only if it was before.", false)]
    [InlineData("Running", "Running", "Sharing is on.", false, "Sharing is on only if it was before.", false)]
    [InlineData("Running", "Stopped", "Open it to start sharing.", false, "Sharing did not start.", true)]
    [InlineData("Running", "None", "Sharing is not ready yet.", true, "Sharing is not ready yet.", true)]
    [InlineData("Unknown", "Unknown", "Open it to see whether sharing is on.", false, "Sharing is on only if it was before.", false)]
    [InlineData("None", "NotKnownOurs", "Open it to see whether sharing is on.", false, "Sharing is on only if it was before.", false)]
    public void TheLastPageSaysWhatBecameOfSharing(string before, string now, string installed, bool installedSaysHow, string updated, bool updatedSaysHow)
    {
        SetupWords words = PjSetup.SetupWording.WordsFor(Enum.Parse<PjSetup.SharingOnThisPc>(before), Enum.Parse<PjSetup.SharingOnThisPc>(now));
        string[] how = ["Open Puddle Jumper, then press Start sharing."];
        SetupPage install = words.Done[SetupJob.Install], update = words.Done[SetupJob.Update];
        Assert.Equal((installed, updated), (install.Line, update.Line));
        Assert.Equal(installedSaysHow ? how : [], install.Facts);
        Assert.Equal(updatedSaysHow ? how : [], update.Facts);
        Assert.Equal(SetupButton.Open, SetupScreens.For(SetupStep.Done, SetupJob.Install, SetupRefusal.None, words).Primary);   // the first of the two things to press is on the page
        Assert.Equal(W.Done[SetupJob.Repair], words.Done[SetupJob.Repair]);   // a repair leaves sharing alone
        SetupPage removed = words.Done[SetupJob.Remove];
        Assert.Equal(now == "Running" ? ("Sharing may still be on.", true) : (string.Empty, false), (removed.Line, removed.Stays));   // a removal that worked leaves no sharing on
    }

    [Fact]
    public void TheWordsAreAskedForAgainWithSharingAsItIsThen()
    {
        PjSetup.SharingOnThisPc now = PjSetup.SharingOnThisPc.Running;
        string[] left = OneLeft;
        SetupFacts facts = PjSetup.SetupWording.FactsFor(PjSetup.SharingOnThisPc.Running, () => now, () => left);
        Assert.Equal("Sharing stops for good.", facts.Words.Remove.Line);
        now = PjSetup.SharingOnThisPc.Stopped;
        SetupWords again = facts.WordsNow!();
        Assert.Equal(("Sharing Puddle Jumper started is removed.", "Sharing did not start."), (again.Remove.Line, again.Done[SetupJob.Update].Line));
        now = PjSetup.SharingOnThisPc.None;
        Assert.Equal("Some sharing files are still on this PC.", facts.WordsNow!().Done[SetupJob.Remove].Line);
        Assert.Equal((W.Done[SetupJob.Remove], W.RestartNeeded[SetupJob.Remove]), (facts.Words.Done[SetupJob.Remove], facts.Words.RestartNeeded[SetupJob.Remove]));   // before a removal, nothing is left of one
        left = [];
        Assert.Equal(("Puddle Jumper's files are removed from this PC.", W.Done[SetupJob.Remove]), (facts.WordsNow!().Remove.Line, facts.WordsNow!().Done[SetupJob.Remove]));
    }

    /// <summary>
    /// The last page of a removal names the files of sharing it left. It says an administrator can delete them only where the service was Puddle Jumper's as the setup started and is
    /// gone, and nothing where another app's service stays. The page that asks for a restart says the same.
    /// </summary>
    [Theory]
    [InlineData("Running", "None", true, true)]
    [InlineData("Stopped", "None", true, true)]
    [InlineData("Running", "Stopped", true, false)]
    [InlineData("Stopped", "Stopped", true, false)]   // the removal did not end as it should
    [InlineData("Running", "Running", true, false)]
    [InlineData("Running", "Unknown", true, false)]
    [InlineData("None", "None", true, false)]
    [InlineData("Unknown", "None", true, false)]
    [InlineData("NotKnownOurs", "None", true, false)]   // an early Puddle Jumper's has no record; the service went, so it was taken as ours
    [InlineData("NotKnownOurs", "NotKnownOurs", false, false)]
    [InlineData("Running", "NotKnownOurs", false, false)]
    public void TheLastPageOfARemovalNamesWhatItLeft(string before, string now, bool named, bool canDelete)
    {
        foreach (string[] left in new[] { OneLeft, BothLeft, [LeftKept], [] })
        {
            SetupWords words = PjSetup.SetupWording.WordsFor(Enum.Parse<PjSetup.SharingOnThisPc>(before), Enum.Parse<PjSetup.SharingOnThisPc>(now), left);
            foreach ((SetupPage page, SetupPage plain) in new[] { (words.Done[SetupJob.Remove], W.Done[SetupJob.Remove]), (words.RestartNeeded[SetupJob.Remove], W.RestartNeeded[SetupJob.Remove]) })
            {
                if (now == "Running" && left.Length == 0) { Assert.Equal(plain with { Line = "Sharing may still be on.", Stays = true }, page); continue; }
                if (!named || left.Length == 0) { Assert.Equal(plain, page); continue; }
                Assert.Equal((plain.Headline, now == "Running" ? "Sharing may still be on." : "Some sharing files are still on this PC."), (page.Headline, page.Line));
                Assert.True(page.Stays);   // the app starts its removal passive, and that window would close by itself
                Assert.Equal(canDelete ? ["An administrator can delete " + string.Join(" and ", left) + "."] : left, page.Facts);
            }
            SetupWords without = PjSetup.SetupWording.WordsFor(Enum.Parse<PjSetup.SharingOnThisPc>(before), Enum.Parse<PjSetup.SharingOnThisPc>(now));
            foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair }) { Assert.Equal((without.Done[job].Line, without.RestartNeeded[job].Line), (words.Done[job].Line, words.RestartNeeded[job].Line)); }
        }
    }

    /// <summary>Setup does not see a firewall rule or a speed limit that stayed, so the page says that the app is removed and nothing more.</summary>
    [Fact]
    public void TheLastPageOfARemovalNeverSaysThatNothingIsLeft()
    {
        foreach (SetupPage page in new[] { W.Done[SetupJob.Remove], W.RestartNeeded[SetupJob.Remove] })
        {
            Assert.Equal("", page.Line + string.Concat(page.Facts) + string.Concat(page.LearnMore));
        }
    }

    /// <summary>What a repair does beside its files: the app closes, and sharing, which the installer leaves alone in a repair, goes on.</summary>
    [Fact]
    public void ARepairSaysItLeavesSharingOn()
    {
        Assert.Equal(["Puddle Jumper closes while it repairs.", "If sharing is on, it stays on."], W.Repair.LearnMore);
        Assert.Contains("NOT Installed", File.ReadAllText(Repo.File("installer/Package.wxs")), StringComparison.Ordinal);
    }

    /// <summary>A sentence names a button only on a page that has it: in every state of sharing, on every page a job can end on, with the program there to open and without.</summary>
    [Fact]
    public void ASentenceNamesOnlyAButtonOnItsPage()
    {
        foreach (SetupWords words in EveryWords())
        {
            foreach (SetupStep step in new[] { SetupStep.Failed, SetupStep.Cancelled })
            {
                foreach (SetupJob job in Enum.GetValues<SetupJob>())
                {
                    foreach (int code in new[] { 1603, 1625, 1618, 1260 })
                    {
                        foreach (int how in Enumerable.Range(0, 4))
                        {
                            SetupScreen s = SetupScreens.For(step, job, SetupRefusal.None, words, code, begun: (how & 1) != 0, programThere: (how & 2) != 0);
                            string said = string.Join(" ", [s.Page.Headline, s.Page.Line, .. s.Page.Facts, .. s.Page.LearnMore]);
                            if (said.Contains("Open Puddle Jumper", StringComparison.Ordinal)) { Assert.Contains(SetupButton.Open, new[] { s.Primary, s.Secondary }); }
                            Assert.DoesNotContain("press Try again", said, StringComparison.OrdinalIgnoreCase);
                            // the setup may have closed the app, and Windows may have begun: only a page of a job that never started says nothing was changed
                            if (said.Contains("Nothing", StringComparison.Ordinal)) { Assert.Equal(SetupStep.Cancelled, step); }
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void TheWordsTheAppSaysTooAreTheAppsOwn()
    {
        // whether the people who connect can reach this PC's files: the setup's first page and the app before the first start both say they cannot
        Assert.Contains(PjSetup.SetupWording.NoFiles, W.Install.Facts);
        Assert.Contains("cannot reach your files", PuddleJumper.Core.SnowflakeSummary.ReadyToStart.More, StringComparison.Ordinal);
        // who connects, and that they see this PC's address: the sentence before the first start, on the setup's first page too
        Assert.Contains(PjSetup.SetupWording.What, W.Install.Facts);
        Assert.StartsWith(PjSetup.SetupWording.What, PuddleJumper.Core.SnowflakeSummary.FirstStartLine, StringComparison.Ordinal);
        Assert.Equal("They see its internet address, not your files.", PjSetup.SetupWording.NoFiles);
        // whose Snowflake is and that the Tor Project did not make the app (DESIGN_SYSTEM.md section 11), as About's legal lines say it
        string tor = W.Install.LearnMore.Single(s => s.Contains("Tor Project", StringComparison.Ordinal));
        foreach (string said in new[] { tor, AboutWindow.SnowflakeText })
        {
            Assert.Contains("uses Snowflake, from the Tor Project, but is not made ", said, StringComparison.Ordinal);
            Assert.EndsWith(" by the Tor Project.", said, StringComparison.Ordinal);
        }
        // the 0.8.0 beta is no earlier install the setup refuses: its MSI replaces it, so the run is an update (docs\decisions.md; PjPackTests checks the row)
        Assert.Empty(PjSetup.SetupWording.Facts.EarlierUpgradeCodes);
        Assert.Null(W.RemoveEarlier);
        // the beta was a Velopack release (app id "PuddleJumper", its packId in the 0.8.0 build), and the update removes the copy it left in the person's profile
        Assert.Equal("PuddleJumper", PjSetup.SetupWording.Facts.EarlierVelopackAppId);
        // the program "Open Puddle Jumper" starts is where the MSI puts it
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        Assert.Contains("Id=\"CurrentFolder\" Name=\"current\"", package, StringComparison.Ordinal);
        Assert.Contains("Id=\"InstallFolder\" Name=\"PuddleJumper\"", package, StringComparison.Ordinal);
        Assert.Equal(@"PuddleJumper\current\PuddleJumper.App.exe", PjSetup.SetupWording.ProgramPath);
        // the setup asks the open app to close by the name of the app's own one-copy lock, so its tray icon goes with it
        Assert.Equal(PjShell.OneCopyName, PjSetup.SetupWording.Facts.OneCopyName);
    }

    /// <summary>
    /// The removal's own sharing step has no rollback, so a removal that failed, or was stopped once its package began, never says that nothing was changed, nor
    /// that all of it is still there. One stopped before that, as by a no to Windows, changed nothing and says so.
    /// </summary>
    [Fact]
    public void AStoppedOrFailedRemovalNeverSaysNothingWasChanged()
    {
        // a stopped removal says so, and does not reuse the failed page's headline; a failed one says it was not removed (sgc-labs/PuddleJumper#254)
        Assert.Equal("The removal was stopped", W.RemoveCancelled.Headline);
        Assert.Equal("Puddle Jumper was not removed", W.Failed[SetupJob.Remove].Headline);
        foreach (SetupPage p in new[] { W.RemoveCancelled, W.Failed[SetupJob.Remove] })
        {
            Assert.Equal(p == W.RemoveCancelled ? "Sharing may be off." : "Sharing may be on.", p.Line);   // what the person did not ask for
            Assert.Equal("Open Puddle Jumper", p.Primary);   // the button is the step, so the line only says what may be so
            Assert.Contains("Settings, logs and totals may be deleted.", p.Facts);   // for good, and the speed and data limits with them
            Assert.DoesNotContain("Nothing", p.Headline + p.Line, StringComparison.Ordinal);
            Assert.DoesNotContain("still", p.Headline + p.Line, StringComparison.Ordinal);
        }
        Assert.Same(W.RemoveCancelled, SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, W, 1602, begun: true, programThere: true).Page);
        Assert.Equal(W.RemoveCancelled.Facts, SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, W, 1602, begun: true, programThere: false).Page.Facts);
        SetupScreen untouched = SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, W, 1602, begun: false, programThere: true);
        Assert.Equal(W.Cancelled with { Primary = "Open Puddle Jumper" }, untouched.Page);
        Assert.Equal(("Nothing was changed", "", SetupButton.Open), (untouched.Page.Headline, untouched.Page.Line, untouched.Primary));
        Assert.Empty(untouched.Page.Facts);
        Assert.Same(W.Cancelled, SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, W, 1602).Page);
    }

    /// <summary>
    /// With the program gone a stopped or failed removal has only Close, so its line asks for nothing that has no button.
    /// </summary>
    [Theory]
    [InlineData(SetupStep.Cancelled)]
    [InlineData(SetupStep.Failed)]
    public void AStoppedRemovalWithNoProgramNeverMentionsOpen(SetupStep step)
    {
        SetupScreen s = SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, W, 1603, begun: true);
        Assert.Equal(step == SetupStep.Cancelled ? "The removal was stopped" : "Puddle Jumper was not removed", s.Page.Headline);
        Assert.Equal("Sharing may be on.", s.Page.Line);
        Assert.Equal(SetupButton.Close, s.Primary);
        Assert.Equal(SetupButton.None, s.Secondary);
        Assert.DoesNotContain("Open", s.Page.Line + string.Join(" ", s.Page.LearnMore), StringComparison.Ordinal);
    }

    /// <summary>A newer Puddle Jumper installed is a calm page that opens it, and offers only Close when its program is gone.</summary>
    [Fact]
    public void ANewerPuddleJumperInstalledOffersToOpenIt()
    {
        SetupScreen there = SetupScreens.For(SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled, W, programThere: true);
        Assert.Equal("A newer Puddle Jumper is installed", there.Page.Headline);
        Assert.Equal(Sgc.Core.SummaryLevel.Paused, there.Level);
        Assert.Equal((SetupButton.Open, SetupButton.Close), (there.Primary, there.Secondary));
        Assert.Equal("Open Puddle Jumper", there.Label(SetupButton.Open, W));
        SetupScreen gone = SetupScreens.For(SetupStep.Refused, SetupJob.Update, SetupRefusal.NewerInstalled, W);
        Assert.Equal((SetupButton.Close, SetupButton.None), (gone.Primary, gone.Secondary));
    }

    /// <summary>
    /// A failed install, update or repair says why on the page, not behind Learn more (sgc-labs/PuddleJumper#246): Windows' error number as a fact,
    /// the number filled in, and what to do after it. Each page offers Try again (the shared setup window's own tests hold the button).
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void AFailedJobSaysWhyOnThePage(SetupJob job)
    {
        SetupScreen s = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, 1603, programThere: true);
        Assert.Equal(["Windows stopped it (error 1603).", .. job == SetupJob.Remove ? ["Settings, logs and totals may be deleted."] : Array.Empty<string>(), "Restart this PC, then try again."], s.Page.Facts);
        Assert.Empty(s.Page.LearnMore);   // what to do is on show
        Assert.Equal(job switch { SetupJob.Install => "", SetupJob.Update => "The version you had is still installed.", SetupJob.Repair => "It is still installed.", _ => "Sharing may be on." }, s.Page.Line);
        if (job != SetupJob.Remove) { Assert.Equal(SetupButton.TryAgain, s.Primary); }
    }

    /// <summary>
    /// The page for a Windows too old for Puddle Jumper names what it needs (Windows 10 version 1607 or later, the version Windows' own About page shows,
    /// since the first two Windows 10 versions are too old too),
    /// says nothing was changed and what to do.
    /// </summary>
    [Fact]
    public void ATooOldWindowsNamesWhatItNeedsAndWhatToDo()
    {
        SetupPage p = W.WindowsTooOld;
        Assert.Equal("It needs Windows 10 version 1607 or later.", p.Line);
        Assert.Equal(["Nothing was changed."], p.Facts);
        Assert.Equal(["If this is Windows 10, install all its updates first."], p.LearnMore);
        Assert.DoesNotContain("14393", p.Headline + p.Line + string.Join(" ", p.Facts) + string.Join(" ", p.LearnMore), StringComparison.Ordinal);   // the build number is not what people see
    }

    /// <summary>
    /// A job this PC's rules refused, whether its permission (error 1260, before anything ran) or by Windows Installer as the package started (1625), when the setup has closed the app already:
    /// the page says what is on the PC, never that nothing was changed, with what to do behind Learn more, and never asks for a restart, which would not change the PC's settings.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install, "installed", "install")]
    [InlineData(SetupJob.Update, "updated", "update")]
    [InlineData(SetupJob.Repair, "repaired", "repair")]
    [InlineData(SetupJob.Remove, "removed", "remove")]
    public void ARefusedPermissionSaysWhatIsStillThere(SetupJob job, string done, string verb)
    {
        SetupPage p = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, SetupFlow.PermissionBlocked).Page;
        Assert.Equal($"Puddle Jumper was not {done}", p.Headline);
        Assert.Equal(job switch { SetupJob.Install => "", SetupJob.Update => "The version you had is still installed.", _ => "It is still installed." }, p.Line);
        if (job != SetupJob.Remove) { Assert.Equal(p.Line, SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, SetupFlow.PolicyForbidden, begun: true).Page.Line); }
        Assert.Equal(["Windows did not let it start (error 1260)."], p.Facts);
        Assert.Equal([$"This PC's settings refused permission. Ask an administrator of this PC to {verb} Puddle Jumper."], p.LearnMore);
        Assert.DoesNotContain("Restart", string.Join(" ", p.LearnMore), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, p.Primary);
        // any other failure keeps its page, and so does a removal that began, which never says nothing was changed
        Assert.Equal(W.Failed[job].Line, SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, 1603, programThere: true).Page.Line);
        if (job == SetupJob.Remove) { Assert.Equal(W.Failed[job].Line, SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, 1260, begun: true, programThere: true).Page.Line); }
    }

    /// <summary>
    /// The reason line says what Windows did, true to the page it is on: a job Windows ended part way says it stopped before it finished, and a job
    /// Windows refused its permission (error 1260, before anything ran) says it did not let it start. Each fills in Windows' own error number.
    /// </summary>
    [Fact]
    public void TheReasonLineSaysWhatWindowsDidOnEachPage()
    {
        foreach (SetupJob job in new[] { SetupJob.Install, SetupJob.Update, SetupJob.Repair, SetupJob.Remove })
        {
            Assert.Equal("Windows stopped it (error {code}).", W.Failed[job].Facts[0]);
            Assert.Equal("Restart this PC, then try again.", W.Failed[job].Facts[^1]);
            Assert.Equal(["Windows did not let it start (error {code})."], W.Blocked[job].Facts);
            Assert.Equal(["Windows did not let it start (error 1260)."], SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, SetupFlow.PermissionBlocked).Page.Facts);
        }
        foreach (SetupJob job in new[] { SetupJob.Update, SetupJob.Repair })
        {
            Assert.Equal(["Windows stopped it (error {code}).", "Restart this PC, then try again."], W.FailedMidJob[job].Facts);
            SetupPage midJob = SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, 1603, begun: true, programThere: true).Page;
            Assert.Same(W.FailedMidJob[job].Headline, midJob.Headline);
            Assert.Equal("Windows stopped it (error 1603).", midJob.Facts[0]);
        }
    }

    [Theory]
    [InlineData(SetupJob.Install)]
    [InlineData(SetupJob.Update)]
    [InlineData(SetupJob.Repair)]
    [InlineData(SetupJob.Remove)]
    public void ARefusedPermissionKeepsToItsWordBudget(SetupJob job) => Sta.Run(() =>
    {
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Failed, job, SetupRefusal.None, W, SetupFlow.PermissionBlocked));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            int shown = Design.WordBudgetTests.Words((FrameworkElement)w.Content);
            Assert.True(shown <= 24, $"{shown} words on show, budget 24");   // the reason line says Windows did not let it start (+3, #279)
        }
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>
    /// A job Windows can finish only when the PC restarts (exit code 3010) is not done yet: its page asks for the restart, never says the job is done, and has only Close,
    /// as the setup never restarts the PC itself. An install, update or repair says what comes after the restart.
    /// </summary>
    [Theory]
    [InlineData(SetupJob.Install, "installation", "Then open Puddle Jumper.")]
    [InlineData(SetupJob.Update, "update", "Then open Puddle Jumper.")]
    [InlineData(SetupJob.Repair, "repair", "Then open Puddle Jumper.")]
    [InlineData(SetupJob.Remove, "removal", "")]
    public void ARestartNeededAsksForItInsteadOfSayingDone(SetupJob job, string noun, string line)
    {
        SetupScreen s = SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, W, SetupFlow.RestartRequired, restartRequired: true);
        Assert.Equal($"Restart this PC to finish the {noun}", s.Page.Headline);
        Assert.Equal(line, s.Page.Line);
        Assert.Empty(s.Page.Facts);
        Assert.Empty(s.Page.LearnMore);
        Assert.Equal(string.Empty, s.Page.Primary);
        Assert.Equal(SetupButton.Close, s.Primary);
        Assert.Equal(SetupButton.None, s.Secondary);
        Assert.Equal(SetupButton.None, s.Danger);
        Assert.Equal(Sgc.Core.SummaryLevel.Warning, s.Level);
    }

    [Theory]
    [InlineData(SetupJob.Install, "installation", false)]
    [InlineData(SetupJob.Update, "update", true)]
    [InlineData(SetupJob.Repair, "repair", true)]
    public void AJobWhoseFilesTheRestartTakesDidNotFinishAndSaysHowToGetThemBack(SetupJob job, string noun, bool hadSettings)
    {
        SetupPage page = SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, W, restartRequired: true, filesLost: true).Page;
        Assert.Equal($"The {noun} did not finish", page.Headline);
        Assert.Equal("Restart this PC, then install Puddle Jumper again.", page.Line);
        Assert.Equal("Download it at github.com/sgc-labs/PuddleJumper/releases.", page.Facts[0]);
        Assert.Equal(hadSettings, page.Facts.Contains("Its settings and totals are kept."));
    }

    [Theory]
    [InlineData(SetupJob.Install, false, 14)]
    [InlineData(SetupJob.Update, false, 14)]
    [InlineData(SetupJob.Repair, false, 14)]
    [InlineData(SetupJob.Remove, false, 10)]
    [InlineData(SetupJob.Install, true, 21)]
    [InlineData(SetupJob.Update, true, 27)]
    [InlineData(SetupJob.Repair, true, 27)]
    public void ARestartNeededKeepsToItsWordBudget(SetupJob job, bool filesLost, int budget) => Sta.Run(() =>
    {
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Present(SetupScreens.For(SetupStep.Done, job, SetupRefusal.None, W, SetupFlow.RestartRequired, restartRequired: true, filesLost: filesLost));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            int shown = Design.WordBudgetTests.Words((FrameworkElement)w.Content);
            Assert.True(shown <= budget, $"{job}: {shown} words on show, budget {budget}");
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void TheNotYetLineClaimsNeitherOpeningNorFailing()
    {
        // Windows gave no answer in time: the start may have worked or failed, so the line says it may open, and where else to go
        Assert.Equal("{name} may open. If not, open it from the Start menu.", W.NotOpenedYet);
        Assert.DoesNotContain("opening", W.NotOpenedYet, StringComparison.OrdinalIgnoreCase);
        // a button that did not work says so, and says where to go
        Assert.Equal("{name} did not open. Open it from the Start menu.", W.NotOpened);
        // after an update that failed, the page has a button that tries again
        Assert.Equal("{name} did not open again.", W.NotOpenedAgain);
    }

    /// <summary>
    /// Pages that read two ways, or said too little (sgc-labs/PuddleJumper#254): the install page says who connects and what they see, and Learn more where sharing starts;
    /// the remove page says what happens to sharing and to anyone using it up front; the repair page says Puddle Jumper is installed; the 4.8 page says what 4.8 is.
    /// </summary>
    [Fact]
    public void ThePagesSayWhatTheyMeanAndWhereTheNextStepIs()
    {
        Assert.Empty(W.Install.Line);
        Assert.Equal(["People whose internet is censored will connect through this PC.", "They see its internet address, not your files."], W.Install.Facts);
        Assert.Equal(["Nothing is shared until you press Start sharing.", "Every account on this PC can start and stop sharing.",
            "It uses Snowflake, from the Tor Project, but is not made by the Tor Project."], W.Install.LearnMore);

        Assert.Equal("Sharing stops for good.", W.Remove.Line);
        Assert.Equal(["Settings, logs and totals are deleted.", "Anyone using it moves to another volunteer's computer."], W.Remove.Facts);   // the effect is on show, not behind Learn more
        Assert.Empty(W.Remove.LearnMore);

        Assert.Equal("Already installed. Repair puts back missing files.", W.Repair.Line);

        Assert.Contains("a free part of Windows", W.FrameworkNeeded.Headline, StringComparison.Ordinal);
        Assert.Contains(".NET Framework 4.8", W.FrameworkNeeded.Headline, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed.", W.FrameworkNeeded.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void NoScreenUsesAWordTheFamilysVoiceForbids()
    {
        List<string> all = [W.Preparing, W.CancelButton, W.CloseButton, W.RemoveButton, W.RemoveButtonSpoken, W.LicenceLink, W.PrivacyLink, W.PageNotOpened, W.LearnMoreButton, W.CheckingStatus, W.GoHelp, W.SettingsName];
        // what a button opens, when it could not be (sgc-shared's UnelevatedShell), with each name it is said with: a line like any other
        foreach (string name in new[] { PjSetup.SetupWording.Facts.AppName, W.SettingsName })
        {
            foreach (string line in new[] { W.NotOpened, W.NotOpenedYet, W.NotOpenedAgain })
            {
                string said = line.Replace("{name}", name, StringComparison.Ordinal);
                all.Add(said);
                Assert.True(said.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 12, $"\"{said}\": twelve words or fewer, as \"open it from the Start menu\" needs (sgc-labs/PuddleJumper#270)");
            }
        }
        foreach (SetupPage p in EveryWords().SelectMany(PagesOf))
        {
            all.AddRange([p.Headline, p.Line, p.Primary, .. p.Facts, .. p.LearnMore]);
            // Windows' own message, a yes-or-no question about its page, is counted as a whole (TheMessagesWindowsShowsForTheSetupKeepToTheirBudget)
            Assert.True(p.Line.Length == 0 || p.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 8, $"\"{p.Line}\": \"at most one short line (aim for eight words)\", DESIGN_SYSTEM.md section 11");
        }
        string text = string.Join("\n", all);
        // DESIGN_SYSTEM.md sections 10 and 11
        foreach (string banned in new[] { "Wizard", "Readme", "Please", "please", "Click Next", "Stargate", "proxy", "service", "broker", "Oops", "!" })
        {
            Assert.DoesNotContain(banned, text, StringComparison.Ordinal);
        }
        Assert.DoesNotMatch(Capitals().ToString(), text.Replace("GNU", "", StringComparison.Ordinal).Replace(".NET Framework", "", StringComparison.Ordinal).Replace("SGC Labs", "", StringComparison.Ordinal));   // the licence's own name and Microsoft's product's are the ones
        Assert.EndsWith("…", W.RemoveButton, StringComparison.Ordinal);   // it asks first
        Assert.Equal("Remove Puddle Jumper…", W.RemoveButtonSpoken);
    }

    [Fact]
    public void EverySetupSourceFileHasTheSection7Permission()
    {
        // the setup program links WiX's MS-RL library, so every file compiled into it says so (as sgc-shared's Sgc.Setup does)
        const string Permission = "Additional permission under GNU GPL version 3 section 7";
        string project = File.ReadAllText(Repo.File("src/PuddleJumper.Setup/PuddleJumper.Setup.csproj"));
        List<string> files = [.. Directory.EnumerateFiles(Repo.File("src/PuddleJumper.Setup"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))];
        foreach (Match m in Linked().Matches(project))
        {
            // a file of the library's is named from $(SgcRoot), the library's own folder (Directory.Build.props)
            const string FromLibrary = "$(SgcRoot)";
            string named = m.Groups[1].Value;
            files.Add(named.StartsWith(FromLibrary, StringComparison.Ordinal)
                ? Path.GetFullPath(Repo.LibraryFile(named[FromLibrary.Length..]))
                : Path.GetFullPath(Path.Join(Repo.File("src/PuddleJumper.Setup"), named)));
        }
        Assert.Contains(files, f => f.EndsWith("PuddleJumperMark.cs", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("PuddleJumperCraft.cs", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("Net48.cs", StringComparison.Ordinal));   // the 4.8 build's stand-ins
        Assert.All(files, f => Assert.True(File.Exists(f), f));
        foreach (string f in files)
        {
            Assert.True(File.ReadAllText(f).Contains(Permission, StringComparison.Ordinal), $"{f} is compiled into the setup program and lacks the section 7 permission");
        }
    }

    [GeneratedRegex("Compile Include=\"([^\"]+)\"")]
    private static partial Regex Linked();

    // words in all capitals of three letters or more, which the voice does not use (sentence case; DESIGN_SYSTEM.md section 3)
    [GeneratedRegex(@"\b[A-Z]{3,}\b")]
    private static partial Regex Capitals();
}
