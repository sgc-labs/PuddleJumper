// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PjPack;

/// <summary>
/// An MSI's tables read through Windows Installer's own scripting object, opened read only: the database is looked at, never run, so nothing is
/// installed, no file is extracted and no restore point is made. A table the MSI does not have has no rows; any other failure to read a table is
/// thrown, so a check that something is absent cannot pass because the question failed.
/// </summary>
public sealed class WindowsInstallerTables : IMsiTables
{
    private const int ReadOnly = 0;   // msiOpenDatabaseModeReadOnly
    private const int TableNotThere = 2;   // msiTableStateNone: what the database's TablePersistent says of a table it does not have (1 is a table that is there)
    private readonly object _installer;
    private readonly object _database;
    private bool _disposed;

    /// <summary>Opens the MSI, read only.</summary>
    public WindowsInstallerTables(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        Type type = Type.GetTypeFromProgID("WindowsInstaller.Installer") ?? throw new InvalidOperationException("Windows Installer's scripting object is not available.");
        _installer = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Windows Installer's scripting object could not be made.");
        try { _database = Call(_installer, "OpenDatabase", Path.GetFullPath(path), ReadOnly); }
        catch
        {
            _ = Marshal.FinalReleaseComObject(_installer);   // nothing else holds it when the constructor does not finish
            throw;
        }
    }

    /// <summary>A table's or a column's name as these queries take it: letters, digits and underscores (Windows Installer's own tables, such as _Validation, start with one).</summary>
    private static bool Plain(string name) => name.Length > 0 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <inheritdoc />
    public IReadOnlyList<string[]> Rows(string table, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(columns);
        if (!Plain(table) || columns.Any(c => !Plain(c))) { throw new ArgumentException("A table or column name that is not plain."); }
        string list = columns.Length == 0 ? "*" : string.Join(',', columns.Select(c => "`" + c + "`"));
        object? view = null;
        bool executed = false;
        try
        {
            try
            {
                view = Call(_database, "OpenView", $"SELECT {list} FROM `{table}`");
                _ = Call(view, "Execute");
                executed = true;
            }
            catch (TargetInvocationException e) when (e.InnerException is COMException failure)
            {
                // Only a table the MSI does not have is empty. A column it lacks, a damaged file or anything else is a failed question, not an answer.
                if (TableIsThere(table)) { throw new InvalidOperationException($"Windows Installer could not read the MSI's {table} table: {failure.Message}", failure); }
                return [];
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
                if (executed) { _ = Call(view, "Close"); }   // a view whose Execute failed has nothing to close, and closing it would hide the real error
                _ = Marshal.FinalReleaseComObject(view);
            }
        }
    }

    private bool TableIsThere(string table) => Get(_database, "TablePersistent", table) is not TableNotThere;

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true;
        _ = Marshal.FinalReleaseComObject(_database);
        _ = Marshal.FinalReleaseComObject(_installer);
    }

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, binder: null, target, args, CultureInfo.InvariantCulture)!;

    private static object? Get(object target, string property, params object[] args) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, binder: null, target, args, CultureInfo.InvariantCulture);
}
