// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The real PC's side of the Snowflake setup: the proxy's folder, the event log source, the ports. What needs an administrator is skipped, and says so, in an ordinary run.</summary>
public sealed class SnowflakeWindowsTests
{
    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";

    private static readonly Dictionary<string, byte[]> Files = new()
    {
        [SnowflakeLayout.ExeName] = Encoding.ASCII.GetBytes("exe"),
        [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("Capacity=10\r\n"),
        [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker("SgcSnowflake", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), new string('a', 64))),
    };

    /// <summary>A folder only administrators can change, inside the test folder: what the real parent (ProgramData\SGC Labs, a name with a space) is.</summary>
    private static string AdminParent(TestFolder temp)
    {
        string parent = temp.Combine("admin");
        AdminOnly.CreateFolder(parent);
        return parent;
    }

    [Fact]
    public void ReservedPortRangesAreReadFromNetshOutput()
    {
        const string output = "\r\nProtocol tcp Port Exclusion Ranges\r\n\r\nStart Port    End Port\r\n----------    --------\r\n      1723        1723\r\n     50000       50059     *\r\n\r\n* - Administered port exclusions.\r\n";
        Assert.Equal([(1723, 1723), (50000, 50059)], WindowsProxyRuntime.ParseReserved(output));
        Assert.Empty(WindowsProxyRuntime.ParseReserved(string.Empty));
        Assert.Empty(WindowsProxyRuntime.ParseReserved("5 3\r\n99999 100000\r\n"));   // backwards, or past the last port
    }

    [Fact]
    public void ThisPcsListeningPortsAndReservationsCanBeRead()
    {
        WindowsProxyRuntime runtime = new(new WindowsServiceManager());
        Assert.All(runtime.ListeningPorts(), p => Assert.InRange(p, 1, 65535));
        Assert.All(runtime.ReservedPorts(), r => Assert.True(r.From <= r.To));
    }

    [Fact]
    public async Task ASetupWaitThatFindsNoServiceSaysSoInAPlainSentence()
    {
        WindowsProxyRuntime runtime = new(new WindowsServiceManager(), (_, _) => Task.CompletedTask);
        string why = await runtime.WaitUpAsync("ChappaaiNoSuchService", 12345, TimeSpan.FromMilliseconds(200), CancellationToken.None);
        Assert.Equal("the service is gone", why);
    }

    [Fact]
    public void AnEventSourceNameThatIsNotPlainIsRefused()
    {
        RegistryEventSources sources = new();
        _ = Assert.Throws<ArgumentException>(() => sources.KindOf(@"a\b"));
        _ = Assert.Throws<ArgumentException>(() => sources.KindOf("Chappa'ai\n"));
        Assert.Equal(EventSourceKind.None, sources.KindOf("ChappaaiNoSuchSource" + Guid.NewGuid().ToString("N")[..8]));
    }

    [ElevatedFact]
    public void AnEventSourceIsMarkedOursAndRemovedOnlyIfOurs()
    {
        RegistryEventSources sources = new();
        string name = "ChappaaiTest" + Guid.NewGuid().ToString("N")[..12];
        try
        {
            Assert.Equal(EventSourceKind.None, sources.KindOf(name));
            sources.Create(name);
            Assert.Equal(EventSourceKind.Own, sources.KindOf(name));
            Assert.True(sources.RemoveOwn(name));
            Assert.Equal(EventSourceKind.None, sources.KindOf(name));
            Assert.False(sources.RemoveOwn(name));
        }
        finally
        {
            _ = sources.RemoveOwn(name);
        }
    }

    [Fact]
    public void AFolderThatIsNotThereIsNotThereAndHasNoMarker()
    {
        using TestFolder temp = new();
        ProxyFolder folder = new();
        Assert.False(folder.Exists(temp.Combine("none")));
        Assert.Null(folder.ReadMarker(temp.Combine("none")));
        Assert.True(folder.Exists(temp.Path));
    }

    // the sharing program makes crash.log, and the temporary file a scrub writes, with a list of their own (snowflake\host\crashacl_windows.go).
    // The person running the tests stands in for the service's identity, in a folder with the data folder's own list. Elevated, the Administrators entry
    // would allow it whatever the list said.
    [NotElevatedFact]
    public void TheServiceCanMakeAFileWithItsOwnList()
    {
        using TestFolder temp = new();
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string me = identity.User!.Value;
        string data = DataFolderFor(temp, "data", SnowflakeLayoutRights.DataSddl(ServiceSid, "S-1-5-21-1-2-3-1001"), me);

        foreach (string name in new[] { "crash.log", ".crash-1.tmp" })
        {
            string path = Path.Combine(data, name);
            MakeWithOwnList(path, me);
            FileSecurity made = new FileInfo(path).GetAccessControl();
            Assert.True(made.AreAccessRulesProtected);
            Assert.DoesNotContain(made.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>(), r => r.IdentityReference.Value == "S-1-5-32-545");   // no other account reads it
        }

        // The service still cannot change the folder's own list.
        DirectorySecurity wider = new();
        wider.SetSecurityDescriptorSddlForm($"D:P(A;OICI;FA;;;{me})", AccessControlSections.Access);
        _ = Assert.ThrowsAny<UnauthorizedAccessException>(() => new DirectoryInfo(data).SetAccessControl(wider));

        // Without that entry Windows refuses, which is what a PC set up by 0.9.0 showed.
        string before = DataFolderFor(temp, "before", SnowflakeLayoutRights.DataSddl(ServiceSid, "S-1-5-21-1-2-3-1001").Replace($"(A;OIIO;WD;;;{ServiceSid})", string.Empty, StringComparison.Ordinal), me);
        _ = Assert.Throws<UnauthorizedAccessException>(() => MakeWithOwnList(Path.Combine(before, "crash.log"), me));
    }

