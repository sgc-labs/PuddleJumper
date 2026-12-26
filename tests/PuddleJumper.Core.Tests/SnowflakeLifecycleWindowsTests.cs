// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The whole life of a proxy on a real Windows, with the real program: set up (service, event log source, folder, speed limit, start),
/// change its settings while it runs, and remove it. Needs an administrator, so it is skipped otherwise; run it on a throwaway Windows VM
/// (in a container the real program cannot start as a service: services.exe runs in session 1 there and Go's IsWindowsService wants session 0, checked with a probe; so it skips there), never on a PC with a real proxy
/// (it is then skipped, changing nothing, and the run shows "Skipped" with the reason, not a pass). The real proxy program it runs talks to the Tor Project's servers for a short time.
/// </summary>
public sealed class SnowflakeLifecycleWindowsTests
{
    private sealed class Offering(GeoIpFiles files) : IGeoIpSource
    {
        public Task<GeoIpFiles?> FetchAsync(CancellationToken cancel) => Task.FromResult<GeoIpFiles?>(files);
    }

    private static string? RepoProgram()
    {
        for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string candidate = Path.Join(dir, "snowflake", SnowflakeLayout.ExeName);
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

    /// <summary>Why this test cannot run here, or null. It is a skip the runner shows (not a pass that did nothing): see <see cref="LifecycleFactAttribute"/>.</summary>
    private static string? WhyNotHere()
    {
        if (!Host.IsElevated) { return "needs an elevated (administrator) process"; }
        if (RepoProgram() is null) { return "this checkout has no built proxy program (snowflake\\sgc-snowflake.exe: snowflake\\build.ps1 makes it)"; }
        // in a container "sc start" of the real program fails with 1053 though "-console" runs (services.exe is in session 1 in a container and Go's IsWindowsService wants session 0, checked with a probe); run this on a Windows VM or PC
        if (InContainer()) { return "a Windows container cannot start the real proxy as a service (it runs services in session 1): run this on a throwaway Windows VM"; }
        try
        {
            // a real proxy lives here: never touch this PC (the app's own check finds its service names; any service whose command line has "snowflake" in it counts too)
            if (new WindowsPcInventory().SnowflakeServices().Count > 0 || SnowflakeLikeServices().Count > 0) { return "a proxy service is set up on this PC, and this test never touches a real proxy: run it on a throwaway Windows VM"; }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            return "the PC's services could not be listed, so it cannot be checked that no real proxy is here";
        }
        return null;
    }

    /// <summary>
    /// The services whose command line has "snowflake" in it, running or stopped: a proxy under any name, including one an older build or another tool
    /// made (a test VM may have one). Broader than the app's own check on purpose: a test that sets up a real proxy must never run beside another.
    /// </summary>
    internal static IReadOnlyList<string> SnowflakeLikeServices()
    {
        List<string> found = [];
        using Microsoft.Win32.RegistryKey? root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        if (root is null) { return found; }
        foreach (string name in root.GetSubKeyNames())
        {
            using Microsoft.Win32.RegistryKey? key = root.OpenSubKey(name);
            string image = key?.GetValue("ImagePath", string.Empty, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) switch
            {
                string one => one,
                string[] many => string.Join(' ', many),
                _ => string.Empty,
            };
            if (image.Contains("snowflake", StringComparison.OrdinalIgnoreCase)) { found.Add(name); }
        }
        return found;
    }

    /// <summary>A fact that is skipped, with the reason shown in the test run, wherever <see cref="WhyNotHere"/> says it cannot run.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    private sealed class LifecycleFactAttribute : FactAttribute
    {
        public LifecycleFactAttribute() => Skip = WhyNotHere();
    }

    [LifecycleFact]
    public async Task AProxyIsSetUpChangedAndRemovedWithTheRealProgram()
    {
        string program = RepoProgram() ?? throw new InvalidOperationException("the proxy program is gone since the test was found");
        WindowsPcInventory pc = new();

        string admin = Path.Join(MachineFolders.Get(MachineFolder.ProgramData), "SGC Labs Test-" + Guid.NewGuid().ToString("N")[..8]);   // under the real ProgramData, as the real folder is: its whole chain must be admin-only; with a space, as ProgramData\SGC Labs has, so the service is made, read back and started from a path with a space
        AdminOnly.CreateFolder(admin);
        string appFolder = Path.Join(admin, "app");
        AdminOnly.CreateFolder(appFolder);
        string installed = SnowflakeOperations.InstalledExePath(appFolder);
        AdminOnly.CreateFolder(Path.GetDirectoryName(installed)!);
        SafeFs.EnablePrivileges();
        using (SafeNode folder = SafeFs.OpenRoot(Path.GetDirectoryName(installed)!, directory: true))
        using (SafeNode file = SafeFs.CreateChild(folder, SnowflakeLayout.ExeName, directory: false, SafeFs.FromSddl("O:BAG:SY")))
        {
            SafeFs.ReplaceAll(file, File.ReadAllBytes(program));
        }

        // country lists beside the program, as an app that carries an approved pair has them (made up here: the real host reads them as it reads tor's)
        GeoIpFiles lists = GeoIpTestLists.Pair(new DateTime(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc));
        (string installedFour, string installedSix) = SnowflakeOperations.InstalledGeoIpPaths(appFolder);
        using (SafeNode folder = SafeFs.OpenRoot(Path.GetDirectoryName(installed)!, directory: true))
        {
            foreach ((string name, byte[] bytes) in new[] { (GeoIpLists.V4Name, lists.V4), (GeoIpLists.V6Name, lists.V6) })
            {
                using SafeNode file = SafeFs.CreateChild(folder, name, directory: false, SafeFs.FromSddl("O:BAG:SY"));
                SafeFs.ReplaceAll(file, bytes);
            }
        }
        GeoIpPin pin = new(SnowflakeLayout.Sha256(lists.V4), SnowflakeLayout.Sha256(lists.V6));

        string service = "ChappaaiTest" + Guid.NewGuid().ToString("N")[..6];
        string root = Path.Join(admin, "proxy");
        WindowsServiceManager sc = new();
        RegistryEventSources events = new();
        ProxyFolder files = new();
        string statusKey = SnowflakeProxy.StatusKeyIn(root);   // this proxy's own key: the page answers nothing without it
        WindowsProxyRuntime runtime = new(sc, statusKeyPath: statusKey);
        WindowsSpeedLimits limits = new();
        SnowflakeService control = new(sc);
        List<string> said = [];
        try
        {
            SnowflakeSetup setup = new(sc, events, files, runtime, new InstalledExeSource(installed), SnowflakeOperations.PinnedExeSha256, root, service, inventory: pc, limits: limits,
                geoIp: new PinnedGeoIpSource(new AdminOnlyFileReader(), installedFour, installedSix, pin));
            ElevatedResult made = await RunAsync(setup, said, ("userSid", "S-1-5-21-1-2-3-1001"), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false), ("rateMbit", 5), ("torWarningAccepted", true));
            Assert.True(made.Done, made.Reason + " | " + string.Join("; ", said));
            Assert.Equal("RUNNING", await control.StateAsync(service, CancellationToken.None));
            Assert.Contains(" ", root, StringComparison.Ordinal);
            ServiceConfig? config = sc.Config(service);
            Assert.Equal(SnowflakeLayout.ImagePath(root), config?.ImagePath);   // Windows gives the command line back whole, the path with its space in quotes
            Assert.Equal("delayed-auto", config?.StartType);
            Assert.Equal(new System.Security.Principal.NTAccount(@"NT SERVICE\" + service).Translate(typeof(System.Security.Principal.SecurityIdentifier)).Value, ServiceIdentity.Sid(service));   // the identity the folder was given is the one Windows has for the service
            Assert.Equal(EventSourceKind.Own, events.KindOf(service));
            Assert.Null(AdminOnly.Check(root));
            Assert.NotNull(SnowflakeProxy.ReadStatusKey(statusKey));   // the key the wait above needed is where this proxy keeps it
            Assert.Null(limits.Find(SnowflakeProxy.SpeedLimitName(service)));   // the program holds its limit itself
            Assert.Equal(lists.V4, File.ReadAllBytes(Path.Join(root, GeoIpLists.V4Name)));
            Assert.Equal(lists.V6, File.ReadAllBytes(Path.Join(root, GeoIpLists.V6Name)));
            Assert.Null(AdminOnly.Check(Path.Join(root, GeoIpLists.V4Name)));
            Assert.True(SnowflakeConf.TryParse(File.ReadAllText(Path.Join(root, SnowflakeLayout.ConfName)), out SnowflakeSettings? written, out _) && written!.GeoIP && written.GeoIPv6);
            Assert.Equal(5, written.RateMbit);

            SnowflakeSettingsChange settings = new(sc, files, new ProxyConfFile(), new ProxyStatusReader(statusKey), runtime, root, new RegistryServiceRecords(), new ProxyStopFile(), service, limits: limits);
            ElevatedResult changed = await RunAsync(settings, said, ("userSid", "S-1-5-21-1-2-3-1001"), ("capacity", 4), ("rateMbit", 2));
            Assert.True(changed.Done, changed.Reason + " | " + string.Join("; ", said));
            Assert.Equal("RUNNING", await control.StateAsync(service, CancellationToken.None));
            Assert.Null(limits.Find(SnowflakeProxy.SpeedLimitName(service)));
            string conf = File.ReadAllText(Path.Join(root, SnowflakeLayout.ConfName));
            Assert.True(SnowflakeConf.TryParse(conf, out SnowflakeSettings? after, out _));
            Assert.Equal((4, 2), (after!.Capacity, after.RateMbit));
            Assert.Equal(lists.V4, File.ReadAllBytes(Path.Join(root, GeoIpLists.V4Name)));   // a change of settings leaves the lists alone

            // a newer pair is put in and the proxy, which reads its lists only when it starts, is started again
            GeoIpFiles newer = GeoIpTestLists.Pair(new DateTime(2026, 12, 1, 4, 0, 0, DateTimeKind.Utc), country: "NZ");
            int before = await control.ProcessIdAsync(service, CancellationToken.None);
            SnowflakeGeoIpUpdate update = new(sc, files, new ProxyConfFile(), new ProxyLists(), new Offering(newer), runtime, root, new RegistryServiceRecords(), service);
            ElevatedResult updated = await RunAsync(update, said, ("userSid", "S-1-5-21-1-2-3-1001"));
            Assert.True(updated.Done, updated.Reason + " | " + string.Join("; ", said));
            Assert.Equal("RUNNING", await control.StateAsync(service, CancellationToken.None));
            Assert.NotEqual(before, await control.ProcessIdAsync(service, CancellationToken.None));
            Assert.Equal(newer.V4, File.ReadAllBytes(Path.Join(root, GeoIpLists.V4Name)));
            Assert.Equal(newer.V6, File.ReadAllBytes(Path.Join(root, GeoIpLists.V6Name)));

            RegistryServiceRecords records = new();   // the record on a real service's key
            records.Write(service);
            Assert.True(records.ProvesPuddleJumper(service) && !records.NamesAnother(service));
            using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service, writable: true)!)
            {
                key.SetValue(RegistryServiceRecords.RecordName, "Chappaai");
                Assert.True(records.NamesAnother(service) && !records.ProvesPuddleJumper(service));
                key.DeleteValue(RegistryServiceRecords.RecordName);
                Assert.False(records.NamesAnother(service) || records.ProvesPuddleJumper(service));
            }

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
