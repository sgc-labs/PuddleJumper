// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;

namespace Midway.Core;

/// <summary>
/// A file read from a place only administrators can change: the file and every folder above it, checked, then opened through a
/// handle that refuses links. Whoever can change the file could change what the proxy counts, so nothing else is read.
/// </summary>
public sealed class AdminOnlyFileReader : IGeoIpFileReader
{
    /// <inheritdoc />
    public byte[]? Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            _ = File.GetAttributes(path);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        if (AdminOnly.CheckChain(path) is { } reason) { throw new UnsafePathException($"Refusing to use {path} as administrator: {reason}."); }
        using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
        return SafeFs.ReadAll(file, GeoIpLists.MostBytes);
    }
}

/// <summary>
/// The country lists in the proxy's real folder, every step through handles that never follow a link. A list is made with the
/// folder's permissions (administrators change it; the proxy and the person read it), and a write is read back before it counts.
/// </summary>
public sealed class ProxyLists : IProxyLists
{
    // Only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder, as setup's own files are.
    private const string FileSddl = "O:BAG:SY";

    /// <inheritdoc />
    public byte[]? Read(string root, string name)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.Read);
        return file is null ? null : SafeFs.ReadAll(file, GeoIpLists.MostBytes);
    }

    /// <inheritdoc />
    public byte[]? ReadHead(string root, string name, int count)
    {
        RequireName(name);
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode? file = OpenOrNull(folder, name, SafeAccess.Read);
        return file is null ? null : SafeFs.ReadHead(file, count);
    }

    /// <inheritdoc />
    public void Write(string root, string name, byte[] bytes)
    {
        RequireName(name);
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > GeoIpLists.MostBytes) { throw new ArgumentException("Not a country list.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        SafeNode? existing = OpenOrNull(folder, name, SafeAccess.ReadWrite);
        if (existing is null) { SafeFs.EnablePrivileges(); }   // setting the owner of a new file needs them; replacing one does not
        using SafeNode file = existing ?? SafeFs.CreateChild(folder, name, directory: false, SafeFs.FromSddl(FileSddl));
        SafeFs.ReplaceAll(file, bytes);
        if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException($"{name} was not written as given."); }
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
        catch (Exception e) when (IsNotThere(e))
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
        catch (Exception e) when (IsNotThere(e))
        {
            return null;
        }
    }

    private static bool IsNotThere(Exception e) =>
        e is FileNotFoundException or DirectoryNotFoundException or IOException { InnerException: Win32Exception { NativeErrorCode: 2 or 3 } };   // SafeFs reports "not there" as error 2 or 3

    private static void RequireName(string name)
    {
        if (name is not (GeoIpLists.V4Name or GeoIpLists.V6Name)) { throw new ArgumentException($"Not a country list: '{name}'.", nameof(name)); }
    }
}
