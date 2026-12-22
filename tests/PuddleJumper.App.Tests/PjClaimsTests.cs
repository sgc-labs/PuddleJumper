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
            Assert.DoesNotContain("firewall", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);   // behind Learn more, not on show (the word budget)
        }
        w.Apply(new SnowflakeReading { State = ProxyState.PausedByUser, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);
        Assert.DoesNotContain("firewall", w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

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
        Assert.Contains("It does one of three jobs and ends: putting sharing in place or right, settings and country lists.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("The helper does one of three jobs and ends: put sharing in place or right, change its settings, or update its country lists.", ItPage, StringComparison.Ordinal);
        Assert.Equal(3, SnowflakeOperations.Allowlist(AppContext.BaseDirectory).Count);
        // and what Windows Installer starts it for
        Assert.Contains("Windows Installer starts the same helper to get sharing ready at an install or update, and to remove it.", Flat(Readme), StringComparison.Ordinal);
        Assert.Contains("Windows Installer also starts it, as the system, to get sharing ready, update it or remove it.", ItPage, StringComparison.Ordinal);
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
            "| People at once, 1 to 200 or no limit | 10 |", "| Data each month, and spreading it across the month | no limit |", "| Speed | no limit |",
            "| Pause on battery | on |", "| Pause on a connection Windows calls metered (from Windows 10 version 2004) | on, or off on a PC updated from 0.9.0 or 0.8.0 |", "| Keep logs | on |",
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
    public void AppDownloadsOnlyItsOwnUpdateAndOnlyAfterAClick()
    {
        // PRIVACY.md, the IT page and the notes: apart from the status page on this PC, the app asks GitHub for its list of releases, and downloads its own update
        // once it is asked to. No installer or update library, no update code of one, and no other address asked for or other way to the network.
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
        // the addresses the code names: the three pages About opens in the browser when pressed (the legal FAQ), the status page on this PC and the unreachable
        // addresses of a test configuration. The library makes GitHub's addresses from the owner's and the repository's name.
        HashSet<string> named = new(StringComparer.Ordinal)
        {
            AboutWindow.SourceOnline, AboutWindow.LicenceOnline, SafetyAnswers.LegalFaq, "http://127.0.0.1:9/", "ws://127.0.0.1:9/",
        };
        Assert.Equal("https://github.com/sgc-labs/PuddleJumper/releases.atom", ReleaseCheck.Source.Feed.AbsoluteUri);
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
            // only the status page's reader sends requests of its own
            if (Path.GetFileName(file) != "SnowflakeProxy.cs")
            {
                foreach (string network in new[] { "HttpClient", "SocketsHttpHandler", "HttpMessageInvoker", "WebRequest", "WebClient", "TcpClient", "UdpClient", "ClientWebSocket", "new Socket(" })
                {
                    Assert.False(text.Contains(network, StringComparison.Ordinal), $"{Path.GetFileName(file)} names {network}");
                }
            }
        }
        // the library's one way to the network is its reader of releases, and what this app says of a release names no file, program or download
        string[] shared = [.. Directory.EnumerateFiles(Repo.File("lib/sgc-shared/src"), "*.cs", SearchOption.AllDirectories).Where(Built)];
        Assert.Equal(["ReleaseWeb.cs"], shared.Where(f => { string text = File.ReadAllText(f); return text.Contains("HttpClient", StringComparison.Ordinal) || text.Contains("SocketsHttp", StringComparison.Ordinal); }).Select(f => Path.GetFileName(f)!));
        string check = Read("src/PuddleJumper.App/ReleaseCheck.cs");
        foreach (string doing in new[] { "File.", "FileStream", "Process.Start", "ProcessStartInfo", "new Process", "msiexec", ".msi", "/releases/download" })
        {
            Assert.False(check.Contains(doing, StringComparison.Ordinal), $"ReleaseCheck.cs names {doing}");
        }
        // the download and the setup start only where a button is pressed: the line's and About's
        foreach (string call in new[] { ".UpdateAsync()", ".InstallAsync()" })
        {
            Assert.Equal(["AboutWindow.xaml.cs", "UpdateNotice.cs"], shared.Concat(sources).Where(f => File.ReadAllText(f).Contains(call, StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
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
        Assert.Contains("AppDownloadsOnlyItsOwnUpdateAndOnlyAfterAClick", Read("docs/release-puddle-jumper.md"), StringComparison.Ordinal);
        Assert.Contains(ReleaseCheck.Source.Feed.AbsoluteUri, Read("PRIVACY.md"), StringComparison.Ordinal);
        Assert.Contains(ReleaseCheck.Source.Feed.AbsoluteUri, Read("docs/for-it-departments.md"), StringComparison.Ordinal);
        foreach (string host in new[] { "github.com", ReleaseSource.ApiHost, "release-assets.githubusercontent.com" }) { Assert.Contains($"| `{host}` | TCP 443 |", Read("docs/for-it-departments.md"), StringComparison.Ordinal); }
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
        // the document quotes the progress window's no-break space as a plain one
        string putBack = ElevatedRunner.PutBack.Replace('\u00A0', ' ');
        Assert.Contains("\"" + putBack + "\"", design, StringComparison.Ordinal);
    }

    /// <summary>
    /// #311: sharing pauses on a connection Windows marks as metered, and Windows often does not mark a phone's hotspot. So no page and no text of a window gives a
    /// hotspot as an example of where it pauses: wherever one is named, the same line says to set that in Windows, or that it was not tried.
    /// And the address a site sees is a Tor server's, said so ("a Tor address" can be read as the reader's own).
    /// </summary>
    [Fact]
    public void NoPageOrWindowPromisesAPauseOnAPhonesHotspot()
    {
        string root = Path.GetFullPath(Repo.File("README.md") + "/..");
        char s = Path.DirectorySeparatorChar;
        bool Ours(string f) => !f.Contains($"{s}obj{s}", StringComparison.Ordinal) && !f.Contains($"{s}bin{s}", StringComparison.Ordinal) && !f.Contains($"{s}audit{s}", StringComparison.Ordinal);
        List<string> files = [Path.Combine(root, "README.md"), Path.Combine(root, "PRIVACY.md"), Path.Combine(root, "SECURITY.md"), Path.Combine(root, "CHANGELOG.md"), Path.Combine(root, "CONTRIBUTING.md")];
        files.AddRange(Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories).Where(Ours));
        foreach (string kind in (string[])["*.cs", "*.xaml", "*.md"]) { files.AddRange(Directory.EnumerateFiles(Path.Combine(root, "src"), kind, SearchOption.AllDirectories).Where(Ours)); }
        List<string> wrong = [];
        HashSet<string> named = new(StringComparer.Ordinal);
        foreach (string file in files)
        {
            foreach (string line in File.ReadLines(file))
            {
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)) { continue; }   // a comment is not read by a person who uses the app
                if (line.Contains("hotspot", StringComparison.OrdinalIgnoreCase)) { named.Add(Path.GetRelativePath(root, file).Replace(s, '/')); }
                if (PromisesAHotspot(line) || line.Contains("a Tor address", StringComparison.OrdinalIgnoreCase)) { wrong.Add(Path.GetRelativePath(root, file) + ": " + line.Trim()); }
            }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        foreach (string page in (string[])["src/PuddleJumper.App/SettingsWindow.xaml.cs", "docs/design/puddle-jumper-design.md", "docs/proxy-host-facts.md"]) { Assert.Contains(page, named); }   // it reads the lines it is for

        // the tip stands once, in the note behind the switch's "i"
        Assert.StartsWith("Pauses when Windows calls the connection metered.", SettingsWindow.MeteredHelp, StringComparison.Ordinal);
        Assert.EndsWith("For a phone's hotspot, set that in Windows' Wi-Fi settings.", SettingsWindow.MeteredHelp, StringComparison.Ordinal);
        Assert.Contains("The sites they visit see a Tor server's address, not yours.", Read("README.md"), StringComparison.Ordinal);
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
}
