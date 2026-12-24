// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// What one version added, from <c>CHANGELOG.md</c>, which is built into the program: the lines of its entry's Added part, in the file's order.
/// A line keeps the file's <c>**bold**</c>; code marks are dropped and a link keeps only its words. About shows them, and the main window has a note after an
/// update to a version that has any. The rest of the entry is on the page About links to.
/// </summary>
internal sealed partial class WhatsNew
{
    /// <summary>The heading of the part that is read.</summary>
    private const string AddedHeading = "### Added";

    /// <summary>The name <c>CHANGELOG.md</c> is built into the program under.</summary>
    internal const string ResourceName = "CHANGELOG.md";

    private static readonly Lazy<WhatsNew?> s_running = new(() => ReleaseCheck.Running is { } running && Embedded() is { } text ? For(text, running) : null);

    private WhatsNew(ReleaseVersion version, IReadOnlyList<string> added)
    {
        Version = version;
        Added = added;
    }

    /// <summary>The version the entry is for.</summary>
    internal ReleaseVersion Version { get; }

    /// <summary>The lines of the Added part, in the file's order; never empty.</summary>
    internal IReadOnlyList<string> Added { get; }

    /// <summary>What the running version added; null for a build of its own, or when the file has no entry for it or the entry has nothing added.</summary>
    internal static WhatsNew? Running => s_running.Value;

    /// <summary>What About's item and the main window's button are called. About has the version at its top, so it is not said again.</summary>
    internal const string Title = "What's new";

