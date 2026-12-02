// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace Midway.Core.Tests;

/// <summary>The real PC's side of the Snowflake setup: the proxy's folder, the event log source, the ports. What needs an administrator is skipped, and says so, in an ordinary run.</summary>
public sealed class SnowflakeWindowsTests
{
    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";

    private static readonly Dictionary<string, byte[]> Files = new()
    {
        [SnowflakeLayout.ExeName] = Encoding.ASCII.GetBytes("exe"),
        [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("Capacity=10\r\n"),
        [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker("MidwaySnowflake", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), new string('a', 64))),
    };

    /// <summary>A folder only administrators can change, inside the test folder: what the real parent (ProgramDataMidway) is.</summary>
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
        WindowsProxyRuntime runtime = new(new ScExe());
        Assert.All(runtime.ListeningPorts(), p => Assert.InRange(p, 1, 65535));
        Assert.All(runtime.ReservedPorts(), r => Assert.True(r.From <= r.To));
    }

    [Fact]
    public async Task ASetupWaitThatFindsNoServiceSaysSoInAPlainSentence()
    {
        WindowsProxyRuntime runtime = new(new ScExe(), (_, _) => Task.CompletedTask);
        string why = await runtime.WaitUpAsync("MidwayNoSuchService", 12345, TimeSpan.FromMilliseconds(200), CancellationToken.None);
        Assert.Equal("the service is gone", why);
    }

    [Fact]
    public void AnEventSourceNameThatIsNotPlainIsRefused()
    {
        RegistryEventSources sources = new();
        _ = Assert.Throws<ArgumentException>(() => sources.KindOf(@"a\b"));
        _ = Assert.Throws<ArgumentException>(() => sources.KindOf("Midway\n"));
        Assert.Equal(EventSourceKind.None, sources.KindOf("MidwayNoSuchSource" + Guid.NewGuid().ToString("N")[..8]));
    }

    [ElevatedFact]
    public void AnEventSourceIsMadeMarkedAndRemovedOnlyWhenItIsOurs()
    {
        RegistryEventSources sources = new();
        string name = "MidwayTest" + Guid.NewGuid().ToString("N")[..12];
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

    [NotElevatedFact]
    public void WithoutElevationNothingIsMade()
    {
        using TestFolder temp = new();
        ProxyFolder folder = new();
        Assert.ThrowsAny<Exception>(() => folder.Create(temp.Combine("proxy"), ServiceSid, Files));
        Assert.False(Directory.Exists(temp.Combine("proxy")));
    }

    [ElevatedFact]
    public async Task AFolderIsMadeAdminOnlyWithItsFilesAndRemovedWhole()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        folder.Create(root, ServiceSid, Files);
        Assert.Null(AdminOnly.Check(root));
        Assert.Equal(SnowflakeLayout.Marker("MidwaySnowflake", new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), new string('a', 64)), folder.ReadMarker(root));
        Assert.True(Directory.Exists(Path.Combine(root, "data")));
        foreach ((string name, byte[] bytes) in Files) { Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root, name))); }
        using (SafeNode node = SafeFs.OpenRoot(root, directory: true))
        {
            Assert.Equal(SnowflakeLayoutRights.RootSddl(ServiceSid), SafeFs.ToSddl(SafeFs.GetSecurity(node)));
        }
        await folder.RemoveAsync(root, CancellationToken.None);
        Assert.False(Directory.Exists(root));
        await folder.RemoveAsync(root, CancellationToken.None);   // already gone is fine
    }

    [ElevatedFact]
    public void AParentFolderThatAnotherAccountOwnsIsNeverBuiltIn()
    {
        using TestFolder temp = new();
        string parent = temp.MakeDirectory("theirs");   // the user's own: not admin-only
        ProxyFolder folder = new();
        _ = Assert.Throws<UnsafePathException>(() => folder.Create(Path.Combine(parent, "proxy"), ServiceSid, Files));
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
        Assert.ThrowsAny<IOException>(() => folder.Create(there, ServiceSid, Files));
        Assert.True(File.Exists(Path.Combine(there, "theirs.txt")));
    }

    [ElevatedFact]
    public void AFolderWhoseFileCannotBeWrittenIsRemovedAgainWhole()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        Dictionary<string, byte[]> bad = new(Files) { ["a\\b"] = [1] };   // not a plain name
        ProxyFolder folder = new();
        Assert.ThrowsAny<Exception>(() => folder.Create(root, ServiceSid, bad));
        Assert.False(Directory.Exists(root));
    }

    [ElevatedFact]
    public void AMarkerOverFourKilobytesIsNotOne()
    {
        using TestFolder temp = new();
        string root = Path.Combine(AdminParent(temp), "proxy");
        ProxyFolder folder = new();
        folder.Create(root, ServiceSid, new Dictionary<string, byte[]> { [SnowflakeLayout.MarkerName] = new byte[5000] });
        Assert.Null(folder.ReadMarker(root));
    }
}
