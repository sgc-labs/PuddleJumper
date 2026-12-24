// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A copy of the app that carries on with administrator rights opens web pages, Settings pages and files through <see cref="AsThePerson"/>,
/// so what it opens runs as the signed-in person (docs/for-it-departments.md). A shell start made directly would pass the rights on.
/// Every place in the app's own code that starts a program, or builds what one is started from, is on the list below with what
/// it is for; a new one, in any form (a call split over lines, a method group, a <c>new Process</c>), fails until it is listed.
/// </summary>
public sealed class AsThePersonTests
{
    /// <summary>Each way of starting a program, or of building what one is started from, that the check looks for.</summary>
    private static readonly (string Kind, Regex Pattern)[] Starts =
    [
        ("Process.Start", new Regex(@"\bProcess\s*\.\s*Start\b", RegexOptions.CultureInvariant)),
        ("new Process", new Regex(@"\bnew\s+(System\s*\.\s*Diagnostics\s*\.\s*)?Process\s*[({]|\bProcess\s+\w+\s*=\s*new\s*[({]", RegexOptions.CultureInvariant)),
        ("new ProcessStartInfo", new Regex(@"\bnew\s+(System\s*\.\s*Diagnostics\s*\.\s*)?ProcessStartInfo\b|\bProcessStartInfo\s+\w+\s*(\([^)]*\)\s*=>|=)\s*new\s*[({]", RegexOptions.CultureInvariant)),
        ("UnelevatedShell", new Regex(@"\bUnelevatedShell\s*\.\s*\w+", RegexOptions.CultureInvariant)),
        ("ScExe.StartWithoutPrivileges", new Regex(@"\bScExe\s*\.\s*StartWithoutPrivileges\b", RegexOptions.CultureInvariant)),
        ("native start", new Regex(@"\b(CreateProcess\w*|ShellExecute\w*|WinExec)\b", RegexOptions.CultureInvariant)),
    ];

    /// <summary>The intended places, by file and kind, with how many of each.</summary>
    private static readonly Dictionary<string, int> Intended = new(StringComparer.Ordinal)
    {
        // The person's own start: a page, Settings page or file, opened through the desktop's shell as the signed-in person.
        ["src/PuddleJumper.App/AsThePerson.cs: UnelevatedShell"] = 1,
        // Opening the installed copy after a fix, the same way.
        ["src/PuddleJumper.App/RefusalFixes.cs: UnelevatedShell"] = 1,
        // The fix's page, handed to the start it was given: AsThePerson.Start outside the tests.
        ["src/PuddleJumper.App/RefusalFixes.cs: new ProcessStartInfo"] = 1,
        // Starting again without administrator rights, through the desktop.
        ["src/PuddleJumper.App/UnelevatedStart.cs: UnelevatedShell"] = 1,
        // The licence and the other pages (online, or Notepad for the copy beside the app), handed to AsThePerson.Start.
        ["src/PuddleJumper.App/AboutWindow.xaml.cs: new ProcessStartInfo"] = 2,
        // Windows Security, opened with AsThePerson.Start.
        // The network page of Windows' Settings, while the PC is offline, through the same.
        ["src/PuddleJumper.App/MainWindow.xaml.cs: new ProcessStartInfo"] = 2,
        // Windows' list of installed apps, and the setup program's own removal.
        ["src/PuddleJumper.App/AppUninstall.cs: new ProcessStartInfo"] = 2,
        // Settings' removal: the list of installed apps through AsThePerson.Start; the setup program with this copy's rights,
        // because removing the app needs them and its engine asks Windows itself (never "runas").
        ["src/PuddleJumper.App/SettingsWindow.xaml.cs: Process.Start"] = 1,
        // netsh, to read which ports Windows keeps for itself: no window, its privileges taken away.
        ["src/PuddleJumper.Core/SnowflakeWindows.cs: new ProcessStartInfo"] = 1,
        ["src/PuddleJumper.Core/SnowflakeWindows.cs: ScExe.StartWithoutPrivileges"] = 1,
    };

