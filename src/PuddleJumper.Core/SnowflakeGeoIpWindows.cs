// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Reads a file only if it and every folder above it can be changed by administrators alone, each folder checked before anything in it is opened, and
/// through the handle that was checked. A link, or a path off this PC's own drives, is refused.
/// Anyone who could change the file could change what the proxy counts.
/// </summary>
public sealed class AdminOnlyFileReader : IGeoIpFileReader
{
    /// <inheritdoc />
    public byte[]? Read(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        try
        {
            using SafeNode file = AdminOnly.OpenChecked(path, directory: false, SafeAccess.Read);
            return SafeFs.ReadAll(file, GeoIpLists.MaxBytes);
        }
        catch (UnsafePathException e)
        {
            throw new UnsafePathException($"Refusing to use {path} as administrator: {e.Message}.");
        }
        catch (IOException e) when (SafeFs.IsNotThere(e))
        {
            return null;
        }
    }
}

/// <summary>
/// The country lists in the proxy's real folder, every step through handles that never follow a link. A list is made with the
/// folder's permissions (administrators change it; the proxy and the person read it). A write goes to a new file beside the list, is read back, and takes
/// the old list's place in one step (<see cref="WriteThenRename"/>), so a cut leaves the old list or the new one, whole.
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
        return file is null ? null : SafeFs.ReadAll(file, GeoIpLists.MaxBytes);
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
        if (bytes.Length > GeoIpLists.MaxBytes) { throw new ArgumentException("Not a country list.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using (OpenOrNull(folder, name, SafeAccess.None)) { }   // a list that is a link is refused here, not replaced
        SafeFs.EnablePrivileges();   // setting the owner of the new file needs them
        WriteThenRename.Replace(folder, name, bytes, SafeFs.FromSddl(FileSddl));   // read back before it takes the old one's place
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
        if (name is not (GeoIpLists.V4Name or GeoIpLists.V6Name)) { throw new ArgumentException($"Not a country list: '{name}'.", nameof(name)); }
    }
}
