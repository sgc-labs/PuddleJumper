// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The folder's permissions and the port picker.</summary>
public sealed class SnowflakeSetupPiecesTests
{
    private const string Sid = "S-1-5-80-1-2-3-4-5";

    [Fact]
    public void TheRootAllowsAdministratorsAndSystemEverythingAndTheServiceAndPeopleOnlyReading()
    {
        Assert.Equal("O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1200a9;;;S-1-5-80-1-2-3-4-5)(A;OICI;0x1200a9;;;BU)", SnowflakeLayoutRights.RootSddl(Sid));
    }

    [Fact]
    public void TheDataFolderLetsTheServiceWriteAndTheOwnerOnlyReadPermissions()
    {
        Assert.Equal("O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1301bf;;;S-1-5-80-1-2-3-4-5)(A;OIIO;WD;;;S-1-5-80-1-2-3-4-5)(A;OICI;0x1200a9;;;BU)(A;OICI;RC;;;OW)", SnowflakeLayoutRights.DataSddl(Sid));
    }

    [Theory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-80-1-2-3-4")]
    [InlineData("S-1-5-80-1-2-3-4-5\n")]
    [InlineData("S-1-5-80-1-2-3-4-5)(A;;GA;;;WD")]
    [InlineData("")]
    public void AnythingButAServiceSidIsRefusedSoNoRuleCanBeSmuggledIn(string sid)
    {
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.RootSddl(sid));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.DataSddl(sid));
    }

    [Fact]
    public void ARandomPortIsPickedWhenItIsFree()
    {
        Assert.Equal(10007, SnowflakePorts.Pick([], [], n => 7));
    }

    [Fact]
    public void ATakenOrReservedOrTorPortIsSkipped()
    {
        Queue<int> tries = new([0, 1, 2, 3]);
        Assert.Equal(10003, SnowflakePorts.Pick([10000], [(10001, 10002)], _ => tries.Dequeue()));
    }

    [Fact]
    public void TorsUsualPortsAreNeverPicked()
    {
        foreach (int tor in SnowflakePorts.TorPorts) { Assert.InRange(tor, 0, 9999); }   // outside the range anyway; and listed, in case the range moves
        Assert.Contains(9001, SnowflakePorts.TorPorts);
    }

    [Fact]
    public void ACrowdedRangeStillFindsTheLastFreePort()
    {
        int[] taken = [.. Enumerable.Range(SnowflakePorts.Lowest, SnowflakePorts.Highest - SnowflakePorts.Lowest + 1).Where(p => p != 39999)];
        Assert.Equal(39999, SnowflakePorts.Pick(taken, [], n => n / 2));
    }

    [Fact]
    public void ARangeWithNothingFreeIsAPlainFailure()
    {
        _ = Assert.Throws<InvalidOperationException>(() => SnowflakePorts.Pick([], [(0, 65535)], n => 1));
    }

    [Fact]
    public void ThePickIsAlwaysInTheRangeWithTheDefaultRandom()
    {
        for (int i = 0; i < 200; i++) { Assert.InRange(SnowflakePorts.Pick([], []), SnowflakePorts.Lowest, SnowflakePorts.Highest); }
    }
}
