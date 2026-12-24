// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The operations Puddle Jumper's elevated helper may do, on the real PC: the whole allowlist, and nothing else.</summary>
public static class SnowflakeOperations
{
    /// <summary>SHA-256 of the one sgc-snowflake.exe this version may install. Change it together with the program; a test checks it matches snowflake\SHA256SUMS.</summary>
    public const string PinnedExeSha256 = "d118a64777049f7a9f67a662f47ed78187bb474ffbc7acdd96fa8039aa6fa74a";

    /// <summary>
    /// SHA-256 of earlier programs that read the <c>PauseOnMetered</c> line. When the pin changes and the old program reads that line,
    /// add the old pin here in the same commit, or a settings change would silently turn the pause off.
    /// </summary>
    public static IReadOnlyList<string> EarlierMeteredExeSha256 { get; } =
    [
        "7cbab3f3459134db29cce2d581b170c848d8bbf9ed337d6554758819e3ce257d",
        "e7919e6254ed14c7f7d86ffc0437414d4bc937bb8247726195705b6fa6bdef3a",
        "a424f49abfd074d4193823a65ac0deb06bb0f756e6db381f8053e318ce5ac0ab",
        "913d6a807fd1679afda28688751bd207307ff4558040265a11b45e4f115c9b23",
        "d9d6c89c014d492bd3d3ca00e1b5595d2d84bbee5e903b81ed0da6d225993c73",
        "8d978aa3d3bf7fbf7fe75f9eaeac7c0c29c63f992681f969e3d29ed74d10d103",
        "8b517c92887f58bb80310baa2e654b7976f7c763e0faee4bebc771ac3def2023",
        "1d962ee7fc1883cf421d50402866a3aab74f510b34385c4310d1b03f9e9ebaa7",
        "ce7ce12ac1c2d3f0bae89f53dc3094bf351a12bd42e6baa8eb4e2486401cf272",
        "84990f9999a3eeb52af0fba75268819759acbb45385c6df9f45e19ec743eb8b0",
    ];

    /// <summary>
    /// SHA-256 of every sgc-snowflake.exe an earlier build shipped. Only these are called older ("a newer version is ready");
    /// any other file that is not <see cref="PinnedExeSha256"/> is reported as a different version. Add the old pin here when the pin changes.
    /// </summary>
    public static IReadOnlyList<string> EarlierExeSha256 { get; } =
    [
        "080963cd0c24e532fd0e7a7ebc687548ee22c306b32742d1a5a5cfe0ad433bf7",
        "0f5b84850a4955a9da062d675fe32dcb8f2993d666f9bc9ba2ad0a368744b7d6",
        "18817669ddd5693a8eb47f319ce0ef48662b3c96657e3562cb00d523e6e149c3",
        "3a3be2b6a49bc3e716f881991fa60831b84a7683fa752002b246c051648e9b10",
        "3c9bf72d907efdafc390474a7568b8e636042e92a88c9b44601b75926b9608b1",
        "467e55d5d29b666b63e2937841fc1f28933461276da567358fda4398b930f87f",
        "694b474d7b2150079c68f6e75e4e36f291a1b67287216d7af7cc100109cc9daf",
        "7c491aaa82aa19a15074ea84f3450413e0eb511079e28cbc17b8463080e57883",
        "84285367cb3cdce2720c9e81d06536952fd0d7a7325857d19df892708acbd406",
        "8a76533ec728f2fbbdae5fb987f0846c15f8c5d3dc2196454ef6681fe6e04240",
        "8acacb9ed133bca9fbf2f3f4e3c3549051d65a0efa2ce6c33cea0fdfc7471976",
        "c9bc502d63bfc4934c02209842f1b0c4de7bed62b929c36725e18651dd4ff40c",
        "d54fad0e70e657ffc9474a9b0636ed12e4d9f51be6ef2e2422c5c49c73d1b074",
        "d940a6734f9504d8505122f37ec4844512282761771b431b17f81b946f72956f",
        "d9a96b5b81f13016163331a127fe904fd4300fe02867767232e3de275f57e035",
        "e78c7ee5be32e6c550212c64641f6f9275a7aff255e3291ed451bf54e39ba6ab",
        "e8b4944e4fc47d5179cb9c04d8ae251fbfe5c362c63b631c0fe3fb0767742c1c",
        "fae124a776d411ac7d899cafa4c21b968218db94fbbd66620fc3441738e16ef4",
        "91695a2b59131b90f125fa870c0c99dc4b5f6ffe2dcc65b0362ee56149251791",
        "d36535cc72205ea70fa25d396ede937444591dbf6668652745fbbbe2edf13fb9",
        "7cbab3f3459134db29cce2d581b170c848d8bbf9ed337d6554758819e3ce257d",
        "e7919e6254ed14c7f7d86ffc0437414d4bc937bb8247726195705b6fa6bdef3a",
        "a424f49abfd074d4193823a65ac0deb06bb0f756e6db381f8053e318ce5ac0ab",
        "913d6a807fd1679afda28688751bd207307ff4558040265a11b45e4f115c9b23",
        "d9d6c89c014d492bd3d3ca00e1b5595d2d84bbee5e903b81ed0da6d225993c73",
        "8d978aa3d3bf7fbf7fe75f9eaeac7c0c29c63f992681f969e3d29ed74d10d103",
        "8b517c92887f58bb80310baa2e654b7976f7c763e0faee4bebc771ac3def2023",
        "1d962ee7fc1883cf421d50402866a3aab74f510b34385c4310d1b03f9e9ebaa7",
        "ce7ce12ac1c2d3f0bae89f53dc3094bf351a12bd42e6baa8eb4e2486401cf272",
        "84990f9999a3eeb52af0fba75268819759acbb45385c6df9f45e19ec743eb8b0",
    ];

