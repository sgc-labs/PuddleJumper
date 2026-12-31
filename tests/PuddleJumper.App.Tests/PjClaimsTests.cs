// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the README and the design pages promise about privacy, the network and the helper, held to the code.
/// </summary>
public sealed partial class PjClaimsTests
{
    private static string Read(string relative) => File.ReadAllText(Repo.File(relative));

    private static string Readme => Read("src/PuddleJumper.App/README.md");

    private static string ItPage => Flat(Read("docs/for-it-departments.md"));

    /// <summary>Text with every run of white space (line ends, the indent of a wrapped bullet) as one space, so a sentence is found wherever the file wraps it.</summary>
    private static string Flat(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    [Fact]
    public void ReadmeHasNoOldNameNotesAndTheMarkKeepsItsPace()
    {
        string readme = Readme;
        Assert.DoesNotContain("working name", readme, StringComparison.OrdinalIgnoreCase);   // the name was decided
        Assert.DoesNotContain("#173", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("stars drifting", readme, StringComparison.OrdinalIgnoreCase);   // the moving mark has snow falling behind the ring; stars are only in the still one
        Assert.Equal(TimeSpan.FromSeconds(12), PuddleJumper.App.PuddleJumperMark.CycleLength);
        Assert.Contains("Puddle Jumper is a pre-release.", Read("README.md"), StringComparison.Ordinal);   // the status line names no version, so it holds before and after a release
    }

    [Fact]
    public void ReadmeSaysStopSharingOnAVpnAsTorAsksAndAppWontCheck()
    {
        // the Tor Project's page for Snowflake volunteers asks them not to run a proxy while connected to a VPN (some countries censor VPN servers)
        string readme = Flat(Read("README.md"));
        Assert.Contains("Stop sharing while a VPN is connected.", readme, StringComparison.Ordinal);   // a button the app has (Stop sharing)
        // a stop is kept on file, so a VPN that connects at sign-in does not have sharing back on
        Assert.Contains("**Stop sharing** keeps it off until you start it again", readme, StringComparison.Ordinal);
        Assert.Contains("Press Stop sharing before you go. It stays off, even after a restart.", readme, StringComparison.Ordinal);
        Assert.Contains("The sharing program keeps a stop on file, so it stays off through a restart.", Flat(Readme), StringComparison.Ordinal);
        // not a block and no detection: what a VPN does differs, and the app cannot tell reliably
        Assert.Contains("It does not look for a VPN", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("the Tor Project asks volunteers not to share while connected to a VPN. Puddle Jumper says so in short under Learn more, but does not check for one.", ItPage, StringComparison.Ordinal);
        // the window says it too, for a person who never reads a page
        Assert.StartsWith("Stop sharing while a VPN is connected.", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.EndsWith("Press Start sharing afterwards.", SnowflakeSummary.VpnMore, StringComparison.Ordinal);   // it does not come back by itself
        Assert.Contains("the sentence about a VPN follows under Learn more", Flat(Read("docs/release-puddle-jumper.md")), StringComparison.Ordinal);   // the live run tells the tester to read it in the real window
        Assert.Contains("`SnowflakeSummary.VpnMore`", Read("docs/proxy-host-facts.md"), StringComparison.Ordinal);
        // no reason of our own in the window: only what to do, and that sharing does not come back by itself
        Assert.DoesNotContain("guess", SnowflakeSummary.VpnMore, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheAddressSentenceClaimsNoMoreThanTheCode()
    {
        string s = SnowflakeSummary.AddressesMore;
        Assert.StartsWith("Your firewall may show addresses you do not know.", s, StringComparison.Ordinal);   // only as what the person sees on screen
        Assert.EndsWith("Many are people you are helping.", s, StringComparison.Ordinal);   // many, not all: the servers sharing uses are among them, and the README names both
        foreach (string word in new[] { "proxy", "Snowflake", "visitor", "relay", "broker", "bridge", "service", "NAT", "Stargate", "gate", "encrypt", "never", "always", "no one", "nobody", "many addresses" })
        {
            Assert.DoesNotContain(word, s, StringComparison.OrdinalIgnoreCase);   // nothing the code does not prove: not "encrypted", not "never kept", not a count of addresses
        }
        // these Contains pin the wording on purpose; the banned words above and the README checks are what guard the claim
        Assert.DoesNotContain("\"", s, StringComparison.Ordinal);   // no quoted word: the quoted-sentence test treats those as app wording
    }

    [Fact]
    public void ThePagesAgreeOnTheAddresses()
    {
        Assert.Contains("`...\\sgc-setup.txt`, `sgc-snowflake.exe`", ItPage, StringComparison.Ordinal);   // the program's real name, as the host's file is called
        Assert.Contains("It keeps no list of the people you help.", Flat(Read("PRIVACY.md")), StringComparison.Ordinal);
        Assert.Contains("There is no list of the people helped.", ItPage, StringComparison.Ordinal);
        Assert.Contains("It sees counts, never who the people are.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("has not been seen in a live Resource Monitor or firewall log", Flat(Read("docs/proxy-host-facts.md")), StringComparison.Ordinal);   // what was and was not checked
        Assert.DoesNotContain("**Resource Monitor**", Readme, StringComparison.Ordinal);   // bold names in the README must be real buttons
        Assert.Contains(SnowflakeSummary.AddressesMore, Flat(Read("docs/design/puddle-jumper-design.md")), StringComparison.Ordinal);
        Assert.Contains("The app's words for it are `SnowflakeSummary.AddressesMore`.", Read("docs/proxy-host-facts.md"), StringComparison.Ordinal);   // the facts page names the source
        Assert.Contains("The sharing program does not browse or open your files", Flat(Read("README.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadmeNamesAsManyHelperJobsAsTheAllowlistHas()
    {
        Assert.DoesNotContain("only those three things", Flat(Readme), StringComparison.Ordinal);
        Assert.DoesNotContain("It does only those", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("It does one of two jobs and ends: putting sharing in place or right, and changing settings.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("The helper does one of two jobs and ends: put sharing in place or right, or change its settings.", ItPage, StringComparison.Ordinal);
        Assert.Equal(2, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);
        // and what Windows Installer starts it for
        Assert.Contains("Windows Installer starts the same helper to get sharing ready at an install or update, and to remove it.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("Windows Installer also starts it, as the system, to get sharing ready, update it or remove it.", ItPage, StringComparison.Ordinal);
    }

    [Fact]
    public void HostFactsGiveNatTypesAndTheProxyWait()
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
            "src/PuddleJumper.App/README.md", "assets/logo-pj/README.md",
            "tests/Run-ElevatedTests.ps1", "docs/proxy-host-facts.md",
        ];
        foreach (string file in files)
        {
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
    public void ElevatedRunnerCommentMatchesTheLifecycleTest()
    {
        string runner = Read("tests/Run-ElevatedTests.ps1");
        Assert.DoesNotContain("no service, no tor and no proxy touched", runner, StringComparison.Ordinal);
        Assert.Contains("SnowflakeLifecycleWindowsTests", runner, StringComparison.Ordinal);   // the elevated run includes it
        Assert.Contains("ChappaaiTest<random>", runner, StringComparison.Ordinal);
        Assert.Contains("talks to the Tor Project's servers", Flat(runner.Replace("#", string.Empty, StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Contains("skipped", runner, StringComparison.Ordinal);
        // the test the comment describes really is the one that makes the throwaway service (a different name would make the comment false)
        string lifecycle = Read("tests/PuddleJumper.Core.Tests/SnowflakeLifecycleWindowsTests.cs");
        Assert.Contains("\"ChappaaiTest\" + Guid.NewGuid()", lifecycle, StringComparison.Ordinal);
        Assert.DoesNotContain("TestRun", lifecycle, StringComparison.Ordinal);   // the real proxy program, with its real servers, not the test-run mode
        Assert.DoesNotContain("{ return; }", lifecycle, StringComparison.Ordinal);   // no pass that is really a skip
    }

    [Fact]
    public void NoticesTableMatchesTheGoModuleCount()
    {
        // the list is made from the program's build information; the table's count is written by hand
        string notices = Read("THIRD-PARTY-NOTICES.md");
        string listed = System.Text.RegularExpressions.Regex.Match(notices, @"\): (\d+) Go modules and Go itself").Groups[1].Value;
        string summed = System.Text.RegularExpressions.Regex.Match(notices, @"Snowflake proxy, Go and (\d+) Go modules").Groups[1].Value;
        Assert.NotEqual(string.Empty, listed);
        Assert.Equal(listed, summed);
    }

    /// <summary>#250: four documents that did not match the code now say what it does.</summary>
    [Fact]
    public void DocumentsSayWhatTheCodeDoes()
    {
        string privacy = Flat(Read("PRIVACY.md"));
        Assert.Contains("The network check runs when sharing starts and once a day. It sends your PC's network addresses to the Tor Project's server that matches people with volunteers, including the ones used only inside your home.", privacy, StringComparison.Ordinal);
        Assert.Contains("two files that are about 1.3 MB at most together", privacy, StringComparison.Ordinal);   // crashlog.go: 256 KB moved aside, the last 1 MB of each kept when scrubbed
        Assert.DoesNotContain("0.5 MB", privacy, StringComparison.Ordinal);
        // the removal goes on past a helper that could not end it, and Windows then deletes the service, the only thing that starts it
        Assert.Contains("the removal fails and Puddle Jumper stays: restart Windows, then remove it again. In rare cases the sharing program keeps running although Windows says it stopped. "
            + "It then ends when Windows restarts, but its folder can stay: setup's last page says where it is.", privacy, StringComparison.Ordinal);
        string package = Read("installer/Package.wxs");
        Assert.Matches("PjRemoveSharingOnUninstall\"[^>]*Return=\"ignore\"", package);
        Assert.Contains("<DeleteServices Condition=\"REMOVE=&quot;ALL&quot;", package, StringComparison.Ordinal);
        string readme = Readme;
        Assert.DoesNotContain("never run as an administrator", readme, StringComparison.Ordinal);
        Assert.Contains("A copy started with administrator rights tries to start itself again without them, unless UAC is off", readme, StringComparison.Ordinal);
        string design = Read("docs/design/puddle-jumper-design.md");
        Assert.DoesNotContain("The changes were put back. Try again.", design, StringComparison.Ordinal);
        // the document quotes the progress window's no-break space as a plain one
        string putBack = ElevatedRunner.PutBack.Replace('\u00A0', ' ');
        Assert.Contains("\"" + putBack + "\"", design, StringComparison.Ordinal);
    }

    private static bool PromisesAHotspot(string line) => line.Contains("hotspot", StringComparison.OrdinalIgnoreCase)
        && (System.Text.RegularExpressions.Regex.IsMatch(line, @"(such as|like|for example|including)[^.:]{0,30}hotspot", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            || !(line.Contains("set that in Windows' Wi-Fi settings", StringComparison.Ordinal) || line.Contains("nothing promises a pause there", StringComparison.Ordinal)
            || line.Contains("Not tried", StringComparison.Ordinal) || line.Contains("not been tried", StringComparison.Ordinal)));

    [Theory]
    [InlineData("- Can pause on a limited-data connection, such as a phone's hotspot", true)]
    [InlineData("A connection Windows calls metered, such as some phone hotspots.", true)]
    [InlineData("It pauses on a phone's hotspot.", true)]
    [InlineData("For a phone's hotspot, set that in Windows' Wi-Fi settings.", false)]
    [InlineData("It pauses on a connection Windows marks as metered.", false)]
    public void TheHotspotCheckSeesAPromise(string line, bool promises) => Assert.Equal(promises, PromisesAHotspot(line));

    /// <summary>
    /// #261: one word for each job. "Install" is the installer's job, "set up" turns sharing on (two words as a verb), and "setup" is only the noun for the setup window.
    /// So no "set-up", no "setup" used as a verb, and no "set up Puddle Jumper" (Puddle Jumper is installed; sharing is set up).
    /// </summary>
    [Fact]
    public void EveryJobHasOneWordInTheDocuments()
    {
        string root = Path.GetFullPath(Repo.File("README.md") + "/..");
        var files = new List<string> { "README.md", "PRIVACY.md", "SECURITY.md", "CHANGELOG.md" };
        files.AddRange(Directory.EnumerateFiles(Path.Join(root, "docs"), "*.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "audit" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)));
        files.AddRange(Directory.EnumerateFiles(Path.Join(root, "src"), "README.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)));
        Assert.True(files.Count > 10);
        var mixed = new System.Text.RegularExpressions.Regex(
            @"set-up|\bto setup\b|\bsetup (it|sharing|again)\b|\bset up (Puddle Jumper|the app|the installer)\b|\binstall(s|ing)? sharing\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        foreach (string file in files.Where(f => File.Exists(Path.Join(root, f))))
        {
            string text = Flat(File.ReadAllText(Path.Join(root, file)));
            var hit = mixed.Match(text);
            Assert.False(hit.Success, file + ": \"" + hit.Value + "\" mixes the words for installing, setting up sharing and the setup window");
        }
    }
}
