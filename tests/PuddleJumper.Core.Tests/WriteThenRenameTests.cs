// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The helper's rewrites of the settings file and the two country lists (sgc-labs/PuddleJumper#7): the new content goes to a file beside the old
/// one and takes its place in one step, so signing out, a restart or a power cut at any moment leaves the old file or the new one, whole.
/// A cut is stood in for by looking at the folder after each step: nothing runs between one step and the next in a cut process, so that is exactly what it leaves.
/// </summary>
public sealed class WriteThenRenameTests
{
    private const string Name = "geoip";

    private const string ServiceSid = "S-1-5-80-1-2-3-4-5";

    private static byte[] Bytes(char c, int count) => Encoding.ASCII.GetBytes(new string(c, count));

    private static readonly byte[] Old = Bytes('o', 9000), New = Bytes('n', 5000), Newer = Bytes('r', 7000);

    /// <summary>Every file in a folder with its bytes, read without keeping anyone else from the file.</summary>
    private static Dictionary<string, byte[]> Snapshot(string folder)
    {
        Dictionary<string, byte[]> files = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.GetFiles(folder))
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using MemoryStream copy = new();
            stream.CopyTo(copy);
            files[Path.GetFileName(path)] = copy.ToArray();
        }
        return files;
    }

    private static void Replace(string folder, byte[] bytes, ReplaceHooks? hooks = null)
    {
        using SafeNode node = SafeFs.OpenRoot(folder, directory: true);
        WriteThenRename.Replace(node, Name, bytes, securityDescriptor: null, hooks);   // the folder's own permissions: a test is not an administrator
    }

    private static Dictionary<ReplaceStep, Dictionary<string, byte[]>> Watch(string folder, byte[] bytes)
    {
        Dictionary<ReplaceStep, Dictionary<string, byte[]>> seen = [];
        Replace(folder, bytes, new ReplaceHooks { After = step => seen[step] = Snapshot(folder) });
        return seen;
    }

    private static void Put(string folder, Dictionary<string, byte[]> files)
    {
        foreach ((string name, byte[] bytes) in files) { File.WriteAllBytes(Path.Combine(folder, name), bytes); }
    }

    // ---- a cut at each step

    [Fact]
    public void ACutAfterAnyStepLeavesTheOldFileUntilTheRenameAndTheNewOneAfterIt()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        Dictionary<ReplaceStep, Dictionary<string, byte[]>> seen = Watch(temp.Path, New);
        Assert.Equal([ReplaceStep.LeftoverGone, ReplaceStep.Made, ReplaceStep.Written, ReplaceStep.Checked, ReplaceStep.Renamed], seen.Keys.Order());
        foreach (ReplaceStep step in new[] { ReplaceStep.LeftoverGone, ReplaceStep.Made, ReplaceStep.Written, ReplaceStep.Checked })
        {
            Assert.Equal(Old, seen[step][Name]);   // whole, and the old one: the new content is not in the file anyone reads
        }
        Assert.Equal([Name], seen[ReplaceStep.LeftoverGone].Keys);
        Assert.Empty(seen[ReplaceStep.Made][Name + WriteThenRename.Suffix]);   // empty beside it: never read as the list
        Assert.Equal(New, seen[ReplaceStep.Written][Name + WriteThenRename.Suffix]);
        Assert.Equal(New, seen[ReplaceStep.Checked][Name + WriteThenRename.Suffix]);
        Assert.Equal(New, seen[ReplaceStep.Renamed][Name]);   // one step: the new one, whole
        Assert.Equal([Name], seen[ReplaceStep.Renamed].Keys);   // and nothing left beside it
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
    }

    [Fact]
    public void ACutDuringTheFirstWriteOfAFileLeavesNoFileAtAllNeverHalfOne()
    {
        using TestFolder temp = new();
        Dictionary<ReplaceStep, Dictionary<string, byte[]>> seen = Watch(temp.Path, New);
        foreach (ReplaceStep step in new[] { ReplaceStep.LeftoverGone, ReplaceStep.Made, ReplaceStep.Written, ReplaceStep.Checked })
        {
            Assert.DoesNotContain(Name, seen[step].Keys);
        }
        Assert.Equal(New, seen[ReplaceStep.Renamed][Name]);
    }

    [Theory]
    [InlineData("LeftoverGone")]
    [InlineData("Made")]
    [InlineData("Written")]
    [InlineData("Checked")]
    [InlineData("Renamed")]
    public void TheNextWriteAfterACutAtThatStepFindsWhatItLeftAndGoesThrough(string step)
    {
        ReplaceStep cutAfter = Enum.Parse<ReplaceStep>(step);
        using TestFolder first = new();
        File.WriteAllBytes(first.Combine(Name), Old);
        Dictionary<string, byte[]> left = Watch(first.Path, New)[cutAfter];   // the folder as a process killed at that moment leaves it
        using TestFolder second = new();
        Put(second.Path, left);
        Replace(second.Path, Newer);
        Assert.Equal([Name], Snapshot(second.Path).Keys);   // the leftover is gone
        Assert.Equal(Newer, File.ReadAllBytes(second.Combine(Name)));
    }

    [Fact]
    public void AHalfWrittenLeftoverIsNeverTrustedOrLeftBehind()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        File.WriteAllBytes(temp.Combine(Name + WriteThenRename.Suffix), New[..100]);
        Replace(temp.Path, Newer);
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
        Assert.Equal(Newer, File.ReadAllBytes(temp.Combine(Name)));
    }

    // ---- a link planted beside the file

    [SymlinkFact]
    public void ASymbolicLinkPlantedBesideTheFileIsRemovedAsItselfAndWhatItPointsAtIsLeftAlone()
    {
        using TestFolder temp = new();
        using TestFolder elsewhere = new();
        string target = elsewhere.Combine("target");
        File.WriteAllBytes(target, Old);
        File.CreateSymbolicLink(temp.Combine(Name + WriteThenRename.Suffix), target);
        Replace(temp.Path, New);
        Assert.Equal([Name], Snapshot(temp.Path).Keys);   // the link is gone, not written through
        Assert.Equal(New, File.ReadAllBytes(temp.Combine(Name)));
        Assert.Null(new FileInfo(temp.Combine(Name)).LinkTarget);   // the new file is a file of its own, not the link renamed
        Assert.Equal(Old, File.ReadAllBytes(target));
    }

    [Fact]
    public void AJunctionPlantedBesideTheFileIsRemovedAsItselfAndTheFolderItPointsAtIsLeftAlone()
    {
        using TestFolder temp = new();
        using TestFolder elsewhere = new();
        string inside = elsewhere.Combine("kept");
        File.WriteAllBytes(inside, Old);
        Host.MakeJunction(temp.Combine(Name + WriteThenRename.Suffix), elsewhere.Path);
        Replace(temp.Path, New);
        Assert.Equal([Name], Directory.GetFileSystemEntries(temp.Path).Select(Path.GetFileName));   // the junction is gone
        Assert.Equal(New, File.ReadAllBytes(temp.Combine(Name)));
        Assert.Equal(["kept"], Directory.GetFileSystemEntries(elsewhere.Path).Select(Path.GetFileName));   // nothing in the folder it pointed at was deleted or added
        Assert.Equal(Old, File.ReadAllBytes(inside));
    }

    [Fact]
    public void AHardLinkPlantedBesideTheFileIsRemovedAsANameAndTheFileItSharesIsLeftAlone()
    {
        using TestFolder temp = new();
        using TestFolder elsewhere = new();
        string other = elsewhere.Combine("other");
        File.WriteAllBytes(other, Old);
        Host.MakeHardLink(temp.Combine(Name + WriteThenRename.Suffix), other);
        Replace(temp.Path, New);
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
        Assert.Equal(New, File.ReadAllBytes(temp.Combine(Name)));
        Assert.Equal(Old, File.ReadAllBytes(other));   // never written through the second name
    }

    // ---- a write that fails

    [Theory]
    [InlineData("LeftoverGone")]
    [InlineData("Made")]
    [InlineData("Written")]
    [InlineData("Checked")]
    public void AFailureAtAnyStepLeavesTheOldFileAsItWasAndTakesTheNewOneAway(string step)
    {
        ReplaceStep failAfter = Enum.Parse<ReplaceStep>(step);
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        _ = Assert.Throws<InvalidOperationException>(() => Replace(temp.Path, New, new ReplaceHooks { After = step => { if (step == failAfter) { throw new InvalidOperationException("stand-in"); } } }));
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(Name)));
    }

    [Fact]
    public void ANewFileThatIsNotWhatWasAskedForNeverTakesTheOldOnesPlace()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        IOException error = Assert.Throws<IOException>(() => Replace(temp.Path, New, new ReplaceHooks
        {
            After = step =>
            {
                if (step != ReplaceStep.Written) { return; }
                using FileStream stream = new(temp.Combine(Name + WriteThenRename.Suffix), FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.WriteByte((byte)'X');   // something changed it after it was written
            },
        }));
        Assert.Contains("not written as given", error.Message);
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(Name)));
    }

    [Fact]
    public void AFileSwappedInAtTheNewNameAfterTheCheckIsFoundAfterTheRenameAndTheChangeFails()
    {
        // The real folder is administrators' only, so nothing can do this there; a test folder stands in for one where something could.
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        string beside = temp.Combine(Name + WriteThenRename.Suffix);
        _ = Assert.Throws<UnsafePathException>(() => Replace(temp.Path, New, new ReplaceHooks
        {
            After = step =>
            {
                if (step != ReplaceStep.Checked) { return; }
                File.Move(beside, temp.Combine("checked"));   // the file that was written and checked goes aside
                File.WriteAllBytes(beside, Newer);               // and another takes its name
            },
        }));
        Assert.False(File.Exists(beside));
        Assert.Equal(New, File.ReadAllBytes(temp.Combine("checked")));   // the one written and checked never took the name
    }

    // ---- a reader has the old file open

    [Fact]
    public void AnOldFileAReaderHasOpenIsReplacedOnceTheReaderLetsGo()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        FileStream reader = new(temp.Combine(Name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);   // open the way a program that does not allow deleting opens a file
        List<TimeSpan> waits = [];
        try
        {
            Replace(temp.Path, New, new ReplaceHooks { Wait = time => { waits.Add(time); reader.Dispose(); } });
        }
        finally
        {
            reader.Dispose();
        }
        Assert.Single(waits);
        Assert.Equal(New, File.ReadAllBytes(temp.Combine(Name)));
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
    }

    [Fact]
    public void AnOldFileThatStaysOpenIsLeftAsItWasAfterAFewTriesAndTheNewOneIsTakenAway()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(Name), Old);
        int waits = 0;
        using (new FileStream(temp.Combine(Name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            _ = Assert.ThrowsAny<IOException>(() => Replace(temp.Path, New, new ReplaceHooks { Wait = _ => waits++ }));
        }
        Assert.Equal(WriteThenRename.RenameTries - 1, waits);
        Assert.Equal([Name], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(Name)));
    }

    // ---- the two files the helper rewrites, as the app uses them

    [Fact]
    public void ASettingsFileThatIsNotThereIsNotMadeByAWrite()
    {
        using TestFolder temp = new();
        _ = Assert.ThrowsAny<IOException>(() => new ProxyConfFile().Write(temp.Path, Encoding.ASCII.GetBytes("Capacity=10\r\n")));
        Assert.Empty(Snapshot(temp.Path));
    }

    [SymlinkFact]
    public void ASettingsFileThatIsASymbolicLinkIsRefusedAndWhatItPointsAtIsLeftAlone()
    {
        using TestFolder temp = new();
        using TestFolder elsewhere = new();
        string target = elsewhere.Combine("target");
        File.WriteAllBytes(target, Old);
        File.CreateSymbolicLink(temp.Combine(SnowflakeLayout.ConfName), target);
        _ = Assert.Throws<UnsafePathException>(() => new ProxyConfFile().Write(temp.Path, New));   // refused before any privilege is asked for, so this needs no elevation
        Assert.Equal([SnowflakeLayout.ConfName], Directory.GetFileSystemEntries(temp.Path).Select(Path.GetFileName));   // the link is still there and nothing is beside it
        Assert.Equal(target, new FileInfo(temp.Combine(SnowflakeLayout.ConfName)).LinkTarget);
        Assert.Equal(Old, File.ReadAllBytes(target));
    }

    [Fact]
    public void ASettingsFileThatIsAHardLinkIsRefusedAndTheFileItSharesIsLeftAlone()
    {
        using TestFolder temp = new();
        using TestFolder elsewhere = new();
        string other = elsewhere.Combine("other");
        File.WriteAllBytes(other, Old);
        Host.MakeHardLink(temp.Combine(SnowflakeLayout.ConfName), other);
        _ = Assert.Throws<UnsafePathException>(() => new ProxyConfFile().Write(temp.Path, New));
        Assert.Equal([SnowflakeLayout.ConfName], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ConfName)));
        Assert.Equal(Old, File.ReadAllBytes(other));
    }

    [NotElevatedFact]
    public void WithoutElevationASettingsWriteChangesNothingAndLeavesNothingBeside()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(SnowflakeLayout.ConfName), Old);
        _ = Assert.ThrowsAny<Exception>(() => new ProxyConfFile().Write(temp.Path, New));
        Assert.Equal([SnowflakeLayout.ConfName], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(SnowflakeLayout.ConfName)));
    }

    [ElevatedFact]
    public void ASettingsFileIsReplacedWholeWithNothingLeftBesideItAndKeepsAdministratorsAsOwnerAndTheFoldersPermissions()
    {
        // the real write path (EnablePrivileges, CreateChild with "O:BAG:SY", the rename over the old file) in a folder made as the real one is, with the proxy's service account allowed to read it
        using TestFolder temp = new();
        string parent = temp.Combine("admin");
        AdminOnly.CreateFolder(parent);
        string root = Path.Combine(parent, "proxy");
        new ProxyFolder(delay: (_, _) => Task.CompletedTask).Create(root, ServiceSid, FakePc.UserSid, new Dictionary<string, byte[]> { [SnowflakeLayout.ConfName] = Old });
        string conf = Path.Combine(root, SnowflakeLayout.ConfName);
        string daclBefore = ReplacedFileRights.Dacl(conf);
        Assert.Contains(ServiceSid, daclBefore, StringComparison.Ordinal);   // the starting point is a file the service can read
        new ProxyConfFile().Write(root, New);
        Assert.Equal([SnowflakeLayout.ConfName], Snapshot(root).Keys);
        Assert.Equal(New, File.ReadAllBytes(conf));
        Assert.Equal(New, new ProxyConfFile().Read(root));
        ReplacedFileRights.AssertUnchangedAndReadableBy(conf, daclBefore, ServiceSid);
    }

    [NotElevatedFact]
    public void WithoutElevationAListThatIsThereIsLeftAsItWasAndNothingIsLeftBesideIt()
    {
        using TestFolder temp = new();
        File.WriteAllBytes(temp.Combine(GeoIpLists.V6Name), Old);
        _ = Assert.ThrowsAny<Exception>(() => new ProxyLists().Write(temp.Path, GeoIpLists.V6Name, New));
        Assert.Equal([GeoIpLists.V6Name], Snapshot(temp.Path).Keys);
        Assert.Equal(Old, File.ReadAllBytes(temp.Combine(GeoIpLists.V6Name)));
    }
}
