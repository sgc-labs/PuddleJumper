// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The folder's permissions and the port picker.</summary>
public sealed class SnowflakeSetupPiecesTests
{
    private const string Sid = "S-1-5-80-1-2-3-4-5";

    [Fact]
    public void TheRootAllowsAdministratorsAndSystemEverythingAndTheServiceAndTheAccountThatSetItUpOnlyReading()
    {
        Assert.Equal("O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1200a9;;;S-1-5-80-1-2-3-4-5)(A;OICI;0x1200a9;;;S-1-5-21-1-2-3-1001)", SnowflakeLayoutRights.RootSddl(Sid, User));
    }

    [Fact]
    public void AFileAlreadyInTheRootGetsTheRootsRightsAndOneWithItsOwnKeepsThem()
    {
        static byte[] Binary(string sddl) => SafeFs.FromSddl(sddl);
        byte[] changed = ProxyFolder.WithFolderRights(Binary("O:BAG:SYD:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;0x1200a9;;;BU)"), SnowflakeLayoutRights.RootFileDacl(Sid, User))!;
        Assert.Equal($"O:BAG:SYD:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;0x1200a9;;;{Sid})(A;ID;0x1200a9;;;{User})", SafeFs.ToSddl(changed));
        Assert.Null(ProxyFolder.WithFolderRights(Binary("O:BAG:SYD:P(A;;FA;;;BA)(A;;FA;;;SY)"), SnowflakeLayoutRights.RootFileDacl(Sid, User)));
    }

    [Fact]
    public void TheDataFolderLetsTheServiceWriteAndTheOwnerOnlyReadPermissions()
    {
        Assert.Equal("O:BAG:SYD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1301bf;;;S-1-5-80-1-2-3-4-5)(A;OIIO;WD;;;S-1-5-80-1-2-3-4-5)(A;OICI;0x1200a9;;;S-1-5-21-1-2-3-1001)(A;OICI;RC;;;OW)", SnowflakeLayoutRights.DataSddl(Sid, User));
    }

    private const string User = "S-1-5-21-1-2-3-1001";

    [Theory]
    [InlineData("BU")]
    [InlineData("S-1-5-32-545")]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-21-1-2-3-1001)(A;;GA;;;WD")]
    public void NoFolderIsOpenedToAGroupOfAccounts(string user)
    {
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.RootSddl(Sid, user));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.RootFileDacl(Sid, user));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.DataSddl(Sid, user));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.DataFileDacl(Sid, user));
    }

    [Fact]
    public void AFileAlreadyInTheDataFolderGetsTheFoldersRightsAndOneWithItsOwnKeepsThem()
    {
        static byte[] Binary(string sddl) => SafeFs.FromSddl(sddl);
        byte[] changed = ProxyFolder.WithFolderRights(Binary("O:LSG:SYD:AI(A;ID;0x1200a9;;;BU)"), SnowflakeLayoutRights.DataFileDacl(Sid, User))!;
        Assert.Equal($"O:LSG:SYD:AI(A;ID;FA;;;BA)(A;ID;FA;;;SY)(A;ID;0x1301bf;;;{Sid})(A;ID;WD;;;{Sid})(A;ID;0x1200a9;;;{User})(A;ID;RC;;;OW)", SafeFs.ToSddl(changed));
        Assert.Null(ProxyFolder.WithFolderRights(Binary("O:LSG:SYD:P(A;;FA;;;BA)(A;;FA;;;SY)"), SnowflakeLayoutRights.DataFileDacl(Sid, User)));
    }

    [Theory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-80-1-2-3-4")]
    [InlineData("S-1-5-80-1-2-3-4-5\n")]
    [InlineData("S-1-5-80-1-2-3-4-5)(A;;GA;;;WD")]
    [InlineData("")]
    public void AnythingButAServiceSidIsRefusedSoNoRuleCanBeSmuggledIn(string sid)
    {
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.RootSddl(sid, User));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.RootFileDacl(sid, User));
        _ = Assert.Throws<ArgumentException>(() => SnowflakeLayoutRights.DataSddl(sid, User));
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
