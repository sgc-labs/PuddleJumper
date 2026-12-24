// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The service behind Windows Firewall. While it is stopped no rule can be read or made: Windows answers 0x800706D9 (EPT_S_NOT_REGISTERED).
/// That number has other causes too, so the service itself is asked before it is named. Any account may ask.
/// </summary>
internal static class FirewallService
{
    /// <summary>Its name ("Windows Defender Firewall" in the list of services; Microsoft Learn, "Windows Firewall").</summary>
    internal const string Name = "MpsSvc";

    /// <summary>
    /// True only when Windows says that the service is stopped, or that there is none. One that is starting, or that Windows does not tell
    /// of, is not called stopped.
    /// </summary>
    internal static bool IsStopped(IServiceQuery services)
    {
        try { return services.Status(Name) is null or { State: 1 }; }
        catch (Win32Exception) { return false; }
    }

    /// <summary>
    /// The look for the home network block among an operation's checks, before anything is changed. Where Windows Firewall fails because
    /// its service is stopped, it refuses with a reason of its own (<see cref="ElevatedWhy.FirewallServiceStopped"/>); any other failure
    /// passes on.
    /// </summary>
    /// <returns>As <see cref="IHomeNetworkBlocks.Find"/>.</returns>
    internal static string? FindBlock(IHomeNetworkBlocks blocks, string service, IServiceQuery services)
    {
        try { return blocks.Find(SnowflakeProxy.HomeNetworkBlockName(service)); }
        catch (Exception e) when (WindowsHomeNetworkBlocks.IsFirewallFailure(e) && IsStopped(services)) { throw new ElevatedRefusal(ElevatedWhy.FirewallServiceStopped); }
    }
}
