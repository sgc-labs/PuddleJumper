// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The pinned proxy program was built from the sources in the repository (#75). snowflake\build.ps1 writes
/// snowflake\SOURCES.sha256 beside SHA256SUMS: one hash over the files that make sgc-snowflake.exe. A change to
/// them without a rebuild and a new pin fails here, in every local check, before GitHub's "Snowflake host"
/// build would. The hash is worked out the same way in build.ps1 (Get-SourcesSha256).
/// </summary>
public sealed class SnowflakeSourcesPinTests
{
    [Fact]
    public void ThePinnedProgramWasBuiltFromTheseSources()
    {
        string folder = Path.Combine(RepoRoot.Path, "snowflake");
        string pinned = File.ReadAllText(Path.Combine(folder, "SOURCES.sha256")).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        // the program's own sources, and the generator of its version information (#99)
        string now = SourcesSha256(Path.Combine(folder, "host")) + "  host\n" + SourcesSha256(Path.Combine(folder, "verinfo")) + "  verinfo";
        Assert.True(pinned == now,
            "snowflake\\host or snowflake\\verinfo changed after sgc-snowflake.exe was pinned. Run snowflake\\build.ps1 -Update, then commit " +
            "snowflake\\SHA256SUMS and snowflake\\SOURCES.sha256, and put the new hash in SnowflakeOperations.PinnedExeSha256 " +
            $"and in the tests that name it. Pinned: {pinned}. Now: {now}.");
    }

    [Fact]
    public void TheProxyProgramOpensItsSettingsFileOnlyAtStartAndOnAReloadAndNeverOnATimer()
    {
        // sgc-labs/PuddleJumper#7: WriteThenRename replaces snowflake.conf over a file that Go's os.Open holds without delete sharing, which fails until it is closed again. That is
        // acceptable only because the file is open for the length of one small read, at start and when the service is told to reload; a timer that read it, or a read that kept it open, would
        // make every settings change fail. docs/elevated-helper.md (F7f) says so and points here.
        string host = Path.Combine(RepoRoot.Path, "snowflake", "host");
        string all = string.Join('\n', Directory.GetFiles(host, "*.go").Where(f => !f.EndsWith("_test.go", StringComparison.Ordinal)).Select(File.ReadAllText)).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Count(all, @"readConfigFile\("));   // the definition, NewHost and reload: no other reader of the file
        string reading = all[all.IndexOf("func readConfigFile(", StringComparison.Ordinal)..];
        reading = reading[..reading.IndexOf("\n}\n", StringComparison.Ordinal)];
        Assert.Contains("os.Open(path)", reading, StringComparison.Ordinal);
        Assert.Contains("defer f.Close()", reading, StringComparison.Ordinal);   // closed when the function returns: after one read of at most maxConfigSize bytes, and the parse
        Assert.Contains("io.LimitReader(f, maxConfigSize+1)", reading, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(all, @"h\.reload\(\)"));   // called only for the controller's "reload" command
        string tick = all[all.IndexOf("func (h *Host) tick()", StringComparison.Ordinal)..];
        tick = tick[..tick.IndexOf("\n}\n", StringComparison.Ordinal)];
        Assert.DoesNotContain("reload", tick, StringComparison.OrdinalIgnoreCase);   // the timer's work never reads the file
        Assert.DoesNotContain("readConfigFile", tick, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHashTakesInOnlyWhatMakesTheProgram()
    {
        using TestFolder dir = new();
        File.WriteAllText(dir.Combine("main.go"), "package main\n");
        File.WriteAllText(dir.Combine("go.mod"), "module x\n");
        string before = SourcesSha256(dir.Path);

        // a test file, a subfolder (test tools) and other files are not part of the program
        File.WriteAllText(dir.Combine("main_test.go"), "package main\n");
        File.WriteAllText(dir.Combine("UPSTREAM.txt"), "notes\n");
        Directory.CreateDirectory(dir.Combine("soak"));
        File.WriteAllText(dir.Combine("soak", "main.go"), "package main\n");
        Assert.Equal(before, SourcesSha256(dir.Path));

        // Windows line ends read the same as the repository's
        File.WriteAllText(dir.Combine("main.go"), "package main\r\n");
        Assert.Equal(before, SourcesSha256(dir.Path));

        // a change to the program's own files is seen
        File.WriteAllText(dir.Combine("main.go"), "package main // changed\n");
        Assert.NotEqual(before, SourcesSha256(dir.Path));
        File.WriteAllText(dir.Combine("main.go"), "package main\n");
        File.WriteAllText(dir.Combine("go.sum"), "x v1 h1:\n");
        Assert.NotEqual(before, SourcesSha256(dir.Path));
    }

    /// <summary>
    /// SHA-256, in lower-case hex, of the UTF-8 text made of each file in turn: its name, a line end, its text with
    /// CR LF read as LF, and a NUL. The files are the folder's own .go files other than tests, go.mod and go.sum, in
    /// ordinal order of name. build.ps1's Get-SourcesSha256 must give the same answer.
    /// </summary>
    internal static string SourcesSha256(string hostFolder)
    {
        IEnumerable<string> names = Directory.EnumerateFiles(hostFolder)
            .Select(f => Path.GetFileName(f))
            .Where(n => (n.EndsWith(".go", StringComparison.Ordinal) && !n.EndsWith("_test.go", StringComparison.Ordinal)) || n is "go.mod" or "go.sum")
            .Order(StringComparer.Ordinal);
        StringBuilder all = new();
        foreach (string name in names)
        {
            all.Append(name).Append('\n')
               .Append(File.ReadAllText(Path.Combine(hostFolder, name), Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal))
               .Append('\0');
        }
        return Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false).GetBytes(all.ToString())));
    }
}
