// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The program swap on a real disk: renames by handle, the files made with the folder's permissions, and a whole update of a real
/// proxy folder in an administrators-only place, with the service itself pretended. The tests that need an administrator are skipped, and say so, in an
/// ordinary run; <c>lib\sgc-shared\tests\Run-InContainer.ps1 -Repo . -Filter SnowflakeUpdateWindows</c> runs them in a Windows container.
/// </summary>
public sealed class SnowflakeUpdateWindowsTests
{
    private const string Service = "SgcSnowflake";
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");
    private static readonly DateTime Made = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    // ---- the files, by handle (no administrator needed)

    [Fact]
    public void TheThreeNamesCanBeRenamedAndDeleted()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(SnowflakeLayout.ExeName), OldProgram);
        File.WriteAllBytes(temp.Combine(SnowflakeLayout.NewExeName), FakePc.ExeBytes);
        ProxyProgramFiles files = new();
        Assert.Equal(OldProgram, files.Read(temp.Path, SnowflakeLayout.ExeName));
        Assert.Null(files.Read(temp.Path, SnowflakeLayout.OldExeName));
        Assert.True(files.Exists(temp.Path, SnowflakeLayout.NewExeName));
        Assert.False(files.Exists(temp.Path, SnowflakeLayout.OldExeName));
        files.Rename(temp.Path, SnowflakeLayout.ExeName, SnowflakeLayout.OldExeName);
        files.Rename(temp.Path, SnowflakeLayout.NewExeName, SnowflakeLayout.ExeName);
        Assert.Equal(FakePc.ExeBytes, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ExeName)));
        Assert.Equal(OldProgram, File.ReadAllBytes(temp.Combine(SnowflakeLayout.OldExeName)));
        Assert.False(File.Exists(temp.Combine(SnowflakeLayout.NewExeName)));
        files.Rename(temp.Path, SnowflakeLayout.OldExeName, SnowflakeLayout.ExeName);   // the old one goes back over the new one in one step
        Assert.Equal(OldProgram, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ExeName)));
        files.Delete(temp.Path, SnowflakeLayout.OldExeName);   // not there: fine
        files.Delete(temp.Path, SnowflakeLayout.ExeName);
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    /// <summary>What the update relies on: Windows lets a program that runs be renamed, and not replaced, deleted or opened for writing, whatever its name.</summary>
    [Fact]
    public void AProgramThatRunsIsSeenToBeInUseWhereverItIsMoved()
    {
        using TestFolder temp = new();
        string exe = temp.Combine(SnowflakeLayout.ExeName);
        File.WriteAllBytes(exe, File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "ping.exe")));
        ProxyProgramFiles files = new();
        Assert.False(files.IsInUse(temp.Path, SnowflakeLayout.OldExeName));   // not there
        Assert.False(files.IsInUse(temp.Path, SnowflakeLayout.ExeName));
        using System.Diagnostics.Process runs = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            Assert.True(files.IsInUse(temp.Path, SnowflakeLayout.ExeName));
            files.Rename(temp.Path, SnowflakeLayout.ExeName, SnowflakeLayout.OldExeName);
            File.WriteAllBytes(temp.Combine(SnowflakeLayout.NewExeName), FakePc.ExeBytes);
            Assert.True(files.IsInUse(temp.Path, SnowflakeLayout.OldExeName));
            Assert.False(files.IsInUse(temp.Path, SnowflakeLayout.NewExeName));
            _ = Assert.ThrowsAny<Exception>(() => files.Rename(temp.Path, SnowflakeLayout.NewExeName, SnowflakeLayout.OldExeName));
            _ = Assert.ThrowsAny<Exception>(() => files.Delete(temp.Path, SnowflakeLayout.OldExeName));
            Assert.False(runs.HasExited);
        }
        finally
        {
            runs.Kill();
            runs.WaitForExit();
        }
        Assert.True(SpinWait.SpinUntil(() => !files.IsInUse(temp.Path, SnowflakeLayout.OldExeName), TimeSpan.FromSeconds(10)));
    }

    [Theory]
    [InlineData("snowflake.conf")]
    [InlineData("sgc-setup.txt")]
    [InlineData("geoip")]
    [InlineData(@"..\sgc-snowflake.exe")]
    [InlineData(@"data\sgc-snowflake.exe")]
    [InlineData("")]
    public void NoOtherNameIsEverReadRenamedOrDeleted(string name)
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(SnowflakeLayout.ExeName), OldProgram);
        ProxyProgramFiles files = new();
        _ = Assert.ThrowsAny<ArgumentException>(() => files.Read(temp.Path, name));
        _ = Assert.ThrowsAny<ArgumentException>(() => files.Exists(temp.Path, name));
        _ = Assert.ThrowsAny<ArgumentException>(() => files.IsInUse(temp.Path, name));
        _ = Assert.ThrowsAny<ArgumentException>(() => files.Delete(temp.Path, name));
        _ = Assert.ThrowsAny<ArgumentException>(() => files.Rename(temp.Path, name, SnowflakeLayout.OldExeName));
        _ = Assert.ThrowsAny<ArgumentException>(() => files.Rename(temp.Path, SnowflakeLayout.ExeName, name));
        Assert.Equal(OldProgram, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ExeName)));
    }

    [Fact]
    public void OnlyTheNewNameIsEverWrittenNeverTheProgramThatRuns()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(SnowflakeLayout.ExeName), OldProgram);
        ProxyProgramFiles files = new();
        _ = Assert.Throws<ArgumentException>(() => files.Write(temp.Path, SnowflakeLayout.ExeName, FakePc.ExeBytes));
        _ = Assert.Throws<ArgumentException>(() => files.Write(temp.Path, SnowflakeLayout.OldExeName, FakePc.ExeBytes));
        Assert.Equal(OldProgram, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ExeName)));
    }

    [Fact]
    public void AnOpenProgramIsNotRenamedOrDeleted()
    {
        using TestFolder temp = new();
        string exe = temp.Combine(SnowflakeLayout.ExeName);
        File.WriteAllBytes(exe, OldProgram);
        using FileStream running = new(exe, FileMode.Open, FileAccess.Read, FileShare.Read);   // as a running program is: no one may rename or delete it
        ProxyProgramFiles files = new();
        _ = Assert.ThrowsAny<IOException>(() => files.Rename(temp.Path, SnowflakeLayout.ExeName, SnowflakeLayout.OldExeName));
        _ = Assert.ThrowsAny<IOException>(() => files.Delete(temp.Path, SnowflakeLayout.ExeName));
        Assert.Equal(OldProgram, File.ReadAllBytes(exe));
    }

    [NotElevatedFact]
    public void WithoutElevationNoNewProgramIsMade()
    {
        using TestFolder temp = new();
        _ = Assert.ThrowsAny<Exception>(() => new ProxyProgramFiles().Write(temp.Path, SnowflakeLayout.NewExeName, FakePc.ExeBytes));
        Assert.False(File.Exists(temp.Combine(SnowflakeLayout.NewExeName)));
    }

    // ---- as an administrator, in an administrators-only place

    private static string NewRoot() => Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "ChappaaiTest-" + Guid.NewGuid().ToString("N")[..8], "Snowflake");

    private static async Task RemoveAsync(string root)
    {
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        await folder.RemoveAsync(root, CancellationToken.None);
        _ = folder.RemoveEmptyParent(root);
    }

    /// <summary>A real proxy folder (made as a set-up makes it) holding these files, and a PC that pretends the service and the program that answers.</summary>
    private static FakePc ProxyAt(string root, IReadOnlyDictionary<string, byte[]> program)
    {
        Dictionary<string, byte[]> files = new(program, StringComparer.Ordinal)
        {
            [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(SnowflakeSettings.Default(12345) with { Capacity = 7, CapGB = 3 })),
            [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker(Service, Made, FakePc.ExeSha)),
        };
        new ProxyFolder().Create(root, FakePc.ServiceSid, FakePc.UserSid, files);
        return new FakePc
        {
            ServiceState = "RUNNING",
            ImagePath = SnowflakeLayout.ImagePath(root),
            Sddl = ServiceSddl.WithUser(FakePc.Original, FakePc.UserSid, grant: true, ServiceSddl.StartStopPauseRights),
            ProgramInUseOverride = () => File.Exists(Path.Combine(root, SnowflakeLayout.ExeName)) ? File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ExeName)) : null,
        };
    }

    private static Task<ElevatedResult> UpdateAsync(FakePc pc, string root)
    {
        SnowflakeUpdate op = new(pc, new ProxyFolder(), new ProxyConfFile(), new ProxyProgramFiles(), pc, FakePc.ExeSha, new ProxyLists(), null, pc, root, Service, (_, _) => Task.CompletedTask);
        Dictionary<string, JsonElement> args = new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) };
        return ElevatedRunner.RunAsync(op, new ElevatedRequest(SnowflakeUpdate.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
    }

    private static List<string> FilesIn(string root) => [.. Directory.GetFiles(root).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];

    [ElevatedFact]
    public async Task ANewProgramIsAdminOnlyAndReplacedWhole()
    {
        string root = NewRoot();
        try
        {
            _ = ProxyAt(root, new Dictionary<string, byte[]> { [SnowflakeLayout.ExeName] = OldProgram });
            ProxyProgramFiles files = new();
            files.Write(root, SnowflakeLayout.NewExeName, FakePc.ExeBytes);
            Assert.Equal(FakePc.ExeBytes, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.NewExeName)));
            Assert.Null(AdminOnly.Check(Path.Combine(root, SnowflakeLayout.NewExeName)));
            byte[] longer = [.. FakePc.ExeBytes, .. new byte[5000]];
            files.Write(root, SnowflakeLayout.NewExeName, FakePc.ExeBytes);   // there already: replaced, and cut to the new length
            files.Write(root, SnowflakeLayout.NewExeName, longer);
            files.Write(root, SnowflakeLayout.NewExeName, FakePc.ExeBytes);
            Assert.Equal(FakePc.ExeBytes.Length, new FileInfo(Path.Combine(root, SnowflakeLayout.NewExeName)).Length);
        }
        finally
        {
            await RemoveAsync(root);
        }
    }

    [ElevatedFact]
    public async Task AnUpdateKeepsSettingsMarkerAndPermissions()
    {
        string root = NewRoot();
        try
        {
            FakePc pc = ProxyAt(root, new Dictionary<string, byte[]> { [SnowflakeLayout.ExeName] = OldProgram });
            byte[] conf = File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ConfName));
            byte[] marker = File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.MarkerName));
            ElevatedResult r = await UpdateAsync(pc, root);
            Assert.True(r.Done, r.Reason);
            Assert.Equal(FakePc.ExeBytes, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ExeName)));
            Assert.Equal(conf, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ConfName)));
            Assert.Equal(marker, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.MarkerName)));
            Assert.Equal([SnowflakeLayout.ConfName, SnowflakeLayout.MarkerName, SnowflakeLayout.ExeName], FilesIn(root).OrderBy(n => n == SnowflakeLayout.ExeName ? 2 : n == SnowflakeLayout.MarkerName ? 1 : 0).ToList());
            Assert.Null(AdminOnly.Check(Path.Combine(root, SnowflakeLayout.ExeName)));   // the program is still the administrators' alone
            Assert.Null(AdminOnly.Check(root));
            Assert.Equal(1, pc.Log.Count(l => l == "sc stop"));
            Assert.Equal(1, pc.Log.Count(l => l == "sc start"));
        }
        finally
        {
            await RemoveAsync(root);
        }
    }

    [ElevatedFact]
    public async Task ANewProgramThatDoesNotAnswerIsRolledBack()
    {
        string root = NewRoot();
        try
        {
            FakePc pc = ProxyAt(root, new Dictionary<string, byte[]> { [SnowflakeLayout.ExeName] = OldProgram });
            pc.BrokenProgram = FakePc.ExeBytes;
            ElevatedResult r = await UpdateAsync(pc, root);
            Assert.False(r.Done);
            Assert.Equal(ElevatedRunner.PutBack, r.Reason);
            Assert.Equal(OldProgram, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ExeName)));
            Assert.DoesNotContain(FilesIn(root), n => n.EndsWith(".new", StringComparison.Ordinal) || n.EndsWith(".old", StringComparison.Ordinal));
            Assert.Equal("RUNNING", pc.ServiceState);
            Assert.Equal(2, pc.Log.Count(l => l == "sc start"));
        }
        finally
        {
            await RemoveAsync(root);
        }
    }

    [ElevatedFact]
    public async Task AnInterruptedUpdateIsFinishedNextTime()
    {
        string root = NewRoot();
        try
        {
            FakePc pc = ProxyAt(root, new Dictionary<string, byte[]> { [SnowflakeLayout.OldExeName] = OldProgram, [SnowflakeLayout.NewExeName] = FakePc.ExeBytes });   // no program at its name
            pc.ServiceState = "STOPPED";
            ElevatedResult r = await UpdateAsync(pc, root);
            Assert.True(r.Done, r.Reason);
            Assert.Equal(FakePc.ExeBytes, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ExeName)));
            Assert.DoesNotContain(FilesIn(root), n => n.EndsWith(".new", StringComparison.Ordinal) || n.EndsWith(".old", StringComparison.Ordinal));
            Assert.Equal("RUNNING", pc.ServiceState);   // that run had stopped a running service and sharing is on: it is started, and has answered
        }
        finally
        {
            await RemoveAsync(root);
        }
    }

    [ElevatedFact]
    public async Task LeftoverBesideTheRightProgramIsTidiedAndOtherFilesKept()
    {
        string root = NewRoot();
        try
        {
            FakePc pc = ProxyAt(root, new Dictionary<string, byte[]> { [SnowflakeLayout.ExeName] = FakePc.ExeBytes, [SnowflakeLayout.OldExeName] = OldProgram });
            Assert.True((await UpdateAsync(pc, root)).Done);
            Assert.DoesNotContain(FilesIn(root), n => n.EndsWith(".old", StringComparison.Ordinal));
            Assert.Equal(FakePc.ExeBytes, File.ReadAllBytes(Path.Combine(root, SnowflakeLayout.ExeName)));
            Assert.DoesNotContain("sc stop", pc.Log);
        }
        finally
        {
            await RemoveAsync(root);
        }
    }
}
