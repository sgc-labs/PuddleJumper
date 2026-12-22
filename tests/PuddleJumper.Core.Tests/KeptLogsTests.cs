// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Deleting the logs Puddle Jumper's side keeps, and what the app tells the helper about them. Everything happens in folders of the test's own.</summary>
public sealed class KeptLogsTests
{
    private static readonly Func<TimeSpan, CancellationToken, Task> NoWait = (_, _) => Task.CompletedTask;

    private static string ProxyFolder(TestFolder folder)
    {
        string root = folder.MakeDirectory("Snowflake");
        folder.MakeFile(@"Snowflake\snowflake.conf", "MetricsPort=2000\r\n");
        folder.MakeFile(@"Snowflake\sgc-setup.txt", "service=SgcSnowflake\r\nkind=snowflake\r\n");
        folder.MakeFile(@"Snowflake\data\state.json", "{\"totals\":1}");
        folder.MakeFile(@"Snowflake\data\totals-since.json", "{\"created\":1}");
        folder.MakeFile(@"Snowflake\data\past-months.json", "{\"months\":1}");
        foreach (string name in new[] { "snowflake.log", "snowflake.log.1", "crash.log", "crash.log.1", ".crash-123456.tmp" }) { folder.MakeFile(@"Snowflake\data\" + name, "a log"); }
        return root;
    }

    [Fact]
    public async Task OnlyProxyLogsAreDeletedAndOtherFilesStay()
    {
        using TestFolder folder = new();
        string root = ProxyFolder(folder);
        folder.MakeFile(@"Snowflake\data\notes.txt", "not a log");
        folder.MakeFile(@"Snowflake\data\snowflake.log.2", "not one of the two it keeps");
        await new KeptLogFiles(folder.Path, NoWait).DeleteProxyLogsAsync(root, CancellationToken.None);
        Assert.Equal(["notes.txt", "past-months.json", "snowflake.log.2", "state.json", "totals-since.json"], Directory.GetFiles(Path.Combine(root, "data")).Select(f => Path.GetFileName(f)!).Order().ToList());
        Assert.True(File.Exists(Path.Combine(root, "snowflake.conf")));
        Assert.True(File.Exists(Path.Combine(root, "sgc-setup.txt")));
        Assert.Equal("{\"totals\":1}", File.ReadAllText(Path.Combine(root, "data", "state.json")));
    }

    [Fact]
    public async Task NoLogsNoDataFolderOrNoProxyFolderIsNotAFailure()
    {
        using TestFolder folder = new();
        KeptLogFiles logs = new(folder.Path, NoWait);
        string root = folder.MakeDirectory("Snowflake");
        await logs.DeleteProxyLogsAsync(root, CancellationToken.None);   // no data folder
        _ = folder.MakeDirectory(@"Snowflake\data");
        await logs.DeleteProxyLogsAsync(root, CancellationToken.None);   // nothing in it
        await logs.DeleteProxyLogsAsync(folder.Combine("Nothing"), CancellationToken.None);   // no proxy
        Assert.True(Directory.Exists(Path.Combine(root, "data")));
    }

    [Fact]
    public void ALogThatVanishesBeforeItsTurnDoesNotKeepTheOthers()
    {
        using TestFolder folder = new();
        string root = ProxyFolder(folder);
        List<string> listed = [];
        KeptLogFiles.DeleteProxyLogsNow(root, name =>
        {
            if (listed.Count == 0) { File.Delete(Path.Combine(root, "data", name)); }   // the program renamed its crash log's working copy just now
            listed.Add(name);
        });
        Assert.Equal(5, listed.Count);
        Assert.Equal(["past-months.json", "state.json", "totals-since.json"], Directory.GetFiles(Path.Combine(root, "data")).Select(f => Path.GetFileName(f)!).Order().ToList());
    }

    [Fact]
    public async Task AFolderThatHasALogsNameIsNotALogAndIsLeftAlone()
    {
        using TestFolder folder = new();
        string root = folder.MakeDirectory("Snowflake");
        folder.MakeFile(@"Snowflake\data\snowflake.log\inside.txt", "kept");
        await new KeptLogFiles(folder.Path, NoWait).DeleteProxyLogsAsync(root, CancellationToken.None);
        Assert.True(File.Exists(Path.Combine(root, "data", "snowflake.log", "inside.txt")));
    }

    [Fact]
    public async Task AnOpenLogIsRetriedAndAStuckOneFails()
    {
        using TestFolder folder = new();
        string root = ProxyFolder(folder);
        string held = Path.Combine(root, "data", "snowflake.log");
        FileStream open = new(held, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);   // as the proxy has it: nobody may delete it
        int waits = 0;
        try
        {
            await new KeptLogFiles(folder.Path, (_, _) => { if (++waits == 2) { open.Dispose(); } return Task.CompletedTask; }).DeleteProxyLogsAsync(root, CancellationToken.None);
        }
        finally
        {
            open.Dispose();
        }
        Assert.Equal(2, waits);
        Assert.False(File.Exists(held));
        Assert.False(File.Exists(Path.Combine(root, "data", "crash.log")));

        // never freed: after the tries it is an IOException, so the run says it could not finish
        string stuck = Path.Combine(root, "data", "crash.log.1");
        folder.MakeFile(@"Snowflake\data\crash.log.1", "again");
        using FileStream never = new(stuck, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        _ = await Assert.ThrowsAnyAsync<IOException>(() => new KeptLogFiles(folder.Path, NoWait).DeleteProxyLogsAsync(root, CancellationToken.None));
        Assert.True(File.Exists(stuck));
    }

    [Fact]
    public void WhichNamesAreTheProxysLogs()
    {
        foreach (string yes in new[] { "snowflake.log", "snowflake.log.1", "crash.log", "crash.log.1", "SNOWFLAKE.LOG", ".crash-8675309.tmp" }) { Assert.True(KeptLogFiles.IsProxyLog(yes), yes); }
        foreach (string no in new[] { "state.json", "totals-since.json", "past-months.json", ".totals-since-8675309.tmp", ".state-8675309.tmp", "snowflake.conf", "snowflake.log.2", "snowflake.log.bak", "crash.log.1.old", "xcrash.log", "crash-1.tmp", "geoip", "" }) { Assert.False(KeptLogFiles.IsProxyLog(no), no); }
    }

    // ---- the helper's support log

    [Fact]
    public void TheSupportLogIsDeletedButItsFolderStays()
    {
        using TestFolder folder = new();
        string helper = folder.MakeDirectory("helper");
        folder.MakeFile(@"helper\support\support.log", "run 2026-12-02T10:15Z SnowflakeSettings\n");
        folder.MakeFile(@"helper\Other.exe", "not touched");
        SupportLogStore.Delete(helper, _ => null);
        Assert.False(File.Exists(SupportLogStore.PathFor(helper)));
        Assert.True(Directory.Exists(Path.Combine(helper, "support")));
        Assert.True(File.Exists(Path.Combine(helper, "Other.exe")));
        SupportLogStore.Delete(helper, _ => null);   // none to delete: fine
        SupportLogStore.Delete(folder.Combine("no-helper"), _ => null);   // no folder: fine
    }

    [Fact]
    public void TheSupportLogOfAFolderOthersCanChangeIsNeverTouched()
    {
        using TestFolder folder = new();
        string helper = folder.MakeDirectory("helper");
        folder.MakeFile(@"helper\support\support.log", "kept");
        _ = Assert.Throws<UnsafePathException>(() => SupportLogStore.Delete(helper, _ => "Users can change it"));
        Assert.True(File.Exists(SupportLogStore.PathFor(helper)));
        _ = Assert.Throws<ArgumentException>(() => SupportLogStore.Delete(@"helper", _ => null));   // never a path that depends on the current folder
    }

    [Fact]
    public void TheSupportLogInUseIsAFailureNotASilentLeftover()
    {
        using TestFolder folder = new();
        string helper = folder.MakeDirectory("helper");
        string log = folder.MakeFile(@"helper\support\support.log", "in use");
        using FileStream open = new(log, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        _ = Assert.ThrowsAny<IOException>(() => SupportLogStore.Delete(helper, _ => null));
        Assert.True(File.Exists(log));
    }

    // ---- what the app tells the helper

    private static string Conf(TestFolder folder, string text) => folder.MakeFile("snowflake.conf", text);

    [Fact]
    public void LogsAreKeptWhereTheFileSaysSoOrSaysNothingAndWhereThereIsNoProxyYet()
    {
        using TestFolder folder = new();
        Assert.True(SnowflakeLogChoice.Keeping(folder.Combine("snowflake.conf")));   // no proxy yet: nothing has been chosen
        Assert.False(SnowflakeLogChoice.TurnedOff(folder.Combine("snowflake.conf")));
        string conf = Conf(folder, "MetricsPort=2000\r\n");
        Assert.True(SnowflakeLogChoice.Keeping(conf));
        File.WriteAllText(conf, "MetricsPort=2000\r\nKeepLogs=1\r\n");
        Assert.True(SnowflakeLogChoice.Keeping(conf));
        Assert.False(SnowflakeLogChoice.TurnedOff(conf));
        File.WriteAllText(conf, "MetricsPort=2000\r\nKeepLogs=0\r\n");
        Assert.False(SnowflakeLogChoice.Keeping(conf));
        Assert.True(SnowflakeLogChoice.TurnedOff(conf));
    }

    [Fact]
    public void AFolderClosedToThisAccountIsNoChoiceToKeepLogs()
    {
        // another account set up sharing: its folder hides the settings file, which is not the same as no proxy
        using TestFolder folder = new();
        string closedFolder = Directory.CreateDirectory(folder.Combine("closed")).FullName;
        string conf = Path.Combine(closedFolder, "snowflake.conf");
        File.WriteAllText(conf, "MetricsPort=2000\r\nKeepLogs=0\r\n");
        DirectoryInfo info = new(closedFolder);
        try
        {
            System.Security.AccessControl.DirectorySecurity closed = new();
            closed.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);   // its owner may still open it again
            info.SetAccessControl(closed);
            Assert.False(WithoutPrivileges.Run(() => SnowflakeLogChoice.Keeping(conf)));   // as the app asks: with no Backup privilege
            Assert.False(WithoutPrivileges.Run(() => SnowflakeLogChoice.TurnedOff(conf)));
        }
        finally
        {
            System.Security.AccessControl.DirectorySecurity open = new();
            open.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
            info.SetAccessControl(open);
        }
    }

    [Fact]
    public void RemovalLogsOnlyWhenTheFileSaysKeepLogs()
    {
        using TestFolder folder = new();
        Assert.False(SnowflakeLogChoice.KeepingSafely(() => Open(folder.Combine("snowflake.conf"))));   // no proxy: nothing to remove, nothing to log
        string conf = Conf(folder, "MetricsPort=2000\r\n");
        Assert.True(SnowflakeLogChoice.KeepingSafely(() => Open(conf)));
        File.WriteAllText(conf, "MetricsPort=2000\r\nKeepLogs=1\r\n");
        Assert.True(SnowflakeLogChoice.KeepingSafely(() => Open(conf)));
        File.WriteAllText(conf, "MetricsPort=2000\r\nKeepLogs=0\r\n");
        Assert.False(SnowflakeLogChoice.KeepingSafely(() => Open(conf)));   // the person turned logs off
        File.WriteAllText(conf, "this is not a settings file");
        Assert.False(SnowflakeLogChoice.KeepingSafely(() => Open(conf)));   // not read: not a choice to write
        File.WriteAllText(conf, "MetricsPort=2000\r\n# " + new string('x', SnowflakeConf.MaxBytes));
        Assert.False(SnowflakeLogChoice.KeepingSafely(() => Open(conf)));

        static SafeNode Open(string path) => SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
    }

    [Fact]
    public void RemovalDoesNotReadASettingsFileOthersCanChange()
    {
        using TestFolder folder = new();   // the person's own folder
        Assert.False(SnowflakeLogChoice.KeepingSafely(Conf(folder, "MetricsPort=2000\r\nKeepLogs=1\r\n")));
    }

    [Fact]
    public void AnUnreadableFileIsNeitherKeepNorOff()
    {
        using TestFolder folder = new();
        string conf = Conf(folder, "this is not a settings file");
        Assert.False(SnowflakeLogChoice.Keeping(conf));   // nothing is written on a guess
        Assert.False(SnowflakeLogChoice.TurnedOff(conf));   // and the person is not told they chose it
        File.WriteAllText(conf, "MetricsPort=2000\r\n# " + new string('x', SnowflakeConf.MaxBytes));
        Assert.False(SnowflakeLogChoice.Keeping(conf));
        Assert.False(SnowflakeLogChoice.TurnedOff(conf));
    }

    [Fact]
    public void ARunsKeepLogsDecidesElseTheCurrentChoice()
    {
        static Dictionary<string, JsonElement> Args(params (string, object)[] values) => values.ToDictionary(v => v.Item1, v => JsonSerializer.SerializeToElement(v.Item2));
        Assert.False(SnowflakeLogChoice.KeepsSupportLog(Args(("keepLogs", false)), keepingNow: true));   // turning them off: this run is not logged
        Assert.False(SnowflakeLogChoice.KeepsSupportLog(Args(("keepLogs", false), ("deleteLogs", true)), keepingNow: true));
        Assert.True(SnowflakeLogChoice.KeepsSupportLog(Args(("keepLogs", true)), keepingNow: false));   // turning them on: it may be
        Assert.False(SnowflakeLogChoice.KeepsSupportLog(Args(("capacity", 5)), keepingNow: false));
        Assert.True(SnowflakeLogChoice.KeepsSupportLog(Args(("capacity", 5)), keepingNow: true));
        Assert.True(SnowflakeLogChoice.KeepsSupportLog(Args(), keepingNow: true));
        Assert.False(SnowflakeLogChoice.KeepsSupportLog(Args(("keepLogs", "no")), keepingNow: false));   // not a bool: the choice now decides
    }
}
