// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The PC's speed limits: Windows QoS policies in the local policy store, through the same management interface Windows' own
/// NetQos commands use (no PowerShell is started, so nothing in the process's environment can change what runs). Only policies
/// of this PC's own store are ever read or changed, never one a domain sets under the same name. Needs an elevated process to change anything.
/// </summary>
public sealed partial class WindowsSpeedLimits : ISpeedLimits
{
    private const string Scope = @"\\.\root\StandardCimv2", Class = "MSFT_NetQosPolicySettingData", LocalStore = "GPO:localhost";

    /// <summary>Whether this is Windows' speed limit management failing to answer, rather than a fault here.</summary>
    public static bool IsLookupFailure(Exception e) => e is ManagementException or COMException or UnauthorizedAccessException;

    /// <inheritdoc />
    public SpeedLimit? Find(string name)
    {
        using ManagementObject? policy = Get(name);
        return policy is null ? null : new SpeedLimit((string?)policy["AppPathNameMatchCondition"] ?? string.Empty, Convert.ToInt64(policy["ThrottleRateAction"], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <inheritdoc />
    public void Create(string name, string exePath, long bitsPerSecond)
    {
        CheckName(name);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitsPerSecond);
        if (Find(name) is not null) { throw new InvalidOperationException("A speed limit of this name exists already."); }
        ManagementScope scope = Connect();
        using ManagementClass cls = new(scope, new ManagementPath(Class), null);
        using ManagementObject made = cls.CreateInstance();
        made["InstanceID"] = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}\\" + name + "\\" + LocalStore;   // Windows replaces the store's part
        made["Name"] = name;
        made["ElementName"] = name;
        made["AppPathNameMatchCondition"] = exePath;
        made["ThrottleRateAction"] = bitsPerSecond;
        made.Put(new PutOptions { Type = PutType.CreateOnly });
    }

    /// <inheritdoc />
    public void SetRate(string name, long bitsPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bitsPerSecond);
        using ManagementObject policy = Get(name) ?? throw new InvalidOperationException("There is no speed limit of this name.");
        policy["ThrottleRateAction"] = bitsPerSecond;
        policy.Put();
    }

    /// <inheritdoc />
    public void Remove(string name)
    {
        using ManagementObject? policy = Get(name);
        policy?.Delete();
    }

    private static ManagementObject? Get(string name)
    {
        CheckName(name);
        ManagementScope scope = Connect();
        using ManagementObjectSearcher searcher = new(scope, new ObjectQuery($"SELECT * FROM {Class} WHERE Name = '{name}'"));   // the name is a checked plain name: nothing to escape
        ManagementObject? found = null;
        using ManagementObjectCollection all = searcher.Get();
        foreach (ManagementBaseObject candidate in all)
        {
            ManagementObject policy = (ManagementObject)candidate;
            string id = (string?)policy["InstanceID"] ?? string.Empty;
            if (found is null && id.EndsWith("\\" + LocalStore, StringComparison.Ordinal) && string.Equals((string?)policy["Name"], name, StringComparison.Ordinal)) { found = policy; }
            else { policy.Dispose(); }
        }
        return found;
    }

    private static ManagementScope Connect()
    {
        ManagementScope scope = new(Scope);
        scope.Connect();
        return scope;
    }

    private static void CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!PlainName().IsMatch(name)) { throw new ArgumentException($"Not a plain speed limit name: '{name}'.", nameof(name)); }
    }

    [GeneratedRegex("^SgcLabs-[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
