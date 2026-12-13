// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PjPack;

/// <summary>
/// The MSI's file and folder removal rows, held so that an update keeps the helper's support log (sgc-labs/sgc-shared#95, #103): an update runs the
/// removal of the version before (MajorUpgrade, afterInstallInitialize), and that removal deletes every file its RemoveFile rows match (Microsoft Learn,
/// "RemoveFile table"). So the only file named is the helper's lock, in the helper's support folder, on removal only; the other rows are folders, which go
/// only when empty. The log of a complete removal is deleted by the helper itself, which the MSI starts only when no upgrade is running
/// (<see cref="UninstallRemoval"/>). These are the rules the built MSI is held to, so a change to the WiX source that breaks one fails the pack.
/// </summary>
public static class SupportLogKept
{
    /// <summary>The helper's lock: the one file the MSI removes by name (Sgc.Core's HelperLock.FileName).</summary>
    public const string LockName = "helper.lock";

    /// <summary>The folder the helper keeps its lock and log in, inside the folder its program is installed in (Sgc.Core's SupportLogStore.FolderName).</summary>
    public const string FolderName = "support";

    /// <summary>The support folder's key in the Directory table.</summary>
    public const string FolderKey = "SupportFolder";

    /// <summary>The folder the helper's program is installed in.</summary>
    public const string ParentKey = "CurrentFolder";

    /// <summary>The RemoveFile table's InstallMode for a removal only (msidbRemoveFileInstallModeOnRemove).</summary>
    public const string OnRemove = "2";

    /// <summary>
    /// What is wrong with the removal rows in these tables, each as a sentence; empty when they are exactly as designed. Fail closed: a wildcard, the log,
    /// its guard or any other file name, a file row in another folder, a row that also runs on install, or no row for the lock is a problem.
    /// </summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        const string Why = "an update runs the removal of the version before, so the support log would go with every update";

        string[][] folder = [.. msi.Rows("Directory", "Directory", "Directory_Parent", "DefaultDir").Where(r => r[0] == FolderKey)];
        if (folder.Length != 1 || folder[0][1] != ParentKey || LongName(folder[0][2].Split(':')[0]) != FolderName)   // DefaultDir may be "target:source": the target
        {
            problems.Add($"The MSI's {FolderKey} is not the folder {FolderName} inside {ParentKey}, where the helper keeps its lock and log.");
        }

        IReadOnlyList<string[]> rows = msi.Rows("RemoveFile", "FileKey", "Component_", "FileName", "DirProperty", "InstallMode");
        int locks = 0;
        foreach (string[] row in rows)
        {
            string key = row[0], name = row[2], where = row[3], mode = row[4];
            if (mode != OnRemove)
            {
                problems.Add($"The MSI's RemoveFile row {key} has InstallMode {(mode.Length == 0 ? "(none)" : mode)}: every row is for a removal only ({OnRemove}).");
            }
            if (name.Length == 0) { continue; }   // a folder, which goes only when empty
            string file = LongName(name);
            if (file == LockName && where == FolderKey) { locks++; continue; }
            problems.Add($"The MSI's RemoveFile row {key} removes {file} in {(where.Length == 0 ? "(no folder)" : where)}: only {LockName} in {FolderKey} is designed, as {Why}.");
        }
        if (locks != 1)
        {
            problems.Add($"The MSI has {locks} RemoveFile rows for {LockName} in {FolderKey}: exactly one is designed, by name, never a wildcard, as {Why}.");
        }
        return problems;
    }

    // a file or folder name as "short|long": the long one is the real name
    private static string LongName(string name)
    {
        int bar = name.IndexOf('|', StringComparison.Ordinal);
        return bar >= 0 ? name[(bar + 1)..] : name;
    }
}
