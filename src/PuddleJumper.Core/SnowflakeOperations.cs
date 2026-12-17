// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The operations Puddle Jumper's elevated helper may do, on the real PC: the whole allowlist, and nothing else.</summary>
public static class SnowflakeOperations
{
    /// <summary>The SHA-256 of the one sgc-snowflake.exe this version may install. Change it with the program, in one commit: snowflake\build.ps1 -Update writes the same value to snowflake\SHA256SUMS, and a test keeps the two equal.</summary>
    public const string PinnedExeSha256 = "913d6a807fd1679afda28688751bd207307ff4558040265a11b45e4f115c9b23";

    /// <summary>
    /// The earlier programs that read the <c>PauseOnMetered</c> line, so a settings change keeps it for them. When the pin
    /// changes and the old pin reads the line, the old pin is added here in the same commit, or a settings change would switch the pause off without a word.
    /// </summary>
    public static IReadOnlyList<string> EarlierMeteredExeSha256 { get; } =
    [
        "7cbab3f3459134db29cce2d581b170c848d8bbf9ed337d6554758819e3ce257d",
        "e7919e6254ed14c7f7d86ffc0437414d4bc937bb8247726195705b6fa6bdef3a",
        "a424f49abfd074d4193823a65ac0deb06bb0f756e6db381f8053e318ce5ac0ab",
    ];

    /// <summary>
    /// The SHA-256 of every sgc-snowflake.exe an earlier build of Puddle Jumper came with (the history of snowflake\SHA256SUMS; the 0.8.0 beta's is
    /// <c>7c491aaa…</c>). Only a program in this list is called older: the app says "a newer version of Snowflake is ready" for it, and for any other one
    /// that is not <see cref="PinnedExeSha256"/> (a newer version's, or a changed file) it says a different version is in use (issue #97). When the pin
    /// changes, the old pin is added here in the same commit.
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
    ];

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
        startEntry: StartEntryName,
        personal: new PersonalValues(PersonalKeyPath, StartAtSignInName, CheckForNewVersionsName));

    /// <summary>The name of Puddle Jumper's value in the person's Run key (start when they sign in to Windows): the app writes it, a removal by the installer takes it away (sgc-labs/Chappaai#310).</summary>
    public const string StartEntryName = "PuddleJumper";

    /// <summary>
    /// The key, under a person's own part of the registry, that keeps what they chose. The app writes the values named below; a removal by the installer takes them away
    /// (sgc-shared's <see cref="PersonalValues"/>), from the accounts signed in at the time. A value added here must be in <see cref="UninstallRemoval"/> too.
    /// </summary>
    public const string PersonalKeyPath = @"Software\SGC Labs\Puddle Jumper";

    /// <summary>The value that keeps whether the person wants Puddle Jumper to open when they sign in: 1 on, 0 off, none until they choose.</summary>
    public const string StartAtSignInName = "StartAtSignIn";

    /// <summary>The value that, at 0, turns the check for new versions off.</summary>
    public const string CheckForNewVersionsName = "CheckForNewVersions";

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
            new SnowflakeSettingsChange(sc, files, new ProxyConfFile(), new ProxyStatusReader(), new WindowsProxyRuntime(sc), root, limits: limits, logs: new KeptLogFiles(appFolder),
                program: new ProxyProgramFiles(), pinnedSha256: PinnedExeSha256),
            new SnowflakeGeoIpUpdate(sc, files, new ProxyConfFile(), new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root),
            new SnowflakeUpdate(sc, files, new ProxyConfFile(), new ProxyProgramFiles(), new InstalledExeSource(InstalledExePath(appFolder)), PinnedExeSha256, new ProxyLists(), geoIp, new WindowsProxyRuntime(sc), root, blocks: blocks),
        ];
        return operations.ToDictionary(o => o.Name, StringComparer.Ordinal);
    }
}
