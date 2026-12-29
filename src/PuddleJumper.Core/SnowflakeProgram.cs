// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The sharing program in the proxy's folder, and the two names it has beside itself during an update
/// (<see cref="SnowflakeLayout.NewExeName"/>, <see cref="SnowflakeLayout.OldExeName"/>). No other name is ever used.
/// </summary>
public interface IProxyProgram
{
    /// <summary>At most 64 MB; null when there is none.</summary>
    byte[]? Read(string root, string name);

    bool Exists(string root, string name);

    /// <summary>
    /// True while a program has the file open so that it cannot be written. One that runs always has its own, by whatever name it was moved
    /// to.
    /// </summary>
    bool IsInUse(string root, string name);

    /// <summary>Writes the new name, the only one written, with the folder's permissions, and reads it back.</summary>
    void Write(string root, string name, byte[] bytes);

    /// <summary>In one step. With <paramref name="replace"/> false it fails when there is a file of that name.</summary>
    void Rename(string root, string from, string newName, bool replace = true);

    /// <summary>Nothing happens when there is none.</summary>
    void Delete(string root, string name);
}

/// <summary>
/// By handles that do not follow links. New files take the folder's permissions: administrators change them; the service and the person
/// read and run them.
/// </summary>
public sealed class ProxyProgramFiles : IProxyProgram
{
    public const int MaxBytes = 64 * 1024 * 1024;

    // Only the owner is set (administrators, not whoever runs this): the permissions are inherited from the folder.
    private const string FileSddl = "O:BAG:SY";

    public byte[]? Read(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.Read);
        return file is null ? null : SafeFs.ReadAll(file, MaxBytes);
    }

    public bool Exists(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.None);
        return file is not null;
    }

    public bool IsInUse(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        try
        {
            using SafeNode? file = OpenOrNull(folder, name, SafeAccess.ReadWrite);
            return false;
        }
        catch (Exception e) when (KeptSharing.IsHeld(e)) { return true; }
        catch (Exception e) when (KeptSharing.IsDenied(e)) { return false; }   // not known: as before it could be asked
    }

    public void Write(string root, string name, byte[] bytes)
    {
        if (name != SnowflakeLayout.NewExeName) { throw new ArgumentException($"Only {SnowflakeLayout.NewExeName} is written: '{name}'.", nameof(name)); }
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MaxBytes) { throw new ArgumentException("Not a program of this size.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        SafeNode? existing = OpenOrNull(folder, name, SafeAccess.ReadWrite);
        if (existing is null) { SafeFs.EnablePrivileges(); }   // setting the owner of a new file needs them; replacing one does not
        using SafeNode file = existing ?? SafeFs.CreateChild(folder, name, directory: false, SafeFs.FromSddl(FileSddl));
        SafeFs.ReplaceAll(file, bytes);
        if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException("The new program was not written as given."); }
    }

    public void Rename(string root, string from, string newName, bool replace = true)
    {
        RequireName(from);
        RequireName(newName);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        SafeFs.RenameChild(folder, from, newName, replace);
    }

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
