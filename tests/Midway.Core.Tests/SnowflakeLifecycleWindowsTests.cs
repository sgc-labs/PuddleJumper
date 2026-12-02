// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace Midway.Core.Tests;

/// <summary>
/// The whole life of a proxy on a real Windows, with the real program: set up (service, event log source, folder, speed limit, start),
/// change its settings while it runs, and remove it. Needs an administrator, so it is skipped otherwise; run it on a throwaway Windows VM
/// (in a container the real program does not start as a service (cause not confirmed), so it skips there), never on a PC with a real proxy (it then stops by itself, changing nothing).
/// </summary>
public sealed class SnowflakeLifecycleWindowsTests
{
    private static string? RepoProgram()
    {
        for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string candidate = Path.Combine(dir, "snowflake", SnowflakeLayout.ExeName);
            if (File.Exists(candidate)) { return candidate; }
        }
        return null;
    }

    private static bool InContainer()
    {
        using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control");
        return key?.GetValue("ContainerType") is not null;
    }

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, List<string> said, params (string Key, object Value)[] values) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, Args(values), Guid.NewGuid().ToString("D")), p => { said.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);

    [ElevatedFact]
    public async Task AProxyIsSetUpChangedAndRemovedWithTheRealProgram()
    {
        string? program = RepoProgram();
        if (program is null) { return; }   // a checkout without the program: nothing to run
        WindowsPcInventory pc = new();
        if (pc.SnowflakeServices().Count > 0) { return; }   // a real proxy lives here: never touch this PC
        if (InContainer()) { return; }   // in a container "sc start" of the real program fails with 1053 though "-console" runs (cause not confirmed); run this on a Windows VM or PC

        string admin = Path.Combine(MachineFolders.Get(MachineFolder.ProgramData), "MidwayTest-" + Guid.NewGuid().ToString("N")[..8]);   // under the real ProgramData, as the real folder is: its whole chain must be admin-only
        AdminOnly.CreateFolder(admin);
        string appFolder = Path.Combine(admin, "app");
        AdminOnly.CreateFolder(appFolder);
        string installed = SnowflakeOperations.InstalledExePath(appFolder);
        AdminOnly.CreateFolder(Path.GetDirectoryName(installed)!);
        SafeFs.EnablePrivileges();
        using (SafeNode folder = SafeFs.OpenRoot(Path.GetDirectoryName(installed)!, directory: true))
        using (SafeNode file = SafeFs.CreateChild(folder, SnowflakeLayout.ExeName, directory: false, SafeFs.FromSddl("O:BAG:SY")))
        {
            SafeFs.ReplaceAll(file, File.ReadAllBytes(program));
        }

        string service = "MidwayTest" + Guid.NewGuid().ToString("N")[..6];
        string root = Path.Combine(admin, "proxy");
        ScExe sc = new();
        RegistryEventSources events = new();
        ProxyFolder files = new();
        WindowsProxyRuntime runtime = new(sc);
        WindowsSpeedLimits limits = new();
        SnowflakeService control = new(sc);
        List<string> said = [];
        try
        {
            SnowflakeSetup setup = new(sc, events, files, runtime, new InstalledExeSource(installed), SnowflakeOperations.PinnedExeSha256, root, service, inventory: pc, limits: limits);
            ElevatedResult made = await RunAsync(setup, said, ("userSid", "S-1-5-21-1-2-3-1001"), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), ("rateMbit", 5), ("torWarningAccepted", true));
            Assert.True(made.Done, made.Reason + " | " + string.Join("; ", said));
            Assert.Equal("RUNNING", await control.StateAsync(service, CancellationToken.None));
            Assert.Equal(EventSourceKind.Own, events.KindOf(service));
            Assert.Null(AdminOnly.Check(root));
            Assert.Equal(5_000_000, limits.Find(SnowflakeProxy.SpeedLimitName(service))?.BitsPerSecond);

            SnowflakeSettingsChange settings = new(sc, files, new ProxyConfFile(), new ProxyStatusReader(), runtime, root, service, limits: limits);
            ElevatedResult changed = await RunAsync(settings, said, ("capacity", 4), ("rateMbit", 2));
            Assert.True(changed.Done, changed.Reason + " | " + string.Join("; ", said));
            Assert.Equal("RUNNING", await control.StateAsync(service, CancellationToken.None));
            Assert.Equal(2_000_000, limits.Find(SnowflakeProxy.SpeedLimitName(service))?.BitsPerSecond);

            SnowflakeRemove remove = new(sc, events, files, root, service, limits: limits);
            ElevatedResult gone = await RunAsync(remove, said);
            Assert.True(gone.Done, gone.Reason + " | " + string.Join("; ", said));
        }
        finally
        {
            _ = await RunAsync(new SnowflakeRemove(sc, events, files, root, service, limits: limits), []);   // whatever is left of it
            if (Directory.Exists(admin)) { Directory.Delete(admin, recursive: true); }
        }
        Assert.Null(await control.StateAsync(service, CancellationToken.None));
        Assert.Equal(EventSourceKind.None, events.KindOf(service));
        Assert.False(files.Exists(root));
        Assert.Null(limits.Find(SnowflakeProxy.SpeedLimitName(service)));
    }
}
