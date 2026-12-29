// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Sgc.Core.Tests;

namespace PuddleJumper.Core.Tests;

/// <summary>What in the data folder keeps the sharing program from starting, in real files, and what does not.</summary>
public sealed class SnowflakeDataTests
{
    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";
    private const string Nobody = "D:P(D;;FA;;;WD)";
    private static readonly string[] Left =
    [
        "state.json", "totals-since.json", "past-months.json", "past-days.json", "status.key", "stopped",
        "snowflake.log", "crash.log", "crash.log.1", ".state-1.tmp",
    ];

    /// <summary>A proxy's folder with every file the sharing program leaves in its data folder.</summary>
    private static string Laid(TestFolder temp)
    {
        string data = temp.MakeDirectory("data");
        foreach (string name in Left) { File.WriteAllText(Path.Join(data, name), "{}"); }
        return data;
    }

    private static bool Blocks(TestFolder temp) => new ProxyFolder().BlocksAStart(temp.Path);

    [Theory]
    [InlineData("state.json", "folder")]
    [InlineData("state.json", "link")]
    [InlineData("state.json", "second name")]
    [InlineData("status.key", "folder")]
    [InlineData("status.key", "link")]
    [InlineData("status.key", "second name")]
    [InlineData("status.key", "read-only")]
    [InlineData("stopped", "folder")]
    [InlineData("stopped", "link")]
    [InlineData("stopped", "second name")]
    [InlineData("STOPPED", "folder")]
    [InlineData("totals-since.json", "link")]
    [InlineData("totals-since.json", "too long")]
    [InlineData("totals-since.json", "too long, second name")]
    public void WhatKeepsTheProgramFromStartingIsFound(string name, string what)
    {
        using TestFolder temp = new();
        string path = Path.Join(Laid(temp), name);
        Assert.False(Blocks(temp));
        if (what is "folder" or "link") { File.Delete(path); }
        switch (what)
        {
            case "folder": File.WriteAllText(Path.Join(Directory.CreateDirectory(path).FullName, "x"), "x"); break;
            case "link": Host.MakeJunction(path, temp.MakeDirectory("elsewhere")); break;
            case "read-only": File.SetAttributes(path, FileAttributes.ReadOnly); break;
            default: break;
        }
        if (what.StartsWith("too long", StringComparison.Ordinal)) { File.WriteAllBytes(path, new byte[(4 * 1024) + 1]); }
        if (what.EndsWith("second name", StringComparison.Ordinal)) { Host.MakeHardLink(path + "-2", path); }
        Assert.True(Blocks(temp));
        File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);   // or the test's folder cannot be taken away
    }

    /// <summary>
    /// Windows' tool for moving accounts leaves second names, and a restored file can be read-only. Sharing goes on with both.
    /// </summary>
    [Theory]
    [InlineData("totals-since.json", "second name")]
    [InlineData("past-months.json", "second name")]
    [InlineData("snowflake.log", "second name")]
    [InlineData("crash.log", "second name")]
    [InlineData("state.json", "read-only")]
    [InlineData("state.json", "too long")]
    [InlineData("snowflake.log", "too long")]
    [InlineData("a folder", "folder")]
    [InlineData("state.json", "gone")]
    public void WhatDoesNotKeepItFromStartingIsNoSign(string name, string what)
    {
        using TestFolder temp = new();
        string path = Path.Join(Laid(temp), name);
        switch (what)
        {
            case "second name": Host.MakeHardLink(path + "-2", path); break;
            case "read-only": File.SetAttributes(path, FileAttributes.ReadOnly); break;
            case "too long": File.WriteAllBytes(path, new byte[1024 * 1024]); break;
            case "folder": _ = Directory.CreateDirectory(path); break;
            default: File.Delete(path); break;
        }
        Assert.False(Blocks(temp));
        if (what == "read-only") { File.SetAttributes(path, FileAttributes.Normal); }
    }

    /// <summary>A file an antivirus holds is no sign, is no error either, and hides no other.</summary>
    [Fact]
    public void AHeldFileIsNoSignAndHidesNoOther()
    {
        using TestFolder temp = new();
        string data = Laid(temp);
        using FileStream state = new(Path.Join(data, "state.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using FileStream since = new(Path.Join(data, "totals-since.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.False(Blocks(temp));
        Host.MakeHardLink(Path.Join(data, "x"), Path.Join(data, "stopped"));
        Assert.True(Blocks(temp));
    }

    [Fact]
    public void NoDataFolderIsNoSign()
    {
        using TestFolder temp = new();
        Assert.False(Blocks(temp));
        Assert.False(new ProxyFolder().BlocksAStart(temp.Combine("nowhere")));
    }

    /// <summary>The rights 0.9.0, 0.9.1 and 0.9.2 gave the folder, and rights of a file's own, are no sign.</summary>
    [ElevatedFact]
    public void RightsAreNoSignWhateverTheyAre()
    {
        using TestFolder temp = new();
        SafeFs.EnablePrivileges();
        string data = Laid(temp);
        foreach (string reader in new[] { "S-1-5-32-545", WindowsIdentity.GetCurrent().User!.Value })
        {
            SetList(new DirectoryInfo(data), "D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)"
                + $"(A;OICI;0x1301bf;;;{ServiceSid})(A;OICI;0x1200a9;;;{reader})(A;OICI;RC;;;OW)");
            Assert.False(Blocks(temp));
        }
        foreach (string name in Left) { SetList(new FileInfo(Path.Join(data, name)), Nobody); }
        Assert.False(Blocks(temp));
        Host.MakeHardLink(Path.Join(data, "x"), OpenedAgain(Path.Join(data, "stopped")));
        SetList(new FileInfo(Path.Join(data, "stopped")), Nobody);
        Assert.True(Blocks(temp));   // a file that refuses everybody is looked at all the same
    }

    private static string OpenedAgain(string path)
    {
        SetList(new FileInfo(path), "D:P(A;;FA;;;WD)");
        return path;
    }

    /// <summary>
    /// Files with a second name keep what rights they have and no other is kept from its own, however many there are. What a start depends
    /// on gets the folder's rights even where it refused the service, or everybody.
    /// </summary>
    [ElevatedFact]
    public void AnUpdateOpensWhatAStartDependsOnAndGoesPastSecondNames()
    {
        using TestFolder temp = new();
        string data = Laid(temp);
        foreach (int i in Enumerable.Range(1, 9)) { File.WriteAllText(Path.Join(data, $"a{i}"), "x"); }
        string second = ListOf(data, "a1");   // now: a file with a second name is not opened
        foreach (int i in Enumerable.Range(1, 9)) { Host.MakeHardLink(Path.Join(data, $"b{i}"), Path.Join(data, $"a{i}")); }
        SetList(new FileInfo(Path.Join(data, "crash.log")), "D:P(A;;FA;;;BA)(A;;FA;;;SY)");
        string crash = ListOf(data, "crash.log");
        SetList(new FileInfo(Path.Join(data, "state.json")), $"D:P(D;;FA;;;{ServiceSid})(A;;FA;;;BA)(A;;FA;;;SY)");
        SetList(new FileInfo(Path.Join(data, "status.key")), Nobody);
        SetList(new FileInfo(Path.Join(data, "stopped")), Nobody);

        new ProxyFolder().ProtectFolders(temp.Path, ServiceSid, null);

        foreach (string name in new[] { "state.json", "status.key", "stopped" })
        {
            FileSecurity now = new FileInfo(Path.Join(data, name)).GetAccessControl();
            FileSystemAccessRule[] rules = [.. now.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()];
            Assert.False(now.AreAccessRulesProtected);
            Assert.All(rules, r => Assert.Equal(AccessControlType.Allow, r.AccessControlType));
            Assert.Contains(rules, r => r.IdentityReference.Value == ServiceSid && r.FileSystemRights.HasFlag(FileSystemRights.Modify));
        }
        File.Delete(Path.Join(data, "b1"));
        Assert.Equal(second, ListOf(data, "a1"));
        Assert.Equal(crash, ListOf(data, "crash.log"));
    }

    /// <summary>
    /// With the rights the helper switches on as it takes its lock, before any run: nothing that refuses everybody stays.
    /// </summary>
    [ElevatedFact]
    public async Task ARemovalTakesWhatRefusesEverybody()
    {
        using TestFolder temp = new();
        string root = temp.MakeDirectory("proxy"), data = temp.MakeDirectory("proxy", "data");
        foreach (string name in new[] { "stopped", "state.json" })
        {
            string folder = Directory.CreateDirectory(Path.Join(data, name)).FullName, file = Path.Join(folder, "x");
            File.WriteAllText(file, "x");
            SetList(new FileInfo(file), Nobody);
            SetList(new DirectoryInfo(folder), Nobody);
        }
        string helper = temp.Combine("helper");
        AdminOnly.CreateFolder(helper);
        // The folders above a test's own are the person's, so only what the lock makes is looked at.
        static string? Check(string path) => path.EndsWith("helper", StringComparison.Ordinal) ? null : AdminOnly.Check(path);
        using (IDisposable? taken = HelperLock.TryTake(helper, Check, elevated: true))
        {
            Assert.NotNull(taken);
            await new ProxyFolder(delay: (_, _) => Task.CompletedTask).RemoveAsync(root, CancellationToken.None);
        }
        Assert.False(Directory.Exists(root));
    }

    /// <summary>A month with no content is put in the new folder as it is: the sharing program finds it damaged.</summary>
    [ElevatedFact]
    public void AMonthWithNoContentIsPutBackWithNone()
    {
        using TestFolder temp = new();
        _ = temp.MakeDirectory("data");
        new ProxyTotalsFiles().Put(temp.Path, new Dictionary<string, byte[]> { ["state.json"] = [] });
        Assert.Empty(File.ReadAllBytes(temp.Combine("data", "state.json")));
    }

    private static void SetList(FileInfo file, string dacl)
    {
        FileSecurity security = new();
        security.SetSecurityDescriptorSddlForm(dacl, AccessControlSections.Access);
        file.SetAccessControl(security);
    }

    private static void SetList(DirectoryInfo folder, string dacl)
    {
        DirectorySecurity security = new();
        security.SetSecurityDescriptorSddlForm(dacl, AccessControlSections.Access);
        folder.SetAccessControl(security);
    }

    /// <summary>As it is stored: .NET marks entries as inherited or not by what the folder has now.</summary>
    private static string ListOf(string folder, string name)
    {
        using SafeNode data = SafeFs.OpenRoot(folder, directory: true);
        using SafeNode file = SafeFs.OpenChild(data, name, directory: false);
        return SafeFs.ToSddl(SafeFs.GetSecurity(file));
    }
}
