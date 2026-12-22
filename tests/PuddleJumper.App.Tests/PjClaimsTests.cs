// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the README and the design pages promise about privacy, the network and the helper, held to the code.
/// </summary>
public sealed class PjClaimsTests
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
    public void ReadmeSaysPauseSharingOnAVpnAsTorAsksAndAppWontCheck()
    {
        // the Tor Project's page for Snowflake volunteers asks them not to run a proxy while connected to a VPN (some countries censor VPN servers)
        string readme = Flat(Read("README.md"));
        Assert.Contains("Pause sharing while a VPN is connected, as the Tor Project asks.", readme, StringComparison.Ordinal);   // a button the app has (Pause sharing)
        // a pause ends when Windows restarts: the advice says so
        Assert.Contains("Pausing does not last past a restart: sharing starts again", readme, StringComparison.Ordinal);
        Assert.Contains("Sharing starts again when Windows does, paused or not.", Flat(Readme), StringComparison.Ordinal);
        // not a block and no detection: what a VPN does differs, and the app cannot tell reliably
        Assert.Contains("It does not look for a VPN", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("the Tor Project asks volunteers not to share while connected to a VPN. Puddle Jumper says so in short under Learn more, but does not check for one.", ItPage, StringComparison.Ordinal);
        // the window says it too, for a person who never reads a page
        Assert.Contains("pause sharing while the VPN is connected", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("Tor Project asks", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("the VPN is connected", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
        Assert.Contains("the sentence about a VPN follows under Learn more", Flat(Read("docs/release-puddle-jumper.md")), StringComparison.Ordinal);   // the live run tells the tester to read it in the real window
        Assert.Contains("`SnowflakeSummary.VpnMore`", Read("docs/proxy-host-facts.md"), StringComparison.Ordinal);
        // no reason of our own in the window: only what the Tor Project asks and what a pause lasts for
        Assert.DoesNotContain("guess", SnowflakeSummary.VpnMore, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("A pause lasts until you press Start sharing or this PC restarts.", SnowflakeSummary.VpnMore, StringComparison.Ordinal);
    }

    [Fact]
    public void VpnAdviceInLearnMoreNotTheHeadlineAndInTheDesign() => Sta.Run(() =>
    {
        var w = new PuddleJumper.App.MainWindow();
        w.Apply(new SnowflakeReading { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, NatType = "open" }, DateTimeOffset.Now);
        Assert.Contains(SnowflakeSummary.VpnMore, w.ADetails.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("VPN", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);
        w.Close();
        Assert.Contains(SnowflakeSummary.VpnMore, Flat(Read("docs/design/puddle-jumper-design.md")), StringComparison.Ordinal);
    });

    // what a person sees in Resource Monitor or a firewall's log. One string in code (SnowflakeSummary.AddressesMore) is what the window says; the README and the design
    // page say it in their own words, so the parts of the claim are held in each.
    [Fact]
    public void AddressHelpIsUnderLearnMoreOnlyWhileSharing() => Sta.Run(() =>
    {
        var w = new PuddleJumper.App.MainWindow();
        foreach (int people in (int[])[0, 3])
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, NatType = "open", ClientsNow = people }, DateTimeOffset.Now);
            Assert.Contains(SnowflakeSummary.AddressesMore, w.ADetails.Text, StringComparison.Ordinal);   // the screen reader reads ADetails.Text, so it reads the same words
            Assert.DoesNotContain("Resource Monitor", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);   // behind Learn more, not on show (the word budget)
        }
        w.Apply(new SnowflakeReading { State = ProxyState.PausedByUser, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);
        Assert.DoesNotContain("Resource Monitor", w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheAddressSentenceClaimsNoMoreThanTheCode()
    {
        string s = SnowflakeSummary.AddressesMore;
        Assert.Contains("Resource Monitor", s, StringComparison.Ordinal);   // only as what the person sees on screen
        Assert.Contains("firewall's log", s, StringComparison.Ordinal);
        Assert.Contains("addresses you do not recognise", s, StringComparison.Ordinal);
        Assert.Contains("Many will be the people being helped and the servers that help people find you or pass their traffic on", s, StringComparison.Ordinal);   // not only people; the companies are named on About and in setup
        Assert.Contains("normal for sharing like this", s, StringComparison.Ordinal);
        Assert.Contains("The sharing program does not browse or open your files", s, StringComparison.Ordinal);   // scoped to the program, not to every address on screen
        Assert.Contains("does not show who they are", s, StringComparison.Ordinal);   // the host exposes no address
        Assert.Contains("does not save a list of them", s, StringComparison.Ordinal);   // state.json holds counts only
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
        Assert.Contains("Resource Monitor", Read("docs/release-notes-puddle-jumper-0.9.0.md"), StringComparison.Ordinal);
        Assert.Contains("SnowflakeSummary.AddressesMore", Read("docs/release-notes-puddle-jumper-0.9.0.md"), StringComparison.Ordinal);   // the evidence row names the source
        Assert.Contains("The sharing program does not browse or open your files", Flat(Read("README.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadmeNamesAsManyHelperJobsAsTheAllowlistHas()
    {
        Assert.DoesNotContain("only those three things", Flat(Readme), StringComparison.Ordinal);
        Assert.DoesNotContain("It does only those", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("It does one of five jobs and ends: the first start, settings, removal, country lists and updating the sharing program.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("The helper does one of five jobs and ends: set sharing up, change its settings, remove it, update its country lists or update its program.", ItPage, StringComparison.Ordinal);
        Assert.Equal(5, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);   // the first start, settings, remove, country lists, update
    }

    [Fact]
    public void ThePagesSayWhatSharingMeansAsTheWindowsDo()
    {
        string readme = Flat(Readme);
        string privacy = Flat(Read("PRIVACY.md"));
        Assert.Contains("- The Tor Project's servers:", privacy, StringComparison.Ordinal);
        Assert.Contains("one run by Google and one by BlackBerry", privacy, StringComparison.Ordinal);
        Assert.Contains("It goes to the Tor Project's Snowflake server and nowhere else.", privacy, StringComparison.Ordinal);
        // the numbers SetupNotice tells and MainWindow sends
        foreach (string row in new[]
        {
            "| People at once, 1 to 200 or no limit | 10 |", "| Data each month, and spreading it across the month | no limit |", "| Speed (not on Windows Home) | no limit |",
            "| Pause on battery | on |", "| Pause on a connection Windows calls metered (from Windows 10 version 2004) | on, or off on a PC updated from an earlier version |", "| Keep logs | on |",
        })
        {
            Assert.Contains(row, ItPage, StringComparison.Ordinal);
        }
        Assert.Contains("A bridge added later is not noticed.", readme, StringComparison.Ordinal);
        Assert.Contains("it waits at least 3 minutes from when it stopped", readme, StringComparison.Ordinal);
        Assert.Contains("The app cannot tell one person from another.", readme, StringComparison.Ordinal);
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
    public void AppFetchesOnlyTheReleaseListAndNoDownloads()
    {
        // PRIVACY.md, the IT page and the notes: apart from the status page on this PC, the app's one request is GitHub's list of releases, and it downloads
        // and installs nothing. No installer or update library, no update code of one, and no other address asked for or other way to the network.
        foreach (string projectFile in new[] { "src/PuddleJumper.App/PuddleJumper.App.csproj", "src/PuddleJumper.Core/PuddleJumper.Core.csproj" })
        {
            string project = Read(projectFile);
            foreach (string library in new[] { "Velopack", "Squirrel", "NetSparkle", "AutoUpdater", "WixToolset" })
            {
                Assert.DoesNotContain(library, project, StringComparison.OrdinalIgnoreCase);
            }
        }
        string separator = Path.DirectorySeparatorChar.ToString();
        bool Built(string f) => !f.Contains(separator + "obj" + separator, StringComparison.Ordinal) && !f.Contains(separator + "bin" + separator, StringComparison.Ordinal);
        string[] folders = ["src/PuddleJumper.App", "src/PuddleJumper.Core"];
        string[] sources = [.. folders
            .SelectMany(d => Directory.EnumerateFiles(Repo.File(d), "*.cs", SearchOption.AllDirectories)).Where(Built)];
        Assert.Contains(sources, f => Path.GetFileName(f) == "ReleaseFeed.cs");
        // the addresses the code names: the list of releases, the three pages About opens in the browser when pressed (the legal FAQ), the status page on this PC, the unreachable
        // addresses of a test configuration, and Atom's name for itself (a name, never asked for)
        HashSet<string> named = new(StringComparer.Ordinal)
        {
            ReleaseFeed.Address, AboutWindow.SourceOnline, AboutWindow.LicenceOnline, SafetyAnswers.LegalFaq, "http://www.w3.org/2005/Atom", "http://127.0.0.1:9/", "ws://127.0.0.1:9/",
        };
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/releases.atom", ReleaseFeed.Address);
        Assert.Equal(AboutWindow.SourceOnline + "/releases", RefusalFixes.DownloadPage);   // the page opened is fixed, never taken from the list
        foreach (string file in sources)
        {
            string text = File.ReadAllText(file);
            string code = string.Join('\n', text.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));   // a comment that quotes "https://" asks for nothing
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, "\"(?:https?|wss?)://[^\"]*\""))
            {
                string address = m.Value.Trim('"');
                Assert.True(named.Contains(address) || address.StartsWith("http://127.0.0.1:{", StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} names {address}");
            }
            // only the status page's reader and the list's reader send requests
            if (Path.GetFileName(file) is not ("SnowflakeProxy.cs" or "ReleaseFeed.cs"))
            {
                foreach (string network in new[] { "HttpClient", "SocketsHttpHandler", "HttpMessageInvoker", "WebRequest", "WebClient", "TcpClient", "UdpClient", "ClientWebSocket", "new Socket(" })
                {
                    Assert.False(text.Contains(network, StringComparison.Ordinal), $"{Path.GetFileName(file)} names {network}");
                }
            }
        }
        // what reads and handles the list only reads it: no file written, no program started, nothing installed
        foreach (string file in new[] { "src/PuddleJumper.Core/ReleaseFeed.cs", "src/PuddleJumper.App/ReleaseCheck.cs" })
        {
            string text = Read(file);
            foreach (string doing in new[] { "File.", "FileStream", "Directory.", "Process", "msiexec", ".exe", ".msi", "/releases/download" })
            {
                Assert.False(text.Replace("DtdProcessing", "", StringComparison.Ordinal).Replace("IgnoreProcessingInstructions", "", StringComparison.Ordinal)
                    .Contains(doing, StringComparison.Ordinal), $"{file} names {doing}");
            }
        }
        foreach (string file in sources.Where(f => f.Contains(separator + "PuddleJumper.App" + separator, StringComparison.Ordinal)))
        {
            // the clean-up of what the 0.8.0 beta left in a profile is named after that release's installer; it has no update code (checked below)
            string text = File.ReadAllText(file).Replace("VelopackLeftovers", "", StringComparison.Ordinal).Replace("EarlierVelopackAppId", "", StringComparison.Ordinal);
            foreach (string update in new[] { "Velopack", "UpdateManager", "GithubSource", "SimpleWebSource", "DownloadUpdatesAsync", "CheckForUpdates" })
            {
                Assert.False(text.Contains(update, StringComparison.Ordinal), $"{Path.GetFileName(file)} names {update}");
            }
        }
        string cleanUp = Read("lib/sgc-shared/src/Sgc.Core/VelopackLeftovers.cs");
        foreach (string update in new[] { "using Velopack", "UpdateManager", "GithubSource", "SimpleWebSource", "DownloadUpdatesAsync", "CheckForUpdates" }) { Assert.DoesNotContain(update, cleanUp, StringComparison.Ordinal); }
        Assert.DoesNotContain("Velopack", Read("lib/sgc-shared/src/Sgc.Core/Sgc.Core.csproj"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AppFetchesOnlyTheReleaseListAndNoDownloads", Read("docs/release-puddle-jumper.md"), StringComparison.Ordinal);
        Assert.Contains(ReleaseFeed.Address, Read("PRIVACY.md"), StringComparison.Ordinal);
        Assert.Contains(ReleaseFeed.Address, Read("docs/for-it-departments.md"), StringComparison.Ordinal);
        Assert.DoesNotContain("no update check", Read("PRIVACY.md"), StringComparison.OrdinalIgnoreCase);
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

    [Fact]
    public void ThePagesSayWhatTheLogsSwitchIsAndWhatItTurnsOff()
    {
        // this check lived in the shared library's PrivacySwitchTests until the split (sgc-labs/sgc-shared 3754a95) and was
        // removed there with nothing in its place; it now names the switch as Settings shows it ("Keep logs"), not its earlier name
        string readme = Flat(Readme);
        Assert.Contains("Content=\"Keep logs\"", Read("src/PuddleJumper.App/SettingsWindow.xaml"), StringComparison.Ordinal);
        Assert.True(new SnowflakeSettings(10, 2000, 0, 1, false, true).KeepLogs);   // on by default
        Assert.Contains("**Keep logs** in Settings turns the logs off.", ItPage, StringComparison.Ordinal);
        foreach (string file in new[] { @"data\snowflake.log`", "`snowflake.log.1`", @"data\crash.log`", "`crash.log.1`", @"support\support.log`" }) { Assert.Contains(file, ItPage, StringComparison.Ordinal); }
        Assert.Contains("writes `KeepLogs=0` to `snowflake.conf` when it is off", readme, StringComparison.Ordinal);
        Assert.Contains("KeepLogs=0", SnowflakeConf.Write(new SnowflakeSettings(10, 2000, 0, 1, false, true, KeepLogs: false)), StringComparison.Ordinal);
        Assert.DoesNotContain("KeepLogs", SnowflakeConf.Write(new SnowflakeSettings(10, 2000, 0, 1, false, true)), StringComparison.Ordinal);
        Assert.Contains("`" + SupportLogOption.Name + " " + SupportLogOption.Off + "`", readme, StringComparison.Ordinal);
        Assert.Contains("**Keep logs** in Settings turns the logs and the note off.", Read("PRIVACY.md"), StringComparison.Ordinal);
        Assert.DoesNotContain("There is no switch here yet", readme, StringComparison.Ordinal);
        Assert.DoesNotContain("Keep logs to help fix problems", readme, StringComparison.Ordinal);
    }

    /// <summary>#250: four documents that did not match the code now say what it does.</summary>
    [Fact]
    public void DocumentsSayWhatTheCodeDoes()
    {
        string privacy = Flat(Read("PRIVACY.md"));
        Assert.Contains("The network check runs when sharing starts and once a day. It sends your PC's network addresses to the Tor Project's server that matches people with volunteers, including the ones used only inside your home.", privacy, StringComparison.Ordinal);
        Assert.Contains("two files that are about 1.3 MB at most together", privacy, StringComparison.Ordinal);   // crashlog.go: 256 KB moved aside, the last 1 MB of each kept when scrubbed
        Assert.DoesNotContain("0.5 MB", privacy, StringComparison.Ordinal);
        string readme = Readme;
        Assert.DoesNotContain("never run as an administrator", readme, StringComparison.Ordinal);
        Assert.Contains("A copy started with administrator rights tries to start itself again without them, unless UAC is off", readme, StringComparison.Ordinal);
        string design = Read("docs/design/puddle-jumper-design.md");
        Assert.DoesNotContain("The changes were put back. Try again.", design, StringComparison.Ordinal);
        Assert.Contains("\"" + ElevatedRunner.PutBack.Replace('\u00A0', ' ') + "\"", design, StringComparison.Ordinal);   // the words the progress window shows (the document quotes its no-break space as a plain one)
    }

    /// <summary>
    /// #261: one word for each job. "Install" is the installer's job, "set up" turns sharing on (two words as a verb), and "setup" is only the noun for the setup window.
    /// So no "set-up", no "setup" used as a verb, and no "set up Puddle Jumper" (Puddle Jumper is installed; sharing is set up).
    /// </summary>
    [Fact]
    public void EveryJobHasOneWordInTheDocuments()
    {
        string root = Path.GetFullPath(Repo.File("README.md") + "/..");
        var files = new List<string> { "README.md", "PRIVACY.md", "SECURITY.md", "CHANGELOG.md" };
        files.AddRange(Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "audit" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)));
        files.AddRange(Directory.EnumerateFiles(Path.Combine(root, "src"), "README.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)));
        Assert.True(files.Count > 10);
        var mixed = new System.Text.RegularExpressions.Regex(
            @"set-up|\bto setup\b|\bsetup (it|sharing|again)\b|\bset up (Puddle Jumper|the app|the installer)\b|\binstall(s|ing)? sharing\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        foreach (string file in files.Where(f => File.Exists(Path.Combine(root, f))))
        {
            string text = Flat(File.ReadAllText(Path.Combine(root, file)));
            var hit = mixed.Match(text);
            Assert.False(hit.Success, file + ": \"" + hit.Value + "\" mixes the words for installing, setting up sharing and the setup window");
        }
    }

    /// <summary>#261: the words the app itself uses say "set up sharing", not "set up Puddle Jumper".</summary>
    [Fact]
    public void TheAppSaysSetUpSharing()
    {
        Assert.Equal("Start sharing?", SetupNotice.Heading);
        Assert.Equal("Before you start sharing in Puddle Jumper", SetupNotice.WindowTitle);
        Assert.Equal("Starts sharing. Windows asks for your permission next.", SetupNotice.SetUpHelp);
        Assert.Equal("Does not start sharing. Nothing is changed.", SetupNotice.CancelHelp);
    }
}
