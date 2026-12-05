// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// The size Windows' list of apps shows for Puddle Jumper (issue #49). The MSI vpk makes hides Windows Installer's own record (<c>ARPSYSTEMCOMPONENT=1</c>) and writes
/// its own through the Registry table, in the component <see cref="Component"/>, with no <c>EstimatedSize</c>, so Settings &gt; Apps shows no size; vpk 1.2.161 has no
/// option for one. PjPack adds the one Registry row after vpk, in that component and key: a whole number of kilobytes (written <c>#n</c>, a number, as vpk's own
/// <c>NoModify</c> is), the sum of the File table's sizes rounded up. It is what the MSI puts in the install folder; the sharing program the setup copies to
/// ProgramData later is not counted, as no installer counts what the app makes after it is installed.
/// </summary>
public static class AppsListSize
{
    /// <summary>The row's key in the Registry table.</summary>
    public const string RowKey = "PjEstimatedSize";

    /// <summary>The record vpk's template writes (Root -1: HKLM for a per-machine install).</summary>
    public const string ArpKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MSI:" + PackFacts.PackId;

    /// <summary>The component vpk's template puts the record in: the row is installed and removed with the rest of the record.</summary>
    public const string Component = "ArpRegistration";

    /// <summary>The value Windows reads for the size, in kilobytes.</summary>
    public const string ValueName = "EstimatedSize";

    /// <summary>Root -1: HKLM for a per-machine install, HKCU for a per-user one (the same root vpk's record uses).</summary>
    public const int Root = -1;

    /// <summary>The installed files' size in kilobytes: the File table's sizes summed, rounded up. Throws when a size is not a whole number of bytes, or the sum does not fit the value.</summary>
    public static int Kilobytes(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        long bytes = 0;
        foreach (string[] file in msi.Rows("File", "File", "FileSize"))
        {
            if (!long.TryParse(file[1], NumberStyles.None, CultureInfo.InvariantCulture, out long size)) { throw new InvalidOperationException($"The MSI's file {file[0]} has the size '{file[1]}', which is not a whole number of bytes."); }
            if (size > long.MaxValue - 1023 - bytes) { throw new InvalidOperationException("The MSI's files come to more bytes than can be counted."); }   // PjPack reports this one, not an OverflowException
            bytes += size;
        }
        long kilobytes = (bytes + 1023) / 1024;
        return kilobytes is > 0 and <= int.MaxValue
            ? (int)kilobytes
            : throw new InvalidOperationException($"The MSI's files come to {bytes} bytes, which is not a size Windows' list of apps can show.");
    }

    /// <summary>The value as the Registry table writes a number.</summary>
    public static string Value(IMsiTables msi) => "#" + Kilobytes(msi).ToString(CultureInfo.InvariantCulture);

