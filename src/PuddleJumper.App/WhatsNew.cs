// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// The lines of a version's Added part in <c>CHANGELOG.md</c>, which is built into the program. A line keeps its <c>**bold**</c>; code
/// marks go, and a link keeps only its words.
/// </summary>
internal sealed partial class WhatsNew
{
    private const string AddedHeading = "### Added";

    internal const string ResourceName = "CHANGELOG.md";

    private static readonly Lazy<WhatsNew?> s_running = new(() => ReleaseCheck.Running is { } running && Embedded() is { } text ? For(text, running) : null);

    private WhatsNew(ReleaseVersion version, IReadOnlyList<string> added)
    {
        Version = version;
        Added = added;
    }

    internal ReleaseVersion Version { get; }

    /// <summary>Never empty.</summary>
    internal IReadOnlyList<string> Added { get; }

    /// <summary>Null for a build of its own, or when nothing was added.</summary>
    internal static WhatsNew? Running => s_running.Value;

    /// <summary>About has the version at its top, so it is not said again.</summary>
    internal const string Title = "What's new";

    /// <summary>Null when <paramref name="changelog"/> has no entry for <paramref name="version"/>, or nothing in the entry was added.</summary>
    internal static WhatsNew? For(string changelog, ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(changelog);
        ArgumentNullException.ThrowIfNull(version);
        bool inEntry = false, inAdded = false;
        List<string> added = [];
        foreach (string line in changelog.Split('\n').Select(raw => raw.TrimEnd('\r', ' ')))
        {
            Match heading = EntryHeading().Match(line);
            if (heading.Success || line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (inEntry) { break; }   // the next version's entry
                inEntry = heading.Success && Same(heading.Groups["v"].Value, version);
                continue;
            }
            if (!inEntry) { continue; }
            if (line.StartsWith("### ", StringComparison.Ordinal)) { inAdded = line == AddedHeading; }
            else if (inAdded && line.StartsWith("- ", StringComparison.Ordinal)) { added.Add(Plain(line[2..].Trim())); }
        }
        return added.Count == 0 ? null : new WhatsNew(version, added);
    }

    // the heading writes a pre-release as "0.8.0 beta", the version as 0.8.0-beta
    private static bool Same(string heading, ReleaseVersion version) =>
        ReleaseVersion.TryParse(heading.Trim().Replace(' ', '-'), out ReleaseVersion? v) && v == version;

    internal static string Plain(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Link().Replace(line, "${text}").Replace("`", string.Empty, StringComparison.Ordinal);
    }

    internal static IReadOnlyList<(string Text, bool Bold)> Spans(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string[] pieces = line.Split("**");
        if (pieces.Length % 2 == 0) { return [(line, false)]; }   // a mark with no partner
        List<(string, bool)> spans = [];
        for (int i = 0; i < pieces.Length; i++)
        {
            if (pieces[i].Length > 0) { spans.Add((pieces[i], i % 2 == 1)); }
        }
        return spans;
    }

    /// <summary>For a screen reader, without the bold marks.</summary>
    internal static string Spoken(string line) => string.Concat(Spans(line).Select(s => s.Text));

    /// <summary>Null if <c>CHANGELOG.md</c> is missing from the program.</summary>
    internal static string? Embedded()
    {
        using Stream? stream = typeof(WhatsNew).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) { return null; }
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"^## \[(?<v>[^\]]+)\] - .+$", RegexOptions.CultureInvariant)]
    private static partial Regex EntryHeading();

    [GeneratedRegex(@"\[(?<text>[^\]]+)\]\([^)\s]+\)", RegexOptions.CultureInvariant)]
    private static partial Regex Link();
}

internal enum UpdatedNote
{
    /// <summary>The version seen is this one already.</summary>
    Nothing,

    /// <summary>
    /// No note, because this was no update that can be known: no value, one that is not a version, or a newer version than this.
    /// </summary>
    Remember,

    /// <summary>This version is remembered once the note has been on screen.</summary>
    Show,
}

/// <summary>
/// The last version whose start a person has seen, kept as HKEY_CURRENT_USER\Software\SGC Labs\Puddle Jumper, VersionSeen. It tells a start
/// after an update from the first one after a new install.
/// </summary>
internal static class VersionSeen
{
    internal const string KeyPath = ReleaseChoice.KeyPath;

    internal const string ValueName = SnowflakeOperations.VersionSeenName;

    internal static Func<string?>? TestRead { get; set; }

    internal static Action<ReleaseVersion>? TestWrite { get; set; }

    /// <summary>
    /// Decides whether the main window says that Puddle Jumper was updated, and remembers this version at once when it does not.
    /// </summary>
    /// <param name="mayWrite">False in a copy that could not start again without administrator rights: it could be led to write in another
    /// account's part of the registry.</param>
    internal static void AtStart(ReleaseNews news, bool mayWrite) => AtStart(news, mayWrite, ReleaseCheck.Running, WhatsNew.Running);

    internal static void AtStart(ReleaseNews news, bool mayWrite, ReleaseVersion? running, WhatsNew? entry)
    {
        ArgumentNullException.ThrowIfNull(news);
        news.RemembersSeen = mayWrite;
        if (running is not { } version) { return; }   // nothing to show or remember
        string? seen;
        try { seen = Read(); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return;   // refused is not the same as no value: a note that is due waits for a start that can read
        }
        switch (Decide(seen, version))
        {
            case UpdatedNote.Show:
                news.Updated = version;
                news.Added = entry?.Version == version ? entry : null;
                break;
            case UpdatedNote.Remember when mayWrite:
                Write(version);
                break;
            default:
                break;
        }
    }

    /// <summary>Null when there is no value. A refusal by Windows is thrown.</summary>
    internal static string? Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.VersionSeen);
        return Read(Registry.CurrentUser);
    }

    internal static string? Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        using RegistryKey? key = user.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) as string;
    }

    /// <summary>When Windows refuses, the note is shown again at the next start.</summary>
    internal static void Write(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (TestWrite is { } fake) { fake(version); return; }
        RealPc.Counts.Reached(RealPcSeam.VersionSeen);
        _ = Write(Registry.CurrentUser, version);
    }

    /// <summary>False when Windows refused it.</summary>
    internal static bool Write(RegistryKey user, ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(version);
        try
        {
            using RegistryKey key = user.CreateSubKey(KeyPath, writable: true);
            key.SetValue(ValueName, version.Text, RegistryValueKind.String);
            return true;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Only a value that names an older version is an update. With no value it cannot be told from a new install. An update that added
    /// nothing shows the note too: it is how a person who pressed Install sees that it worked.
    /// </summary>
    internal static UpdatedNote Decide(string? seen, ReleaseVersion? running)
    {
        if (running is null) { return UpdatedNote.Nothing; }   // a build of its own
        ReleaseVersion? before = ReleaseVersion.TryParse(seen, out ReleaseVersion? v) ? v : null;
        if (before is not null && before == running) { return UpdatedNote.Nothing; }
        bool updated = before is not null && before < running;
        return updated ? UpdatedNote.Show : UpdatedNote.Remember;
    }
}
