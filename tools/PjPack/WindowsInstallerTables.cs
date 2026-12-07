// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PjPack;

/// <summary>
/// An MSI's tables read through Windows Installer's own scripting object, opened read only: the database is looked at, never run, so nothing is
/// installed, no file is extracted and no restore point is made. A table the MSI does not have has no rows; any other failure to read a table is thrown, so a check that something is absent cannot
/// pass because the question failed. Opened to write (only PjPack's own step on a
/// copy of the MSI, issue sgc-labs/Chappaai#222), the changes are held in a transaction until <see cref="Commit"/>: closing without it drops them.
/// </summary>
public sealed class WindowsInstallerTables : IMsiEditor
{
    private const int ReadOnly = 0, Transact = 1;   // msiOpenDatabaseModeReadOnly, msiOpenDatabaseModeTransact
    private const uint Success = 0, NoMoreItems = 259, BadQuerySyntax = 1615;
    private const int TableNotThere = 2;   // msiTableStateNone: what the database's TablePersistent says of a table it does not have (1 is a table that is there)
    private readonly object _installer;
    private readonly object _database;
    private readonly string _path;
    private bool _disposed;

    /// <summary>Opens the MSI, read only unless <paramref name="write"/> says otherwise.</summary>
    public WindowsInstallerTables(string path, bool write = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        _path = Path.GetFullPath(path);
        Type type = Type.GetTypeFromProgID("WindowsInstaller.Installer") ?? throw new InvalidOperationException("Windows Installer's scripting object is not available.");
        _installer = Activator.CreateInstance(type) ?? throw new InvalidOperationException("Windows Installer's scripting object could not be made.");
        try { _database = Call(_installer, "OpenDatabase", path, write ? Transact : ReadOnly); }
        catch
        {
            _ = Marshal.FinalReleaseComObject(_installer);   // nothing else holds it when the constructor does not finish
            throw;
        }
    }