    /// <summary>The rows that write <see cref="ValueName"/> in vpk's record (each as Registry, Root, Key, Name, Value, Component_).</summary>
    private static string[][] SizeRows(IMsiTables msi) =>
        [.. msi.Rows("Registry", "Registry", "Root", "Key", "Name", "Value", "Component_")
            .Where(r => string.Equals(r[2], ArpKey, StringComparison.OrdinalIgnoreCase) && string.Equals(r[3], ValueName, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Whether vpk's record is there as this expects: at least one row of it in <see cref="Component"/>, with Root -1, and none of it in another component.</summary>
    private static string? RecordProblem(IMsiTables msi)
    {
        string[][] record = [.. msi.Rows("Registry", "Registry", "Root", "Key", "Name", "Value", "Component_").Where(r => string.Equals(r[2], ArpKey, StringComparison.OrdinalIgnoreCase))];
        if (!msi.Rows("Component", "Component").Any(c => c[0] == Component)) { return $"The MSI has no {Component} component, where vpk's record in Windows' list of apps goes."; }
        if (!record.Any(r => r[5] == Component && r[1] == Root.ToString(CultureInfo.InvariantCulture))) { return $"The MSI writes no record at {ArpKey} in {Component}: Windows' list of apps would have no entry for the size to go in."; }
        return record.FirstOrDefault(r => r[5] != Component) is { } stray
            ? $"The MSI writes part of the record at {ArpKey} (the Registry row {stray[0]}) from the component {stray[5]}, not {Component}."
            : null;
    }

    /// <summary>
    /// Adds the row unless it is there exactly as it must be. Returns true when it changed the tables (and committed them). Throws <see cref="InvalidOperationException"/>, with nothing
    /// changed, when the MSI is not one the row can be added to as designed: no record in <see cref="Component"/>, or a size row already there that is not this one (vpk
    /// writing its own one day, or a row with another value): two rows writing one value would leave which one wins to Windows Installer.
    /// </summary>
    public static bool Apply(IMsiEditor msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        if (RecordProblem(msi) is { } problem) { throw new InvalidOperationException(problem); }
        string value = Value(msi);
        string[][] rows = SizeRows(msi);
        if (rows.Length == 1 && IsOurs(rows[0], value)) { return false; }
        if (rows.Length > 0) { throw new InvalidOperationException($"The MSI already writes {ValueName} in its record in Windows' list of apps ({string.Join(", ", rows.Select(r => r[0] + " = " + r[4]))}), and not as PjPack would ({RowKey} = {value})."); }
        if (msi.Rows("Registry", "Registry").Any(r => r[0] == RowKey)) { throw new InvalidOperationException($"The MSI already has a Registry row called {RowKey} that is not the one PjPack adds."); }
        msi.Insert("Registry", ("Registry", RowKey), ("Root", Root), ("Key", ArpKey), ("Name", ValueName), ("Value", value), ("Component_", Component));
        msi.Commit();
        return true;
    }

    private static bool IsOurs(string[] row, string value) =>
        row[0] == RowKey && row[1] == Root.ToString(CultureInfo.InvariantCulture) && row[2] == ArpKey && row[3] == ValueName && row[4] == value && row[5] == Component;

    /// <summary>What is wrong with the size in these tables, each as a sentence; empty when it is there exactly as designed (one row, this key, this component, the File table's sum).</summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        if (RecordProblem(msi) is { } record) { problems.Add(record); }
        string value;
        try { value = Value(msi); }
        catch (InvalidOperationException e)
        {
            problems.Add(e.Message);
            return problems;
        }
        string[][] rows = SizeRows(msi);
        if (rows.Length == 0) { problems.Add($"The MSI writes no {ValueName} in its record in Windows' list of apps: Settings > Apps would show no size."); }
        else if (rows.Length > 1) { problems.Add($"The MSI writes {ValueName} {rows.Length} times ({string.Join(", ", rows.Select(r => r[0]))}): only one may."); }
        else if (!IsOurs(rows[0], value))
        {
            string[] r = rows[0];
            problems.Add($"The MSI's {ValueName} row is {r[0]} in {r[5]} at root {r[1]} with the value {r[4]}, not {RowKey} in {Component} at root {Root} with {value} (the installed files' size in kilobytes).");
        }
        return problems;
    }

    /// <summary>Adds the row to an MSI file, on a copy that is checked before it replaces the original (<see cref="MsiPatch.PatchFile"/>).</summary>
    /// <returns>True when the MSI was changed, false when it already had the row.</returns>
    public static bool PatchFile(string msiPath, Func<string, IMsiEditor> openForWrite, Func<string, IMsiTables> openForRead) =>
        MsiPatch.PatchFile(msiPath, Apply, Problems, openForWrite, openForRead);
}

/// <summary>How PjPack changes the MSI vpk made: the file is copied, the copy is changed in a transaction, the copy is read back and checked, and only then does it replace the original.</summary>
public static class MsiPatch
{
    /// <summary>
    /// Makes one change to an MSI file. A file that is not as the change needs (<paramref name="apply"/> throws), or does not check afterwards, is left as it was and the reason is thrown.
    /// </summary>
    /// <param name="msiPath">The MSI.</param>
    /// <param name="apply">Makes the change and commits it; false when the MSI already had it.</param>
    /// <param name="problems">What is wrong with the change in tables read back; empty when it is as designed.</param>
    /// <param name="openForWrite">Opens an MSI's tables for changing.</param>
    /// <param name="openForRead">Opens an MSI's tables read only.</param>
    /// <returns>True when the MSI was changed, false when it already had the change.</returns>
    public static bool PatchFile(string msiPath, Func<IMsiEditor, bool> apply, Func<IMsiTables, IReadOnlyList<string>> problems, Func<string, IMsiEditor> openForWrite, Func<string, IMsiTables> openForRead)
    {
        ArgumentException.ThrowIfNullOrEmpty(msiPath);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(problems);
        ArgumentNullException.ThrowIfNull(openForWrite);
        ArgumentNullException.ThrowIfNull(openForRead);
        string work = msiPath + ".patching";
        File.Copy(msiPath, work, overwrite: true);
        try
        {
            bool changed;
            using (IMsiEditor edit = openForWrite(work)) { changed = apply(edit); }
            if (!changed) { return false; }
            IReadOnlyList<string> found;
            IMsiTables back = openForRead(work);
            try { found = problems(back); }
            finally { (back as IDisposable)?.Dispose(); }
            if (found.Count > 0) { throw new InvalidOperationException("The changed MSI did not check: " + string.Join(" ", found)); }
            File.Move(work, msiPath, overwrite: true);
            return true;
        }
        finally
        {
            if (File.Exists(work)) { File.Delete(work); }
        }
    }
}
