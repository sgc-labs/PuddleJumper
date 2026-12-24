// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

public sealed partial class PjClaimsTests
{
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
            Assert.Equal(["AboutWindow.Update.cs", "UpdateNotice.cs"], shared.Concat(sources).Where(f => File.ReadAllText(f).Contains(call, StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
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
}
