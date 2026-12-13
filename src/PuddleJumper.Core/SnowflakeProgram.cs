// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The sharing program in the proxy's folder, and the two names it has beside itself while it is replaced (<see cref="SnowflakeLayout.NewExeName"/>
/// and <see cref="SnowflakeLayout.OldExeName"/>), so the update can be tested without touching ProgramData. Only these three names are ever used.
/// </summary>
public interface IProxyProgram
{
    /// <summary>The whole file (at most 64 MB), or null when there is none.</summary>
    byte[]? Read(string root, string name);

    /// <summary>True when there is a file of this name.</summary>
    bool Exists(string root, string name);

    /// <summary>Makes the file with the folder's permissions, or replaces the whole content of the one that is there, and reads it back before it counts. Only the new name is ever written: the program that runs is never changed in place.</summary>
    void Write(string root, string name, byte[] bytes);

    /// <summary>Renames a file to another of the three names in one step, replacing the file that has that name (if any), or with <paramref name="replace"/> false failing when there is one.</summary>
    void Rename(string root, string from, string newName, bool replace = true);

    /// <summary>Deletes the file; nothing happens when there is none.</summary>
    void Delete(string root, string name);
}

/// <summary>
/// The sharing program in the proxy's real folder, every step through handles that never follow a link. A file is made with the folder's
/// permissions (administrators change it; the service and the person read and run it), and a write is read back before it counts.
/// </summary>
public sealed class ProxyProgramFiles : IProxyProgram
{
    /// <summary>The most bytes the program may have.</summary>
    public const int MostBytes = 64 * 1024 * 1024;

    // Only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder, as setup's own files are.
    private const string FileSddl = "O:BAG:SY";

    /// <inheritdoc />
    public byte[]? Read(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.Read);
        return file is null ? null : SafeFs.ReadAll(file, MostBytes);
    }

    /// <inheritdoc />
    public bool Exists(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.None);
        return file is not null;
    }

    /// <inheritdoc />
    public void Write(string root, string name, byte[] bytes)
    {
        if (name != SnowflakeLayout.NewExeName) { throw new ArgumentException($"Only {SnowflakeLayout.NewExeName} is written: '{name}'.", nameof(name)); }
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MostBytes) { throw new ArgumentException("Not a program of this size.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        SafeNode? existing = OpenOrNull(folder, name, SafeAccess.ReadWrite);
        if (existing is null) { SafeFs.EnablePrivileges(); }   // setting the owner of a new file needs them; replacing one does not
        using SafeNode file = existing ?? SafeFs.CreateChild(folder, name, directory: false, SafeFs.FromSddl(FileSddl));
        SafeFs.ReplaceAll(file, bytes);
        if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException("The new program was not written as given."); }
    }

    /// <inheritdoc />
    public void Rename(string root, string from, string newName, bool replace = true)
    {
        RequireName(from);
        RequireName(newName);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        SafeFs.RenameChild(folder, from, newName, replace);
    }

    /// <inheritdoc />
    public void Delete(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        try
        {
            SafeFs.DeleteChild(folder, name);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // already gone
        }
    }

    private static SafeNode? OpenOrNull(SafeNode folder, string name, SafeAccess access)
    {
        try
        {
            return SafeFs.OpenChild(folder, name, directory: false, access);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return null;
        }
    }

    private static void RequireName(string name)
    {
        if (name is not (SnowflakeLayout.ExeName or SnowflakeLayout.NewExeName or SnowflakeLayout.OldExeName)) { throw new ArgumentException($"Not a name the program has: '{name}'.", nameof(name)); }
    }
}
