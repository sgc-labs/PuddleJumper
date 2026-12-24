// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The file in the proxy's data folder whose name is the person's stop: while it is there, the sharing program starts no proxy and tells Windows
/// it is paused (snowflake\host\choice.go). The program makes it on a pause and deletes it on a continue. The helper makes or deletes it only while
/// the service is stopped, or about to be, so that a program put in place of an older one starts as the person left sharing. Only the word of a settings reset is cut while it may run.
/// Tests can swap this out to avoid touching ProgramData.
/// </summary>
public interface IProxyStop
{
    /// <summary>The file's content (at most <see cref="ProxyStop.MaxBytes"/>), or null when there is none.</summary>
    byte[]? Read(string root);

    /// <summary>Makes the file with this content and reads it back. Fails when the name is taken: a file that is there is never written over.</summary>
    void Make(string root, byte[] content);

    /// <summary>
    /// Makes the file say that the settings were reset (<see cref="ProxyStop.SettingsReset"/>), over what is there: the name is there at every moment. Only while
    /// the service is stopped.
    /// </summary>
    void HoldForReset(string root);

    /// <summary>
    /// Ends the wait after a settings reset: a file that says so is cut to nothing in its place, which is an ordinary stop. The name is there at every moment, so no
    /// start of the program finds none and shares by itself. A file that says anything else, or none, is left as it is.
    /// </summary>
    void EndReset(string root);

    /// <summary>Deletes the file; nothing happens when there is none.</summary>
    void Delete(string root);
}

/// <summary>What the stop file holds.</summary>
public static class ProxyStop
{
    /// <summary>The file's name in the data folder (<c>stoppedName</c> in the sharing program).</summary>
    public const string FileName = "stopped";

    /// <summary>The data folder's name in the proxy's folder.</summary>
    public const string DataFolder = "data";

    /// <summary>The most bytes the sharing program reads from the file (<c>maxStoppedSize</c>); a longer one still means stopped.</summary>
    public const int MaxBytes = 32;

    /// <summary>A stop with no time: the name alone is the state.</summary>
    public static byte[] NoTime => [];

    /// <summary>
    /// A stop made because the settings, a data limit among them, could not be read back: sharing waits for the person to look at them. The sharing
    /// program starts for nobody while the file says so: only emptying it in its place, once the settings are saved, makes it an ordinary stop.
    /// </summary>
    public static byte[] SettingsReset => Encoding.ASCII.GetBytes("settings-reset\n");

    /// <summary>Whether this is the content of a stop that waits for the settings to be saved, read as the sharing program reads it: the word and nothing else.</summary>
    public static bool IsSettingsReset(byte[]? content) => content is not null && content.AsSpan().SequenceEqual(SettingsReset);

    /// <summary>
    /// A stop the sharing program made itself (<c>lostText</c> there): with a data limit set, how much of it is used could not be read any more.
    /// The person's next start ends it. An earlier sharing program reads it as a stop with no time.
    /// </summary>
    public static byte[] TotalsLost => Encoding.ASCII.GetBytes("totals-lost\n");

    /// <summary>
    /// A person's stop whose time nobody wrote down, made when sharing they stopped under an earlier program gets the new one. The sharing program reads
    /// it as a stop with no time; the words tell it from the setup program's own stop, before the first Start (<see cref="NoTime"/>).
    /// </summary>
    public static byte[] TimeNotKnown => Encoding.ASCII.GetBytes("stopped\n");

    /// <summary>A stop made at this time, as the sharing program writes it: unix seconds in digits and a line end.</summary>
    public static byte[] Since(DateTimeOffset when) => Encoding.ASCII.GetBytes(when.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + "\n");
}

/// <summary>
/// The stop file in the proxy's real data folder. Every step uses handles that follow no link: the service can write its data folder, so a name in it
/// is never trusted to be a plain file. A new file takes the folder's permissions, which let the service delete it when the person starts sharing.
/// </summary>
public sealed class ProxyStopFile : IProxyStop
{
    // Only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the data folder, as the service's own files there are.
    private const string FileSddl = "O:BAG:SY";

    /// <inheritdoc />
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

    /// <inheritdoc />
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

    /// <inheritdoc />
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
    /// Writes the word over the file that is there; false when there is none. A link, an empty folder or another file's name, which only the service can have put there, is never
    /// written through: the name goes, and there is none. A folder with something in it stays, and the run fails. No program can start meanwhile, since its settings are not whole yet.
    /// </summary>
    internal static bool HeldInPlace(SafeNode data)
    {
        // Windows answers for a folder, or a link to one, as for a file it will not open: it is told by its entry.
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

    /// <inheritdoc />
    public void EndReset(string root)
    {
        using SafeNode folder = AdminOnly.OpenChecked(root, directory: true);
        using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
        CutInPlace(data);
    }

    /// <summary>Cuts a file that holds the word, and only such a one, to nothing. What is read and what is cut is one open file.</summary>
    internal static void CutInPlace(SafeNode data)
    {
        SafeNode file;
        try { file = SafeFs.OpenChild(data, ProxyStop.FileName, directory: false, SafeAccess.ReadWrite); }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return; }
        using (file)
        {
            if (!ProxyStop.IsSettingsReset(SafeFs.ReadHead(file, ProxyStop.MaxBytes))) { return; }
            try { SafeFs.ReplaceAll(file, ProxyStop.NoTime); }
            // Cut, and only its way to the disk failed: after a power cut the wait may be there again, which is safe. To fail here would put the old settings back with the wait over.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (StillThere(file)) { throw; }
            }
        }
    }

    private static bool StillThere(SafeNode file)
    {
        try { return SafeFs.ReadHead(file, 1).Length != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }   // not known: a save that stands beside a wait is safe, old settings with none are not
    }

    /// <inheritdoc />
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
