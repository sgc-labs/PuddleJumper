// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The operations Puddle Jumper's elevated helper may do, on the real PC: the whole allowlist, and nothing else.</summary>
public static class SnowflakeOperations
{
    /// <summary>The SHA-256 of the one sgc-snowflake.exe this version may install. Change it with the program, in one commit: snowflake\build.ps1 -Update writes the same value to snowflake\SHA256SUMS, and a test keeps the two equal.</summary>
    public const string PinnedExeSha256 = "18817669ddd5693a8eb47f319ce0ef48662b3c96657e3562cb00d523e6e149c3";

    /// <summary>
    /// The SHA-256 of the one pair of country lists (geoip and geoip6) this version may install from the files that come with the app,
    /// read from the manifest <c>assets\geoip\SHA256SUMS</c> that is embedded in this assembly when the build had one (docs/geoip-lists.md),
    /// or null when this version carries none. With no pin the files beside the app are never used, so nothing unapproved can be
    /// installed, and the app says country counts are off without calling it an error. The manifest, the two lists and
    /// THIRD-PARTY-NOTICES.md's entry for them go in one commit (<c>GeoIpShippingTests</c> fails otherwise).
    /// </summary>
    public static GeoIpPin? BundledGeoIpPin => GeoIpManifest.Bundled;

    /// <summary>Where the program is installed, beside the app: <c>snowflake\sgc-snowflake.exe</c>.</summary>
    public static string InstalledExePath(string appFolder) => Path.Combine(appFolder, "snowflake", SnowflakeLayout.ExeName);

    /// <summary>Where the country lists that come with the app are, beside the program: <c>snowflake\geoip</c> and <c>snowflake\geoip6</c>.</summary>
    public static (string V4, string V6) InstalledGeoIpPaths(string appFolder) =>
        (Path.Combine(appFolder, "snowflake", GeoIpLists.V4Name), Path.Combine(appFolder, "snowflake", GeoIpLists.V6Name));

    /// <summary>The country lists a new proxy gets, and a proxy is updated with: a tor relay's on this PC when there is one, otherwise the pair that came with the app. This is the one place a real source is added (for example a signed download).</summary>
    /// <param name="appFolder">The folder the helper runs from.</param>
    /// <param name="inventory">The tor services on this PC.</param>
    public static IGeoIpSource GeoIpSource(string appFolder, IPcInventory inventory)
    {
        AdminOnlyFileReader reader = new();
        (string four, string six) = InstalledGeoIpPaths(appFolder);
        return new FirstGeoIpSource(new RelayGeoIpSource(inventory, reader), new PinnedGeoIpSource(reader, four, six, BundledGeoIpPin));
    }

    /// <summary>
    /// What the helper does when Windows Installer removes the app (issue sgc-labs/Chappaai#222): the same removal as the Remove button's (<see cref="SnowflakeRemove"/>, built by
    /// the same <see cref="MakeRemove"/> as the allowlist's, so its seams are the real ones), with its waits bounded so the removal of the app is never held
    /// up for long, and with one check more: nobody is asked here, so only a proxy whose marker proves Puddle Jumper set it up is removed (issue sgc-labs/Chappaai#229). The support log is written only when the person has not turned logs off (<see cref="SnowflakeLogChoice.KeepingSafely"/>).
    /// </summary>
    public static ElevatedUninstallJob UninstallRemoval { get; } = new(
        delay => MakeRemove(new WindowsServiceManager(), new RegistryEventSources(), new ProxyFolder(delay), new WindowsSpeedLimits(), new WindowsHomeNetworkBlocks(), delay, onlyPuddleJumpers: true),
        () => SnowflakeLogChoice.KeepingSafely(SnowflakeProxy.ConfPath),
        appEnder: new InstalledAppEnder(new WindowsProcessTable()),
        startEntry: StartEntryName);

    /// <summary>The name of Puddle Jumper's value in the person's Run key (start when they sign in to Windows): the app writes it, a removal by the installer takes it away (sgc-labs/Chappaai#310).</summary>
    public const string StartEntryName = "PuddleJumper";

    /// <summary>The removal of a proxy, on the real PC's seams (the allowlist's and the installer's removal are made here, so they differ only in what is passed).</summary>
    private static SnowflakeRemove MakeRemove(WindowsServiceManager sc, RegistryEventSources events, ProxyFolder files, WindowsSpeedLimits limits, WindowsHomeNetworkBlocks blocks, Func<TimeSpan, CancellationToken, Task>? delay = null, bool onlyPuddleJumpers = false) =>
        new(sc, events, files, SnowflakeProxy.RootPath, delay: delay, limits: limits, onlyPuddleJumpers: onlyPuddleJumpers, blocks: blocks);

    /// <summary>The allowlist, keyed by operation name.</summary>
    /// <param name="appFolder">The folder the helper runs from (its own, already checked admin-only).</param>
    public static IReadOnlyDictionary<string, IElevatedOperation> Allowlist(string appFolder)
    {
        WindowsServiceManager sc = new();
        RegistryEventSources events = new();
        ProxyFolder files = new();
        string root = SnowflakeProxy.RootPath;
        WindowsSpeedLimits limits = new();
        WindowsHomeNetworkBlocks blocks = new();
        WindowsPcInventory inventory = new();
        IGeoIpSource geoIp = GeoIpSource(appFolder, inventory);
        IElevatedOperation[] operations =
        [
            new SnowflakeSetup(sc, events, files, new WindowsProxyRuntime(sc), new InstalledExeSource(InstalledExePath(appFolder)), PinnedExeSha256, root, inventory: inventory, limits: limits, geoIp: geoIp, blocks: blocks),
            MakeRemove(sc, events, files, limits, blocks),
            new SnowflakeSettingsChange(sc, files, new ProxyConfFile(), new ProxyStatusReader(), new WindowsProxyRuntime(sc), root, limits: limits, logs: new KeptLogFiles(appFolder)),
            new SnowflakeGeoIpUpdate(sc, files, new ProxyConfFile(), new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root),
            new SnowflakeUpdate(sc, files, new ProxyConfFile(), new ProxyProgramFiles(), new InstalledExeSource(InstalledExePath(appFolder)), PinnedExeSha256, new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root, blocks: blocks),
        ];
        return operations.ToDictionary(o => o.Name, StringComparer.Ordinal);
    }
}
