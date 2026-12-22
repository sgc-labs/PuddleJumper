// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace PuddleJumper.Core.Tests;

/// <summary>Noticing that the program file this run started from has been replaced by an upgrade. The disk cases use real files in a folder of their own.</summary>
public sealed class RunningProgramTests : IDisposable
{
    private readonly TestFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    /// <summary>A real program file (a copy of a built assembly, which carries a version) at a name in the folder.</summary>
    private string MakeProgram(string name, Type from)
    {
        string path = _folder.Combine(name);
        File.Copy(from.Assembly.Location, path);
        return path;
    }

    [Fact]
    public void AnUntouchedFileStaysUnchanged()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        Assert.NotNull(program.AtStart);
        Assert.False(string.IsNullOrEmpty(program.AtStart.Version));   // the real file's version was read
        Assert.Equal(new FileInfo(path).Length, program.AtStart.Length);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(ProgramFileState.Unchanged, program.Check());
        }
        Assert.False(program.HasBeenReplaced());
    }

    [Fact]
    public void ADeletedFileIsReplaced()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        File.Delete(path);
        Assert.Equal(ProgramFileState.Replaced, program.Check());
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void AFolderThatIsGoneIsReplacedToo()
    {
        string folder = _folder.MakeDirectory("current");
        string path = Path.Combine(folder, "app.exe");
        File.Copy(typeof(RunningProgram).Assembly.Location, path);
        RunningProgram program = RunningProgram.Remember(path);
        Directory.Delete(folder, recursive: true);
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void RenamedAwayAndSwappedForAnotherFileIsReplaced()
    {
        // what an upgrade does to a program that is running: Windows will not overwrite it, so it is renamed (or kept) and the new one is written at the path
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        File.Move(path, _folder.Combine("app.exe.old"));
        File.Copy(typeof(FactAttribute).Assembly.Location, path);   // another file of another size and version
        Assert.Equal(ProgramFileState.Replaced, program.Check());
    }

    [Fact]
    public void ARenamedProgramWithNothingPutBackIsReplaced()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        File.Move(path, _folder.Combine("app.exe.old"));
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void ANewWriteTimeAloneMeansReplaced()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddMinutes(7));
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void AFileOfAnotherSizeAtTheSameTimeIsReplaced()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        DateTime written = File.GetLastWriteTimeUtc(path);
        RunningProgram program = RunningProgram.Remember(path);
        File.AppendAllText(path, "more");
        File.SetLastWriteTimeUtc(path, written);
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void ThePathBeingAFolderNowIsReplacedNotAnError()
    {
        string path = MakeProgram("app.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        File.Delete(path);
        Directory.CreateDirectory(path);
        Assert.True(program.HasBeenReplaced());
    }

    [Fact]
    public void MissingAtStartStaysUnknownEvenOnceItAppears()
    {
        RunningProgram program = RunningProgram.Remember(_folder.Combine("never.exe"));
        Assert.Null(program.AtStart);
        Assert.Equal(ProgramFileState.Unknown, program.Check());
        string path = MakeProgram("never.exe", typeof(RunningProgram));   // appearing later does not make it "replaced": nothing was known
        Assert.Equal(ProgramFileState.Unknown, program.Check());
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("app.exe")]   // not a full path: it would be read against whatever folder the process is in
    public void NoUsablePathIsAlwaysUnknown(string? path)
    {
        RunningProgram program = RunningProgram.Remember(path);
        Assert.Equal(ProgramFileState.Unknown, program.Check());
        Assert.False(program.HasBeenReplaced());
    }

    private sealed class Reader(Func<string, ProgramFileFacts?> read) : IProgramFileReader
    {
        public int Reads { get; private set; }

        public ProgramFileFacts? Read(string path)
        {
            Reads++;
            return read(path);
        }
    }

    private static readonly DateTime When = new(2026, 12, 1, 3, 4, 5, DateTimeKind.Utc);
    private const string Here = @"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe";

    [Fact]
    public void ADifferentVersionWithTheSameSizeAndTimeIsReplaced()
    {
        // an installer may give every file one fixed time, so a rebuilt file can match on size and time: the version tells
        ProgramFileFacts now = new(1000, When, "0.9.0");
        Reader reader = new(_ => now);
        RunningProgram program = RunningProgram.Remember(Here, reader);
        Assert.Equal(ProgramFileState.Unchanged, program.Check());
        now = new ProgramFileFacts(1000, When, "0.9.1");
        Assert.Equal(ProgramFileState.Replaced, program.Check());
    }

    [Fact]
    public void AFileThatCannotBeLookedAtNowIsUnknownNotReplaced()
    {
        bool fail = false;
        Reader reader = new(_ => fail ? throw new UnauthorizedAccessException() : new ProgramFileFacts(1000, When, "0.9.0"));
        RunningProgram program = RunningProgram.Remember(Here, reader);
        fail = true;
        Assert.Equal(ProgramFileState.Unknown, program.Check());
        Assert.False(program.HasBeenReplaced());
        fail = false;
        Assert.Equal(ProgramFileState.Unchanged, program.Check());   // a later look that works says so: nothing was remembered from the failure
    }

    [Fact]
    public void ARealFileWindowsWillNotShowIsUnknownNotReplaced()
    {
        string folder = Directory.CreateDirectory(_folder.Combine("current")).FullName;
        string path = Path.Combine(folder, "app.exe");
        File.Copy(typeof(RunningProgram).Assembly.Location, path);
        RunningProgram program = RunningProgram.Remember(path);
        Assert.Equal(ProgramFileState.Unchanged, program.Check());
        // no look at the file or at its folder's list, for this account: the right to change the rules back is kept
        FileSystemAccessRule noLook = new(WindowsIdentity.GetCurrent().User!, FileSystemRights.Read | FileSystemRights.ExecuteFile,
            InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Deny);
        DirectoryInfo info = new(folder);
        DirectorySecurity rules = info.GetAccessControl();
        rules.AddAccessRule(noLook);
        info.SetAccessControl(rules);
        try
        {
            // without this process's privileges: another test may have turned on the one to back up files, which no rule holds back
            (bool there, ProgramFileState found) = WithoutPrivileges.Run(() => (File.Exists(path), program.Check()));
            Assert.False(there);   // what the check used to go by
            Assert.Equal(ProgramFileState.Unknown, found);
        }
        finally
        {
            rules.RemoveAccessRule(noLook);
            info.SetAccessControl(rules);
        }
        Assert.Equal(ProgramFileState.Unchanged, program.Check());
        File.Delete(path);
        Assert.Equal(ProgramFileState.Replaced, program.Check());
        Directory.Delete(folder);
        Assert.Equal(ProgramFileState.Replaced, program.Check());   // the whole folder gone, as an upgrade leaves it for a moment
    }

    [Fact]
    public void ARealFileAnotherProgramKeepsClosedIsUnknownNotReplaced()
    {
        string path = MakeProgram("held.exe", typeof(RunningProgram));
        RunningProgram program = RunningProgram.Remember(path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(new FileInfo(path).Length, program.AtStart!.Length);   // it can be looked at, and its version cannot be read
            Assert.Equal(ProgramFileState.Unknown, program.Check());
        }
        Assert.Equal(ProgramFileState.Unchanged, program.Check());
    }

    [Fact]
    public void AnUnreadableFileAtStartIsUnknown()
    {
        Reader reader = new(_ => throw new IOException("busy"));
        RunningProgram program = RunningProgram.Remember(Here, reader);
        Assert.Null(program.AtStart);
        Assert.Equal(ProgramFileState.Unknown, program.Check());
    }

    [Fact]
    public void OneReadAtStartThenOneReadPerCheck()
    {
        Reader reader = new(_ => new ProgramFileFacts(1000, When, "0.9.0"));
        RunningProgram program = RunningProgram.Remember(Here, reader);
        Assert.Equal(1, reader.Reads);   // the start
        _ = program.Check();
        _ = program.HasBeenReplaced();
        Assert.Equal(3, reader.Reads);
    }

    [Fact]
    public void ThisProgramsOwnFileCanBeRememberedAndIsUnchanged()
    {
        // under the test host the process is dotnet's own host program: a real file, never touched
        RunningProgram program = RunningProgram.RememberThisProgram();
        Assert.Equal(ProgramFileState.Unchanged, program.Check());
    }
}
