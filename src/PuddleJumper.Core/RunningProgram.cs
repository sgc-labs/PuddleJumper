// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;

namespace PuddleJumper.Core;

/// <summary>What is known of a program's file: how long it is, when it was last written and which version it says it is.</summary>
/// <param name="Length">The file's size in bytes.</param>
/// <param name="LastWriteUtc">When the file was last written, in UTC.</param>
/// <param name="Version">The version the file says it is (its file version, then its product version), or an empty text when it says none.</param>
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
        FileInfo file = new(path);
        if (!file.Exists) { return null; }
        long length = file.Length;
        DateTime written = file.LastWriteTimeUtc;
        FileVersionInfo version = FileVersionInfo.GetVersionInfo(path);
        string text = !string.IsNullOrEmpty(version.FileVersion) ? version.FileVersion : version.ProductVersion ?? string.Empty;
        return new ProgramFileFacts(length, written, text);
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
/// Notices that the program file this run started from has since been replaced by another (issue sgc-labs/Chappaai#225): an upgrade that ran while the app was open
/// in somebody else's session puts a newer version where the running one was, and the running one cannot do what it was asked any more. The
/// identity taken at the start is the file's size, its last-write time and its version; the file is replaced when its path is missing now (an
/// upgrade replaces the whole <c>current</c> folder, and a running program can be renamed away or kept by Windows, never overwritten) or when
/// any of the three differs. The version is in because an installer may give files fixed times, so a new build of the same size could pass on
/// size and time alone. A file that cannot be looked at is never called replaced: the answer is <see cref="ProgramFileState.Unknown"/>, so
/// the person is never told a newer version is installed on a guess.
/// <para>Cheap (one look at the file), never throws, and does nothing until asked.</para>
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

    /// <summary>Remembers the file at <paramref name="path"/> as it is now. Never throws: a path that cannot be looked at gives a detector that always says Unknown.</summary>
    /// <param name="path">The program's own file (its full path).</param>
    /// <param name="reader">How to look at the file; the real disk when omitted.</param>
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
