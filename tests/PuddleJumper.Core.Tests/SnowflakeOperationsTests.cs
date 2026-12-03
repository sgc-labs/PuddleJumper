// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>The helper's allowlist, and the one pinned program.</summary>
public sealed class SnowflakeOperationsTests
{
    [Fact]
    public void TheAllowlistIsExactlyTheOperationsWrittenSoFarEachUnderItsOwnName()
    {
        IReadOnlyDictionary<string, IElevatedOperation> all = SnowflakeOperations.Allowlist(@"C:\Program Files\Puddle Jumper");
        Assert.Equal(["snowflake-geoip", "snowflake-remove", "snowflake-settings", "snowflake-setup"], all.Keys.Order(StringComparer.Ordinal));
        Assert.All(all, p => Assert.Equal(p.Key, p.Value.Name));
        Assert.All(all.Keys, name => Assert.Matches("^[a-z0-9-]{1,40}$", name));   // a name the helper's command line accepts
    }

    [Fact]
    public void TheProgramIsLookedForBesideTheAppInASnowflakeFolder()
    {
        Assert.Equal(@"C:\Program Files\Puddle Jumper\snowflake\midway-snowflake.exe", SnowflakeOperations.InstalledExePath(@"C:\Program Files\Puddle Jumper"));
    }

    [Fact]
    public void TheProxysFolderIsUnderProgramDataFromWindowsRecords()
    {
        Assert.EndsWith(@"\Midway\Snowflake", SnowflakeProxy.RootPath, StringComparison.Ordinal);
        Assert.Equal(Path.Combine(SnowflakeProxy.RootPath, "snowflake.conf"), SnowflakeProxy.ConfPath);
        Assert.Equal(MachineFolders.Get(MachineFolder.ProgramData), Path.GetDirectoryName(Path.GetDirectoryName(SnowflakeProxy.RootPath)));
    }

    [Fact]
    public void ThePinnedHashIsTheOneMidwaysScriptsPin()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !File.Exists(Path.Combine(folder, "Midway.sln"))) { folder = Path.GetDirectoryName(folder); }
        Assert.NotNull(folder);
        string script = File.ReadAllText(Path.Combine(folder, "tools", "MidwaySnowflake.ps1"));
        Match m = Regex.Match(script, @"\$script:SnowflakeSha256 = '([0-9a-f]{64})'");
        Assert.True(m.Success);
        Assert.Equal(SnowflakeOperations.PinnedExeSha256, m.Groups[1].Value);
    }
}