    // what 0.9.0 gave the data folder, word for word, and what a file made there took from it. An update must mend both.
    private const string DataSddlOf090 = $"O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1301bf;;;{ServiceSid})(A;OICI;0x1200a9;;;BU)(A;OICI;RC;;;OW)";

    [NotElevatedFact]
    public void ADataFolderOf090LetsTheServiceMakeItsCrashRecordOnceItHasTheListAnUpdateGivesIt()
    {
        using TestFolder temp = new();
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string me = identity.User!.Value;
        // The last entry is for this folder alone and no file takes it: it lets the test change the list afterwards, as the administrator's helper does.
        string data = DataFolderFor(temp, "data", $"{DataSddlOf090}(A;;WD;;;{me})", me);
        string crash = Path.Combine(data, "crash.log");
        _ = Assert.Throws<UnauthorizedAccessException>(() => MakeWithOwnList(crash, me));

        SetList(data, SnowflakeLayoutRights.DataSddl(ServiceSid, "S-1-5-21-1-2-3-1001"), me);
        MakeWithOwnList(crash, me);
        Assert.True(new FileInfo(crash).GetAccessControl().AreAccessRulesProtected);
    }

    /// <summary>A real folder with the data folder's permissions, <paramref name="me"/> in the service's place. Its owner and group stay the test's.</summary>
    private static string DataFolderFor(TestFolder temp, string name, string sddl, string me)
    {
        string folder = temp.MakeDirectory(name);
        SetList(folder, sddl, me);
        return folder;
    }

    private static void SetList(string folder, string sddl, string me)
    {
        DirectorySecurity security = new();
        security.SetSecurityDescriptorSddlForm(sddl[sddl.IndexOf("D:", StringComparison.Ordinal)..].Replace(ServiceSid, me, StringComparison.Ordinal), AccessControlSections.Access);
        new DirectoryInfo(folder).SetAccessControl(security);
    }

