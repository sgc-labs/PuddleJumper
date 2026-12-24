// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.IO;

namespace PuddleJumper.Setup;

/// <summary>
/// What a removal left of sharing on this PC. The app's helper deletes it, and Windows Installer hears nothing of what the helper could not do, so the setup looks for itself.
/// Only whether the names are there: whose they are is written inside, where an ordinary account may not look.
/// </summary>
internal static class SharingLeftovers
{
    /// <summary>Sharing's folder, as PuddleJumper.Core's SnowflakeProxy.RootPath, and the file beside it, as its ProxyKeptFile (RemovalTruthTests checks they match).</summary>
    internal static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SGC Labs", "Snowflake");

    /// <summary>What goes after the folder's name for the settings and totals an update keeps.</summary>
    internal const string KeptSuffix = ".kept";

    /// <summary>The ones of the two that are there now. Never throws.</summary>
    internal static IReadOnlyList<string> Read() => Read(Folder);

    /// <summary>The same, for a folder of a test's.</summary>
    internal static IReadOnlyList<string> Read(string folder) => [.. new[] { folder, folder + KeptSuffix }.Where(IsThere)];

    // The folder above is for administrators only, so for an ordinary account Directory.Exists says no to what is there. Asked for its attributes, Windows refuses what is there and
    // finds nothing where nothing is. Anything else it says is no proof, so nothing is said of it.
    private static bool IsThere(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }
        catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException or System.Security.SecurityException) { return false; }
    }
}
