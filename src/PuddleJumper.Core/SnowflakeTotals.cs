// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The files in the proxy's data folder that hold what was shared: this month's totals, which the data limit counts with, when counting
/// began, and the days and months before. They are carried over, never read for meaning: the sharing program checks each as it starts, and
/// begins again at zero for one that is damaged.
/// </summary>
public interface IProxyTotals
{
    /// <summary>
    /// File name to content, for each that can be read. This month's totals that are there and cannot be read come with no content, which
    /// the sharing program finds damaged: left out, a data limit would start again unsaid.
    /// </summary>
    /// <exception cref="IOException">Another program holds one just now (<see cref="KeptSharing.IsHeld"/>): left out, it would be
    /// lost.</exception>
    IReadOnlyDictionary<string, byte[]> Read(string root);

    /// <summary>For a proxy that has not run yet. A file whose name is taken is left as it is.</summary>
    void Put(string root, IReadOnlyDictionary<string, byte[]> files);
}

/// <summary>By handles that follow no link, as <see cref="ProxyStopFile"/>.</summary>
public sealed class ProxyTotalsFiles : IProxyTotals
{
    /// <summary>
    /// The most bytes are those the sharing program reads of each (statePath, sinceName, pastName and daysName in snowflake\host).
    /// </summary>
    internal static readonly IReadOnlyList<(string Name, int Most)> Names = [("state.json", 64 * 1024), ("totals-since.json", 4 * 1024), ("past-months.json", 64 * 1024), ("past-days.json", 64 * 1024)];

    private const string FileSddl = "O:BAG:SY";

    /// <summary>
    /// Only a folder that nobody but administrators can change, all the way up. A test swaps it: its own folder is not one.
    /// </summary>
    internal Func<string, SafeNode> OpenToRead { get; init; } = root => AdminOnly.OpenChecked(root, directory: true);

    public IReadOnlyDictionary<string, byte[]> Read(string root)
    {
        Dictionary<string, byte[]> found = new(StringComparer.Ordinal);
        try
        {
            using SafeNode folder = OpenToRead(root);
            using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
            foreach ((string name, int most) in Names)
            {
                try
                {
                    using SafeNode file = SafeFs.OpenChild(data, name, directory: false, SafeAccess.Read);
                    // one that is too long comes over cut, so the sharing program still finds it damaged, not missing
                    found[name] = SafeFs.ReadHead(file, most);
                }
                // not there, or not one to carry over
                catch (Exception e) when (e is IOException or UnauthorizedAccessException && !KeptSharing.IsHeld(e))
                {
                    if (name == Names[0].Name && !SafeFs.IsNotThere(e)) { found[name] = []; }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && !KeptSharing.IsHeld(e)) { }
        return found;
    }

    public void Put(string root, IReadOnlyDictionary<string, byte[]> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0) { return; }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        SafeFs.EnablePrivileges();   // setting the owner of a new file needs them
        foreach ((string name, int most) in Names)
        {
            if (!files.TryGetValue(name, out byte[]? content) || content.Length > most) { continue; }
            using SafeNode file = SafeFs.CreateChild(data, name, directory: false, SafeFs.FromSddl(FileSddl));
            SafeFs.ReplaceAll(file, content);
        }
    }
}
