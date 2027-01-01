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

    /// <summary>Only an earlier program known to keep a stop is taken to: one of ours that is not in that list, and any other, is not.</summary>
    [Fact]
    public void AnEarlierProgramKeepsAStopOnlyWhereThatIsKnown()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Older);
        Assert.Equal(SharingProgramState.UpdateReadyKeepsStop, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier, keepsStopSha256: Earlier));
        Assert.Equal(SharingProgramState.UpdateReady, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: Earlier, keepsStopSha256: []));
        Assert.Equal(SharingProgramState.Different, SharingProgramUpdate.Check(root.Path, Pin, earlierSha256: [], keepsStopSha256: Earlier));
    }

    /// <summary>The programs of the releases, by the start of their hash.</summary>
    [Theory]
    [InlineData("8b517c92", false)]   // 0.9.1
    [InlineData("1d962ee7", true)]    // 0.9.2
    [InlineData("34186ec9", true)]    // 0.9.3
    public void TheProgramsOfTheReleasesAreKnownToKeepAStopOrNot(string start, bool keeps)
    {
        string released = Assert.Single(SnowflakeOperations.EarlierExeSha256, h => h.StartsWith(start, StringComparison.Ordinal));
        Assert.Equal(keeps, SnowflakeOperations.EarlierKeepsStopExeSha256.Contains(released, StringComparer.Ordinal));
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
        try
        {
            Assert.Equal(SharingProgramState.Unknown, WithoutPrivileges.Run(() => SharingProgramUpdate.Check(proxy, Pin)));
            Assert.Equal(SharingProgramPresence.Unknown, WithoutPrivileges.Run(() => SharingProgramUpdate.Presence(proxy)));
        }
        finally { _ = closed.RemoveAccessRule(deny); info.SetAccessControl(closed); }
        Assert.Equal(SharingProgramState.Unknown, SharingProgramUpdate.Check(proxy, Pin));
        Assert.Equal(SharingProgramState.NotSetUp, SharingProgramUpdate.Check(Path.Join(proxy, "none", "here"), Pin));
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

    /// <summary>One that is gone or empty is a set-up's to make, and one this account cannot look at is not known.</summary>
    [Fact]
    public void AFolderWithSomethingInItThatOthersCanChangeIsOpen()
    {
        using TestFolder root = new();   // in the person's own folder, so not only administrators can change it
        Assert.False(SharingProgramUpdate.IsOpenToOthers(root.Path));
        Assert.False(SharingProgramUpdate.IsOpenToOthers(Path.Join(root.Path, "gone")));
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        Assert.True(SharingProgramUpdate.IsOpenToOthers(root.Path));
    }

    [Fact]
    public void AFolderReachedThroughALinkIsOpenAsTheHelperRefusesItToo()
    {
        using TestFolder temp = new();
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), link = Path.Join(temp.Path, "link");
        Assert.False(SharingProgramUpdate.OthersCanChange(folder, parent: false));
        Host.MakeJunction(link, folder);
        Assert.True(SharingProgramUpdate.OthersCanChange(link, parent: false));
    }

    /// <summary>As on a real PC: the folder above, "SGC Labs", does not let an ordinary account look at it.</summary>
    [NotElevatedFact]
    public void AFolderAboveThatThisAccountCannotLookAtIsNotCalledOpen()
    {
        string closed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "System Volume Information");
        _ = Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFileSystemEntries(closed));
        Assert.False(SharingProgramUpdate.OthersCanChange(closed, parent: true));
    }

    /// <summary>Or every Start on a PC as it should be would be refused.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRightsASetUpGivesAreNotOpenToOthers(bool named)
    {
        string service = ServiceIdentity.Sid("SgcSnowflake");
        string? reader = named ? Me : null;
        string sddl = SnowflakeLayoutRights.RootSddl(service, reader);
        Assert.Null(AdminOnly.CheckDescriptor("folder", SafeFs.FromSddl(sddl), parent: false));
        Assert.NotNull(AdminOnly.CheckDescriptor("folder", SafeFs.FromSddl(sddl + "(A;;0x2;;;BU)"), parent: false));
    }

    private const string OpenedToUsers = "(A;;FA;;;BU)";

    /// <summary>What a set-up gives the folder above, for every version.</summary>
    private const string Above = AdminOnly.FolderSddl;

    /// <summary>The rights 0.9.0 gave, then those since 0.9.1, which name a person, or nobody since 0.9.2.</summary>
    private static string[] RightsByVersion
    {
        get
        {
            string service = ServiceIdentity.Sid("SgcSnowflake"), nobody = SnowflakeLayoutRights.RootSddl(service, null);
            return [nobody + "(A;OICI;0x1200a9;;;BU)", SnowflakeLayoutRights.RootSddl(service, Me), nobody];
        }
    }

    [Fact]
    public void NoRightsAReleaseGaveAreCalledOpen()
    {
        foreach (string rights in RightsByVersion) { Assert.False(IsOpen(rights, Above), rights); }
    }

    [Fact]
    public void OneFolderThatOthersCanChangeIsEnough()
    {
        foreach (string rights in RightsByVersion)
        {
            Assert.True(IsOpen(rights, Above + OpenedToUsers), "only the one above: " + rights);
            Assert.True(IsOpen(rights + OpenedToUsers, Above), "only sharing's own: " + rights);
        }
    }

    [Fact]
    public void AFolderAboveThatIsClosedToThisAccountHidesNothing()
    {
        foreach (string rights in RightsByVersion)
        {
            Assert.False(IsOpen(rights, new UnauthorizedAccessException()), rights);
            Assert.True(IsOpen(rights + OpenedToUsers, new UnauthorizedAccessException()), rights);
        }
    }

    /// <summary>A PC as it should be holds nobody's Start back, whoever presses it and whomever the service's rules name.</summary>
    [Fact]
    public void AHealthyPcHoldsNobodyBack()
    {
        UnauthorizedAccessException closed = new();
        foreach (string rights in RightsByVersion) { Assert.False(IsOpen(rights, closed, Rules(Me)), "the person named: " + rights); }
        Assert.False(IsOpen(closed, closed, Rules(Another)), "somebody else is named");
        Assert.False(IsOpen(closed, closed, Rules()), "nobody is named");
        Assert.False(IsOpen(closed, closed, Rules(Me, Another)), "two are named, and the folder may be the other's");
        Assert.False(IsOpen(closed, closed, null), "there is no service");
        Assert.False(IsOpen(closed, closed, "no rules"));
        Assert.False(IsOpen(new IOException(), closed, Rules(Me)), "it could not be read for another reason");
        Assert.True(IsOpen(new IOException(), Above + OpenedToUsers, Rules(Me)), "and the one above is still looked at");
    }

    /// <summary>A set-up lets the one person it names read the folder, so somebody else has closed it.</summary>
    [Fact]
    public void AFolderClosedToTheOnePersonNamedIsCalledOpen()
    {
        UnauthorizedAccessException closed = new();
        IOException asSafeFsSaysIt = new("refused", new System.ComponentModel.Win32Exception(5));   // of one that may be listed
        Assert.True(IsOpen(closed, closed, Rules(Me)));
        Assert.True(IsOpen(asSafeFsSaysIt, asSafeFsSaysIt, Rules(Me)));
        Assert.False(IsOpen(asSafeFsSaysIt, asSafeFsSaysIt, Rules(Another)));
    }

    /// <summary>The same on a real folder that this account may not look into.</summary>
    [NotElevatedFact]
    public void ARealFolderThisAccountMayNotLookIntoIsOpenOnlyWhenItIsTheOneNamed()
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        SetRights(root.Path, "D:P(A;OICI;FA;;;SY)");
        try
        {
            _ = Assert.Throws<UnauthorizedAccessException>(() => Directory.GetFileSystemEntries(root.Path));
            // the folder is the tests' own and not an administrator's, so the rights are given
            foreach (bool named in new[] { false, true })
            {
                Assert.Equal(named, SharingProgramUpdate.IsOpenToOthers(root.Path, _ => SafeFs.FromSddl(Above), () => named));
            }
        }
        finally { SetRights(root.Path, "D:P(A;OICI;FA;;;" + Me + ")"); }
    }

    /// <summary>A program that keeps a folder to itself hides neither its rights nor that it is there.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFolderThatAProgramHoldsIsStillLookedAt(bool safe)
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        using SafeNode held = SafeFs.OpenFromDrive(root.Path, true, SafeAccess.None, 0, null);
        Exception listing = Assert.ThrowsAny<IOException>(() => Directory.GetFileSystemEntries(root.Path));
        Assert.True(KeptSharing.IsHeld(listing));
        // the folder is the tests' own, so rights that only a set-up can give are given
        Assert.Equal(!safe, SharingProgramUpdate.IsOpenToOthers(root.Path,
            folder => folder == root.Path && !safe ? SharingProgramUpdate.RightsOf(folder) : SafeFs.FromSddl(Above), () => false));
    }

    /// <summary>A link is refused even when it leads nowhere: what it leads to can come later.</summary>
    [Fact]
    public void ALinkThatLeadsNowhereIsCalledOpen()
    {
        using TestFolder root = new();
        string link = Path.Join(root.Path, "link"), target = Path.Join(root.Path, "target");
        Directory.CreateDirectory(target);
        Host.MakeJunction(link, target);
        Directory.Delete(target);
        Assert.True(SharingProgramUpdate.IsOpenToOthers(link));
    }

    /// <summary>Windows does not always give the rules or the account, and that is no reason to hold a Start back.</summary>
    [Fact]
    public void RulesOrAnAccountThatCannotBeReadNameNobody()
    {
        Assert.False(SharingProgramUpdate.NamesOnly(() => throw new System.ComponentModel.Win32Exception(5), () => Me));
        Assert.False(SharingProgramUpdate.NamesOnly(() => throw new InvalidOperationException(), () => Me));
        Assert.False(SharingProgramUpdate.NamesOnly(() => Rules(Me), () => throw new System.Security.SecurityException()));
    }

    private const string Another = "S-1-5-21-1111111111-2222222222-3333333333-1001";

    /// <summary>A service's rules as a set-up leaves them: everyone may start it, and these people see its numbers.</summary>
    private static string Rules(params string[] people)
    {
        string rules = ServiceSddl.WithEveryone("D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;IU)", grant: true);
        foreach (string sid in people) { rules = ServiceSddl.WithUser(rules, sid, grant: true, ServiceSddl.StartStopPauseRights); }
        return rules;
    }

    [Fact]
    public void ALinkInPlaceOfEitherFolderIsCalledOpen()
    {
        string rights = RightsByVersion[1];
        Assert.True(IsOpen(rights, new UnsafePathException("a link")));
        Assert.True(IsOpen(new UnsafePathException("a link"), Above));
    }

    /// <summary>The whole check, on rights given as text or on what looking at the folder throws.</summary>
    private static bool IsOpen(object own, object above, string? rules = null)
    {
        using TestFolder root = new();
        _ = Program(root, SnowflakeLayout.ExeName, Current);
        return SharingProgramUpdate.IsOpenToOthers(
            root.Path, folder => Rights(folder == root.Path ? own : above), () => SharingProgramUpdate.NamesOnly(() => rules, () => Me));

        static byte[] Rights(object of) => of is string sddl ? SafeFs.FromSddl(sddl) : throw (Exception)of;
    }

    /// <summary>The folders a set-up makes, looked at as the app does; then with only the one above opened.</summary>
    [ElevatedFact]
    public void TheFoldersOfASetUpAreNotOpenUntilTheOneAboveIs()
    {
        using TestFolder temp = new();
        string above = Path.Join(temp.Path, "above"), root = Path.Join(above, "Snowflake");
        AdminOnly.CreateFolder(above);
        AdminOnly.CreateFolder(root);
        File.WriteAllText(Path.Join(root, "x"), "x");
        Assert.False(SharingProgramUpdate.IsOpenToOthers(root));
        SetRights(above, "D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;;FA;;;BU)");
        Assert.True(SharingProgramUpdate.IsOpenToOthers(root));
    }

    private static string Me => System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;

    private static void SetRights(string folder, string sddl)
    {
        System.Security.AccessControl.DirectorySecurity rights = new();
        rights.SetSecurityDescriptorSddlForm(sddl, System.Security.AccessControl.AccessControlSections.Access);
        new DirectoryInfo(folder).SetAccessControl(rights);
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
