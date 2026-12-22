// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PjPack;

/// <summary>
/// Microsoft Defender's look at what is about to be packed (#276), by the release's own check, <c>tools\Test-Defender.ps1</c>: it updates Defender's
/// security intelligence, scans with a custom scan that changes nothing, and refuses a Defender that is off, passive or not set as on a home PC.
/// A pack goes on only when the script ended with 0 and the record it wrote just now says PASS: a detection stops it, and so does a scan that
/// could not be made, did not end in time or left no record.
/// </summary>
public static partial class DefenderScan
{
    /// <summary>The script, in the repository.</summary>
    public const string ScriptPath = @"tools\Test-Defender.ps1";

    /// <summary>The exit code given for a script that did not end in time or could not be started.</summary>
    public const int DidNotEnd = -1;

    /// <summary>Windows PowerShell's arguments that scan <paramref name="path"/>. The path ends without a separator: <c>\"</c> would be read as a quote.</summary>
    public static IReadOnlyList<string> Arguments(string repoRoot, string path, string record) =>
        ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(repoRoot, ScriptPath), "-Path", Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), "-Out", record];

    /// <summary>Scans one file or folder. What stops the pack, each as one plain sentence; empty only for a clean scan.</summary>
    /// <param name="what">What it is, as the packer says it.</param>
    /// <param name="path">The file or folder.</param>
    /// <param name="record">Where the script writes its record: taken away first, so an older one is never read.</param>
    /// <param name="run">Runs the script on the path, with the record's place, and gives its exit code.</param>
    public static IReadOnlyList<string> Problems(string what, string path, string record, Func<string, string, int> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            File.Delete(record);
            int exit = run(path, record);
            return Read(what, exit, File.Exists(record) ? File.ReadAllText(record) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return [$"Microsoft Defender's check of {what} could not be made: {e.Message}"];
        }
    }

    /// <summary>What the script's exit code and record come to: empty only for code 0 with a record that says PASS.</summary>
    public static IReadOnlyList<string> Read(string what, int exit, string? record)
    {
        string[] results = record is null ? [] : [.. Result().Matches(record).Select(m => m.Groups["r"].Value)];
        if (exit == 0 && results is ["PASS"]) { return []; }
        string definitions = record is not null && Definitions().Match(record) is { Success: true } d ? d.Groups["v"].Value : "not read";
        if (record is not null && results.Contains("DETECTED"))   // not code 1 alone: Windows PowerShell ends with it for faults of its own too
        {
            string threats = Names(Threat().Matches(record), "v"), files = Names(Found().Matches(record), "v");
            return [$"Microsoft Defender found {(threats.Length == 0 ? "something (it gave no name)" : threats)} in {what}{(files.Length == 0 ? string.Empty : $", in {files}")}. Its security intelligence is {definitions}."];
        }
        string why = exit == DidNotEnd ? "it did not end in time" : record is not null && Why().Match(record) is { Success: true } w ? w.Groups["v"].Value : $"the script ended with code {exit} and no clean result";
        return [$"Microsoft Defender's check of {what} could not be made: {why}"];
    }

    /// <summary>
    /// The SHA-256 of every file in a folder, by its path in it. Taken before the scan, so a file put there while it ran, or after it, is not the same
    /// one. A file that cannot be read, as one Defender blocks, has none.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Fingerprints(string folder)
    {
        Dictionary<string, string?> prints = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) { prints[Path.GetRelativePath(folder, file)] = Fingerprint(file); }
        return prints;
    }

    /// <summary>The SHA-256 of one file, or null when it cannot be read.</summary>
    public static string? Fingerprint(string file)
    {
        try
        {
            using FileStream stream = File.OpenRead(file);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The files that were added, changed or taken away between the two, or could not be read in either, each as one plain sentence.</summary>
    public static IReadOnlyList<string> Changed(IReadOnlyDictionary<string, string?> scanned, IReadOnlyDictionary<string, string?> now)
    {
        ArgumentNullException.ThrowIfNull(scanned);
        ArgumentNullException.ThrowIfNull(now);
        return [.. scanned.Keys.Union(now.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)
            .Where(f => !scanned.TryGetValue(f, out string? a) || !now.TryGetValue(f, out string? b) || a is null || a != b)
            .Select(f => $"{f} is not known to be the file Microsoft Defender scanned: it changed, or could not be read.")];
    }

    private static string Names(MatchCollection found, string group) => string.Join(", ", found.Select(m => m.Groups[group].Value).Distinct(StringComparer.Ordinal));

    [GeneratedRegex(@"^Result: (?<r>[A-Z ]+?)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Result();

    [GeneratedRegex(@"^Why: (?<v>.+?)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Why();

    [GeneratedRegex(@"security intelligence (?<v>[0-9][0-9.]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Definitions();

    // Defender's own lines, as the script keeps them, two spaces in
    [GeneratedRegex(@"^\s+Threat\s*:\s*(?<v>.+?)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Threat();

    [GeneratedRegex(@"^\s+(?:file|containerfile)\s*:\s*(?<v>.+?)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Found();
}
