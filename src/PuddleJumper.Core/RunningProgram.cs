// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;

namespace PuddleJumper.Core;

/// <param name="Version">Empty when the file has none.</param>
public sealed record ProgramFileFacts(long Length, DateTime LastWriteUtc, string Version);

public interface IProgramFileReader
{
    /// <summary>Null when there is no such file. Throws when it cannot be looked at (no permission, the disk went away).</summary>
    ProgramFileFacts? Read(string path);
}

public sealed class DiskProgramFileReader : IProgramFileReader
{
    public ProgramFileFacts? Read(string path)
    {
        try
        {
            // FileInfo.Exists is also false for a file that cannot be looked at; this throws for one
            if (File.GetAttributes(path).HasFlag(FileAttributes.Directory)) { return null; }
            // GetVersionInfo gives an empty version, not an error, for a file that cannot be opened; this throws. Shared with all, as the
            // program itself is running.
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

public enum ProgramFileState
{
    Unchanged,

    /// <summary>The file is gone, or another one is there.</summary>
    Replaced,

    /// <summary>The file could not be looked at, at the start or now, so nothing is claimed either way.</summary>
    Unknown,
}

/// <summary>
/// Detects that the program file this run started from has been replaced, as by an upgrade in another session: its size, last-write time or
/// version differs, or the path is gone. Version is compared because an installer may give files fixed times. The person is never told on a
/// guess that a newer version is installed. Never throws.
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

    /// <summary>As given.</summary>
    public string Path { get; }

    /// <summary>Null when the file could not be looked at then.</summary>
    public ProgramFileFacts? AtStart => _atStart;

    /// <summary>Never throws: for an unreadable path every check says <see cref="ProgramFileState.Unknown"/>.</summary>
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

    public static RunningProgram RememberThisProgram() => Remember(Environment.ProcessPath);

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

    /// <summary>False for "not sure".</summary>
    public bool HasBeenReplaced() => Check() == ProgramFileState.Replaced;

    private static bool Same(ProgramFileFacts a, ProgramFileFacts b) =>
        a.Length == b.Length
        && a.LastWriteUtc == b.LastWriteUtc
        && string.Equals(a.Version, b.Version, StringComparison.Ordinal);
}
