// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The real PC's speed limits (Windows QoS policies). They need an administrator, so they are skipped otherwise; each leaves the PC as it found it.</summary>
public sealed class SpeedLimitsWindowsTests
{
    [Theory]
    [InlineData("Midway")]
    [InlineData("Other-x")]
    [InlineData("Midway-")]
    [InlineData("Midway-a'b")]
    [InlineData("Midway-a b")]
    public void OnlyMidwayNamesAreEverLookedUp(string name) => Assert.Throws<ArgumentException>(() => new WindowsSpeedLimits().Find(name));

    [ElevatedFact]
    public void ALimitIsMadeChangedFoundAndRemoved()
    {
        WindowsSpeedLimits limits = new();
        string name = "Midway-Test" + Guid.NewGuid().ToString("N")[..8];
        const string exe = @"C:\ProgramData\Midway\Test\midway-snowflake.exe";
        Assert.Null(limits.Find(name));
        try
        {
            limits.Create(name, exe, 5_000_000);
            Assert.Equal(new SpeedLimit(exe, 5_000_000), limits.Find(name));
            Assert.Throws<InvalidOperationException>(() => limits.Create(name, exe, 1_000_000));   // never replaces one
            limits.SetRate(name, 8_000_000);
            Assert.Equal(new SpeedLimit(exe, 8_000_000), limits.Find(name));
        }
        finally
        {
            limits.Remove(name);
        }
        Assert.Null(limits.Find(name));
        limits.Remove(name);   // already gone is fine
    }
}
