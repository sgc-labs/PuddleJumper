// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>The country lists on the real disk, every step through handles that never follow a link. What needs an administrator is skipped, and says so, in an ordinary run.</summary>
public sealed class ProxyListsWindowsTests
{
    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";

    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static string AdminParent(TestFolder temp)
    {
        string parent = temp.Combine("admin");
        AdminOnly.CreateFolder(parent);
        return parent;
    }

    // ---- the first bytes of a file

    [Fact]
    public void ReadHeadStopsAtTheCountOrTheFileEnd()
    {
        using TestFolder temp = new();
        string path = temp.Combine("big");
        File.WriteAllBytes(path, GeoIpTestLists.Make(true, Made));
        using SafeNode node = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
        byte[] all = File.ReadAllBytes(path);
        Assert.Equal(all.AsSpan(0, 8192).ToArray(), SafeFs.ReadHead(node, 8192));
        Assert.Empty(SafeFs.ReadHead(node, 0));
        Assert.Equal(all, SafeFs.ReadHead(node, all.Length + 1000));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SafeFs.ReadHead(node, -1));
        string small = temp.MakeFile("small", "hello");
        using SafeNode little = SafeFs.OpenRoot(small, directory: false, SafeAccess.Read);
        Assert.Equal("hello", Encoding.ASCII.GetString(SafeFs.ReadHead(little, 8192)));
    }

    // ---- the proxy's lists

    [Fact]
    public void AListIsReadWholeOrByItsStartAndAMissingOneIsNull()
    {
        using TestFolder temp = new();
        byte[] list = GeoIpTestLists.Make(false, Made);
        File.WriteAllBytes(temp.Combine("geoip"), list);
        ProxyLists lists = new();
        Assert.Equal(list, lists.Read(temp.Path, GeoIpLists.V4Name));
        Assert.Equal(list.AsSpan(0, 8192).ToArray(), lists.ReadHead(temp.Path, GeoIpLists.V4Name, 8192));
        Assert.Null(lists.Read(temp.Path, GeoIpLists.V6Name));
        Assert.Null(lists.ReadHead(temp.Path, GeoIpLists.V6Name, 8192));
    }

    [ElevatedFact]
    public void AShorterListLeavesNoOldTailBehind()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine("geoip"), GeoIpTestLists.Make(false, Made, ranges: 8000));
        byte[] shorter = GeoIpTestLists.Make(false, Made.AddDays(30), ranges: 6000);
        new ProxyLists().Write(temp.Path, GeoIpLists.V4Name, shorter);
        Assert.Equal(shorter, File.ReadAllBytes(temp.Combine("geoip")));   // the old, longer content is not left after the new
    }

    [Fact]
    public void DeletingRemovesAListAndAMissingOneIsFine()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine("geoip"), GeoIpTestLists.Make(false, Made));
        ProxyLists lists = new();
        lists.Delete(temp.Path, GeoIpLists.V4Name);
        Assert.False(File.Exists(temp.Combine("geoip")));
        lists.Delete(temp.Path, GeoIpLists.V4Name);
        lists.Delete(temp.Path, GeoIpLists.V6Name);
    }

    [Theory]
    [InlineData("snowflake.conf")]
    [InlineData("sgc-snowflake.exe")]
    [InlineData("sgc-setup.txt")]
    [InlineData(@"..\geoip")]
    [InlineData(@"data\geoip")]
    [InlineData("GEOIP")]
    [InlineData("")]
    public void OnlyTheTwoListsCanBeReadWrittenOrDeletedByName(string name)
    {
        using TestFolder temp = new();
        File.WriteAllText(temp.Combine("snowflake.conf"), "Capacity=10\r\n");
        ProxyLists lists = new();
        _ = Assert.Throws<ArgumentException>(() => lists.Read(temp.Path, name));
        _ = Assert.Throws<ArgumentException>(() => lists.ReadHead(temp.Path, name, 10));
        _ = Assert.Throws<ArgumentException>(() => lists.Write(temp.Path, name, [1]));
        _ = Assert.Throws<ArgumentException>(() => lists.Delete(temp.Path, name));
        Assert.Equal("Capacity=10\r\n", File.ReadAllText(temp.Combine("snowflake.conf")));
    }

    [Fact]
    public void AWriteOverSixtyFourMegabytesIsRefused()
    {
        using TestFolder temp = new();
        File.WriteAllText(temp.Combine("geoip"), "x");
        _ = Assert.Throws<ArgumentException>(() => new ProxyLists().Write(temp.Path, GeoIpLists.V4Name, new byte[GeoIpLists.MaxBytes + 1]));
        Assert.Equal("x", File.ReadAllText(temp.Combine("geoip")));
    }

    [Fact]
    public void AFolderThatIsAJunctionIsRefusedForEveryCall()
    {
        using TestFolder temp = new();
        string real = temp.MakeDirectory("real");
        File.WriteAllBytes(Path.Combine(real, "geoip"), GeoIpTestLists.Make(false, Made));
        string link = temp.Combine("link");
        Host.MakeJunction(link, real);
        ProxyLists lists = new();
        _ = Assert.Throws<UnsafePathException>(() => lists.Read(link, GeoIpLists.V4Name));
        _ = Assert.Throws<UnsafePathException>(() => lists.ReadHead(link, GeoIpLists.V4Name, 100));
        _ = Assert.Throws<UnsafePathException>(() => lists.Write(link, GeoIpLists.V4Name, [1]));
        _ = Assert.Throws<UnsafePathException>(() => lists.Delete(link, GeoIpLists.V4Name));
        Assert.Equal(GeoIpTestLists.Make(false, Made), File.ReadAllBytes(Path.Combine(real, "geoip")));
    }

    [SymlinkFact]
    public void ReadAndWriteRefuseALinkedListAndSpareItsTarget()
    {
        using TestFolder temp = new();
        string target = temp.MakeFile("target", "secret");
        File.CreateSymbolicLink(temp.Combine("geoip"), target);
        ProxyLists lists = new();
        _ = Assert.Throws<UnsafePathException>(() => lists.Read(temp.Path, GeoIpLists.V4Name));
        _ = Assert.Throws<UnsafePathException>(() => lists.Write(temp.Path, GeoIpLists.V4Name, [1, 2, 3]));
        Assert.Equal("secret", File.ReadAllText(target));
    }

    [ElevatedFact]
    public void AListMadeOrReplacedIsAdminOnly()
    {
        using TestFolder temp = new();
        string folder = Path.Combine(AdminParent(temp), "proxy");
        AdminOnly.CreateFolder(folder);
        byte[] list = GeoIpTestLists.Make(true, Made);
        new ProxyLists().Write(folder, GeoIpLists.V6Name, list);
        Assert.Equal(list, File.ReadAllBytes(Path.Combine(folder, "geoip6")));
        Assert.Null(AdminOnly.Check(Path.Combine(folder, "geoip6")));
        new ProxyLists().Write(folder, GeoIpLists.V6Name, list[..200_000]);   // and replaced when it is there
        Assert.Equal(200_000, new FileInfo(Path.Combine(folder, "geoip6")).Length);
        Assert.Null(AdminOnly.Check(Path.Combine(folder, "geoip6")));   // still administrator-only after the replace
    }

    [ElevatedFact]
    public void AReplacedListKeepsServiceRightsAndNoLeftovers()
    {
        // the bytes alone would pass for a file the proxy can no longer open
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        byte[] first = GeoIpTestLists.Make(true, Made);
        new ProxyFolder(delay: (_, _) => Task.CompletedTask).Create(root, ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]> { ["geoip6"] = first });
        string list = Path.Combine(root, "geoip6");
        string daclBefore = ReplacedFileRights.Dacl(list);
        Assert.Contains(ServiceSid, daclBefore, StringComparison.Ordinal);
        byte[] second = first[..200_000];
        new ProxyLists().Write(root, GeoIpLists.V6Name, second);
        Assert.Equal(second, File.ReadAllBytes(list));
        Assert.Equal(["data", "geoip6"], Directory.GetFileSystemEntries(root).Select(Path.GetFileName).Order(StringComparer.Ordinal));   // nothing left beside it but the data folder
        ReplacedFileRights.AssertUnchangedAndReadableBy(list, daclBefore, ServiceSid);
    }

    [NotElevatedFact]
    public void WithoutElevationNoNewListIsMade()
    {
        using TestFolder temp = new();
        _ = Assert.ThrowsAny<Exception>(() => new ProxyLists().Write(temp.Path, GeoIpLists.V4Name, GeoIpTestLists.Make(false, Made)));
        Assert.False(File.Exists(temp.Combine("geoip")));
    }

    // ---- a file read only from where administrators alone can change it

    [Fact]
    public void AMissingFileIsNullAndAnUnsafeOneIsRefused()
    {
        using TestFolder temp = new();
        AdminOnlyFileReader reader = new();
        Assert.Null(reader.Read(Path.Combine(Environment.SystemDirectory, "not-there-geoip")));
        Assert.Null(reader.Read(Path.Combine(Environment.SystemDirectory, "not-there-folder", "geoip")));
        // below a folder others can change nothing is looked for, so whether it is there is not told either
        _ = Assert.Throws<UnsafePathException>(() => reader.Read(temp.Combine("geoip")));
        _ = Assert.Throws<UnsafePathException>(() => reader.Read(temp.Combine("nowhere", "geoip")));
        // refused from the path's text alone, before anything is looked for
        _ = Assert.Throws<UnsafePathException>(() => reader.Read(@"\\?\" + Path.Combine(Environment.SystemDirectory, "not-there-geoip")));
        File.WriteAllBytes(temp.Combine("geoip"), GeoIpTestLists.Make(false, Made));   // in the person's own folder: not admin-only
        _ = Assert.Throws<UnsafePathException>(() => reader.Read(temp.Combine("geoip")));
        _ = Assert.ThrowsAny<ArgumentException>(() => reader.Read(string.Empty));
    }

    [ElevatedFact]
    public async Task AnAdminOnlyFileIsReadAndAPathThroughALinkIsNot()
    {
        // under the real ProgramData, as the real folder is: the whole chain above the file must be admin-only, and the profile's folders are not
        string folder = Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8]);
        AdminOnly.CreateFolder(folder);
        try
        {
            string path = Path.Combine(folder, "geoip");
            SafeFs.EnablePrivileges();
            using (SafeNode parent = SafeFs.OpenRoot(folder, directory: true))
            using (SafeNode file = SafeFs.CreateChild(parent, "geoip", directory: false, SafeFs.FromSddl("O:BAG:SY")))
            {
                SafeFs.ReplaceAll(file, GeoIpTestLists.Make(false, Made));
            }
            Assert.Equal(GeoIpTestLists.Make(false, Made), new AdminOnlyFileReader().Read(path));
            using TestFolder temp = new();
            string link = temp.Combine("link");
            Host.MakeJunction(link, folder);
            _ = Assert.ThrowsAny<IOException>(() => new AdminOnlyFileReader().Read(Path.Combine(link, "geoip")));   // the folder above is the person's own, and a link
        }
        finally
        {
            await new ProxyFolder(delay: (_, _) => Task.CompletedTask).RemoveAsync(folder, CancellationToken.None);
        }
    }
}
