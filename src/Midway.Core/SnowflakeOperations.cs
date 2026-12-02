// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace Midway.Core;

/// <summary>The operations Puddle Jumper's elevated helper may do, on the real PC: the whole allowlist, and nothing else.</summary>
public static class SnowflakeOperations
{
    /// <summary>The SHA-256 of the one midway-snowflake.exe this version may install. Change it with the program, in one commit (tools\MidwaySnowflake.ps1 holds the same value until that script goes).</summary>
    public const string PinnedExeSha256 = "21db236e70c1ca754e130815399552a475a3fb38e23174727d5eff274bb11656";

    /// <summary>Where the program is installed, beside the app: <c>snowflake\midway-snowflake.exe</c>.</summary>
    public static string InstalledExePath(string appFolder) => Path.Combine(appFolder, "snowflake", SnowflakeLayout.ExeName);

    /// <summary>The allowlist, keyed by operation name.</summary>
    /// <param name="appFolder">The folder the helper runs from (its own, already checked admin-only).</param>
    public static IReadOnlyDictionary<string, IElevatedOperation> Allowlist(string appFolder)
    {
        ScExe sc = new();
        RegistryEventSources events = new();
        ProxyFolder files = new();
        string root = SnowflakeProxy.RootPath;
        WindowsSpeedLimits limits = new();
        IElevatedOperation[] operations =
        [
            new SnowflakeSetup(sc, events, files, new WindowsProxyRuntime(sc), new InstalledExeSource(InstalledExePath(appFolder)), PinnedExeSha256, root, inventory: new WindowsPcInventory(), limits: limits),
            new SnowflakeRemove(sc, events, files, root, limits: limits),
            new SnowflakeSettingsChange(sc, files, new ProxyConfFile(), new ProxyStatusReader(), new WindowsProxyRuntime(sc), root, limits: limits),
        ];
        return operations.ToDictionary(o => o.Name, StringComparer.Ordinal);
    }
}
