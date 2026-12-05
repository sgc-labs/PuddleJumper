// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Issue sgc-labs/Chappaai#336: the Chappa'ai app had two earlier names, and no tracked text file in this repository may say either (any case, any
/// extension), nor any file or folder name. Nothing here needs one: Puddle Jumper never read the old names (no build with them was released), and the
/// test that must never run beside a real proxy looks for any service with "snowflake" in its command line instead. The words are built from pieces so
/// that this file does not say them. Binary files are not read, and neither is the library folder (lib/), which belongs to another repository.
/// </summary>
public sealed class OldNameGoneTests
{
    private static readonly Regex OldName = new("mid" + "way|net-?" + "meter", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The lines of a file that say an old name: (line number, text).</summary>
    private static List<(int Line, string Text)> Strays(IEnumerable<string> lines)
    {
        List<(int, string)> stray = [];
        int n = 0;
        foreach (string line in lines)
        {
            n++;
            if (OldName.IsMatch(line)) { stray.Add((n, line.Trim())); }
        }
        return stray;
    }

    // text only: a file with a zero byte early on is binary (a picture, an icon, a program), and is not read
    private static bool IsText(string full)
    {
        byte[] head = new byte[8192];
        using FileStream s = File.OpenRead(full);
        int n = s.Read(head, 0, head.Length);
        return !head.Take(n).Contains((byte)0);
    }

    private static List<string>? Tracked()
    {
        try
        {
            System.Diagnostics.ProcessStartInfo start = new("git", ["-C", Repo.Root, "ls-files", "-z"]) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using System.Diagnostics.Process? git = System.Diagnostics.Process.Start(start);
            if (git is null) { return null; }
            string output = git.StandardOutput.ReadToEnd();
            git.WaitForExit();
            return git.ExitCode != 0 || output.Length == 0 ? null : [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries)];
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }

    private sealed class TrackedFilesFactAttribute : FactAttribute
    {
        public TrackedFilesFactAttribute()
        {
            if (Tracked() is null) { Skip = "git is not available here, so the tracked files cannot be listed (never a pass that checked nothing)"; }
        }
    }

    [TrackedFilesFact]
    public void NoTrackedFileSaysAnOldNameOfChappaai()
    {
        List<string> found = [];
        int files = 0;
        foreach (string path in Tracked()!.Where(p => !p.StartsWith("lib/", StringComparison.Ordinal)))
        {
            string full = Path.Combine(Repo.Root, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full) || !IsText(full)) { continue; }
            files++;
            foreach ((int line, string text) in Strays(File.ReadLines(full)))
            {
                found.Add($"{path}:{line}: {(text.Length > 160 ? text[..160] + "..." : text)}");
            }
        }
        // this repository has about 400 text files: fewer than 250 means the list of tracked files is wrong
        Assert.True(files > 250, $"only {files} text files were read: the list of tracked files is wrong");
        Assert.True(found.Count == 0, "an old name of the Chappa'ai app is still written here (say Chappa'ai, or say nothing):\n" + string.Join("\n", found.Take(60)));
    }

    [TrackedFilesFact]
    public void NoTrackedPathSaysAnOldNameOfChappaai()
    {
        string[] named = [.. Tracked()!.Where(p => !p.StartsWith("lib/", StringComparison.Ordinal) && OldName.IsMatch(p))];
        Assert.True(named.Length == 0, "a file or folder is still named for an old name:\n" + string.Join("\n", named));
    }

    [Fact]
    public void TheRuleCatchesEveryCaseAndSpelling()
    {
        foreach (string line in new[] { "// Mid" + "way reads this", "the MID" + "WAY key", "var mid" + "way = 1;", "Net" + "Meter", "net" + "meter", "Net-" + "Meter", "ProgramData\\Mid" + "way\\Snowflake" })
        {
            _ = Assert.Single(Strays([line]));
        }
        Assert.Empty(Strays(["Chappa'ai sets up the same proxy", "a midsize window", "the way in"]));
    }
}