    private static void MakeWithOwnList(string path, string me)
    {
        FileSecurity security = new();
        security.SetSecurityDescriptorSddlForm($"D:P(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x1301bf;;;{me})(A;;RC;;;S-1-3-4)", AccessControlSections.Access);
        using FileStream file = new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.AppendData | FileSystemRights.Synchronize, FileShare.ReadWrite, 1, FileOptions.None, security);
    }

    [NotElevatedFact]
    public void WithoutElevationNothingIsMade()
    {
        using TestFolder temp = new();
        ProxyFolder folder = new();
        Assert.ThrowsAny<Exception>(() => folder.Create(temp.Combine("proxy"), ServiceSid, FakePc.UserSid, Files));
        Assert.False(Directory.Exists(temp.Combine("proxy")));
    }

    [ElevatedFact]
    public async Task AFolderIsMadeAdminOnlyWithItsFilesAndRemovedWhole()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        folder.Create(root, ServiceSid, FakePc.UserSid, Files);
        Assert.Null(AdminOnly.Check(root));
        Assert.Equal(SnowflakeLayout.Marker("SgcSnowflake", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), new string('a', 64)), folder.ReadMarker(root));
        Assert.True(Directory.Exists(Path.Combine(root, "data")));
        foreach ((string name, byte[] bytes) in Files) { Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root, name))); }
        using (SafeNode node = SafeFs.OpenRoot(root, directory: true))
        {
            Assert.Equal(SnowflakeLayoutRights.RootSddl(ServiceSid, FakePc.UserSid), SafeFs.ToSddl(SafeFs.GetSecurity(node)));
        }
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(Directory.Exists(root));
        await folder.RemoveAsync(root, CancellationToken.None);   // already gone is fine
    }

    [Fact]
    public void WhatIsKeptIsNeitherWrittenToNorReadFromAFolderOthersCanChange()
    {
        using TestFolder temp = new();
        string root = Path.Combine(temp.MakeDirectory("theirs"), "proxy");
        ProxyKeptFile kept = new();
        _ = Assert.ThrowsAny<IOException>(() => kept.Save(root, [1, 2, 3]));
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(root)!));
        File.WriteAllBytes(root + ProxyKeptFile.Suffix, [1, 2, 3]);
        Assert.Null(kept.Read(root));
        Assert.Null(kept.Read(temp.Combine("nothing", "proxy")));
    }

    [Fact]
    public void SettingsAStopAndTotalsAreNotReadFromAFolderOthersCanChange()
    {
        using TestFolder temp = new();
        string root = temp.MakeDirectory("theirs"), data = temp.MakeDirectory("theirs", ProxyStop.DataFolder);
        File.WriteAllBytes(Path.Combine(root, SnowflakeLayout.ConfName), [1]);
        File.WriteAllBytes(Path.Combine(data, ProxyStop.FileName), [1]);
        File.WriteAllBytes(Path.Combine(data, "state.json"), [1]);
        _ = Assert.Throws<UnsafePathException>(() => new ProxyConfFile().Read(root));
        _ = Assert.Throws<UnsafePathException>(() => new ProxyStopFile().Read(root));
        Assert.Empty(new ProxyTotalsFiles().Read(root));
    }

    [ElevatedFact]
    public void WhatIsKeptIsReplacedWholeReadBackAndTakenAway()
    {
        string parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PuddleJumperTest-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(parent, "proxy");
        AdminOnly.CreateFolder(parent);
        try
        {
            ProxyKeptFile kept = new();
            Assert.Null(kept.Read(root));
            kept.Forget(root);   // nothing there is fine
            kept.Save(root, [1, 2, 3]);
            kept.Save(root, [4, 5]);
            Assert.Equal([4, 5], kept.Read(root));
            _ = Assert.Single(Directory.GetFileSystemEntries(parent));
            File.WriteAllBytes(root + ProxyKeptFile.Suffix + WriteThenRename.Suffix, [6]);   // a write cut short
            kept.Forget(root);
            Assert.Empty(Directory.GetFileSystemEntries(parent));
        }
        finally { Directory.Delete(parent, recursive: true); }
    }

    [ElevatedFact]
    public void TheFolderWhatIsKeptGoesInIsMadeForAdministratorsWhenItIsGone()
    {
        string parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PuddleJumperTest-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(parent, "proxy");
        try
        {
            ProxyKeptFile kept = new();
            kept.Save(root, [1, 2, 3]);
            Assert.Null(AdminOnly.Check(parent));
            Assert.Equal([1, 2, 3], kept.Read(root));
        }
        finally { if (Directory.Exists(parent)) { Directory.Delete(parent, recursive: true); } }
    }

    [ElevatedFact]
    public void AParentFolderThatAnotherAccountOwnsIsNeverBuiltIn()
    {
        using TestFolder temp = new();
        string parent = temp.MakeDirectory("theirs");   // the user's own: not admin-only
        ProxyFolder folder = new();
        _ = Assert.Throws<UnsafePathException>(() => folder.Create(Path.Combine(parent, "proxy"), ServiceSid, FakePc.UserSid, Files));
        Assert.Empty(Directory.GetFileSystemEntries(parent));
    }

    [ElevatedFact]
    public void AParentSwappedAfterTheCheckIsNotBuiltIn()
    {
        using TestFolder temp = new();
        string parent = temp.Combine("SGC Labs");
        AdminOnly.CreateFolder(parent);   // admin-only when it is looked at
        AParentFolderSwappedBeforeUseIsNeverBuiltIn(parent);
    }

    [ElevatedFact]
    public void AParentTheSetupMadeThenSwappedIsNotBuiltIn()
    {
        using TestFolder temp = new();
        AParentFolderSwappedBeforeUseIsNeverBuiltIn(temp.Combine("SGC Labs"));   // not there when it is looked at: Create makes it
    }

    // Between the look at the folder above and building in it, the folder is taken away and one the user can change put in its place,
    // as another account could if it got the chance: the setup refuses, and nothing is put inside it or taken away.
    private static void AParentFolderSwappedBeforeUseIsNeverBuiltIn(string parent)
    {
        int swaps = 0;
        ProxyFolder folder = new(delay: null, parentDecided: p =>
        {
            Assert.Equal(parent, p);
            Assert.Null(AdminOnly.Check(p));   // what was looked at, or made, is admin-only
            Directory.Delete(p);
            _ = Directory.CreateDirectory(p);   // inherits the profile folder's permissions: the user can change it
            Assert.NotNull(AdminOnly.Check(p));
            swaps++;
        });
        UnsafePathException e = Assert.Throws<UnsafePathException>(() => folder.Create(Path.Combine(parent, "Snowflake"), ServiceSid, FakePc.UserSid, Files));
        Assert.Equal(1, swaps);
        Assert.StartsWith($"Refusing {parent}:", e.Message, StringComparison.Ordinal);
        Assert.True(Directory.Exists(parent));
        Assert.Empty(Directory.GetFileSystemEntries(parent));
    }

    [ElevatedFact]
    public void AFolderThatIsThereAlreadyIsNeverUsedOrDeleted()
    {
        using TestFolder temp = new();
        string there = Path.Combine(AdminParent(temp), "proxy");
        _ = Directory.CreateDirectory(there);
        File.WriteAllText(Path.Combine(there, "theirs.txt"), "theirs");
        ProxyFolder folder = new();
        Assert.ThrowsAny<IOException>(() => folder.Create(there, ServiceSid, FakePc.UserSid, Files));
        Assert.True(File.Exists(Path.Combine(there, "theirs.txt")));
    }

    [ElevatedFact]
    public void AFolderWhoseFileCannotBeWrittenIsRemovedAgainWhole()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        Dictionary<string, byte[]> bad = new(Files) { ["a\\b"] = [1] };   // not a plain name
        ProxyFolder folder = new();
        Assert.ThrowsAny<Exception>(() => folder.Create(root, ServiceSid, FakePc.UserSid, bad));
        Assert.False(Directory.Exists(root));
    }

    [ElevatedFact]
    public void AMarkerOverFourKilobytesIsNotOne()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        ProxyFolder folder = new();
        folder.Create(root, ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]> { [SnowflakeLayout.MarkerName] = new byte[5000] });
        Assert.Null(folder.ReadMarker(root));
    }

    [Fact]
    public void AParentOthersCanChangeIsNeverRemoved()
    {
        using TestFolder temp = new();
        string parent = temp.MakeDirectory("SGC Labs");   // the user's own folder: not admin-only, so not the helper's to take away
        string root = Path.Combine(parent, "Snowflake");
        ProxyFolder folder = new();
        Assert.True(folder.ParentExists(root));
        Assert.False(folder.RemoveEmptyParent(root));
        Assert.True(Directory.Exists(parent));
        Assert.False(folder.ParentExists(Path.Combine(temp.Combine("nothing"), "Snowflake")));
        Assert.False(folder.RemoveEmptyParent(Path.Combine(temp.Combine("nothing"), "Snowflake")));   // not there: nothing to do, no error
    }

    [ElevatedFact]
    public async Task AParentMadeByAFailedSetupIsRemovedAgain()
    {
        using TestFolder temp = new();
        string above = AdminParent(temp);
        string parent = Path.Combine(above, "SGC Labs");
        string root = Path.Combine(parent, "Snowflake");
        ProxyFolder folder = new();
        Assert.False(folder.ParentExists(root));
        Dictionary<string, byte[]> bad = new(Files) { ["a\\b"] = [1] };   // the folder is made, then a file cannot be: the whole is put back
        Assert.ThrowsAny<Exception>(() => folder.Create(root, ServiceSid, FakePc.UserSid, bad));
        Assert.False(Directory.Exists(root));
        Assert.False(Directory.Exists(parent));   // and so is the folder above it that this call had to make

        folder.Create(root, ServiceSid, FakePc.UserSid, Files);   // made again, and this time it stays
        Assert.True(folder.ParentExists(root));
        Assert.Null(AdminOnly.Check(parent));
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.True(folder.RemoveEmptyParent(root));   // a removal takes the empty folder away too
        Assert.False(Directory.Exists(parent));
        Assert.False(folder.RemoveEmptyParent(root));   // and once it is gone there is nothing to do
    }

    [ElevatedFact]
    public async Task AParentHoldingSomethingElseIsNotRemoved()
    {
        using TestFolder temp = new();
        string parent = Path.Combine(AdminParent(temp), "SGC Labs");
        string root = Path.Combine(parent, "Snowflake");
        ProxyFolder folder = new();
        folder.Create(root, ServiceSid, FakePc.UserSid, Files);
        AdminOnly.CreateFolder(Path.Combine(parent, "Other"));   // something else of SGC Labs lives beside it
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(folder.RemoveEmptyParent(root));
        Assert.True(Directory.Exists(Path.Combine(parent, "Other")));
    }

    [Fact]
    public void OnlyAFolderWithNothingInItIsEmpty()
    {
        using TestFolder temp = new();
        ProxyFolder folder = new();
        Assert.False(folder.IsEmpty(temp.Combine("none")));   // not there
        Assert.True(folder.IsEmpty(temp.Path));
        _ = temp.MakeFile(SnowflakeLayout.MarkerName);
        Assert.False(folder.IsEmpty(temp.Path));   // a marker alone, even one that cannot be read
        File.Delete(temp.Combine(SnowflakeLayout.MarkerName));
        _ = temp.MakeFile(SnowflakeLayout.ExeName);
        Assert.False(folder.IsEmpty(temp.Path));
        File.Delete(temp.Combine(SnowflakeLayout.ExeName));
        _ = temp.MakeDirectory("data");
        Assert.False(folder.IsEmpty(temp.Path));
    }

    [ElevatedFact]
    public async Task ARemovalCutShortLeavesTheMarker()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        folder.Create(root, ServiceSid, FakePc.UserSid, Files);
        Assert.True(string.CompareOrdinal(SnowflakeLayout.MarkerName, SnowflakeLayout.ExeName) < 0);   // listed first, so only the order of the removal keeps it
        using (FileStream held = new(Path.Combine(root, SnowflakeLayout.ExeName), FileMode.Open, FileAccess.Read, FileShare.Read))   // a program still running holds its file like this
        {
            _ = await Assert.ThrowsAnyAsync<IOException>(() => folder.RemoveAsync(root, CancellationToken.None));
        }
        Assert.NotNull(folder.ReadMarker(root));
        Assert.False(Directory.Exists(Path.Combine(root, "data")));
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(Directory.Exists(root));
    }

    /// <summary>A plain folder laid out as the proxy's, which this account may change.</summary>
    private static string Laid(TestFolder temp)
    {
        string root = temp.MakeDirectory("proxy");
        _ = Directory.CreateDirectory(Path.Combine(root, "data", "deeper"));
        foreach (string file in new[] { SnowflakeLayout.MarkerName, SnowflakeLayout.ExeName, SnowflakeLayout.ConfName, @"data\a.log", @"data\state.json", @"data\z.log", @"data\deeper\one", @"data\deeper\two" })
        {
            File.WriteAllText(Path.Combine(root, file), file);
        }
        return root;
    }

    private static string[] FilesIn(string root) => [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f)).Order(StringComparer.Ordinal)];

    /// <summary>A file that is held keeps itself and the marker, and nothing else; the next removal takes both.</summary>
    [Theory]
    [InlineData(@"data\state.json")]
    [InlineData(@"data\deeper\one")]
    [InlineData(@"data\deeper\two")]
    [InlineData(SnowflakeLayout.ExeName)]
    public async Task AHeldFileKeepsOnlyItselfAndTheMarker(string held)
    {
        using TestFolder temp = new();
        string root = Laid(temp);
        int waits = 0;
        ProxyFolder folder = new(delay: (_, _) => { waits++; return Task.CompletedTask; });
        using (new FileStream(Path.Combine(root, held), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            IOException e = await Assert.ThrowsAnyAsync<IOException>(() => folder.RemoveAsync(root, CancellationToken.None));
            Assert.IsNotType<UnsafePathException>(e);
        }
        Assert.Equal(new[] { SnowflakeLayout.MarkerName, held }.Order(StringComparer.Ordinal), FilesIn(root));
        Assert.Equal(9, waits);   // it was waited for, as the program lets go a moment after it stops
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(Directory.Exists(root));
    }

    /// <summary>A folder that a program stands in keeps itself and the marker, and nothing that is in it.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("data")]
    [InlineData(@"data\deeper")]
    public async Task AFolderAProgramStandsInKeepsOnlyItselfAndTheMarker(string held)
    {
        using TestFolder temp = new();
        string root = Laid(temp);
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        using (Process standing = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c echo in& set /p wait=")
            { WorkingDirectory = Path.Combine(root, held), UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!)
        {
            Assert.Equal("in", await standing.StandardOutput.ReadLineAsync());
            _ = await Assert.ThrowsAnyAsync<IOException>(() => folder.RemoveAsync(root, CancellationToken.None));
            Assert.Equal(new[] { SnowflakeLayout.MarkerName }, FilesIn(root));
            Assert.True(Directory.Exists(Path.Combine(root, held)));
            standing.StandardInput.Close();
            await standing.WaitForExitAsync();
        }
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void ALinkGoesAsALinkAndAFolderOfAnyDepthGoesWhole()
    {
        using TestFolder temp = new();
        string root = Laid(temp), target = temp.MakeDirectory("target");
        File.WriteAllText(Path.Combine(target, "kept"), "kept");
        Host.MakeJunction(Path.Combine(root, "link"), target);
        Host.MakeJunction(Path.Combine(root, "data", "link"), target);
        string deep = Path.Combine([root, "data", .. Enumerable.Repeat("in", 12)]);
        _ = Directory.CreateDirectory(deep);
        File.WriteAllText(Path.Combine(deep, "bottom"), "x");
        ProxyFolder.RemoveNow(root);
        Assert.False(Directory.Exists(root));
        Assert.True(File.Exists(Path.Combine(target, "kept")));
    }

    /// <summary>A folder that has become a link is not waited for, and is told of before a file that is only held, whichever comes first.</summary>
    [Theory]
    [InlineData("a file")]
    [InlineData(SnowflakeLayout.ExeName)]
    public void ALinkInAFoldersPlaceIsToldOfBeforeAHeldFile(string held)
    {
        using TestFolder temp = new();
        string root = Laid(temp), data = Path.Combine(root, "data"), target = temp.MakeDirectory("target");
        File.WriteAllText(Path.Combine(target, "kept"), "kept");
        File.WriteAllText(Path.Combine(root, held), "held");
        using FileStream holds = new(Path.Combine(root, held), FileMode.Open, FileAccess.Read, FileShare.Read);
        _ = Assert.Throws<UnsafePathException>(() => ProxyFolder.RemoveNow(root, name =>
        {
            if (name != "data") { return; }
            Directory.Delete(data, recursive: true);
            Host.MakeJunction(data, target);
        }));
        Assert.True(File.Exists(Path.Combine(target, "kept")));
    }

    /// <summary>A file, or a folder, that is gone by the time it is its turn does not end the removal.</summary>
    [Theory]
    [InlineData(SnowflakeLayout.ConfName)]
    [InlineData(@"data\a.log")]
    [InlineData("data")]
    public void WhatIsGoneMeanwhileDoesNotKeepTheRest(string gone)
    {
        using TestFolder temp = new();
        string root = Laid(temp), path = Path.Combine(root, gone);
        int taken = 0;
        ProxyFolder.RemoveNow(root, name =>
        {
            if (name != Path.GetFileName(gone)) { return; }
            taken++;
            if (Directory.Exists(path)) { Directory.Delete(path, recursive: true); }
            else { File.Delete(path); }
        });
        Assert.Equal(1, taken);
        Assert.False(Directory.Exists(root));
        ProxyFolder.RemoveNow(root);   // and a folder that is not there is no failure
    }

    [ElevatedFact]
    public async Task AnUnreadableMarkerStopsTheRemoval()
    {
        string root = Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8], "Snowflake");   // the whole chain admin-only, as the real folder's is
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        try
        {
            folder.Create(root, ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]>(Files) { [SnowflakeLayout.MarkerName] = new byte[SnowflakeLayout.MaxMarkerBytes + 1] });
            Assert.Null(folder.ReadMarker(root));   // too big to be read, so no marker as far as the removal can tell
            FakePc pc = new();   // no service, record or speed limit: only the folder decides
            SnowflakeRemove remove = new(pc, pc, folder, root, "SgcSnowflake", (_, _) => Task.CompletedTask);
            ElevatedResult r = await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
            Assert.False(r.Done);
            Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
            Assert.True(File.Exists(Path.Combine(root, SnowflakeLayout.MarkerName)));
            Assert.True(File.Exists(Path.Combine(root, SnowflakeLayout.ExeName)));
        }
        finally
        {
            if (Directory.Exists(root)) { await folder.RemoveAsync(root, CancellationToken.None); }
            _ = folder.RemoveEmptyParent(root);
        }
    }

    [Fact]
    public void AFolderHoldingOnlyALinkIsNotEmpty()
    {
        using TestFolder temp = new();
        Host.MakeJunction(temp.Combine("data"), Environment.SystemDirectory);
        Assert.False(new ProxyFolder().IsEmpty(temp.Path));
        using TestFolder second = new();
        string link = second.Combine("link");
        Host.MakeJunction(link, temp.MakeDirectory("empty"));
        Assert.False(new ProxyFolder().IsEmpty(link));   // the folder itself a link: not looked through
    }

    private static string UnderProgramData() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..12]);

    [ElevatedFact]
    public void ClosingDataDropsUsersButKeepsCustomFiles()
    {
        using TestFolder temp = new();
        DirectoryInfo data = Directory.CreateDirectory(Path.Combine(temp.Path, "data"));
        DirectorySecurity old = new();
        old.SetSecurityDescriptorSddlForm($"D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;{Me})(A;OICI;0x1200a9;;;BU)", AccessControlSections.Access);
        data.SetAccessControl(old);
        FileInfo totals = new(Path.Combine(data.FullName, "state.json"));
        File.WriteAllText(totals.FullName, "{}");
        FileInfo own = new(Path.Combine(data.FullName, "crash.log"));
        File.WriteAllText(own.FullName, "x");
        FileSecurity kept = new();
        kept.SetSecurityDescriptorSddlForm($"D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FA;;;{Me})", AccessControlSections.Access);
        own.SetAccessControl(kept);
        string before = Dacl(own.GetAccessControl());

        new ProxyFolder(delay: (_, _) => Task.CompletedTask).ProtectFolders(temp.Path, ServiceSid, Me);

        Assert.DoesNotContain(Users, Who(data.GetAccessControl()));
        Assert.DoesNotContain(Users, Who(totals.GetAccessControl()));
        Assert.Contains(Me, Who(totals.GetAccessControl()));
        Assert.Equal(before, Dacl(own.GetAccessControl()));
    }

    [ElevatedFact]
    public void AnUpdateGivesThe090DataFolderTheCrashEntry()
    {
        using TestFolder temp = new();
        string data = DataFolderFor(temp, "data", DataSddlOf090, ServiceSid);
        FileInfo totals = new(Path.Combine(data, "state.json"));
        File.WriteAllText(totals.FullName, "{}");
        Assert.False(MayChangeTheList(new DirectoryInfo(data).GetAccessControl()));
        Assert.False(MayChangeTheList(totals.GetAccessControl()));

        new ProxyFolder(delay: (_, _) => Task.CompletedTask).ProtectFolders(temp.Path, ServiceSid, Me);

        // The folder's entry is for the files in it only, so the service still cannot change the folder's own list.
        FileSystemAccessRule entry = Assert.Single(Rules(new DirectoryInfo(data).GetAccessControl()), r => IsTheServicesRightToChangeTheList(r));
        Assert.Equal((InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly), (entry.InheritanceFlags, entry.PropagationFlags));
        Assert.True(Assert.Single(Rules(totals.GetAccessControl()), r => IsTheServicesRightToChangeTheList(r)).IsInherited);
        Assert.DoesNotContain(Users, Who(totals.GetAccessControl()));
        Assert.Equal("{}", File.ReadAllText(totals.FullName));

        // A file made after the update takes the same entry from the folder.
        FileInfo later = new(Path.Combine(data, "later.json"));
        File.WriteAllText(later.FullName, "{}");
        Assert.True(MayChangeTheList(later.GetAccessControl()));

        static bool MayChangeTheList(FileSystemSecurity security) => Rules(security).Any(IsTheServicesRightToChangeTheList);
        static bool IsTheServicesRightToChangeTheList(FileSystemAccessRule rule) =>
            rule.IdentityReference.Value == ServiceSid && rule.AccessControlType == AccessControlType.Allow && rule.FileSystemRights.HasFlag(FileSystemRights.ChangePermissions);
        static IEnumerable<FileSystemAccessRule> Rules(FileSystemSecurity security) =>
            security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>();
    }

    [ElevatedFact]
    public void AnUpdateDropsUsersFrom090ButKeepsCustomFiles()
    {
        using TestFolder temp = new();
        DirectoryInfo root = new(temp.Path);
        DirectorySecurity of090 = new();
        of090.SetSecurityDescriptorSddlForm($"D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1200a9;;;{ServiceSid})(A;OICI;0x1200a9;;;BU)", AccessControlSections.Access);
        root.SetAccessControl(of090);
        _ = DataFolderFor(temp, "data", DataSddlOf090, ServiceSid);
        FileInfo conf = new(Path.Combine(root.FullName, SnowflakeLayout.ConfName));
        File.WriteAllText(conf.FullName, "port 12345");
        Assert.Contains(Users, Who(conf.GetAccessControl()));
        FileInfo own = new(Path.Combine(root.FullName, "own.txt"));
        File.WriteAllText(own.FullName, "x");
        FileSecurity kept = new();
        kept.SetSecurityDescriptorSddlForm("D:P(A;;FA;;;SY)(A;;FA;;;BA)", AccessControlSections.Access);
        own.SetAccessControl(kept);
        string before = Dacl(own.GetAccessControl());

        new ProxyFolder(delay: (_, _) => Task.CompletedTask).ProtectFolders(temp.Path, ServiceSid, Me);

        Assert.DoesNotContain(Users, Who(root.GetAccessControl()));
        Assert.Contains(Me, Who(root.GetAccessControl()));
        Assert.Equal(Me, new ProxyFolder().ReaderOf(temp.Path));
        Assert.DoesNotContain(Users, Who(conf.GetAccessControl()));
        Assert.Contains(Me, Who(conf.GetAccessControl()));
        Assert.Contains(ServiceSid, Who(conf.GetAccessControl()));
        Assert.Equal("port 12345", File.ReadAllText(conf.FullName));
        Assert.Equal(before, Dacl(own.GetAccessControl()));
    }

    /// <summary>One file, or one of the two folders, that fails leaves nothing else open, and the failure is still told.</summary>
    [ElevatedFact]
    public void WhatFailsWhileTheFoldersAreClosedLeavesNothingElseOpen()
    {
        foreach (string fails in new[] { "", "data", "*", "state.json", SnowflakeLayout.ConfName })
        {
            using TestFolder temp = new();
            DirectoryInfo root = new(temp.Path);
            DirectorySecurity open = new();
            open.SetSecurityDescriptorSddlForm($"D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1200a9;;;{ServiceSid})(A;OICI;0x1200a9;;;BU)", AccessControlSections.Access);
            root.SetAccessControl(open);
            DirectoryInfo data = new(DataFolderFor(temp, "data", DataSddlOf090, ServiceSid));
            FileInfo totals = new(Path.Combine(data.FullName, "state.json")), conf = new(Path.Combine(root.FullName, SnowflakeLayout.ConfName));
            File.WriteAllText(totals.FullName, "{}");
            File.WriteAllText(conf.FullName, "port 12345");
            FileInfo later = new(Path.Combine(data.FullName, "z.json"));   // after the one that fails, in the same folder
            File.WriteAllText(later.FullName, "{}");

            void Fail(string name) { if (name == fails) { throw new IOException("failed at " + name); } }
            IOException told = Assert.Throws<IOException>(() => ProxyFolder.ProtectFolders(temp.Path, ServiceSid, Me, null, Fail));

            Assert.Equal("failed at " + fails, told.Message);
            Assert.Equal(fails.Length == 0, Who(root.GetAccessControl()).Contains(Users));
            Assert.Equal(fails == "data", Who(data.GetAccessControl()).Contains(Users));
            if (fails == "state.json") { Assert.DoesNotContain(Users, Who(later.GetAccessControl())); }
            if (fails is "data" or "state.json") { Assert.DoesNotContain(Users, Who(conf.GetAccessControl())); }
            if (fails == SnowflakeLayout.ConfName) { Assert.DoesNotContain(Users, Who(totals.GetAccessControl())); }
        }
    }

    /// <summary>The sharing program can hold every file in its data folder, and each costs a second.</summary>
    [ElevatedFact]
    public void AfterFiveFailuresNoMoreFilesAreTried()
    {
        using TestFolder temp = new();
        foreach (int i in Enumerable.Range(1, 9)) { File.WriteAllText(Path.Combine(temp.Path, $"{i}.txt"), "x"); }
        List<string> tried = [];
        int changed = 0;
        _ = Assert.Throws<IOException>(() => ProxyFolder.ProtectFolders(temp.Path, ServiceSid, Me, () => changed++, name =>
        {
            tried.Add(name);
            if (name != "*") { throw new IOException("held"); }
        }));
        Assert.Equal(["", "data", "*", "1.txt", "2.txt", "3.txt"], tried);
        Assert.Equal(0, changed);
    }

    /// <summary>
    /// Folders that are as a set-up makes them are not written again, or every failed run would say that repairs were kept.
    /// </summary>
    [ElevatedFact]
    public void FoldersThatAreAsASetUpMakesThemAreNotChanged()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "Snowflake");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        folder.Create(root, ServiceSid, Me, Files);
        File.WriteAllText(Path.Combine(root, "data", "state.json"), "{}");
        Assert.Equal(0, Changed(Me));
        Assert.True(Changed(null) >= 3);   // both folders and each file in them
        Assert.Equal(0, Changed(null));

        int Changed(string? reader)
        {
            int changed = 0;
            folder.ProtectFolders(root, ServiceSid, reader, () => changed++);
            return changed;
        }
    }

    [Fact]
    public void AListWindowsMarksAsInheritedGivesTheSameRights()
    {
        string sddl = SnowflakeLayoutRights.RootSddl(ServiceSid, Me);
        byte[] made = SafeFs.FromSddl(sddl), marked = SafeFs.FromSddl(sddl.Replace("D:P(", "D:PAI(", StringComparison.Ordinal));
        Assert.True(ProxyFolder.SameRights(made, marked));
        Assert.False(ProxyFolder.SameRights(made, SafeFs.FromSddl(SnowflakeLayoutRights.RootSddl(ServiceSid, null))));
        Assert.False(ProxyFolder.SameRights(made, SafeFs.FromSddl(sddl.Replace("D:P(", "D:(", StringComparison.Ordinal))));
    }

    /// <summary>As Windows makes one: without any mark in a folder a set-up made, or every failed run would say that repairs were kept.</summary>
    [Fact]
    public void ANewFileWithoutTheInheritedMarksHasTheSameRights()
    {
        string marked = SnowflakeLayoutRights.DataFileDacl(ServiceSid, Me);
        string made = $"D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;0x1301bf;;;{ServiceSid})(A;;WD;;;{ServiceSid})(A;;0x1200a9;;;{Me})(A;;RC;;;OW)";
        Assert.True(ProxyFolder.SameRights(SafeFs.FromSddl("O:BAG:SY" + made), SafeFs.FromSddl("O:BAG:SY" + marked)));
    }

    [Theory]
    [InlineData("D:(A;;FA;;;BA)(A;;FA;;;BU)", "D:AI(A;ID;FA;;;BA)")]   // one entry more
    [InlineData("D:(A;;FA;;;BU)", "D:AI(A;ID;FA;;;BA)")]               // another account
    [InlineData("D:(A;;FR;;;BA)", "D:AI(A;ID;FA;;;BA)")]               // another right
    [InlineData("D:(D;;FA;;;BA)", "D:AI(A;ID;FA;;;BA)")]               // denied, not allowed
    [InlineData("D:(D;;FA;;;BA)", "D:AI(D;ID;FA;;;BA)")]               // the mark counts on a denied one
    [InlineData("D:(A;CI;FA;;;BA)", "D:AI(A;CIID;FA;;;BA)")]           // and beside another flag
    [InlineData("D:P(A;;FA;;;BA)", "D:AI(A;ID;FA;;;BA)")]              // takes nothing from its folder
    [InlineData("D:AI(A;;FA;;;BA)", "D:AI(A;ID;FA;;;BA)")]             // would keep it when the folder loses it
    public void ListsThatDifferInMoreThanTheMarksAreNotTheSame(string now, string wanted) =>
        Assert.False(ProxyFolder.SameRights(SafeFs.FromSddl("O:BAG:SY" + now), SafeFs.FromSddl("O:BAG:SY" + wanted)));

    private static string Me => System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;

    private const string Users = "S-1-5-32-545";   // the group of every account on the PC

    // By SID, not by the text of the permissions, which shortens some accounts (the built-in administrator reads as LA).
    private static string[] Who(FileSystemSecurity security) =>
        [.. security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(r => r.IdentityReference.Value)];

    private static string Dacl(FileSystemSecurity security) => security.GetSecurityDescriptorSddlForm(AccessControlSections.Access);

    // What an elevated test makes is owned by Administrators, which is not "another account's": the folders are handed to this account, as a
    // standard account's own would be.
    private static void MakeAsAnother(string folder, string top)
    {
        _ = Directory.CreateDirectory(folder);
        for (string? path = folder; path is not null && path.Length >= top.Length; path = Path.GetDirectoryName(path))
        {
            DirectoryInfo directory = new(path);
            DirectorySecurity security = directory.GetAccessControl(AccessControlSections.Owner);
            security.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User!);
            directory.SetAccessControl(security);
        }
    }

    [ElevatedFact]
    public async Task OnlyAnEmptySquattedParentIsReplaced()
    {
        // Every account may add folders to ProgramData, so one can take the name the proxy's folder above needs.
        string squatted = UnderProgramData();
        string root = Path.Combine(squatted, "Snowflake");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        try
        {
            MakeAsAnother(squatted, squatted);
            Assert.Null(folder.ParentProblem(root));   // empty and not a link: it can be replaced
            folder.Create(root, ServiceSid, FakePc.UserSid, Files);
            Assert.Null(AdminOnly.Check(squatted));   // the folder is now an administrator-only one, made at once with its permissions
            Assert.Equal(Files[SnowflakeLayout.MarkerName], File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.MarkerName)));
            await folder.RemoveAsync(root, CancellationToken.None);
            Assert.True(folder.RemoveEmptyParent(root));
            Assert.False(Directory.Exists(squatted));

            MakeAsAnother(squatted, squatted);
            File.WriteAllText(Path.Combine(squatted, "theirs.txt"), "theirs");
            Assert.NotNull(folder.ParentProblem(root));   // anything in it, and it is theirs: never touched
            _ = Assert.Throws<UnsafePathException>(() => folder.Create(root, ServiceSid, FakePc.UserSid, Files));
            Assert.True(File.Exists(Path.Combine(squatted, "theirs.txt")));
            Assert.False(Directory.Exists(root));
        }
        finally
        {
            if (Directory.Exists(squatted)) { Directory.Delete(squatted, recursive: true); }
        }
    }

    [ElevatedFact]
    public async Task AnEmptyFolderAnotherAccountMadeUnderTheProxysOwnNameIsReplacedButOneWithAnythingInItIsNot()
    {
        string squatted = UnderProgramData();
        string root = Path.Combine(squatted, "Snowflake");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        try
        {
            MakeAsAnother(root, squatted);
            Assert.True(folder.LeftEmptyByAnother(root));
            Assert.Null(folder.ParentProblem(root));   // it holds nothing but that empty folder
            folder.Create(root, ServiceSid, FakePc.UserSid, Files);
            Assert.Null(AdminOnly.Check(squatted));
            Assert.Null(AdminOnly.Check(root));
            Assert.False(folder.LeftEmptyByAnother(root));
            await folder.RemoveAsync(root, CancellationToken.None);
            Assert.True(folder.RemoveEmptyParent(root));

            MakeAsAnother(root, squatted);
            File.WriteAllText(Path.Combine(root, "theirs.txt"), "theirs");
            Assert.False(folder.LeftEmptyByAnother(root));
            Assert.NotNull(folder.ParentProblem(root));
            _ = Assert.Throws<UnsafePathException>(() => folder.Create(root, ServiceSid, FakePc.UserSid, Files));
            Assert.True(File.Exists(Path.Combine(root, "theirs.txt")));
        }
        finally
        {
            if (Directory.Exists(squatted)) { Directory.Delete(squatted, recursive: true); }
        }
    }

    [ElevatedFact]
    public void ALinkAboveTheProxysFolderIsNeverRemoved()
    {
        using TestFolder temp = new();
        string above = AdminParent(temp);
        string target = Path.Combine(above, "target");
        AdminOnly.CreateFolder(target);
        string link = Path.Combine(above, "SGC Labs");
        _ = Directory.CreateSymbolicLink(link, target);
        ProxyFolder folder = new();
        Assert.False(folder.RemoveEmptyParent(Path.Combine(link, "Snowflake")));
        Assert.True(Directory.Exists(link));
        Assert.True(Directory.Exists(target));
        Directory.Delete(link);   // the link, not what it points to
    }
}