    /// <summary>What <paramref name="version"/> added, from <paramref name="changelog"/>, the text of <c>CHANGELOG.md</c>; null when it has no entry, or nothing in it was added.</summary>
    internal static WhatsNew? For(string changelog, ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(changelog);
        ArgumentNullException.ThrowIfNull(version);
        bool inEntry = false, inAdded = false;
        List<string> added = [];
        foreach (string raw in changelog.Split('\n'))
        {
            string line = raw.TrimEnd('\r', ' ');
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

    /// <summary>A line as it is shown: a link keeps only its words, and code marks go; <c>**bold**</c> stays, for <see cref="Spans"/>.</summary>
    internal static string Plain(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Link().Replace(line, "${text}").Replace("`", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>A line cut into its plain and bold pieces, in order, without the marks; empty pieces left out.</summary>
    internal static IReadOnlyList<(string Text, bool Bold)> Spans(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string[] pieces = line.Split("**");
        if (pieces.Length % 2 == 0) { return [(line, false)]; }   // a mark with no partner: shown as it is written
        List<(string, bool)> spans = [];
        for (int i = 0; i < pieces.Length; i++)
        {
            if (pieces[i].Length > 0) { spans.Add((pieces[i], i % 2 == 1)); }
        }
        return spans;
    }

    /// <summary>A line as a screen reader is given it: the words alone, without the bold marks.</summary>
    internal static string Spoken(string line) => string.Concat(Spans(line).Select(s => s.Text));

    /// <summary>The text of the <c>CHANGELOG.md</c> built into the program; null if it is missing.</summary>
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

/// <summary>What the app does at start about the note that it was updated.</summary>
internal enum UpdatedNote
{
    /// <summary>Nothing: the version seen is this one already.</summary>
    Nothing,

    /// <summary>Remembers this version as seen at once: a new install, a version that added nothing, or a version older than the one seen.</summary>
    Remember,

    /// <summary>Shows the note in the main window, and remembers this version once the note has been on screen.</summary>
    Show,
}

/// <summary>
/// The last version of Puddle Jumper whose start a person has seen, kept as
/// HKEY_CURRENT_USER\Software\SGC Labs\Puddle Jumper, VersionSeen (a string such as 0.9.2), which needs no permission.
/// It is how a start after an update is told from the first start after a new install. A removal by the installer takes it away with the person's other values.
/// </summary>
internal static class VersionSeen
{
    /// <summary>The person's key the value is kept in.</summary>
    internal const string KeyPath = ReleaseChoice.KeyPath;

    /// <summary>The value's name.</summary>
    internal const string ValueName = SnowflakeOperations.VersionSeenName;

    /// <summary>Test replacement for <see cref="Read()"/>; null in the app.</summary>
    internal static Func<string?>? TestRead { get; set; }

    /// <summary>Test replacement for <see cref="Write(ReleaseVersion)"/>; null in the app.</summary>
    internal static Action<ReleaseVersion>? TestWrite { get; set; }

    /// <summary>Test replacement for <see cref="PlacesKept"/>; null in the app.</summary>
    internal static Func<bool>? TestPlacesKept { get; set; }

    /// <summary>Whether the file of where the windows were is there for this person (sgc-shared's <see cref="Sgc.Core.WindowPlacesFile"/>). Read before any window is made.</summary>
    internal static bool PlacesKept()
    {
        if (TestPlacesKept is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.VersionSeen);
        try
        {
            return Sgc.Core.WindowPlacesFile.PathFor(SupportReportFile.AppName) is { } path && File.Exists(path);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Decides, as the app starts and before any window is made, whether the main window shows the note that Puddle Jumper was updated, and remembers this version
    /// at once when it does not.
    /// </summary>
    /// <param name="news">Where the note is put for the main window.</param>
    /// <param name="mayWrite">False in a copy that could not start again without administrator rights: it decides the same, but remembers nothing, now or later, as such a copy
    /// could be led to write in another account's part of the registry (Program.Main refuses setup's choices there for the same reason).</param>
    internal static void AtStart(ReleaseNews news, bool mayWrite) => AtStart(news, mayWrite, ReleaseCheck.Running, WhatsNew.Running);

    /// <summary>The same, for a running version and its entry given by the tests.</summary>
    internal static void AtStart(ReleaseNews news, bool mayWrite, ReleaseVersion? running, WhatsNew? entry)
    {
        ArgumentNullException.ThrowIfNull(news);
        news.RemembersSeen = mayWrite;
        switch (Decide(Read(), PlacesKept(), running, entry))
        {
            case UpdatedNote.Show:
                news.Updated = entry;
                break;
            case UpdatedNote.Remember when mayWrite:
                // Decide never says Remember without a version
                Write(running!);
                break;
            default:
                break;
        }
    }

    /// <summary>The version last seen, as it was written; null when none was, or it cannot be read.</summary>
    internal static string? Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.VersionSeen);
        return Read(Registry.CurrentUser);
    }

    /// <summary>The rule of <see cref="Read()"/>, on the key given (for the tests).</summary>
    internal static string? Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Remembers <paramref name="version"/> as seen. A refusal by Windows is let go: the note is then shown again at the next start.</summary>
    internal static void Write(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (TestWrite is { } fake) { fake(version); return; }
        RealPc.Counts.Reached(RealPcSeam.VersionSeen);
        _ = Write(Registry.CurrentUser, version);
    }

    /// <summary>The rule of <see cref="Write(ReleaseVersion)"/>, on the key given (for the tests); false when Windows refused it.</summary>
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
    /// What to do at start. <paramref name="seen"/> is the value as read, <paramref name="placesKept"/> whether the file of where the windows were is there,
    /// <paramref name="running"/> this copy's version and <paramref name="entry"/> its entry in the changelog.
    /// Updated means the value names an older version, or there is no value but the windows' places are kept: 0.9.1 kept those and not the value, and the setup
    /// deletes them when it removes the app, not when an update replaces it. A removal that leaves them (by an IT tool, PRIVACY.md) and a new install then count as
    /// an update: the note says the version, which is true, and is shown once. A first start after a new install has neither, and 0.9.0 kept neither, so an update from
    /// 0.9.0 counts as a new install. Only an update to a version that added something shows the note.
    /// </summary>
    internal static UpdatedNote Decide(string? seen, bool placesKept, ReleaseVersion? running, WhatsNew? entry)
    {
        if (running is null) { return UpdatedNote.Nothing; }   // a build of its own: nothing to compare or keep
        ReleaseVersion? before = ReleaseVersion.TryParse(seen, out ReleaseVersion? v) ? v : null;
        if (before is not null && before == running) { return UpdatedNote.Nothing; }
        bool updated = before is not null ? before < running : seen is null && placesKept;
        return updated && entry?.Version == running ? UpdatedNote.Show : UpdatedNote.Remember;
    }
}
