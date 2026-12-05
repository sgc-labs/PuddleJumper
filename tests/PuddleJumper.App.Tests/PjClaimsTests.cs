// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The words that are written in files and not shown by a window (the app's README, the facts file the sentences rest on, the logo notes
/// and the test runner's comment), kept true to the code after the claims and wording audit (issue #32).
/// </summary>
public sealed class PjClaimsTests
{
    private static string Read(string relative) => File.ReadAllText(Repo.File(relative));

    private static string Readme => Read("src/PuddleJumper.App/README.md");

    /// <summary>Text with every run of white space (line ends, the indent of a wrapped bullet) as one space, so a sentence is found wherever the file wraps it.</summary>
    private static string Flat(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    [Fact]
    public void TheReadmeNoLongerCallsTheNameWorkingOrSaysTheAppCannotBeInstalledOrDescribesStarsThatAreNotThere()
    {
        string readme = Readme;
        Assert.DoesNotContain("working name", readme, StringComparison.OrdinalIgnoreCase);   // the name was decided (sgc-labs/Chappaai#176)
        Assert.DoesNotContain("#173", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("stars drifting", readme, StringComparison.OrdinalIgnoreCase);   // the moving mark has snow falling behind the gate; stars are only in the still one
        Assert.Contains("snow falls behind the gate", readme, StringComparison.Ordinal);
        Assert.Contains("every 12 seconds the craft glides off", readme, StringComparison.Ordinal);   // PuddleJumperMark.CycleLength
        Assert.Equal(TimeSpan.FromSeconds(12), PuddleJumper.App.PuddleJumperMark.CycleLength);
        Assert.Contains("Not released.", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadmeSaysWhatTheTorProjectAsksOfPeopleWhoUseAVpnAndThatTheAppDoesNotCheck()
    {
        // sgc-labs/Chappaai#295: the Tor Project's page for Snowflake volunteers asks them not to run a proxy while connected to a VPN (some countries censor VPN servers)
        string readme = Flat(Readme);
        Assert.Contains("The Tor Project asks people not to run Snowflake sharing while connected to a VPN, because some countries block the addresses of VPN services", readme, StringComparison.Ordinal);
        Assert.Contains("pause sharing while the VPN is connected", readme, StringComparison.Ordinal);   // a button the app has (Pause sharing)
        // not a block and no detection (sgc-labs/Chappaai#295): what a VPN does differs, and the app cannot tell reliably
        Assert.Contains("Puddle Jumper does not check for a VPN and does not stop you", readme, StringComparison.Ordinal);
        // a pause ends when Windows restarts, so a VPN that connects at sign-in would have sharing back on: the advice says so
        Assert.Contains("A pause does not last through a restart of Windows (below), so if the VPN connects again when you sign in, pause sharing again.", readme, StringComparison.Ordinal);
        Assert.Contains("A pause does not last through a restart of Windows: sharing starts again.", readme, StringComparison.Ordinal);   // the "below" it points at
        // why the people helped may not reach it is our reading, not the Tor Project's words, and is marked as ours
        Assert.Contains("Our reading of why:", readme, StringComparison.Ordinal);
        // the window says it too (sgc-labs/Chappaai#295), and the README says that it does: the same advice, in the same order of ideas, for a person who never reads the README
        Assert.Contains("The main window says the same in short under Learn more while sharing is working.", readme, StringComparison.Ordinal);
        Assert.Contains("pause sharing while the VPN is connected", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("Tor Project asks", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("the VPN is connected", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("the main window says it in short under Learn more while sharing works", Flat(Read("docs/for-it-departments.md")), StringComparison.Ordinal);   // the IT page points at issue 295 and says the window says it too
        Assert.Contains("sentence about a VPN (sgc-labs/Chappaai#295)", Flat(Read("docs/release-puddle-jumper.md")), StringComparison.Ordinal);   // the live run tells the tester to read it in the real window
        Assert.Contains("sentence about a VPN (sgc-labs/Chappaai#295, `SnowflakeSummary.VpnMore`)", Flat(Read("docs/proxy-host-facts.md")), StringComparison.Ordinal);
        // no reason of our own in the window: the README gives it, marked as our reading; the window gives only what the Tor Project asks and what a pause lasts for
        Assert.DoesNotContain("guess", SnowflakeSummary.VpnMore, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("A pause lasts until you press Continue sharing or this PC restarts.", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRealMainWindowSaysTheVpnAdviceUnderLearnMoreWhileSharingWorksAndTheDesignPageListsIt() => Sta.Run(() =>
    {
        var w = new PuddleJumper.App.MainWindow();
        w.Apply(new SnowflakeReading { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, NatType = "open" }, DateTimeOffset.Now);
        Assert.Contains(SnowflakeSummary.VpnMore, w.ADetails.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("VPN", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);
        w.Close();
        Assert.Contains(SnowflakeSummary.VpnMore, Flat(Read("docs/design/puddle-jumper-design.md")), StringComparison.Ordinal);
    });

    [Fact]
    public void TheReadmeNamesAsManyHelperJobsAsTheAllowlistHas()
    {
        Assert.DoesNotContain("only those three things", Flat(Readme), StringComparison.Ordinal);
        Assert.DoesNotContain("It does only those", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("only five jobs, one at a time: set-up, settings (switching sharing on is one), removal, country lists and updating the sharing program", Flat(Readme), StringComparison.Ordinal);
        Assert.Equal(5, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);   // set up, settings, remove, country lists, update
    }

    [Fact]
    public void TheReadmeSaysWhatSharingMeansAsTheWindowsDo()
    {
        string readme = Flat(Readme);
        Assert.Contains("So can the Tor Project's servers that Puddle Jumper talks to", readme, StringComparison.Ordinal);
        Assert.Contains("one run by Google and one by BlackBerry", readme, StringComparison.Ordinal);
        Assert.Contains("passes through this PC to the Tor Project's Snowflake server and nowhere else", readme, StringComparison.Ordinal);
        Assert.Contains("10 people at once, no monthly limit, no speed limit, paused while on battery", readme, StringComparison.Ordinal);   // the numbers SetupNotice tells and MainWindow sends
        Assert.Contains("a bridge added later is not noticed", readme, StringComparison.Ordinal);
        Assert.Contains("Switch sharing on", readme, StringComparison.Ordinal);
        Assert.Contains("A pause does not last through a restart of Windows", readme, StringComparison.Ordinal);
        Assert.Contains("it waits at least 3 minutes after it stopped", readme, StringComparison.Ordinal);
        Assert.Contains("it cannot tell one person from another", readme, StringComparison.Ordinal);
        Assert.Contains("is not the traffic of the finished ones", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHostFactsSayWhichNetworkTypesTheLibraryReportsAndHowLongTheProxyWaits()
    {
        string facts = Read("docs/proxy-host-facts.md");
        Assert.Contains("**`open`, `moderate` or `strict`**", facts, StringComparison.Ordinal);
        Assert.Contains("`unrestricted` (now open) and `restricted` (now moderate or strict)", facts, StringComparison.Ordinal);
        Assert.DoesNotContain("then `restricted` or `unrestricted`", facts, StringComparison.Ordinal);
        Assert.Contains("**no sooner than** 3 minutes", facts, StringComparison.Ordinal);
        Assert.DoesNotContain("can take up to about 3 minutes", facts, StringComparison.Ordinal);
        Assert.Contains("connections still open included", facts, StringComparison.Ordinal);
        Assert.Contains("host-metrics-nat-*.txt", facts, StringComparison.Ordinal);
        foreach (string kind in new[] { "open", "moderate", "strict" })
        {
            Assert.True(File.Exists(Repo.File($"tests/PuddleJumper.Core.Tests/TestData/host-metrics-nat-{kind}.txt")), kind);   // the pages the facts file names are there
        }
    }

    [Fact]
    public void NoReadmeOrTestMessageOfThisAppsAreaNamesTheShow()
    {
        string[] files =
        [
            "src/PuddleJumper.App/README.md", "assets/logo-pj/README.md", "assets/logo-malp/README.md", "assets/logo-chappaai/README.md",
            "tests/Test-Chappaai.ps1", "tests/Run-ElevatedTests.ps1", "docs/proxy-host-facts.md",
        ];
        foreach (string file in files)
        {
            if (!File.Exists(Repo.File(file))) { continue; }
            Assert.DoesNotContain("Stargate", Read(file), StringComparison.OrdinalIgnoreCase);
        }
        foreach (string source in Directory.EnumerateFiles(Repo.File("src/PuddleJumper.App"), "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".md", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("Stargate", File.ReadAllText(source), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheElevatedTestRunnersCommentSaysWhatTheLifecycleTestReallyDoes()
    {
        string runner = Read("tests/Run-ElevatedTests.ps1");
        Assert.DoesNotContain("no service, no tor and no proxy touched", runner, StringComparison.Ordinal);
        Assert.Contains("SnowflakeLifecycleWindowsTests", runner, StringComparison.Ordinal);
        Assert.Contains("ChappaaiTest<random>", runner, StringComparison.Ordinal);
        Assert.Contains("talks to the Tor Project's servers", Flat(runner.Replace("#", string.Empty, StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("skipped", runner, StringComparison.Ordinal);
        // the test the comment describes really is the one that makes the throwaway service (a different name would make the comment false)
        string lifecycle = Read("tests/PuddleJumper.Core.Tests/SnowflakeLifecycleWindowsTests.cs");
        Assert.Contains("\"ChappaaiTest\" + Guid.NewGuid()", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("TestRun", lifecycle, StringComparison.Ordinal);   // the real proxy program, with its real servers, not the test-run mode
        Assert.DoesNotContain("{ return; }", lifecycle, StringComparison.Ordinal);   // no pass that is really a skip
    }
}
