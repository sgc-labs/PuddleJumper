// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>Telling whether the sharing program in use is the one that comes with the app: by hashing the file, never throwing, and never offering an update the helper would refuse.</summary>
public sealed class SharingProgramUpdateTests
{
    private static readonly byte[] Current = Encoding.ASCII.GetBytes("the program this version comes with");
    private static readonly byte[] Older = Encoding.ASCII.GetBytes("the program before the upgrade");
    private static readonly string Pin = SnowflakeLayout.Sha256(Current);

    private static string Program(TestFolder folder, string name, byte[] bytes)
    {
        string path = folder.Combine(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void TheProgramThatComesWithTheAppIsUpToDate()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        Assert.Equal(SharingProgramState.UpToDate, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Fact]
    public void AnotherProgramIsAnUpdateReadyOnlyWhenTheCopyThatComesWithTheAppIsThePinnedOne()
    {
        using TestFolder root = new();
        using TestFolder app = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        string good = Program(app, "good.exe", Current);
        string bad = Program(app, "bad.exe", Encoding.ASCII.GetBytes("not the pinned one"));
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, good));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, bad));   // the helper would refuse: no button
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, app.Combine("missing.exe")));
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin));   // not asked to look at the copy that comes with the app
    }

    [Fact]
    public void NoFolderIsNotSetUpAndAFolderWithNoProgramOrAnUnreadableOneIsUnknown()
    {
        using TestFolder root = new();
        Assert.Equal(SharingProgramState.NotSetUp, SharingProgramUpdate.Check(root.Combine("nothing-here"), Pin));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));   // the folder, but no program
        using FileStream locked = new(Program(root, SnowflakeLayout.ExeName, Older), FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // held so it cannot be read
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Fact]
    public void AProgramInUseThatIsBeingReplacedStillReadsBecauseItIsOpenedToShare()
    {
        using TestFolder root = new();
        using FileStream running = new(Program(root, SnowflakeLayout.ExeName, Older), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);   // as a running program is
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Fact]
    public void AFileTooBigToBeTheProgramIsUnknownWithoutBeingReadInFull()
    {
        using TestFolder root = new();
        string path = root.Combine(SnowflakeLayout.ExeName);
        using (FileStream big = File.Create(path)) { big.SetLength(SharingProgramUpdate.MostBytes + 1); }   // sparse: nothing is written
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
        using (FileStream atLimit = new(path, FileMode.Open)) { atLimit.SetLength(SharingProgramUpdate.MostBytes); }
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin));   // the largest allowed is read, and is not the pinned one
    }

    [Fact]
    public void ARunCutShortBetweenItsRenamesLeavesNoProgramAndTheOldOneBesideAndThatNeedsARepairTheSameButtonDoes()
    {
        using TestFolder root = new();
        using TestFolder app = new();
        _ = Program(root, SnowflakeLayout.OldExeName, Older);
        string good = Program(app, "good.exe", Current);
        string bad = Program(app, "bad.exe", Encoding.ASCII.GetBytes("not the pinned one"));
        Assert.Equal(SharingProgramState.NeedsRepair, SharingProgramUpdate.Check(root.Path, Pin));
        Assert.Equal(SharingProgramState.NeedsRepair, SharingProgramUpdate.Check(root.Path, Pin, good));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, bad));   // the helper would refuse the run: no button
        _ = Program(root, SnowflakeLayout.NewExeName, Current);   // the new file beside it changes nothing
        Assert.Equal(SharingProgramState.NeedsRepair, SharingProgramUpdate.Check(root.Path, Pin, good));
    }

    [Fact]
    public void AProgramInPlaceIsNeverARepairWhateverIsBesideIt()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.OldExeName, Older);
        _ = Program(root, SnowflakeLayout.ExeName, Current);   // the right program, and a leftover: nothing to offer, the helper is not nagged about it
        Assert.Equal(SharingProgramState.UpToDate, SharingProgramUpdate.Check(root.Path, Pin));
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Fact]
    public void AnOldFileThatIsAFolderOrNoProgramAtAllIsNotARepair()
    {
        using TestFolder root = new();
        _ = root.MakeDirectory(SnowflakeLayout.OldExeName);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
        using TestFolder other = new();
        _ = other.MakeDirectory(SnowflakeLayout.ExeName);   // a folder at the program's name is not a missing program
        _ = Program(other, SnowflakeLayout.OldExeName, Older);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(other.Path, Pin));
    }

    [Fact]
    public void ADirectoryWhereTheProgramShouldBeIsUnknown()
    {
        using TestFolder root = new();
        _ = root.MakeDirectory(SnowflakeLayout.ExeName);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative\\folder")]
    public void ABadFolderIsUnknownNotAnException(string folder)
    {
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(folder, Pin));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ABCDEF")]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]   // upper case: a pin is lower case
    public void ABadPinIsUnknownNotAnException(string pin)
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, pin));
    }

    [Fact]
    public void NullsAndOddPathsNeverThrow()
    {
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(null!, Pin));
        Assert.Equal(SharingProgramState.NotSetUp, SharingProgramUpdate.Check(@"C:\a<b>|c", Pin));   // not a folder that exists, so not set up; and not an exception
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, null!));
    }

    [Fact]
    public async Task TheAsyncCheckGivesTheSameAnswerAndAGivenUpReadingIsUnknown()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.UpdateReady, await SharingProgramUpdate.CheckAsync(root.Path, Pin));
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        Assert.Equal(SharingProgramState.Unknown, await SharingProgramUpdate.CheckAsync(root.Path, Pin, cancel: cancelled.Token));
    }

    [Fact]
    public void TheReaderNeverWritesAnything()
    {
        using TestFolder root = new();
        string path = Program(root, SnowflakeLayout.ExeName, Older);
        DateTime wrote = File.GetLastWriteTimeUtc(path);
        _ = SharingProgramUpdate.Check(root.Path, Pin);
        Assert.Equal(wrote, File.GetLastWriteTimeUtc(path));
        Assert.Equal([SnowflakeLayout.ExeName], Directory.GetFileSystemEntries(root.Path).Select(Path.GetFileName).ToList());
    }
}
