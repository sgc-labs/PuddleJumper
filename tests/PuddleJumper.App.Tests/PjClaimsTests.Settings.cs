// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

public sealed partial class PjClaimsTests
{
    [Fact]
    public void ThePagesSayWhatTheLogsSwitchIsAndWhatItTurnsOff()
    {
        // this check lived in the shared library's PrivacySwitchTests until the split (sgc-labs/sgc-shared 3754a95) and was
        // removed there with nothing in its place; it now names the switch as Settings shows it ("Keep logs"), not its earlier name
        string readme = Flat(Readme);
        string settings = Read("src/PuddleJumper.App/SettingsWindow.xaml");
        Assert.Matches("<TextBlock x:Name=\"ALogsWords\" Text=\"Keep logs\"", settings);   // what is seen beside it
        Assert.Matches("<d:Switch x:Name=\"AKeepLogs\"[^>]* AutomationProperties.Name=\"Keep logs\"", settings);   // what is heard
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
        List<string> files = [Path.Join(root, "README.md"), Path.Join(root, "PRIVACY.md"), Path.Join(root, "SECURITY.md"), Path.Join(root, "CHANGELOG.md"), Path.Join(root, "CONTRIBUTING.md")];
        files.AddRange(Directory.EnumerateFiles(Path.Join(root, "docs"), "*.md", SearchOption.AllDirectories).Where(Ours));
        foreach (string kind in (string[])["*.cs", "*.xaml", "*.md"]) { files.AddRange(Directory.EnumerateFiles(Path.Join(root, "src"), kind, SearchOption.AllDirectories).Where(Ours)); }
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
        foreach (string page in (string[])["src/PuddleJumper.App/SettingsWindow.Form.cs", "docs/design/puddle-jumper-design.md", "docs/proxy-host-facts.md"]) { Assert.Contains(page, named); }   // it reads the lines it is for

        // the tip stands once, in the note behind the switch's "i"
        Assert.StartsWith("Pauses when Windows calls the connection metered.", SettingsWindow.MeteredHelp, StringComparison.Ordinal);
        Assert.EndsWith("For a phone's hotspot, set that in Windows' Wi-Fi settings.", SettingsWindow.MeteredHelp, StringComparison.Ordinal);
        Assert.Contains("The sites they visit see a Tor server's address, not yours.", Read("README.md"), StringComparison.Ordinal);
    }
}
