// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What the file that keeps a stop says (<see cref="ProxyStop.FileName"/>).</summary>
/// <param name="There">Whether there is one: the stop then lasts, whatever restarts.</param>
/// <param name="Since">When the person stopped sharing, or null when it does not say (the setup program's own stop, before the first
/// Start).</param>
/// <param name="SettingsReset">The settings could not be read back and were set again (<see cref="ProxyStop.SettingsReset"/>).</param>
/// <param name="TimeNotKnown">A person's stop whose time nobody wrote down (<see cref="ProxyStop.TimeNotKnown"/>).</param>
/// <param name="TotalsLost">Nobody stopped it: how much of the data limit is used was lost (<see cref="ProxyStop.TotalsLost"/>).</param>
public sealed record StopFound(bool There, DateTimeOffset? Since = null, bool SettingsReset = false, bool TimeNotKnown = false, bool TotalsLost = false)
{
    /// <summary>Reads it as the person; null when it cannot be told (another Windows account's sharing, for one).</summary>
    public static StopFound? Read() => Read(SnowflakeProxy.RootPath);

    internal static StopFound? Read(string root)
    {
        try
        {
            // Opened so that the sharing program can still delete it while it is read.
            string path = Path.Join(root, ProxyStop.DataFolder, ProxyStop.FileName);
            using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
            byte[] content = SafeFs.ReadHead(file, ProxyStop.MaxBytes);
            return new StopFound(true, TimeIn(content), content.AsSpan().SequenceEqual(ProxyStop.SettingsReset), content.AsSpan().SequenceEqual(ProxyStop.TimeNotKnown),
                content.AsSpan().SequenceEqual(ProxyStop.TotalsLost));
        }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return new StopFound(false); }
#pragma warning disable CA1031 // read every few seconds: whatever goes wrong, the answer is "not known"
        catch (Exception) { return null; }
#pragma warning restore CA1031
    }

    /// <summary>
    /// The time in the file's content: unix seconds in digits. Null for anything else, and for one before 2026 or still to come, as the
    /// sharing program reads it.
    /// </summary>
    internal static DateTimeOffset? TimeIn(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        // before 2026 or past the year 9999: the sharing program takes neither for a time (stoppedFloor)
        if (!long.TryParse(Encoding.ASCII.GetString(content).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds) || seconds is < 1_767_225_600 or > 253_402_300_799) { return null; }
        DateTimeOffset at = DateTimeOffset.FromUnixTimeSeconds(seconds);
        return at <= DateTimeOffset.UtcNow ? at : null;   // the clock was ahead then
    }
}

/// <summary>
/// What Windows and sharing's folder say about a service that is there, beside its state, when the status page gives no reading.
/// </summary>
/// <param name="Closed">The settings are closed to this Windows account: it sees whether sharing is on, and no numbers but the hourly
/// ones.</param>
/// <param name="SwitchedOff">The service is switched off in Windows (start type Disabled).</param>
/// <param name="StartsSoon">Windows starts it by itself shortly.</param>
/// <param name="Stop">The stop, or null when this account cannot tell. Where the folder is closed to it, only why sharing waits for a
/// person, if it does (<see cref="SharingWaits"/>).</param>
/// <param name="SettingsDamaged">The service is stopped and its settings file is gone or is no settings file, so it cannot start.</param>
/// <param name="NobodyNamed">No account sees the numbers and settings. Looked at only where they are closed to this one; false when Windows
/// does not say.</param>
/// <param name="NoIdentity">The service is stopped and has no identity of its own, so it cannot share
/// (<see cref="ServiceConfig.HasIdentity"/>).</param>
/// <param name="Numbers">The hourly numbers, read only where the folder is closed to this account and the service is on.</param>
/// <param name="NoPlaceForNumbers">There is no key for the hourly numbers, so none will come. Looked at only where they are read.</param>
/// <param name="KeepsStops">The service's rules show that the program in use keeps a stop through a restart. Looked at only where the folder
/// is closed to this account, which can see no more of the program.</param>
public sealed record ServiceDetails(bool Closed = false, bool SwitchedOff = false, bool StartsSoon = false, StopFound? Stop = null, bool SettingsDamaged = false, bool NobodyNamed = false, bool NoIdentity = false, SharedNumbers? Numbers = null,
    bool NoPlaceForNumbers = false, bool KeepsStops = false)
{
    /// <summary>Nothing more is known.</summary>
    public static ServiceDetails None { get; } = new();
}

public static partial class SnowflakeServiceControl
{
    /// <summary>
    /// What more there is to know about the service after a look (<see cref="ProbeAsync(string, CancellationToken)"/>) found it in this
    /// state. Nothing for one that is not there.
    /// </summary>
    public static async Task<ServiceDetails> DetailsAsync(ControlResult probed, CancellationToken cancel = default)
    {
        if (probed is not (ControlResult.Done or ControlResult.Paused or ControlResult.NotRunning or ControlResult.Changing)) { return ServiceDetails.None; }
        bool stopped = probed == ControlResult.NotRunning;
        bool off = stopped && await IsSwitchedOffAsync(cancel: cancel).ConfigureAwait(false);
        bool soon = stopped && !off && await StartsByItselfSoonAsync(cancel: cancel).ConfigureAwait(false);
        bool bare = stopped && await HasNoIdentityAsync(ThisPc, SnowflakeProxy.ServiceName, cancel).ConfigureAwait(false);
        return await Task.Run(() =>
        {
            bool closed = SnowflakeProxy.SettingsRefused();
            return new ServiceDetails(closed, off, soon, !closed ? StopFound.Read() : probed == ControlResult.Paused ? SharingWaits.Read() : null, stopped && !closed && SnowflakeProxy.SettingsDamaged(), closed && NobodyNamed(() => WindowsServiceQuery.Rules(SnowflakeProxy.ServiceName)),
                bare, closed && probed == ControlResult.Done ? SharedNumbers.Read() : null, closed && probed == ControlResult.Done && !SharedNumbers.HasAPlace(),
                closed && KeepsStops(() => WindowsServiceQuery.Rules(SnowflakeProxy.ServiceName)));
        }, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether the service's rules let everyone signed in start it. A set-up or an update writes that rule once its own program is in use,
    /// and the first version that wrote it was also the first whose program keeps a stop.
    /// </summary>
    internal static bool KeepsStops(Func<string?> rules)
    {
        try { return rules()?.Contains(ServiceSddl.EveryoneRule, StringComparison.Ordinal) is true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>Whether the service's rules name no person's account. False when there are none to read or they cannot be read.</summary>
    internal static bool NobodyNamed(Func<string?> rules)
    {
        try { return rules() is { } sddl && ServiceSddl.PeopleNamed(sddl).Count == 0; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException) { return false; }
    }
}
