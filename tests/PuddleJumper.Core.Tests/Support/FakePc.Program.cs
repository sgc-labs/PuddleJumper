// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The sharing program in the fake proxy's folder, with the two names it has beside itself while it is replaced.</summary>
internal sealed partial class FakePc : IProxyProgram
{
    /// <summary>The nth rename of the program (counting from 1) fails, after the ones before it were made; 0 for none.</summary>
    public int FailProgramRenameNumber { get; set; }

    /// <summary>Every rename of the program is made, and then reported as failed.</summary>
    public bool ProgramRenameFailsOnceMade { get; set; }

    /// <summary>Writing the new program fails (after the file is made, as a full disk would).</summary>
    public bool FailProgramWrite { get; set; }

    /// <summary>Deleting the old program or the new one fails.</summary>
    public bool FailProgramDelete { get; set; }

    /// <summary>A program that does not answer when the service starts with it; null for none.</summary>
    public byte[]? BrokenProgram { get; set; }

    /// <summary>A pause the service accepts and never shows as paused.</summary>
    public bool PauseNeverShows { get; set; }

    public int ProgramRenames { get; private set; }

    /// <summary>Runs just after the new program is written (something else reaching the folder meanwhile).</summary>
    public Action? AfterProgramWrite { get; set; }

    /// <summary>Where the program really is when a test uses real files: what the service would run (null to use the fake folder).</summary>
    public Func<byte[]?>? ProgramInUseOverride { get; set; }

    private string _runsFrom = SnowflakeLayout.ExeName;

    /// <summary>The name the program that runs has now, or null while none does. As Windows: it keeps running when it is renamed.</summary>
    public string? RunsFrom => ServiceState is not (null or "STOPPED") || _unseen > 0 ? _runsFrom : null;

    /// <summary>A run cut short left the earlier program running under the name it was moved to.</summary>
    public void RunsMovedAside() => _runsFrom = SnowflakeLayout.OldExeName;

    /// <summary>A file that a program which is not the service has open.</summary>
    public string? ScannedProgram { get; set; }

    /// <summary>The program in use (what is in the folder under its own name).</summary>
    public byte[]? ProgramInUse => ProgramInUseOverride is { } over ? over() : Folder is not null && Folder.TryGetValue(SnowflakeLayout.ExeName, out byte[]? bytes) ? bytes : null;

    public bool Exists(string root, string name) => Folder is not null && FolderRoot == root && Folder.ContainsKey(name);

    void IProxyProgram.Write(string root, string name, byte[] bytes)
    {
        Log.Add("program write " + name);
        Assert.Equal(SnowflakeLayout.NewExeName, name);   // the program that runs is never written in place
        Folder![name] = FailProgramWrite ? bytes[..(bytes.Length / 2)] : bytes;
        if (FailProgramWrite) { throw new IOException("disk full"); }
        AfterProgramWrite?.Invoke();
    }

    public void Rename(string root, string from, string newName, bool replace = true)
    {
        if (from == SnowflakeLayout.ExeName && ProgramMoving is { } moving) { ProgramMoving = null; moving(); }
        ProgramRenames++;
        Log.Add($"program rename {from} {newName}");
        if (ProgramRenames == FailProgramRenameNumber) { throw new IOException("in use"); }
        if (replace && newName == RunsFrom) { throw new UnauthorizedAccessException("a program that runs is not replaced"); }
        if (!replace && Folder!.ContainsKey(newName)) { throw new IOException("already there"); }
        if (!Folder!.Remove(from, out byte[]? bytes)) { throw new FileNotFoundException(from); }
        Folder[newName] = bytes;   // what was at the new name is replaced
        if (from == RunsFrom) { _runsFrom = newName; }
        if (ProgramRenameFailsOnceMade) { throw new IOException("the handle could not be closed"); }
    }

    void IProxyProgram.Delete(string root, string name)
    {
        Log.Add("program delete " + name);
        if (FailProgramDelete || name == ScannedProgram) { throw new IOException("in use"); }
        if (name == RunsFrom) { throw new UnauthorizedAccessException("a program that runs is not deleted"); }
        _ = Folder?.Remove(name);
    }

    bool IProxyProgram.IsInUse(string root, string name) => Folder?.ContainsKey(name) == true && (name == RunsFrom || name == ScannedProgram);
}
