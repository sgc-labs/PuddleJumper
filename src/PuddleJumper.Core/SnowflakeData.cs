// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The names in the proxy's data folder that a start of the sharing program, or our look at it, depends on. The service can write that
/// folder, so what is there may not be what the program leaves.
/// </summary>
internal static class ProxyData
{
    private const string Since = "totals-since.json";

    internal static readonly IReadOnlyList<string> NeededToStart = ["state.json", SnowflakeProxy.StatusKeyName, ProxyStop.FileName];

    internal static bool IsNeededToStart(string name) => NeededToStart.Contains(name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a name that a start, or our look at it, depends on holds what the sharing program does not leave there. Sharing is then made
    /// again. It can come back while the program that left it still runs: after a restart, the next update or Start sharing gets through.
    /// </summary>
    /// <param name="data">The data folder.</param>
    /// <param name="path">Its path, for what is asked by path: a file with a second name is not opened.</param>
    internal static bool BlocksAStart(SafeNode data, string path) => SafeFs.ListChildren(data).Any(e => Blocks(data, path, e));

    private static bool Blocks(SafeNode data, string path, SafeEntry entry)
    {
        string full = Path.Join(path, entry.Name);
        try
        {
            // The program reads this one whole before it looks at its length.
            if (Is(Since)) { return entry.IsLink || new FileInfo(full).Length > MostSince; }
            // Any other file may have a second name: Windows' tool for moving accounts to a new Windows leaves them.
            if (!IsNeededToStart(entry.Name)) { return false; }
            if (entry.IsDirectory || entry.IsLink) { return true; }
            using SafeNode file = SafeFs.OpenChild(data, entry.Name, directory: false);
            // Windows puts no new file over a read-only one, and the key is a new file at each start.
            return Is(SnowflakeProxy.StatusKeyName) && File.GetAttributes(full).HasFlag(FileAttributes.ReadOnly);
        }
        catch (UnsafePathException) { return true; }
        // held, refused or gone just now: an antivirus, or the program saving it
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }

        bool Is(string name) => entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    private static int MostSince => ProxyTotalsFiles.Names.Single(n => n.Name == Since).Most;
}
