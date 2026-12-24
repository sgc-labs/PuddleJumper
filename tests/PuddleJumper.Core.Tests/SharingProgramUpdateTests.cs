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
    private static readonly string[] Earlier = [SnowflakeLayout.Sha256(Older)];   // the program before the upgrade is one an earlier version came with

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
    public void UpdateReadyOnlyWithThePinnedCopy()
    {
        using TestFolder root = new();
        using TestFolder app = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        string good = Program(app, "good.exe", Current);
        string bad = Program(app, "bad.exe", Encoding.ASCII.GetBytes("not the pinned one"));
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, good, Earlier));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, bad, Earlier));   // the helper would refuse: no button
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, app.Combine("missing.exe"), Earlier));
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier));   // not asked to look at the copy that comes with the app
    }

    [Fact]
    public void AnUnpinnedProgramIsDifferentAndABadCopyIsUnknown()
    {
        // an older app put over a newer one finds the newer program, and a changed file is not one either: neither is called older
        using TestFolder root = new();
        using TestFolder app = new();
        _ = Program(root, SnowflakeLayout.ExeName, Encoding.ASCII.GetBytes("a newer version's program, or a changed one"));
        string good = Program(app, "good.exe", Current);
        string bad = Program(app, "bad.exe", Encoding.ASCII.GetBytes("not the pinned one"));
        Assert.Equal(SharingProgramState.Different, SharingProgramUpdate.Check(root.Path, Pin, good, Earlier));
        Assert.Equal(SharingProgramState.Different, SharingProgramUpdate.Check(root.Path, Pin, good));   // no earlier ones given: nothing is called older
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, bad, Earlier));   // the helper would refuse: no button either way
    }

    [Fact]
    public void EarlierPinsAreUniqueHashesNotTheCurrent()
    {
        IReadOnlyList<string> earlier = SnowflakeOperations.EarlierExeSha256;
        Assert.NotEmpty(earlier);
        Assert.All(earlier, h => Assert.Matches("^[0-9a-f]{64}$", h));
        Assert.Equal(earlier.Count, earlier.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(SnowflakeOperations.PinnedExeSha256, earlier);
        Assert.Contains("7c491aaa82aa19a15074ea84f3450413e0eb511079e28cbc17b8463080e57883", earlier);   // the 0.8.0 beta's, the one published before 0.9.0
    }

    [Fact]
    public void NoFolderIsNotSetUpAndMissingOrLockedProgramIsUnknown()
    {
        using TestFolder root = new();
        Assert.Equal(SharingProgramState.NotSetUp, SharingProgramUpdate.Check(root.Combine("nothing-here"), Pin));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));   // the folder, but no program
        using FileStream locked = new(Program(root, SnowflakeLayout.ExeName, Older), FileMode.Open, FileAccess.ReadWrite, FileShare.None);   // held so it cannot be read
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
    }

    [Fact]
    public void AFolderThisAccountMayNotLookIntoIsUnknownNotNotSetUp()
    {
        using TestFolder root = new();
        string parent = root.MakeDirectory("closed");
        string proxy = root.MakeDirectory(@"closed\Snowflake");
        DirectoryInfo info = new(parent);
        System.Security.AccessControl.DirectorySecurity closed = info.GetAccessControl();
        System.Security.AccessControl.FileSystemAccessRule deny = new(System.Security.Principal.WindowsIdentity.GetCurrent().User!, System.Security.AccessControl.FileSystemRights.ReadAndExecute,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit, System.Security.AccessControl.PropagationFlags.None, System.Security.AccessControl.AccessControlType.Deny);
        closed.AddAccessRule(deny);
        info.SetAccessControl(closed);
        try { Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(proxy, Pin)); }
        finally { _ = closed.RemoveAccessRule(deny); info.SetAccessControl(closed); }
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(proxy, Pin));
        Assert.Equal(SharingProgramState.NotSetUp, SharingProgramUpdate.Check(Path.Combine(proxy, "none", "here"), Pin));
    }

    [Fact]
    public void ARunningProgramCanStillBeRead()
    {
        using TestFolder root = new();
        using FileStream running = new(Program(root, SnowflakeLayout.ExeName, Older), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);   // as a running program is
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier));
    }

    [Fact]
    public void OversizedFileIsUnknownButOneAtTheLimitIsRead()
    {
        using TestFolder root = new();
        string path = root.Combine(SnowflakeLayout.ExeName);
        using (FileStream big = File.Create(path)) { big.SetLength(SharingProgramUpdate.MaxBytes + 1); }   // sparse: nothing is written
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin));
        using (FileStream atLimit = new(path, FileMode.Open)) { atLimit.SetLength(SharingProgramUpdate.MaxBytes); }
        Assert.Equal(SharingProgramState.Different, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier));   // the largest allowed is read, and is neither the pinned one nor an earlier one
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
        Assert.Equal(SharingProgramState.NoCopy, SharingProgramUpdate.Check(root.Path, Pin, bad));   // the helper would refuse the run: install again
        _ = Program(root, SnowflakeLayout.NewExeName, Current);   // the new file beside it changes nothing
        Assert.Equal(SharingProgramState.NeedsRepair, SharingProgramUpdate.Check(root.Path, Pin, good));
    }

    [Fact]
    public void AProgramGoneWithNothingBesideItInAFolderSetupMadeIsMissingAndOfferedOnlyWithThePinnedCopy()
    {
        // an antivirus took it, say
        using TestFolder root = new();
        using TestFolder app = new();
        string good = Program(app, "good.exe", Current);
        string bad = Program(app, "bad.exe", Encoding.ASCII.GetBytes("not the pinned one"));
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, Pin, good));   // no marker: not a folder this app's setup made
        _ = Program(root, SnowflakeLayout.MarkerName, Encoding.ASCII.GetBytes("marker"));
        Assert.Equal(SharingProgramState.Missing, SharingProgramUpdate.Check(root.Path, Pin, good));
        Assert.Equal(SharingProgramState.Missing, SharingProgramUpdate.Check(root.Path, Pin));
        Assert.Equal(SharingProgramState.NoCopy, SharingProgramUpdate.Check(root.Path, Pin, bad));   // the helper would refuse: install again
        Assert.Equal(SharingProgramState.NoCopy, SharingProgramUpdate.Check(root.Path, Pin, app.Combine("gone-too.exe")));   // the app's own copy went too: nothing to put back
        _ = Program(root, SnowflakeLayout.OldExeName, Older);
        Assert.Equal(SharingProgramState.NeedsRepair, SharingProgramUpdate.Check(root.Path, Pin, good));   // the old one beside it: a run cut short, as before
        Assert.Equal(SharingProgramState.NoCopy, SharingProgramUpdate.Check(root.Path, Pin, bad));   // and nothing to finish it with
    }
    [Fact]
    public void AProgramInPlaceIsNeverARepairWhateverIsBesideIt()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.OldExeName, Older);
        _ = Program(root, SnowflakeLayout.ExeName, Current);   // the right program, and a leftover: nothing to offer, the helper is not nagged about it
        Assert.Equal(SharingProgramState.UpToDate, SharingProgramUpdate.Check(root.Path, Pin));
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier));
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
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(@"C:\a<b>|c", Pin));   // Windows does not say "not there" of a name no file can have; and not an exception
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(root.Path, null!));
    }

    /// <summary>The right program in a folder others can change is no reason for a plain start: the helper has to see the folder.</summary>
    [Fact]
    public async Task TheRightProgramInAFolderOthersCanChangeIsSaidToBeSo()
    {
        using TestFolder root = new();   // in the person's own folder, so not only administrators can change it
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        Assert.Equal(SharingProgramState.OpenToOthers, await SharingProgramUpdate.CheckAsync(root.Path, Pin));
    }

    /// <summary>As on a real PC: the folder above, "SGC Labs", does not let an ordinary account look at it.</summary>
    [Fact]
    public void AFolderOthersCanChangeIsSeenBelowOneThatIsClosed()
    {
        string above = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "pj-test-" + Guid.NewGuid().ToString("N")), root = Path.Combine(above, "Snowflake");
        _ = Directory.CreateDirectory(root);
        try
        {
            string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
            SetRights(root, $"D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;{me})");
            SetRights(above, "D:P(A;;FA;;;SY)(A;;0x110000;;;OW)");   // the owner may delete it again, and no more
            _ = Assert.ThrowsAny<Exception>(() => new DirectoryInfo(above).GetAccessControl());
            Assert.Equal(SharingProgramState.OpenToOthers, SharingProgramUpdate.InItsFolder(root, SharingProgramState.UpToDate));
        }
        finally
        {
            Directory.Delete(root);
            Directory.Delete(above);
        }
    }

    private static void SetRights(string folder, string sddl)
    {
        System.Security.AccessControl.DirectorySecurity rights = new();
        rights.SetSecurityDescriptorSddlForm(sddl, System.Security.AccessControl.AccessControlSections.Access);
        new DirectoryInfo(folder).SetAccessControl(rights);
    }

    [Fact]
    public void TheRightProgramInAFolderOnlyAdministratorsCanChangeIsUpToDate()
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\dotnet";
        if (!Directory.Exists(folder)) { folder = Environment.SystemDirectory; }
        using TestFolder elsewhere = new();
        Assert.Equal(SharingProgramState.UpToDate, SharingProgramUpdate.InItsFolder(folder, SharingProgramState.UpToDate));
        Assert.Equal(SharingProgramState.UpToDate, SharingProgramUpdate.InItsFolder(Path.Combine(folder, "gone"), SharingProgramState.UpToDate));   // a folder that cannot be looked at: as before
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.InItsFolder(elsewhere.Path, SharingProgramState.UpdateReady));   // the helper is asked for that one anyway
    }

    [Fact]
    public async Task AsyncCheckMatchesAndCancelledIsUnknown()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.UpdateReady, await SharingProgramUpdate.CheckAsync(root.Path, Pin, earlierSha256: Earlier));
        Assert.Equal(SharingProgramState.Different, await SharingProgramUpdate.CheckAsync(root.Path, Pin));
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

    [Fact]
    public void PresenceSaysWhatIsOnDiskWithoutReadingIt()
    {
        using TestFolder root = new();
        string gone = root.Combine("not-there");
        Assert.Equal(SharingProgramPresence.NoFolder, SharingProgramUpdate.Presence(gone));
        Assert.Equal(SharingProgramPresence.NoProgram, SharingProgramUpdate.Presence(root.Path));
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        Assert.Equal(SharingProgramPresence.Program, SharingProgramUpdate.Presence(root.Path));
        Assert.Equal(SharingProgramPresence.Unknown, SharingProgramUpdate.Presence("relative"));
        Assert.Equal(SharingProgramPresence.Unknown, SharingProgramUpdate.Presence(""));
    }
}