    /// <summary>
    /// SHA-256 pin for the bundled country lists (geoip and geoip6), read from the embedded manifest <c>assets\geoip\SHA256SUMS</c>, or null if none.
    /// With no pin the bundled files are never used and the app says country counts are off.
    /// Change the manifest, the lists and THIRD-PARTY-NOTICES.md together; <c>GeoIpShippingTests</c> checks it.
    /// </summary>
    public static GeoIpPin? BundledGeoIpPin => GeoIpManifest.Bundled;

    /// <summary>Where the program is installed, beside the app: <c>snowflake\sgc-snowflake.exe</c>.</summary>
    public static string InstalledExePath(string appFolder) => Path.Combine(appFolder, "snowflake", SnowflakeLayout.ExeName);

    /// <summary>Where the country lists that come with the app are, beside the program: <c>snowflake\geoip</c> and <c>snowflake\geoip6</c>.</summary>
    public static (string V4, string V6) InstalledGeoIpPaths(string appFolder) =>
        (Path.Combine(appFolder, "snowflake", GeoIpLists.V4Name), Path.Combine(appFolder, "snowflake", GeoIpLists.V6Name));

    /// <summary>The country lists for new and updated proxies: a tor relay's on this PC if present, else the bundled pair.</summary>
    public static IGeoIpSource GeoIpSource(string appFolder, IPcInventory inventory)
    {
        AdminOnlyFileReader reader = new();
        (string four, string six) = InstalledGeoIpPaths(appFolder);
        return new FirstGeoIpSource(new RelayGeoIpSource(inventory, reader), new PinnedGeoIpSource(reader, four, six, BundledGeoIpPin));
    }

    /// <summary>The country lists the app ships, from the helper's own folder, and no others.</summary>
    internal static IGeoIpSource ShippedGeoIpSource(string appFolder)
    {
        (string four, string six) = InstalledGeoIpPaths(appFolder);
        return new PinnedGeoIpSource(new AdminOnlyFileReader(), four, six, BundledGeoIpPin);
    }

    /// <summary>
    /// Putting sharing right (<see cref="SnowflakeInstall"/>) on the real PC's seams: for the setup program (<paramref name="byTheInstaller"/>),
    /// and for the app's Start sharing behind Windows' prompt. Neither looks for a Tor relay's country lists: the lists are the ones the app
    /// ships, in the helper's own folder. The setup program's run, which nobody approves, also opens no torrc and no other proxy's settings
    /// (<see cref="RegistryOnlyInventory"/>), and never names a reader for sharing that is already there.
    /// </summary>
    /// <param name="appFolder">The folder the helper runs from (its own, already checked admin-only).</param>
    /// <param name="byTheInstaller">True for the run the setup program starts.</param>
    public static SnowflakeInstall PutSharingRight(string appFolder, bool byTheInstaller)
    {
        WindowsServiceManager sc = new();
        RegistryEventSources events = new();
        ProxyFolder files = new();
        string root = SnowflakeProxy.RootPath;
        WindowsSpeedLimits limits = new();
        WindowsHomeNetworkBlocks blocks = new();
        IPcInventory inventory = byTheInstaller ? new RegistryOnlyInventory(new WindowsPcInventory()) : new WindowsPcInventory();
        IGeoIpSource geoIp = ShippedGeoIpSource(appFolder);
        InstalledExeSource program = new(InstalledExePath(appFolder));
        SnowflakeSetup setup = new(sc, events, files, new WindowsProxyRuntime(sc), program, PinnedExeSha256, root, inventory: inventory, limits: limits, geoIp: geoIp, blocks: blocks, records: new RegistryServiceRecords(), numbers: new RegistrySharedNumbersKey());
        SnowflakeUpdate update = new(sc, files, new ProxyConfFile(), new ProxyProgramFiles(), program, PinnedExeSha256, new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root, blocks: blocks, stop: new ProxyStopFile(), limits: limits, numbers: new RegistrySharedNumbersKey());
        return new SnowflakeInstall(setup, update, sc, events, files, new ProxyConfFile(), new ProxyStopFile(), new RegistryServiceRecords(), root, limits: limits, byTheInstaller: byTheInstaller, totals: new ProxyTotalsFiles(), saved: new ProxyKeptFile());
    }

