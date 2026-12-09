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
/// Puddle Jumper's setup window (#109): its words are the app's where the app says the same thing, keep to the budgets of docs\design\puddle-jumper-design.md
/// ("Setup window"), use none of the words the family's voice forbids, and every source file compiled into the setup program carries the GPLv3 section 7 permission
/// its link to WiX's MS-RL library needs.
/// </summary>
[Collection("TextScale")]
public sealed partial class PjSetupWordingTests
{
    private static SetupWords W => PjSetup.SetupWording.Words;

    /// <summary>Every screen the window can show, with its budget of words on show as it opens (the band's name and the buttons included).</summary>
    public static TheoryData<SetupStep, SetupJob, SetupRefusal, int> Screens() => new()
    {
        { SetupStep.Checking, SetupJob.Install, SetupRefusal.None, 6 },
        { SetupStep.Ready, SetupJob.Install, SetupRefusal.None, 49 },
        { SetupStep.Ready, SetupJob.Update, SetupRefusal.None, 15 },
        { SetupStep.Ready, SetupJob.Repair, SetupRefusal.None, 17 },
        { SetupStep.Ready, SetupJob.Remove, SetupRefusal.None, 16 },
        { SetupStep.Working, SetupJob.Install, SetupRefusal.None, 10 },
        { SetupStep.Working, SetupJob.Update, SetupRefusal.None, 10 },
        { SetupStep.Working, SetupJob.Repair, SetupRefusal.None, 11 },
        { SetupStep.Working, SetupJob.Remove, SetupRefusal.None, 10 },
        { SetupStep.Done, SetupJob.Install, SetupRefusal.None, 16 },
        { SetupStep.Done, SetupJob.Update, SetupRefusal.None, 10 },
        { SetupStep.Done, SetupJob.Repair, SetupRefusal.None, 10 },
        { SetupStep.Done, SetupJob.Remove, SetupRefusal.None, 7 },
        { SetupStep.Failed, SetupJob.Install, SetupRefusal.None, 16 },
        { SetupStep.Failed, SetupJob.Update, SetupRefusal.None, 17 },
        { SetupStep.Failed, SetupJob.Repair, SetupRefusal.None, 10 },
        { SetupStep.Failed, SetupJob.Remove, SetupRefusal.None, 18 },
        { SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, 6 },
        { SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, 16 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.NewerInstalled, 12 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.WindowsUpdates, 16 },
        { SetupStep.Refused, SetupJob.Install, SetupRefusal.RemoveEarlier, 21 },
    };

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryScreenKeepsToItsBudgetOfWordsOnShow(SetupStep step, SetupJob job, SetupRefusal refusal, int budget) => Sta.Run(() =>
    {
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Present(SetupScreens.For(step, job, refusal, W, 1603));
            if (step == SetupStep.Working) { w.Progress(40); w.Step(W.Working[job].Line); }
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            int shown = Design.WordBudgetTests.Words((FrameworkElement)w.Content);
            Assert.True(shown <= budget, $"{step} {job} {refusal}: {shown} words on show, budget {budget}");
        }
        finally { w.MayClose = true; w.Close(); }
    });

    /// <summary>
    /// The two messages Windows' own box shows before the window can (the window failed; .NET Framework 4.8 is missing) keep to a budget of words, headline and
    /// line together, the buttons being Windows'. Where 4.8 is missing the line asks the one question the message's Yes and No answer.
    /// </summary>
    [Fact]
    public void TheMessagesWindowsShowsForTheSetupKeepToTheirBudget()
    {
        foreach ((SetupPage page, int budget) in new[] { (W.WindowFailed, 11), (W.FrameworkNeeded, 13) })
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

    [Fact]
    public void TheWordsTheAppSaysTooAreTheAppsOwn()
    {
        // issue 12: whether the people who connect can reach this PC's files, in the very sentence Set up gives
        Assert.Equal(SharingNotice.NoFiles, PjSetup.SetupWording.NoFiles);
        Assert.Contains(SharingNotice.NoFiles, W.Install.Facts);
        // that it is not made by the Tor Project (DESIGN_SYSTEM.md section 11), as the app's own sentence says it
        string tor = W.Install.LearnMore.Single(s => s.Contains("Tor Project", StringComparison.Ordinal));
        Assert.Contains(tor, SharingNotice.What, StringComparison.Ordinal);
        // the beta the setup asks to be removed first is the one the decision names (Velopack's code for the 0.8.0 beta's MSI), and it is the WiX package's own
        // no more (a fresh code, docs\decisions.md, 9 Dec 2026)
        Assert.Contains(PjSetup.SetupWording.BetaUpgradeCode, File.ReadAllText(Repo.File("docs/decisions.md")), StringComparison.Ordinal);
        Assert.Equal([PjSetup.SetupWording.BetaUpgradeCode], PjSetup.SetupWording.Facts.EarlierUpgradeCodes);
        Assert.DoesNotContain(PjSetup.SetupWording.BetaUpgradeCode, File.ReadAllText(Repo.File("installer/Package.wxs")), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(PjSetup.SetupWording.BetaUpgradeCode, File.ReadAllText(Repo.File("installer/Bundle.wxs")), StringComparison.OrdinalIgnoreCase);
        // the program "Open Puddle Jumper" starts is where the MSI puts it
        string package = File.ReadAllText(Repo.File("installer/Package.wxs"));
        Assert.Contains("Id=\"CurrentFolder\" Name=\"current\"", package, StringComparison.Ordinal);
        Assert.Contains("Id=\"InstallFolder\" Name=\"PuddleJumper\"", package, StringComparison.Ordinal);
        Assert.Equal(@"PuddleJumper\current\PuddleJumper.App.exe", PjSetup.SetupWording.ProgramPath);
    }

    /// <summary>
    /// A removal started from the app has removed sharing before the setup starts, and the removal's own sharing step has no rollback, so a removal that was
    /// stopped or failed never says that nothing was changed, nor that all of it is still there (sgc-labs/PuddleJumper#133).
    /// </summary>
    [Fact]
    public void AStoppedOrFailedRemovalNeverSaysNothingWasChanged()
    {
        foreach (SetupPage p in new[] { W.RemoveCancelled, W.Failed[SetupJob.Remove] })
        {
            Assert.Equal("Puddle Jumper was not removed", p.Headline);
            Assert.Equal("Sharing may be off. Open it to check.", p.Line);
            Assert.DoesNotContain("Nothing", p.Headline + p.Line, StringComparison.Ordinal);
            Assert.DoesNotContain("still", p.Headline + p.Line, StringComparison.Ordinal);
        }
        Assert.Same(W.RemoveCancelled, SetupScreens.For(SetupStep.Cancelled, SetupJob.Remove, SetupRefusal.None, W, 1602).Page);
        Assert.Same(W.Cancelled, SetupScreens.For(SetupStep.Cancelled, SetupJob.Install, SetupRefusal.None, W, 1602).Page);
    }

    [Fact]
    public void NoScreenUsesAWordTheFamilysVoiceForbids()
    {
        List<string> all = [W.Preparing, W.CancelButton, W.CloseButton, W.RemoveButton, W.LearnMoreButton, W.CheckingStatus];
        foreach (SetupPage p in new[] { W.Checking, W.Install, W.Update, W.Repair, W.Remove, W.Cancelled, W.RemoveCancelled, W.NewerInstalled, W.WindowsUpdates, W.RemoveEarlier!, W.WindowFailed, W.FrameworkNeeded }
            .Concat(W.Working.Values).Concat(W.Done.Values).Concat(W.Failed.Values))
        {
            all.AddRange([p.Headline, p.Line, p.Primary, .. p.Facts, .. p.LearnMore]);
            Assert.True(p.Line.Length == 0 || p.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 8, $"\"{p.Line}\": a line is eight words or fewer (DESIGN_SYSTEM.md section 11)");
        }
        string text = string.Join("\n", all);
        // DESIGN_SYSTEM.md sections 10 and 11
        foreach (string banned in new[] { "Wizard", "Readme", "Please", "please", "Click Next", "Stargate", "proxy", "service", "broker", "Oops", "!" })
        {
            Assert.DoesNotContain(banned, text, StringComparison.Ordinal);
        }
        Assert.DoesNotMatch(Capitals().ToString(), text.Replace("GNU", "", StringComparison.Ordinal).Replace(".NET Framework", "", StringComparison.Ordinal));   // the licence's own name and Microsoft's product's are the ones
        Assert.EndsWith("…", W.RemoveButton, StringComparison.Ordinal);   // it asks first
    }

    [Fact]
    public void EverySourceFileOfTheSetupProgramCarriesTheSection7Permission()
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
                : Path.GetFullPath(Path.Combine(Repo.File("src/PuddleJumper.Setup"), named)));
        }
        Assert.Contains(files, f => f.EndsWith("PuddleJumperMark.cs", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith("Net48.cs", StringComparison.Ordinal));   // the 4.8 build's stand-ins (#130)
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
