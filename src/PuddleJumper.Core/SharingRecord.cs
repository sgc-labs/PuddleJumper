// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The support report's part about the sharing program, read without administrator rights and written from closed lists only: of the log,
/// whole fixed lines (<see cref="HostEvent"/>) are counted and no text is copied. The crash log needs administrator rights to open, so only
/// whether there is one, and when it last changed, is noted.
/// </summary>
public static partial class SharingRecord
{
    public static string ThisPc() => Section(Gather(new WindowsServiceQuery(), SnowflakeProxy.ServiceName, SnowflakeProxy.RootPath, SnowflakeProxy.ConfPath, ReadPage, WindowsHomeNetworkBlocks.ReadState) with
    {
        UnknownError = SnowflakeServiceControl.LastUnknownError,
    });

    private static SnowflakeReading? ReadPage() => SnowflakeProxy.ReadAsync().GetAwaiter().GetResult();

    /// <summary>Throws nothing: what cannot be read is recorded as such.</summary>
    internal static SharingFacts Gather(IServiceQuery windows, string service, string root, string confPath, Func<SnowflakeReading?> page, Func<FirewallState?> firewall)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(firewall);
        bool said = true;
        ServiceStatus? status = null;
        ServiceConfig? config = null;
        try
        {
            status = windows.Status(service);
            if (status is not null) { config = windows.Config(service); }
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            said = status is not null;   // the state was read, the start type was not
        }
        SnowflakeReading? reading = null;
        try { reading = page(); }
#pragma warning disable CA1031 // a status page that does not answer, whatever the reason, is said so; the record is still made
        catch (Exception) { }
#pragma warning restore CA1031
        FirewallState? wall = null;
        try { wall = firewall(); }
#pragma warning disable CA1031 // Windows Firewall that cannot be read, whatever the reason, is said so; the record is still made
        catch (Exception) { }
#pragma warning restore CA1031
        SharingLogState state = SnowflakeLogChoice.Read(confPath) switch
        {
            SnowflakeLogChoice.Choice.Off => SharingLogState.TurnedOff,
            SnowflakeLogChoice.Choice.Unknown => SharingLogState.ChoiceNotKnown,
            _ => SharingLogState.Read,
        };
        SharingLog? log = null;
        int? crashes = null;
        DateTime? newestCrash = null;
        if (state == SharingLogState.Read)
        {
            (state, log) = ReadLog(root);
            (crashes, newestCrash) = ListCrashRecords(root);
        }
        return new SharingFacts { WindowsSaid = said, Status = status, Config = config, Firewall = wall, Reading = reading, LogState = state, Log = log, CrashRecords = crashes, NewestCrash = newestCrash };
    }

    /// <summary>
    /// From the folder's list only: administrators, SYSTEM and the service alone can open a crash log. Null if the folder cannot be
    /// listed.
    /// </summary>
    private static (int?, DateTime?) ListCrashRecords(string root)
    {
        try
        {
            // the folders are opened first through handles that follow no link; only administrators and the service may change them
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
            int count = 0;
            DateTime? newest = null;
            foreach (FileInfo file in new DirectoryInfo(Path.Join(root, "data")).EnumerateFiles())
            {
                if (file.Name is not ("crash.log" or "crash.log.1") || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length == 0) { continue; }
                count++;
                if (newest is null || file.LastWriteTimeUtc > newest) { newest = file.LastWriteTimeUtc; }
            }
            return (count, newest);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            return (0, null);
        }
#pragma warning disable CA1031 // a folder that cannot be listed is said so
        catch (Exception)
        {
            return (null, null);
        }
#pragma warning restore CA1031
    }
}
