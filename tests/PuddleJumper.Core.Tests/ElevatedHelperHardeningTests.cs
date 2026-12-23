// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>What the review of the elevated path closed: one helper at a time, what is looked at before the helper runs, and the proxy's removal and settings put back as they were.</summary>
public sealed class ElevatedHelperHardeningTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    // ---- one helper at a time

    private static HelperLock? Take(string folder) => HelperLock.TryTake(folder, _ => null, elevated: false);

    [Fact]
    public void TheLockIsRefusedWhileHeldAndFreeOnceReleased()
    {
        using TestFolder folder = new();
        using (HelperLock? first = Take(folder.Path))
        {
            Assert.NotNull(first);
            Assert.Null(Take(folder.Path));   // held: the second helper changes nothing
            Assert.Null(Take(folder.Path));   // and is not remembered as having asked
        }
        using HelperLock? again = Take(folder.Path);
        Assert.NotNull(again);   // a helper that ended (or was killed) frees it: nothing to clean up
    }

    [Fact]
    public void LocksOfTwoFoldersAreIndependent()
    {
        using TestFolder one = new();
        using TestFolder two = new();
        using HelperLock? a = Take(one.Path);
        using HelperLock? b = Take(two.Path);
        Assert.NotNull(a);
        Assert.NotNull(b);
    }

    [Fact]
    public void ALockInANonAdminFolderIsRefused()
    {
        using TestFolder folder = new();
        Assert.Throws<UnsafePathException>(() => HelperLock.TryTake(folder.Path, _ => "the folder can be changed by Users", elevated: false));
        Assert.Throws<UnsafePathException>(() => HelperLock.TryTake(folder.Path));   // the real check: a folder in the profile is no administrator-only place
        Assert.False(Directory.Exists(Path.Combine(folder.Path, SupportLogStore.FolderName)));   // nothing was made in a folder that failed the check
    }

    [Fact]
    public void AFailedLockFileCheckLeavesNoHandleOpen()
    {
        using TestFolder folder = new();
        int calls = 0;
        Assert.Throws<UnsafePathException>(() => HelperLock.TryTake(folder.Path, p => ++calls >= 3 ? "the lock file can be changed by Users" : null, elevated: false));
        Assert.Equal(3, calls);   // the helper's folder, its support folder, then the lock file itself
        using HelperLock? after = Take(folder.Path);
        Assert.NotNull(after);   // the failed try let go of the file
    }

    [Fact]
    public void ALockNeedsAFullPath()
    {
        Assert.Throws<ArgumentException>(() => Take("relative"));
        Assert.Throws<ArgumentException>(() => Take(string.Empty));
    }

    [Fact]
    public void OthersCanReadTheLockFileButNotHoldIt()
    {
        byte[] descriptor = SafeFs.FromSddl(HelperLock.FileSddl);
        Assert.Null(AdminOnly.CheckDescriptor("the lock file", descriptor));   // the app's check of the install folder accepts it
        // Users get only: read permissions (0x20000), read attributes (0x80), synchronise (0x100000). Any data right would let one hold the file open and keep every helper out.
        Assert.Contains("(A;;0x120080;;;BU)", HelperLock.FileSddl, StringComparison.Ordinal);
        Assert.DoesNotContain("WD", HelperLock.FileSddl, StringComparison.Ordinal);
    }

    [ElevatedFact]
    public void AnElevatedLockIsAdminOnlyAndHeldOnce()
    {
        using TestFolder folder = new();
        string helper = folder.Combine("helper");
        AdminOnly.CreateFolder(helper);
        // (the chain above the folder is a real PC's to check, not a test folder's: only the folder, its support folder and the lock file are looked at here)
        static string? Check(string path) => path.EndsWith("helper", StringComparison.Ordinal) ? null : AdminOnly.Check(path);
        using (HelperLock? first = HelperLock.TryTake(helper, Check, elevated: true))
        {
            Assert.NotNull(first);
            Assert.Null(HelperLock.TryTake(helper, Check, elevated: true));
            string? reason = AdminOnly.CheckTree(helper);
            Assert.True(reason is null, reason);   // what the app looks at before it runs the helper: the lock's folder and file are in order
        }
        using HelperLock? again = HelperLock.TryTake(helper, Check, elevated: true);
        Assert.NotNull(again);
    }

    // ---- what is looked at before the helper runs, and before something is made

    [Fact]
    public void ParentChainPassesWindowsFoldersNotOnesOthersChange()
    {
        Assert.Null(AdminOnly.CheckParentChain(Environment.SystemDirectory));
        Assert.Null(AdminOnly.CheckParentChain(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)));   // ProgramData: users may add folders, as in the stock install, but not delete from it
        Assert.Null(AdminOnly.CheckParentChain(Path.GetPathRoot(Environment.SystemDirectory)!));   // the root of the drive itself ("C:\", not the drive's current folder "C:")
        using TestFolder folder = new();
        Assert.NotNull(AdminOnly.CheckParentChain(folder.Path));
    }

    [Fact]
    public void AParentChainNeedsAFullPath()
    {
        Assert.Contains("not a full path", AdminOnly.CheckParentChain(@"ProgramData\SGC Labs"), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => AdminOnly.CheckParentChain(string.Empty));
    }

    [Fact]
    public void AProfileTreeOrBadPathIsRefusedWithAReason()
    {
        using TestFolder folder = new();
        _ = folder.MakeFile("a.txt");
        Assert.NotNull(AdminOnly.CheckTree(folder.Path));
        Assert.Contains("not a full path", AdminOnly.CheckTree("relative"), StringComparison.Ordinal);
        Assert.Contains("cannot be checked", AdminOnly.CheckTree(folder.Combine("missing")), StringComparison.Ordinal);
        Assert.Contains("not on a local drive", AdminOnly.CheckTree(@"\\server\share\folder"), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => AdminOnly.CheckTree(string.Empty));
    }

    [Fact]
    public void ATreeTooBigToLookAtInFullIsRefusedNotSkipped()
    {
        // Windows' own folder is administrator-only throughout and has far more than the most entries one check will read.
        string? reason = AdminOnly.CheckTree(Environment.SystemDirectory);
        Assert.NotNull(reason);
    }

    [Fact]
    public void TheInstallCheckLooksAtTheProgramAndEverythingBesideIt()
    {
        using TestFolder folder = new();
        string exe = folder.MakeFile("PuddleJumper.Elevated.exe");
        Assert.NotNull(AdminOnly.CheckInstall(exe));
        Assert.Throws<ArgumentException>(() => AdminOnly.CheckInstall(string.Empty));
    }

    // A real elevated token makes new items owned by Administrators; a container's makes them the signed-in account's, so the owner is set explicitly.
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    private static void MakeFolder(string path)
    {
        Directory.CreateDirectory(path);
        DirectoryInfo info = new(path);
        DirectorySecurity security = info.GetAccessControl(AccessControlSections.Owner);
        security.SetOwner(Administrators);
        info.SetAccessControl(security);
    }

    private static void MakeFile(string path)
    {
        File.WriteAllText(path, "x");
        FileInfo info = new(path);
        FileSecurity security = info.GetAccessControl(AccessControlSections.Owner);
        security.SetOwner(Administrators);
        info.SetAccessControl(security);
    }

    [ElevatedFact]
    public void AdminOnlyInstallPassesUntilOneFileIsLoosened()
    {
        using TestFolder folder = new();
        string install = folder.Combine("install");
        AdminOnly.CreateFolder(install);
        MakeFile(Path.Combine(install, "a.dll"));
        MakeFolder(Path.Combine(install, "sub"));
        MakeFile(Path.Combine(install, "sub", "b.dll"));
        string? clean = AdminOnly.CheckTree(install);
        Assert.True(clean is null, clean);
        FileInfo loose = new(Path.Combine(install, "sub", "b.dll"));
        FileSecurity security = loose.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify, AccessControlType.Allow));
        loose.SetAccessControl(security);
        Assert.NotNull(AdminOnly.CheckTree(install));   // a file moved in keeps the permissions it had, so each one is looked at
    }

    [ElevatedFact]
    public void AnInstallWithALinkOrTooDeepIsRefused()
    {
        using TestFolder folder = new();
        string install = folder.Combine("install");
        AdminOnly.CreateFolder(install);
        Host.MakeJunction(Path.Combine(install, "link"), Environment.SystemDirectory);
        string? linked = AdminOnly.CheckTree(install);
        Assert.True(linked is not null && linked.Contains("is a link", StringComparison.Ordinal), linked);
        Directory.Delete(Path.Combine(install, "link"));
        string deep = install;
        for (int i = 0; i < AdminOnly.TreeMostDepth + 2; i++)
        {
            deep = Path.Combine(deep, "d");
            MakeFolder(deep);
        }
        string? tooDeep = AdminOnly.CheckTree(install);
        Assert.True(tooDeep is not null && tooDeep.Contains("folders deep", StringComparison.Ordinal), tooDeep);
    }

    // ---- programs the helper starts do not get its backup and restore rights

    private static string StateOf(string privilege, bool withoutPrivileges)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "whoami.exe")) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (string a in new[] { "/priv", "/fo", "csv", "/nh" }) { start.ArgumentList.Add(a); }
        using Process process = (withoutPrivileges ? ScExe.StartWithoutPrivileges(start) : Process.Start(start))!;
        string text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        string line = text.Split('\n').First(l => l.Contains(privilege, StringComparison.Ordinal));
        return line.Split(',').Last().Trim().Trim('"');
    }

    [ElevatedFact]
    public void ChildLosesBackupRestoreAndOwnershipRightsNotHelper()
    {
        SafeFs.EnablePrivileges();
        // whoami names the state in the PC's language ("Enabled", "Aktiviert"), so the states are compared with each other; the English words are
        // checked too where Windows speaks English
        bool english = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
        foreach (string privilege in new[] { "SeBackupPrivilege", "SeRestorePrivilege", "SeTakeOwnershipPrivilege" })
        {
            string on = StateOf(privilege, withoutPrivileges: false);   // a plain start would hand them on: this is what the scope prevents
            string off = StateOf(privilege, withoutPrivileges: true);
            Assert.NotEqual(on, off);
            Assert.Equal(on, StateOf(privilege, withoutPrivileges: false));   // and the helper has them again straight after
            if (english)
            {
                Assert.Equal("Enabled", on);
                Assert.Equal("Disabled", off);
            }
        }
    }

    [Fact]
    public void ThePrivilegeScopeCanBeDisposedTwice()
    {
        IDisposable scope = SafeFs.WithoutPrivileges();
        scope.Dispose();
        scope.Dispose();
    }

    // ---- the service is marked for deletion (sc.exe 1072)

    [Fact]
    public async Task MarkedForDeletionCountsAsDeletedOtherErrorsThrow()
    {
        FakePc pc = new() { ServiceState = "STOPPED", DeleteExitCode = SnowflakeService.MarkedForDeletion };
        SnowflakeService service = new(pc, (_, _) => Task.CompletedTask);
        await service.DeleteAsync(Service, CancellationToken.None);   // does not throw: it goes when the program holding it lets go
        pc.DeleteExitCode = 5;
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(Service, CancellationToken.None));
    }

    // ---- a removal after a setup or a removal was cut short

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static async Task<FakePc> WithProxyAsync()
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1);
        ElevatedResult r = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName,
            Args(("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        pc.Log.Clear();
        return pc;
    }

    private static Task<ElevatedResult> RemoveAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, records: pc), new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task AnEmptyUnmarkedFolderIsRemoved()
    {
        FakePc pc = await WithProxyAsync();
        pc.Folder!.Clear();   // a setup cut short before its marker
        pc.ServiceRecord = RegistryServiceRecords.RecordValue;
        ElevatedResult r = await RemoveAsync(pc);
        Assert.True(r.Done);
        Assert.Null(pc.FolderRoot);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task AnUnmarkedFolderWithSetupFilesIsLeftAlone()
    {
        FakePc pc = await WithProxyAsync();
        _ = pc.Folder!.Remove(SnowflakeLayout.MarkerName);   // what is left could be Chappa'ai's as well as ours
        ElevatedResult r = await RemoveAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.NotNull(pc.FolderRoot);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task AnotherProxysMarkerKeepsTheFolder()
    {
        FakePc pc = await WithProxyAsync();
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\napp=PuddleJumper\r\n");
        ElevatedResult r = await RemoveAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.NotNull(pc.FolderRoot);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AnUnsafeFolderGivesTheStandardReasonNotTheHelpers()
    {
        FakePc pc = await WithProxyAsync();
        pc.FolderUnsafe = "the folder can be changed by Users";
        ElevatedResult r = await RemoveAsync(pc);
        Assert.Equal(ElevatedWhy.FolderNotSafe, r.Why);
        Assert.DoesNotContain("Users", r.Reason, StringComparison.Ordinal);   // the helper's own text for it does not reach the person
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.FolderNotSafe), r.Reason);
    }

    // ---- turning the proxy off: a stop that is slow is not left half done

    [Fact]
    public async Task ATurnOffThatStopsTooSlowlyIsUndone()
    {
        FakePc pc = await WithProxyAsync();
        Assert.Equal("RUNNING", pc.ServiceState);
        pc.StopTakesQueries = 130;   // longer than the three tries of a stop, shorter than the wait to put it back
        ElevatedResult r = await ElevatedRunner.RunAsync(
            new SnowflakeSettingsChange(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask),
            new ElevatedRequest(SnowflakeSettingsChange.OperationName, Args(("userSid", FakePc.UserSid), ("enabled", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("RUNNING", pc.ServiceState);   // the stop that was sent and then took too long is not left to finish on its own: the proxy is started again
        Assert.True(SnowflakeConf.TryParse(Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), out SnowflakeSettings? settings, out _));
        Assert.True(settings!.Enabled);
        Assert.Equal("delayed-auto", pc.StartType);
    }

    [Fact]
    public async Task APausedProxyWhoseTurnOffStopsTooSlowlyIsPausedAgain()
    {
        FakePc pc = await WithProxyAsync();
        pc.ServiceState = "PAUSED";
        pc.StopTakesQueries = 130;
        ElevatedResult r = await ElevatedRunner.RunAsync(
            new SnowflakeSettingsChange(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask),
            new ElevatedRequest(SnowflakeSettingsChange.OperationName, Args(("userSid", FakePc.UserSid), ("enabled", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal("PAUSED", pc.ServiceState);   // started again and paused again, as it was: a service cannot be started paused
        Assert.Equal("delayed-auto", pc.StartType);
    }

    [Fact]
    public async Task ATurnOffThatWorksStillEndsStopped()
    {
        FakePc pc = await WithProxyAsync();
        pc.StopTakesQueries = 3;
        ElevatedResult r = await ElevatedRunner.RunAsync(
            new SnowflakeSettingsChange(pc, pc, pc, pc, pc, Root, pc, pc, Service, (_, _) => Task.CompletedTask),
            new ElevatedRequest(SnowflakeSettingsChange.OperationName, Args(("userSid", FakePc.UserSid), ("enabled", false)), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(r.Done);
        Assert.Equal("STOPPED", pc.ServiceState);
    }
}
