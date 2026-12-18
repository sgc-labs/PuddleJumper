// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The installer test updates from the release named by <c>previous</c> in <c>docs/audit/lifecycle.json</c>, and finds it installed by its
/// Windows Installer upgrade code. These hold that setting to the installer's own source and to the release's own address.
/// </summary>
public sealed class PreviousReleaseSettingTests
{
    private static JsonElement Previous(out JsonElement owns)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot.Path, "docs", "audit", "lifecycle.json")));
        owns = config.RootElement.GetProperty("owns").Clone();
        return config.RootElement.GetProperty("previous").Clone();
    }

    // the UpgradeCode of the MSI in installer/Package.wxs, which every version keeps
    private static string PackageUpgradeCode()
    {
        string wxs = File.ReadAllText(Path.Combine(RepoRoot.Path, "installer", "Package.wxs"));
        Match m = Regex.Match(wxs, "<Package\\b[^>]*\\bUpgradeCode=\"(\\{[0-9A-Fa-f-]{36}\\})\"", RegexOptions.None, TimeSpan.FromSeconds(1));
        Assert.True(m.Success, "installer/Package.wxs has no Package UpgradeCode");
        return m.Groups[1].Value;
    }

    [Fact]
    public void PreviousUpgradeCodeIsTheInstallersOwn()
    {
        JsonElement previous = Previous(out JsonElement owns);
        string code = previous.GetProperty("upgradeCode").GetString()!;
        Assert.Equal(PackageUpgradeCode(), code, ignoreCase: true);
        Assert.Contains(owns.GetProperty("upgradeCodes").EnumerateArray(), c => string.Equals(c.GetString(), code, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PreviousIsThatVersionsSetupFromThisRepository()
    {
        JsonElement previous = Previous(out _);
        string version = previous.GetProperty("version").GetString()!;
        Assert.Equal("exe", previous.GetProperty("kind").GetString());
        Assert.Equal("sys", previous.GetProperty("session").GetString());
        Assert.Equal($"https://github.com/sgc-labs/PuddleJumper/releases/download/puddle-jumper-v{version}/PuddleJumperSetup-{version}.exe",
            previous.GetProperty("url").GetString());
        Assert.Matches("^[0-9A-F]{64}$", previous.GetProperty("sha256").GetString()!);
    }
}
