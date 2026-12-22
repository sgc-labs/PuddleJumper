// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;

namespace PuddleJumper.Core;

/// <summary>Size, last-write time (UTC) and version of a program file. Version is empty when the file has none.</summary>
public sealed record ProgramFileFacts(long Length, DateTime LastWriteUtc, string Version);

/// <summary>Looks at a program's file (replaceable in tests, so the detector can be driven through every case).</summary>
public interface IProgramFileReader
{
    /// <summary>The facts of the file at <paramref name="path"/>, or null when there is no such file. Throws when it cannot be looked at (no permission, the disk went away).</summary>
    ProgramFileFacts? Read(string path);
}

/// <summary>The real disk: one look at the file's size and time, and one at its version resource.</summary>
public sealed class DiskProgramFileReader : IProgramFileReader
{
    /// <inheritdoc />
    public ProgramFileFacts? Read(string path)
    {
        try
        {
            // FileInfo.Exists is also false for a file that cannot be looked at: this throws for one, and says which it is
            if (File.GetAttributes(path).HasFlag(FileAttributes.Directory)) { return null; }
            // and the version of a file that cannot be opened is given as empty, not as an error: opening it throws. The program itself is running, so
            // nothing is asked of the others that have it open
            using FileStream opened = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            FileInfo file = new(path);
            long length = file.Length;
            DateTime written = file.LastWriteTimeUtc;
            FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
            string text = !string.IsNullOrEmpty(version.FileVersion) ? version.FileVersion : version.ProductVersion ?? string.Empty;
            return new ProgramFileFacts(length, written, text);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }
}

/// <summary>What <see cref="RunningProgram.Check"/> found.</summary>
public enum ProgramFileState
{
    /// <summary>The file at the path is the one that was running at the start.</summary>
    Unchanged,

    /// <summary>The file at the path is no longer the one that was running at the start: it is gone, or another one is there.</summary>
    Replaced,

    /// <summary>Nothing can be said: the file could not be looked at (at the start or now), so nothing is claimed either way.</summary>
    Unknown,
}

/// <summary>
/// Detects that the program file this run started from has been replaced, for example by an upgrade run in another session.
/// At start it records the file's size, last-write time and version; the file counts as replaced if any one differs or the path is gone.
/// A missing path means replaced: an upgrade replaces the whole <c>current</c> folder, and Windows lets a running program be renamed away or kept, never overwritten.
/// Version is compared because an installer may give files fixed times, so a new build of the same size could pass on size and time alone.
/// A file that cannot be read gives <see cref="ProgramFileState.Unknown"/>, so the user is never told a newer version is installed on a guess.
/// Does one file lookup, only when asked, and never throws.
/// </summary>
public sealed class RunningProgram
{
    private readonly IProgramFileReader _reader;
    private readonly ProgramFileFacts? _atStart;

    private RunningProgram(string path, IProgramFileReader reader, ProgramFileFacts? atStart)
    {
        Path = path;
        _reader = reader;
        _atStart = atStart;
    }

    /// <summary>The path the program was started from, as given.</summary>
    public string Path { get; }

    /// <summary>What the file was at the start, or null when it could not be looked at then (every check then says <see cref="ProgramFileState.Unknown"/>).</summary>
    public ProgramFileFacts? AtStart => _atStart;

    /// <summary>Records the file at <paramref name="path"/> as it is now. Never throws: an unreadable path gives a detector that always says Unknown.</summary>
    public static RunningProgram Remember(string? path, IProgramFileReader? reader = null)
    {
        reader ??= new DiskProgramFileReader();
        string full = path ?? string.Empty;
        ProgramFileFacts? facts = null;
        if (!string.IsNullOrWhiteSpace(full) && System.IO.Path.IsPathFullyQualified(full))
        {
            try { facts = reader.Read(full); }
            catch (Exception e) when (e is not OutOfMemoryException) { facts = null; }
        }
        return new RunningProgram(full, reader, facts);
    }

    /// <summary>Remembers this process's own program file (<see cref="Environment.ProcessPath"/>).</summary>
    public static RunningProgram RememberThisProgram() => Remember(Environment.ProcessPath);

    /// <summary>Looks at the file now and says whether it is still the one that was running at the start.</summary>
    public ProgramFileState Check()
    {
        if (_atStart is null) { return ProgramFileState.Unknown; }
        try
        {
            ProgramFileFacts? now = _reader.Read(Path);
            if (now is null) { return ProgramFileState.Replaced; }
            return Same(_atStart, now) ? ProgramFileState.Unchanged : ProgramFileState.Replaced;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return ProgramFileState.Unknown;
        }
    }

    /// <summary>True only when the file is known to have been replaced (false for "not sure").</summary>
    public bool HasBeenReplaced() => Check() == ProgramFileState.Replaced;

    private static bool Same(ProgramFileFacts a, ProgramFileFacts b) =>
        a.Length == b.Length
        && a.LastWriteUtc == b.LastWriteUtc
        && string.Equals(a.Version, b.Version, StringComparison.Ordinal);
}