    /// <inheritdoc />
    public void Insert(string table, params (string Column, object Value)[] row)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(row);
        if (row.Length == 0 || !Plain(table) || row.Any(c => c.Column.Length == 0 || !c.Column.All(c1 => char.IsAsciiLetterOrDigit(c1) || c1 == '_'))) { throw new ArgumentException("A table or column name that is not plain."); }
        string columns = string.Join(',', row.Select(c => "`" + c.Column + "`")), marks = string.Join(',', row.Select(_ => "?"));
        object? view = null, record = null;
        try
        {
            view = Call(_database, "OpenView", $"INSERT INTO `{table}` ({columns}) VALUES ({marks})");
            record = Call(_installer, "CreateRecord", row.Length);
            for (int i = 0; i < row.Length; i++)
            {
                switch (row[i].Value)
                {
                    case int number: Set(record, "IntegerData", i + 1, number); break;
                    case string text: Set(record, "StringData", i + 1, text); break;
                    default: throw new ArgumentException("A value that is neither text nor a whole number.");
                }
            }
            _ = Call(view, "Execute", record);
        }
        finally
        {
            if (record is not null) { _ = Marshal.FinalReleaseComObject(record); }
            if (view is not null)
            {
                _ = Call(view, "Close");
                _ = Marshal.FinalReleaseComObject(view);
            }
        }
    }

    /// <inheritdoc />
    public void Delete(string table, string keyColumn, string key)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(keyColumn);
        ArgumentNullException.ThrowIfNull(key);
        if (table.Length == 0 || keyColumn.Length == 0 || key.Length == 0 || !Plain(table) || !keyColumn.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) { throw new ArgumentException("A table, column or key that is not plain."); }
        object? view = null;
        try
        {
            view = Call(_database, "OpenView", $"DELETE FROM `{table}` WHERE `{keyColumn}` = '{key}'");
            _ = Call(view, "Execute");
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
    public void Commit() => _ = Call(_database, "Commit");

    /// <inheritdoc />
    public bool HasTable(string table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (!Plain(table)) { throw new ArgumentException("A table name that is not plain."); }
        return TableIsThere(table);
    }

    /// <summary>A table's name as these queries take it: letters, digits and underscores (Windows Installer's own tables, such as _Validation, start with one).</summary>
    private static bool Plain(string table) => table.Length > 0 && table.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <inheritdoc />
    public void CreateTable(string table, string columns)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(columns);
        if (table.Length == 0 || !table.All(char.IsAsciiLetterOrDigit) || columns.Length == 0 || columns.Any(char.IsControl)) { throw new ArgumentException("A table name or columns that are not plain."); }
        object? view = null;
        try
        {
            view = Call(_database, "OpenView", $"CREATE TABLE `{table}` ({columns})");
            _ = Call(view, "Execute");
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
    public IReadOnlyList<string[]> Rows(string table, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(columns);
        if (!Plain(table) || columns.Any(c => !c.All(c1 => char.IsAsciiLetterOrDigit(c1) || c1 == '_'))) { throw new ArgumentException("A table or column name that is not plain."); }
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
    /// <remarks>
    /// Read through msi.dll itself, on its own read-only handle: the scripting object hands a stream back only as text, which does not keep a picture's
    /// bytes as they are.
    /// </remarks>
    public byte[]? Binary(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.')) { throw new ArgumentException("A row name that is not plain."); }
        Check(NativeMethods.MsiOpenDatabaseW(_path, IntPtr.Zero, out uint database));   // no persist mode: MSIDBOPEN_READONLY
        uint view = 0, record = 0;   // an MSIHANDLE is 32 bits, not a pointer
        try
        {
            uint opened = NativeMethods.MsiDatabaseOpenViewW(database, $"SELECT `Data` FROM `Binary` WHERE `Name` = '{name}'", out view);
            if (opened == BadQuerySyntax) { return null; }   // the MSI has no Binary table
            Check(opened);
            Check(NativeMethods.MsiViewExecute(view, 0));
            uint fetched = NativeMethods.MsiViewFetch(view, out record);
            if (fetched == NoMoreItems) { return null; }
            Check(fetched);
            byte[] data = new byte[NativeMethods.MsiRecordDataSize(record, 1)];
            int read = 0;
            while (read < data.Length)
            {
                uint chunk = (uint)(data.Length - read);
                byte[] part = new byte[chunk];
                Check(NativeMethods.MsiRecordReadStream(record, 1, part, ref chunk));
                if (chunk == 0) { break; }
                Array.Copy(part, 0, data, read, chunk);
                read += (int)chunk;
            }
            return read == data.Length ? data : throw new InvalidOperationException($"The MSI's {name} stopped after {read} of its {data.Length} bytes.");
        }
        finally
        {
            foreach (uint handle in new[] { record, view, database })
            {
                if (handle != 0) { _ = NativeMethods.MsiCloseHandle(handle); }
            }
        }
    }

    private static void Check(uint result)
    {
        if (result != Success) { throw new Win32Exception((int)result); }
    }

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

    private static void Set(object target, string property, params object[] args) =>
        target.GetType().InvokeMember(property, BindingFlags.SetProperty, binder: null, target, args, CultureInfo.InvariantCulture);

    private static object? Get(object target, string property, params object[] args) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, binder: null, target, args, CultureInfo.InvariantCulture);

    private static class NativeMethods
    {
        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiOpenDatabaseW(string databasePath, IntPtr persist, out uint database);

        [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiDatabaseOpenViewW(uint database, string query, out uint view);

        [DllImport("msi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiViewExecute(uint view, uint record);

        [DllImport("msi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiViewFetch(uint view, out uint record);

        [DllImport("msi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiRecordDataSize(uint record, uint field);

        [DllImport("msi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiRecordReadStream(uint record, uint field, [Out] byte[] buffer, ref uint size);

        [DllImport("msi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint MsiCloseHandle(uint handle);
    }
}
