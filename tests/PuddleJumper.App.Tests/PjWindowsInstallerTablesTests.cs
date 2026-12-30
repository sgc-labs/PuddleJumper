// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Reflection;
using PjPack;

namespace PuddleJumper.App.Tests;

/// <summary>
/// How PjPack reads an MSI's tables through Windows Installer: a table the MSI does not have is empty, any other failure to read a table is an error and never
/// "no rows" (a check that something is absent must not pass because the question failed), and the file is let go of. Each test makes its own small database in its own folder:
/// no release, no installer and nothing on the PC is touched.
/// </summary>
public sealed class PjWindowsInstallerTablesTests : IDisposable
{
    private readonly string _scratch = Path.Join(Repo.Root, ".pack-test-" + Guid.NewGuid().ToString("N")[..8]);   // its own folder, as the other classes have

    public PjWindowsInstallerTablesTests() => Directory.CreateDirectory(_scratch);

    public void Dispose()
    {
        try { Directory.Delete(_scratch, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>A database with one table, Thing (Key, Value), holding the rows given.</summary>
    private string Database(params (string Key, string Value)[] things)
    {
        string path = Path.Join(_scratch, Guid.NewGuid().ToString("N")[..8] + ".msi");
        object installer = Activator.CreateInstance(Type.GetTypeFromProgID("WindowsInstaller.Installer")!)!;
        object database = Call(installer, "OpenDatabase", path, 3);   // msiOpenDatabaseModeCreate
        try
        {
            Execute(database, "CREATE TABLE `Thing` (`Key` CHAR(32) NOT NULL, `Value` CHAR(72) PRIMARY KEY `Key`)");
            foreach ((string key, string value) in things)
            {
                object record = Call(installer, "CreateRecord", 2);
                Set(record, "StringData", 1, key);
                Set(record, "StringData", 2, value);
                Execute(database, "INSERT INTO `Thing` (`Key`, `Value`) VALUES (?, ?)", record);
                _ = System.Runtime.InteropServices.Marshal.FinalReleaseComObject(record);   // a database stays open while anything made from it is held
            }
            _ = Call(database, "Commit");
        }
        finally
        {
            _ = System.Runtime.InteropServices.Marshal.FinalReleaseComObject(database);
            _ = System.Runtime.InteropServices.Marshal.FinalReleaseComObject(installer);
        }
        return path;
    }

    private static void Execute(object database, string sql, object? record = null)
    {
        object view = Call(database, "OpenView", sql);
        _ = record is null ? Call(view, "Execute") : Call(view, "Execute", record);
        _ = Call(view, "Close");
        _ = System.Runtime.InteropServices.Marshal.FinalReleaseComObject(view);
    }

    private static object Call(object target, string method, params object[] args) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, binder: null, target, args, CultureInfo.InvariantCulture)!;

    private static void Set(object target, string property, params object[] args) =>
        target.GetType().InvokeMember(property, BindingFlags.SetProperty, binder: null, target, args, CultureInfo.InvariantCulture);

    [Fact]
    public void ATableTheMsiHasIsReadAsItsRows()
    {
        using WindowsInstallerTables tables = new(Database(("a", "one"), ("b", "two")));
        Assert.Equal([["a", "one"], ["b", "two"]], tables.Rows("Thing", "Key", "Value").OrderBy(r => r[0], StringComparer.Ordinal));
        Assert.Equal(2, tables.Rows("Thing").Count);   // with no column named, only how many rows there are
    }

    [Fact]
    public void ATableTheMsiDoesNotHaveHasNoRows()
    {
        using WindowsInstallerTables tables = new(Database(("a", "one")));
        Assert.Empty(tables.Rows("ServiceInstall", "ServiceInstall", "Name"));
        Assert.Empty(tables.Rows("Environment", "Environment"));
        Assert.Single(tables.Rows("Thing", "Key"));   // and asking after a missing table does not spoil the next question
    }

    [Fact]
    public void AColumnATableLacksIsAnErrorAndNotAnEmptyTable()
    {
        using WindowsInstallerTables tables = new(Database(("a", "one")));
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => tables.Rows("Thing", "Key", "Nothing"));
        Assert.Contains("Thing", error.Message, StringComparison.Ordinal);
        Assert.NotNull(error.InnerException);
        Assert.Single(tables.Rows("Thing", "Key"));   // the failed question leaves it usable
    }

    [Theory]
    [InlineData("Thing` WHERE", "Key")]
    [InlineData("Thing", "Key` FROM")]
    [InlineData("", "Key")]
    public void ANameThatIsNotPlainIsNotAsked(string table, string column)
    {
        using WindowsInstallerTables tables = new(Database(("a", "one")));
        _ = Assert.Throws<ArgumentException>(() => tables.Rows(table, column));
    }

    [Fact]
    public void ATableAnEmptyDatabaseHoldsWithNoRowsIsEmptyToo()
    {
        using WindowsInstallerTables tables = new(Database());
        Assert.Empty(tables.Rows("Thing", "Key", "Value"));
    }

    [Fact]
    public void LettingGoReleasesTheFileAndDoingItTwiceIsHarmless()
    {
        string path = Database(("a", "one"));
        WindowsInstallerTables tables = new(path);
        Assert.Single(tables.Rows("Thing", "Key"));
        tables.Dispose();
        tables.Dispose();
        File.Delete(path);   // a file still held open would refuse
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AFileThatIsNotAnMsiFailsToOpen()
    {
        string path = Path.Join(_scratch, "not-an-msi.msi");
        File.WriteAllText(path, "this is not a database");
        _ = Assert.ThrowsAny<Exception>(() => new WindowsInstallerTables(path));
        File.Delete(path);   // and leaves the file alone (the installer object it releases never opened it, so this cannot see that release)
        Assert.False(File.Exists(path));
    }
}