    /// <summary>
    /// What the helper does when Windows Installer has installed or updated the app: sharing is put right and left as it was, or, set up for the first time, left
    /// stopped (<see cref="PutSharingRight"/>, by the installer). Only <c>--ready-for-install</c> reaches it, never the pipe. The support log is written only if logs are
    /// not turned off.
    /// </summary>
    public static ElevatedInstallJob InstallReady { get; } = new(
        folder => PutSharingRight(folder, byTheInstaller: true),
        () => SnowflakeLogChoice.KeepingSafely(SnowflakeProxy.ConfPath));

    /// <summary>
    /// What the helper does when Windows Installer removes the app: sharing is taken away whole (<see cref="SnowflakeRemove"/>),
    /// with bounded waits so uninstall is not held up. This is the one place it is made, and only <c>--remove-for-uninstall</c> reaches it, never the pipe.
    /// Nobody is asked and no account is named, so whose sharing it is is not asked either; only a proxy proved Puddle Jumper's is removed, and a service with no folder is left too.
    /// The support log is written only if logs are not turned off.
    /// </summary>
    public static ElevatedUninstallJob UninstallRemoval { get; } = new(
        delay => new SnowflakeRemove(new WindowsServiceManager(), new RegistryEventSources(), new ProxyFolder(delay), SnowflakeProxy.RootPath, delay: delay, limits: new WindowsSpeedLimits(), blocks: new WindowsHomeNetworkBlocks(), records: new RegistryServiceRecords(), saved: new ProxyKeptFile()),
        () => SnowflakeLogChoice.KeepingSafely(SnowflakeProxy.ConfPath),
        appEnder: new InstalledAppEnder(new WindowsProcessTable()),
        startEntry: StartEntryName,
        personal: new PersonalValues(PersonalKeyPath, StartAtSignInName, CheckForNewVersionsName, VersionSeenName, StartedSharingName, ThemeName, KeepOnTopName));

    /// <summary>Name of Puddle Jumper's value in the user's Run key. The app writes it; the installer's removal deletes it.</summary>
    public const string StartEntryName = "PuddleJumper";

    /// <summary>
    /// The key, under a person's own part of the registry, that keeps what they chose. The app writes the values named below; a removal by the installer takes them away
    /// (sgc-shared's <see cref="PersonalValues"/>), from the accounts signed in at the time. A value added here must be in <see cref="UninstallRemoval"/> too.
    /// </summary>
    public const string PersonalKeyPath = @"Software\SGC Labs\Puddle Jumper";

    /// <summary>The value in <see cref="PersonalKeyPath"/> for the windows' theme: 1 light, 2 dark, absent for Windows' own.</summary>
    public const string ThemeName = "Theme";

    /// <summary>The value in <see cref="PersonalKeyPath"/> that, at 1, keeps the windows in front of other apps' windows.</summary>
    public const string KeepOnTopName = "KeepOnTop";

    /// <summary>The value that keeps whether the person wants Puddle Jumper to open when they sign in: 1 on, 0 off, none until they choose.</summary>
    public const string StartAtSignInName = "StartAtSignIn";

    /// <summary>The value that, at 0, turns the check for new versions off.</summary>
    public const string CheckForNewVersionsName = "CheckForNewVersions";

    /// <summary>The value that keeps the last version of Puddle Jumper the person has seen started, such as 0.9.2, to tell a start after an update from a new install.</summary>
    public const string VersionSeenName = "VersionSeen";

    /// <summary>The value that, at 1, says that this account has started or stopped sharing before, so what sharing means is no longer the first thing said.</summary>
    public const string StartedSharingName = "StartedSharing";

    /// <summary>What the app may ask the helper for, keyed by operation name: putting sharing right (Start sharing), a change of settings, and the country lists. Removal is not on it.</summary>
    /// <param name="appFolder">The folder the helper runs from (its own, already checked admin-only).</param>
    public static IReadOnlyDictionary<string, IElevatedOperation> Allowlist(string appFolder)
    {
        WindowsServiceManager sc = new();
        ProxyFolder files = new();
        string root = SnowflakeProxy.RootPath;
        WindowsSpeedLimits limits = new();
        RegistryServiceRecords records = new();
        IGeoIpSource geoIp = GeoIpSource(appFolder, new WindowsPcInventory());
        IElevatedOperation[] operations =
        [
            PutSharingRight(appFolder, byTheInstaller: false),
            new SnowflakeSettingsChange(sc, files, new ProxyConfFile(), new ProxyStatusReader(), new WindowsProxyRuntime(sc), root, records, new ProxyStopFile(), limits: limits, logs: new KeptLogFiles(appFolder),
                program: new ProxyProgramFiles(), pinnedSha256: PinnedExeSha256),
            new SnowflakeGeoIpUpdate(sc, files, new ProxyConfFile(), new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root, records),
        ];
        return operations.ToDictionary(o => o.Name, StringComparer.Ordinal);
    }
}
