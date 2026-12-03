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
        // the pin the build checks the proxy program against (snowflake\SHA256SUMS, which is this repository's)
        string sums = File.ReadAllText(Path.Combine(RepoRoot.Path, "snowflake", "SHA256SUMS"));
        Match pin = Regex.Match(sums, @"(?m)^([0-9a-f]{64})\s+\*?midway-snowflake\.exe\s*$");
        Assert.True(pin.Success);
        Assert.Equal(SnowflakeOperations.PinnedExeSha256, pin.Groups[1].Value);
        // and the PowerShell setup's (Midway's script: only where it is in the checkout, which it is not once the apps are split)
        string scriptFile = Path.Combine(RepoRoot.Path, "tools", "MidwaySnowflake.ps1");
        if (File.Exists(scriptFile))
        {
            Match m = Regex.Match(File.ReadAllText(scriptFile), @"\$script:SnowflakeSha256 = '([0-9a-f]{64})'");
            Assert.True(m.Success);
            Assert.Equal(SnowflakeOperations.PinnedExeSha256, m.Groups[1].Value);
        }
    }
}
