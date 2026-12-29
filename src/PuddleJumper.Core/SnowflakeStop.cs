// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The file in the proxy's data folder whose name is the person's stop: while it is there, the sharing program starts no proxy and tells
/// Windows it is paused (snowflake\host\choice.go). The program makes it on a pause and deletes it on a continue. The helper does so only
/// while the service is stopped, or about to be, so that a new program starts as the person left sharing. Only the word of a settings reset
/// is cut while it may run.
/// </summary>
public interface IProxyStop
{
    /// <summary>At most <see cref="ProxyStop.MaxBytes"/> of it; null when there is none.</summary>
    byte[]? Read(string root);

    /// <summary>Makes the file and reads it back. Fails when one is there: it is never written over.</summary>
    void Make(string root, byte[] content);

    /// <summary>
    /// Makes the file say that the settings were reset, over what is there: the name is there at every moment. Only while the service is
    /// stopped.
    /// </summary>
    void HoldForReset(string root);

    /// <summary>
    /// Ends the wait after a settings reset: a file that says so is cut to nothing, which is an ordinary stop. The name is there at every
    /// moment, so no start of the program finds none and shares by itself. Any other file is left as it is.
    /// </summary>
    void EndReset(string root);

    /// <summary>Nothing happens when there is none.</summary>
    void Delete(string root);
}

public static class ProxyStop
{
    /// <summary><c>stoppedName</c> in the sharing program.</summary>
    public const string FileName = "stopped";

    public const string DataFolder = "data";

    /// <summary>The most the sharing program reads (<c>maxStoppedSize</c>); a longer file still means stopped.</summary>
    public const int MaxBytes = 32;

    /// <summary>A stop with no time: the name alone is the state.</summary>
    public static byte[] NoTime => [];

    /// <summary>
    /// The settings, a data limit among them, could not be read back: the sharing program starts for nobody until the file is emptied in
    /// its place, once the person has saved them.
    /// </summary>
    public static byte[] SettingsReset => Encoding.ASCII.GetBytes("settings-reset\n");

    /// <summary>The word and nothing else, as the sharing program reads it.</summary>
    public static bool IsSettingsReset(byte[]? content) => content is not null && content.AsSpan().SequenceEqual(SettingsReset);

    /// <summary>
    /// Made by the sharing program itself (<c>lostText</c> there): with a data limit set, how much of it is used could not be read any
    /// more. The person's next start ends it. An earlier program reads it as a stop with no time.
    /// </summary>
    public static byte[] TotalsLost => Encoding.ASCII.GetBytes("totals-lost\n");

    /// <summary>
    /// A person's stop whose time nobody wrote down, made when sharing they stopped under an earlier program gets the new one. The sharing
    /// program reads it as a stop with no time; the word tells it from setup's own stop before the first Start (<see cref="NoTime"/>).
    /// </summary>
    public static byte[] TimeNotKnown => Encoding.ASCII.GetBytes("stopped\n");

    /// <summary>As the sharing program writes it: unix seconds and a line end.</summary>
    public static byte[] Since(DateTimeOffset when) => Encoding.ASCII.GetBytes(when.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "\n");
}

/// <summary>
/// The stop file on the real disk, by handles that follow no link: the service can write its data folder, so a name in it is never trusted
/// to be a plain file. A new file takes the folder's permissions, which let the service delete it when the person starts sharing.
/// </summary>
public sealed class ProxyStopFile : IProxyStop
{
    // only the owner is set (administrators, not whoever runs this): the permissions are inherited from the data folder
    private const string FileSddl = "O:BAG:SY";

    public byte[]? Read(string root)
    {
        using SafeNode folder = AdminOnly.OpenChecked(root, directory: true);   // only administrators can change it, all the way up
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        try
        {
            using SafeNode file = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false, SafeAccess.Read);
            return SafeFs.ReadHead(file, ProxyStop.MaxBytes);   // a longer file still means stopped; its start is all that is kept
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return null;
        }
    }

    public void Make(string root, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > ProxyStop.MaxBytes) { throw new ArgumentException("Not a stop file of this size.", nameof(content)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        SafeFs.EnablePrivileges();   // setting the owner of a new file needs them
        using SafeNode file = SafeFs.CreateChild(data, ProxyStop.FileName, directory: false, SafeFs.FromSddl(FileSddl));
        if (content.Length != 0) { SafeFs.ReplaceAll(file, content); }
        if (!SafeFs.ReadAll(file, ProxyStop.MaxBytes).AsSpan().SequenceEqual(content)) { throw new IOException("The stop was not written as given."); }
    }

    public void HoldForReset(string root)
    {
        using (SafeNode folder = AdminOnly.OpenChecked(root, directory: true))
        using (SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true))
        {
            if (HeldInPlace(data)) { return; }
        }
        Make(root, ProxyStop.SettingsReset);
    }

    /// <summary>
    /// Writes the word over the file that is there; false when there is none. A link, an empty folder or another file's name, which only
    /// the service can have put there, is never written through: it goes. A folder with something in it stays, and the run fails. No
    /// program can start meanwhile, since its settings are not whole yet.
    /// </summary>
    internal static bool HeldInPlace(SafeNode data)
    {
        // Windows answers for a folder, or a link to one, as for a file it will not open, so its entry is looked at.
        if (SafeFs.ListChildren(data).Any(e => string.Equals(e.Name, ProxyStop.FileName, StringComparison.OrdinalIgnoreCase) && (e.IsDirectory || e.IsLink)))
        {
            SafeFs.DeleteChild(data, ProxyStop.FileName);
            return false;
        }
        try
        {
            using SafeNode file = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false, SafeAccess.ReadWrite);
            if (ProxyStop.IsSettingsReset(SafeFs.ReadHead(file, ProxyStop.MaxBytes))) { return true; }
            SafeFs.ReplaceAll(file, ProxyStop.SettingsReset);
            return ProxyStop.IsSettingsReset(SafeFs.ReadHead(file, ProxyStop.MaxBytes)) ? true : throw new IOException("The stop was not written as given.");
        }
        catch (UnsafePathException)
        {
            SafeFs.DeleteChild(data, ProxyStop.FileName);
            return false;
        }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return false; }
    }

    public void EndReset(string root)
    {
        using SafeNode folder = AdminOnly.OpenChecked(root, directory: true);
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        CutInPlace(data);
    }

    /// <summary>Cuts only a file that holds the word. What is read and what is cut is one open file.</summary>
    internal static void CutInPlace(SafeNode data)
    {
        SafeNode file;
        try { file = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false, SafeAccess.ReadWrite); }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return; }
        using (file)
        {
            if (!ProxyStop.IsSettingsReset(SafeFs.ReadHead(file, ProxyStop.MaxBytes))) { return; }
            try { SafeFs.ReplaceAll(file, ProxyStop.NoTime); }
            // Only its way to the disk failed: after a power cut the wait may be there again, which is safe. To fail here would put the old
            // settings back with the wait over.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (StillThere(file)) { throw; }
            }
        }
    }

    private static bool StillThere(SafeNode file)
    {
        try { return SafeFs.ReadHead(file, 1).Length != 0; }
        // not known: a save that stands beside a wait is safe, old settings with none are not
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Delete(string root)
    {
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        try
        {
            SafeFs.DeleteChild(data, ProxyStop.FileName);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // already gone
        }
    }
}
