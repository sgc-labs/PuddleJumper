// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;

namespace PuddleJumper.App.Tests;

/// <summary>
/// <c>SHA256SUMS.txt</c> lists every program in the setup program and our .dll files beside them, each taken out of the setup program itself: the script that makes it, and the release page's
/// command for it. The script is run on a real setup program by hand (it needs WiX's tool, msiexec and the real build); these tests keep it and the page in step (the five names are checked against the script and the page, not against the setup program itself).
/// </summary>
public sealed class PjReleaseSumsTests
{
    private static readonly string[] Programs = ["PuddleJumper.App.exe", "PuddleJumper.Elevated.exe", "PuddleJumper.Elevated.Helper.exe", "sgc-snowflake.exe", "PuddleJumper.Setup.exe"];

    [Fact]
    public void TheScriptListsExactlyTheFivePrograms()
    {
        string script = File.ReadAllText(Repo.File("tools/Get-ReleaseSums.ps1"));
        string line = script.Split('\n').Single(l => l.StartsWith("$Programs = ", StringComparison.Ordinal));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(line, "'([^']+)'").Select(m => m.Groups[1].Value)];
        Assert.Equal(Programs, named);
        // taken out of the setup program itself (WiX's own tool, then the MSI's administrative extraction), installing nothing, and refusing when a program is missing or doubled
        Assert.Contains("burn extract", script, StringComparison.Ordinal);
        Assert.Contains("msiexec", script, StringComparison.Ordinal);
        Assert.Contains("'/a'", script, StringComparison.Ordinal);
        Assert.Contains("must hold exactly one", script, StringComparison.Ordinal);
    }

    /// <summary>Runs the script on a file that is no setup program, so it always fails; gives all it said.</summary>
    private static string RunOnNoSetupProgram(string setup, params string[] extra)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(setup)!,
        };
        foreach (string a in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Repo.File("tools/Get-ReleaseSums.ps1"), "-Setup", setup, .. extra]) { start.ArgumentList.Add(a); }
        _ = start.Environment.Remove("PSModulePath");   // one inherited from PowerShell 7 hides Get-FileHash from Windows PowerShell
        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string said = process.StandardOutput.ReadToEnd() + error.GetAwaiter().GetResult();
        Assert.True(process.WaitForExit(TimeSpan.FromMinutes(2)), "the script did not finish");
        Assert.NotEqual(0, process.ExitCode);
        return System.Text.RegularExpressions.Regex.Replace(said, @"\s+", string.Empty);   // PowerShell breaks its errors into lines
    }

    /// <summary>A failed run leaves no list and no Defender record of an earlier one, read-only or not; one it cannot delete is what it stops at.</summary>
    [Fact]
    public void AFailedRunLeavesNoEarlierListBehind()
    {
        string folder = Directory.CreateTempSubdirectory("pj-sums-test-").FullName;
        try
        {
            string setup = Path.Combine(folder, "PuddleJumperSetup-9.9.9.exe"), list = Path.Combine(folder, "SHA256SUMS.txt"), record = Path.Combine(folder, "PuddleJumperSetup-9.9.9-defender.txt");
            File.WriteAllText(setup, "not a setup program");
            void Earlier(string its)
            {
                File.WriteAllText(list, new string('A', 64) + "  PuddleJumperSetup-9.9.8.exe\n");
                File.WriteAllText(its, "Microsoft Defender check of the release files (sgc-labs/PuddleJumper#3, tools\\Test-Defender.ps1)\r\nResult: PASS\r\n");
            }
            foreach (FileAttributes as_ in new[] { FileAttributes.Normal, FileAttributes.ReadOnly, FileAttributes.ReadOnly | FileAttributes.Hidden })
            {
                Earlier(record);
                foreach (string old in new[] { list, record }) { File.SetAttributes(old, as_); }
                _ = RunOnNoSetupProgram(setup);
                Assert.False(File.Exists(list), as_.ToString());
                Assert.False(File.Exists(record), as_.ToString());
            }
            Earlier(record);
            using (new FileStream(list, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Contains("SHA256SUMS.txt", RunOnNoSetupProgram(setup), StringComparison.Ordinal);   // held by another program: said, and nothing goes on
                Assert.False(File.Exists(record));
            }
            // and where the setup program is not there, or is a trial
            foreach (string none in new[] { Path.Combine(folder, "PuddleJumperSetup-8.8.8.exe"), Path.Combine(folder, "PuddleJumperSetup-9.9.9-trial.exe") })
            {
                if (none.Contains("trial", StringComparison.Ordinal)) { File.WriteAllText(none, "not a setup program"); }
                string its = Path.ChangeExtension(none, null) + "-defender.txt";
                Earlier(its);
                _ = RunOnNoSetupProgram(none);
                Assert.False(File.Exists(list) || File.Exists(its), none);
            }
            foreach (string[] wrong in new string[][] { ["-Out", setup], ["-Out", "PuddleJumperSetup-9.9.9.exe"], ["-ScanOut", setup], ["-Also", list, "-Out", list], ["-Out", @"\\?\" + setup], ["-Out", @"\\.\" + setup], ["-Also", "LICENSE," + list + ",other.md", "-Out", list] })
            {
                File.WriteAllText(list, "a file to list");
                Assert.Contains("isoneofthefilestolist", RunOnNoSetupProgram(setup, wrong), StringComparison.Ordinal);
                Assert.True(File.Exists(setup) && (wrong[0] != "-Also" || File.Exists(list)), string.Join(' ', wrong));
            }
            // whatever else is at the place to write stays, under any name: the setup program through a link is one
            string link = Path.Combine(folder, "link");
            using (Process mk = Process.Start(new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "/c", "mklink", "/J", link, folder }, RedirectStandardOutput = true })!)
            {
                mk.WaitForExit();
                Assert.Equal(0, mk.ExitCode);
            }
            try
            {
                foreach (string[] wrong in new string[][] { ["-Out", Path.Combine(link, Path.GetFileName(setup))], ["-ScanOut", Path.Combine(link, Path.GetFileName(setup))], ["-Out", list] })
                {
                    File.WriteAllText(list, "a file of the person's");
                    Assert.Contains("isnotoneofthisscript'sown", RunOnNoSetupProgram(setup, wrong), StringComparison.Ordinal);
                    Assert.Equal(("not a setup program", "a file of the person's"), (File.ReadAllText(setup), File.ReadAllText(list)));
                }
            }
            finally { Directory.Delete(link); }
        }
        finally
        {
            foreach (string f in Directory.EnumerateFiles(folder)) { File.SetAttributes(f, FileAttributes.Normal); }
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheReleasePageGivesTheCommandAndNamesEveryProgram()
    {
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        Assert.Matches(@"\.\\tools\\Get-ReleaseSums\.ps1 -Setup dist\\PuddleJumper\\releases\\PuddleJumperSetup-\d+\.\d+\.\d+\.exe -Also LICENSE,THIRD-PARTY-NOTICES\.md -Out dist\\PuddleJumper\\SHA256SUMS\.txt", page);
        foreach (string program in Programs)
        {
            Assert.Contains("`" + program + "`", page, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Since #130 the app's and the helper's own code is in .dll files beside them. The release page's signing step names every .dll file the packaging page's
    /// "Signing" says is to be signed, so the two never disagree; and its checksum step names our seven .dll files the list carries.
    /// </summary>
    [Fact]
    public void ReleasePageNamesEveryLibraryToSign()
    {
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        string signing = packaging[packaging.IndexOf("## Signing", StringComparison.Ordinal)..packaging.IndexOf("## Steps to publish", StringComparison.Ordinal)];
        string[] libraries = [.. System.Text.RegularExpressions.Regex.Matches(signing, "`([A-Za-z.]+\\.dll)`").Select(m => m.Groups[1].Value).Distinct()];
        Assert.Equal(9, libraries.Length);   // our five, the tray icon library's three, the setup window's Sgc.Setup.dll; Sgc.Shell.dll is named for both
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        string step = page[page.IndexOf("**Signing**, once SignPath", StringComparison.Ordinal)..page.IndexOf("**Where it is listed.**", StringComparison.Ordinal)];
        foreach (string library in libraries)
        {
            Assert.True(step.Contains("`" + library + "`", StringComparison.Ordinal), library + " is to be signed (docs/packaging-puddle-jumper.md) but the release page's signing step does not name it");
        }
        Assert.Contains("are not ours and are not listed", page, StringComparison.Ordinal);
    }

    /// <summary>
    /// The list carries our seven .dll files too: the five beside the app and the helper by name, and the setup window's
    /// two under setup-window/, since its Sgc.Shell.dll is the .NET Framework 4.8 build and not the app's. Each is the packaging page's own list, and the
    /// release page names each the way the list shows it.
    /// </summary>
    [Fact]
    public void TheScriptListsOurLibrariesBesideTheProgramsAndTheSetupWindow()
    {
        string script = File.ReadAllText(Repo.File("tools/Get-ReleaseSums.ps1"));
        static string[] Named(string script, string variable)
        {
            string line = script.Split('\n').Single(l => l.StartsWith(variable + " = ", StringComparison.Ordinal));
            return [.. System.Text.RegularExpressions.Regex.Matches(line, "'([^']+)'").Select(m => m.Groups[1].Value)];
        }
        string[] libraries = ["PuddleJumper.App.dll", "PuddleJumper.Core.dll", "PuddleJumper.Elevated.dll", "Sgc.Core.dll", "Sgc.Shell.dll"];
        string[] window = ["Sgc.Setup.dll", "Sgc.Shell.dll"];
        Assert.Equal(libraries, Named(script, "$Libraries"));
        Assert.Equal(window, Named(script, "$WindowLibraries"));
        Assert.Contains("\"setup-window/$name\"", script, StringComparison.Ordinal);
        string packaging = File.ReadAllText(Repo.File("docs/packaging-puddle-jumper.md"));
        foreach (string library in libraries.Concat(window))
        {
            Assert.Contains("`" + library + "`", packaging, StringComparison.Ordinal);
        }
        string page = File.ReadAllText(Repo.File("docs/release-puddle-jumper.md"));
        foreach (string library in libraries)
        {
            Assert.Contains("`" + library + "`", page, StringComparison.Ordinal);
        }
        foreach (string library in window)
        {
            Assert.Contains("`setup-window/" + library + "`", page, StringComparison.Ordinal);
        }
    }
}
