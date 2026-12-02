// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PjPack;

/// <summary>
/// An MSI's tables read through Windows Installer's own scripting object, opened read only: the database is looked at, never run, so nothing is
/// installed, no file is extracted and no restore point is made. A table the MSI does not have has no rows.
/// </summary>
public sealed class WindowsInstallerTables : IMsiTables, IDisposable
{
    private const int ReadOnly = 0;   // msiOpenDatabaseModeReadOnly
    private readonly object _installer;
    private readonly object _database;

    /// <summary>Opens the MSI.</summary>
    public WindowsInstallerTables(string path)
    {
        Type type = Type.GetTypeFromProgID("WindowsInstaller.Installer") ?? throw new InvalidOperationException("Windows Installer's scripting object is not available.");
        _installer = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Windows Installer's scripting object could not be made.");
        _database = Call(_installer, "OpenDatabase", path, ReadOnly);
    }

    /// <inheritdoc />
    public IReadOnlyList<string[]> Rows(string table, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(columns);
        if (!table.All(char.IsAsciiLetterOrDigit) || columns.Any(c => !c.All(c1 => char.IsAsciiLetterOrDigit(c1) || c1 == '_'))) { throw new ArgumentException("A table or column name that is not plain."); }
        string list = columns.Length == 0 ? "*" : string.Join(',', columns.Select(c => "`" + c + "`"));
        object? view = null;
        try
        {
            try
            {
                view = Call(_database, "OpenView", $"SELECT {list} FROM `{table}`");
                _ = Call(view, "Execute");
            }
            catch (TargetInvocationException e) when (e.InnerException is COMException)
            {
                return [];   // no such table (or no such column: the callers name only columns the MSI's tables have)
            }
            List<string[]> rows = [];
            while (Call(view, "Fetch") is { } record)
            {
                try
                {
                    string[] values = new string[columns.Length];
                    for (int i = 0; i < values.Length; i++)
                    {
                        values[i] = (Get(record, "StringData", i + 1) as string) ?? string.Empty;
                    }
                    rows.Add(values);
                }
                finally { _ = Marshal.FinalReleaseComObject(record); }
            }
            return rows;
        }
        finally
        {
            if (view is not null)
            {
                _ = Call(view, "Close");
                _ = Marshal.FinalReleaseComObject(view);
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _ = Marshal.FinalReleaseComObject(_database);
        _ = Marshal.FinalReleaseComObject(_installer);
    }

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, binder: null, target, args, CultureInfo.InvariantCulture)!;

    private static object? Get(object target, string property, params object[] args) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, binder: null, target, args, CultureInfo.InvariantCulture);
}