    [Fact]
    public void EveryProgramTheAppStartsIsOneItMeansToStart()
    {
        Dictionary<string, int> found = new(StringComparer.Ordinal);
        List<string> where = [];
        foreach (string project in new[] { "PuddleJumper.App", "PuddleJumper.Core" })
        {
            string source = Path.Combine(Repo.Root, "src", project);
            foreach (string file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(Repo.Root, file).Replace('\\', '/');
                if (name.Contains("/obj/", StringComparison.Ordinal) || name.Contains("/bin/", StringComparison.Ordinal)) { continue; }
                string code = CodeOnly(File.ReadAllText(file));
                foreach ((string kind, Regex pattern) in Starts)
                {
                    foreach (Match m in pattern.Matches(code))
                    {
                        string key = name + ": " + kind;
                        found[key] = found.GetValueOrDefault(key) + 1;
                        where.Add(name + ":" + (code.AsSpan(0, m.Index).Count('\n') + 1) + " " + kind);
                    }
                }
            }
        }
        List<string> wrong = [];
        foreach (string key in found.Keys.Union(Intended.Keys).Order(StringComparer.Ordinal))
        {
            int has = found.GetValueOrDefault(key), meant = Intended.GetValueOrDefault(key);
            if (has != meant) { wrong.Add(key + ": " + has + " in the code, " + meant + " on the list"); }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong) + Environment.NewLine + "Found:" + Environment.NewLine + string.Join(Environment.NewLine, where));
    }

    [Fact]
    public void TheCheckSeesEveryForm()
    {
        string code = CodeOnly("""
            using Process? a = Process
                .Start(new ProcessStartInfo("x") { UseShellExecute = true });
            Func<ProcessStartInfo, Process?> b = Process.Start;
            Process c = new() { StartInfo = info };
            var d = new System.Diagnostics.Process { };
            ProcessStartInfo e = new("y");
            // Process.Start("in a comment")
            /* new Process() */
            static ProcessStartInfo H(string page) => new(page);
            string f = "Process.Start(";
            string g = @"new ProcessStartInfo(""z"")";
            """);
        int hits = Starts.Sum(s => s.Pattern.Count(code));
        Assert.Equal(7, hits);   // the two Process.Start, the two new Process, the three new ProcessStartInfo; nothing in a comment or a string
    }

    [Fact]
    public void AWindowGivenAStartIsGivenThePersonsStart()
    {
        string about = CodeOnly(File.ReadAllText(Path.Combine(Repo.Root, "src", "PuddleJumper.App", "AboutWindow.xaml.cs")));
        string fixes = CodeOnly(File.ReadAllText(Path.Combine(Repo.Root, "src", "PuddleJumper.App", "RefusalFixes.cs")));
        Assert.Contains("this(AsThePerson.Start, AppContext.BaseDirectory, PuddleJumperMark.PrefersStill, news)", about, StringComparison.Ordinal);
        Assert.Contains("Apply(fix, App.HandOver, AsThePerson.Start)", fixes, StringComparison.Ordinal);
    }

    /// <summary>The code with its comments and the insides of its strings and characters blanked, line breaks kept.</summary>
    internal static string CodeOnly(string text)
    {
        StringBuilder s = new(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < text.Length && text[i] != '\n') { s.Append(' '); i++; }
            }
            else if (c == '/' && next == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                Blank(s, text, i, end);
                i = end;
            }
            else if (c == '"' && next == '"' && i + 2 < text.Length && text[i + 2] == '"')
            {
                int quotes = 0;
                while (i + quotes < text.Length && text[i + quotes] == '"') { quotes++; }
                string fence = new('"', quotes);
                int end = text.IndexOf(fence, i + quotes, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + quotes;
                s.Append('"');
                Blank(s, text, i + 1, end - 1);
                s.Append('"');
                i = end;
            }
            else if (c == '"' || c == '\'')
            {
                bool verbatim = c == '"' && i > 0 && (text[i - 1] == '@' || (text[i - 1] == '$' && i > 1 && text[i - 2] == '@'));
                int j = i + 1;
                while (j < text.Length)
                {
                    if (verbatim && text[j] == '"' && j + 1 < text.Length && text[j + 1] == '"') { j += 2; continue; }
                    if (!verbatim && text[j] == '\\') { j += 2; continue; }
                    if (text[j] == c || (!verbatim && text[j] == '\n')) { break; }
                    j++;
                }
                int end = Math.Min(j + 1, text.Length);
                s.Append(c);
                Blank(s, text, i + 1, end - 1);
                if (end - 1 > i) { s.Append(text[end - 1]); }
                i = end;
            }
            else
            {
                s.Append(c);
                i++;
            }
        }
        return s.ToString();
    }

    private static void Blank(StringBuilder s, string text, int from, int to)
    {
        for (int k = from; k < to; k++) { s.Append(text[k] == '\n' ? '\n' : ' '); }
    }
}
