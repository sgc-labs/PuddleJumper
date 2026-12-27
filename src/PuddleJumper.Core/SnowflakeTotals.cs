// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The files in the proxy's data folder that hold what was shared: this month's totals, which the data limit counts with, when counting
/// began, and the days and months before. They are carried over, never read for meaning: the sharing program checks each as it starts and
/// begins again at zero for one that is damaged.
/// </summary>
public interface IProxyTotals
{
    /// <summary>
    /// File name to content, for each that is there and can be read. Empty when there are none. This month's totals that are there and
    /// cannot be read have no content, which the sharing program finds damaged: left out, a data limit would start again unsaid.
    /// </summary>
    /// <exception cref="IOException">Another program holds one just now (<see cref="KeptSharing.IsHeld"/>): left out, it would be
    /// lost.</exception>
    IReadOnlyDictionary<string, byte[]> Read(string root);

    /// <summary>Puts them in the data folder of a proxy that has not run yet. One whose name is taken is left as it is.</summary>
    void Put(string root, IReadOnlyDictionary<string, byte[]> files);
}

/// <summary>The totals in the proxy's real data folder, by handles that follow no link, as <see cref="ProxyStopFile"/> does.</summary>
public sealed class ProxyTotalsFiles : IProxyTotals
{
    /// <summary>
    /// The files and the most bytes the sharing program reads of each (statePath, sinceName, pastName and daysName in snowflake\host).
    /// </summary>
    internal static readonly IReadOnlyList<(string Name, int Most)> Names = [("state.json", 64 * 1024), ("totals-since.json", 4 * 1024), ("past-months.json", 64 * 1024), ("past-days.json", 64 * 1024)];

    private const string FileSddl = "O:BAG:SY";

    /// <summary>
    /// Opens the folder the totals are read in: only one that nobody but administrators can change, all the way up. A test swaps it, as its
    /// own folder is not one.
    /// </summary>
    internal Func<string, SafeNode> OpenToRead { get; init; } = root => AdminOnly.OpenChecked(root, directory: true);

    /// <inheritdoc />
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

    /// <inheritdoc />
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
