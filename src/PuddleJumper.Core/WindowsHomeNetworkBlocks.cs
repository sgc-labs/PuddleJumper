// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The PC's home network blocks (issue #107): outbound Windows Firewall rules of this PC's own store that block one program, for every protocol and every
/// network profile, from sending to <see cref="SnowflakeProxy.HomeNetworkAddresses"/>. Made through Windows Firewall's own interface (HNetCfg.FwPolicy2),
/// with no PowerShell or netsh started. A block rule wins over Windows Firewall's rules that allow, except one set to override block rules; Windows Firewall
/// must be on, a policy can tell Windows to ignore rules made on the PC, and other programs' own filters are not ruled by it (docs/for-it-departments.md says
/// what it does not cover). Needs an elevated process to change anything; reading needs none.
/// </summary>
public sealed partial class WindowsHomeNetworkBlocks : IHomeNetworkBlocks
{
    /// <summary>
    /// Whether an exception is Windows Firewall failing (its service stopped, access refused, a value refused): late-bound COM turns the error code into the matching
    /// .NET exception (FileNotFoundException, UnauthorizedAccessException, ArgumentException) or a COMException.
    /// </summary>
    public static bool IsFirewallFailure(Exception e) => e is COMException or IOException or UnauthorizedAccessException or ArgumentException;

    private const int Outbound = 2, Block = 0, AnyProtocol = 256, AllProfiles = 0x7FFFFFFF, NotFound = unchecked((int)0x80070002);

    /// <summary>What Windows Firewall shows for the rule.</summary>
    internal const string Description = "Stops Puddle Jumper's sharing program sending anything to your home network.";

    /// <inheritdoc />
    public string? Find(string name)
    {
        CheckName(name);
        using Store store = new();
        return Find(store, name);
    }

    /// <inheritdoc />
    public void Create(string name, string exePath)
    {
        CheckName(name);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (!Path.IsPathFullyQualified(exePath) || exePath.StartsWith(@"\\", StringComparison.Ordinal) || !string.Equals(Path.GetFullPath(exePath), exePath, StringComparison.Ordinal))
        {
            throw new ArgumentException("The program's path is not a plain full path on this PC.", nameof(exePath));   // no UNC or \\?\ path, no '..', no '/'
        }
        using Store store = new();
        if (Find(store, name) is not null) { throw new InvalidOperationException("A home network block of this name exists already."); }
        object rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;
        try
        {
            dynamic r = rule;
            r.Name = name;
            r.Description = Description;
            r.ApplicationName = exePath;
            r.Protocol = AnyProtocol;
            r.Direction = Outbound;
            r.Action = Block;
            r.Profiles = AllProfiles;
            r.RemoteAddresses = SnowflakeProxy.HomeNetworkAddresses;
            r.Grouping = "Puddle Jumper";
            r.Enabled = true;
            store.Rules.Add(rule);
        }
        finally
        {
            Release(rule);
        }
    }

    /// <inheritdoc />
    public void Remove(string name)
    {
        CheckName(name);
        using Store store = new();
        for (int i = 0; i < 16 && Find(store, name) is not null; i++) { store.Rules.Remove(name); }   // a rule of the same name made twice goes too; bounded, so a store that will not let go never hangs the helper
    }

    private static string? Find(Store store, string name)
    {
        object? rule = null;
        try
        {
            try { rule = store.Rules.Item(name); }
            catch (Exception e) when (e.HResult == NotFound) { return null; }   // late-bound COM turns the error code into FileNotFoundException, not a COMException
            string? app = (string?)((dynamic)rule!).ApplicationName;
            // A rule of the name for every program has no program: it is there, and it is not ours. One saved from Windows Firewall's window may name the folder as %ProgramData%.
            return app is null ? string.Empty : Environment.ExpandEnvironmentVariables(app);
        }
        finally
        {
            Release(rule);
        }
    }

    /// <summary>Lets go of a Windows Firewall object at once, rather than whenever the garbage collector next runs (#120).</summary>
    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com)) { _ = Marshal.ReleaseComObject(com); }
    }

    /// <summary>Windows Firewall's policy and its rules, made once for a call and let go when it ends (#120).</summary>
    private sealed class Store : IDisposable
    {
        private readonly object _policy;
        private readonly object _rules;

        public Store()
        {
            _policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            try
            {
                _rules = ((dynamic)_policy).Rules;
            }
            catch
            {
                Release(_policy);
                throw;
            }
        }

        public dynamic Rules => _rules;

        public void Dispose()
        {
            Release(_rules);
            Release(_policy);
        }
    }

    private static void CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!PlainName().IsMatch(name)) { throw new ArgumentException($"Not a plain rule name: '{name}'.", nameof(name)); }
    }

    [GeneratedRegex("^SgcLabs-[A-Za-z][A-Za-z0-9_-]{0,63}(-HomeNetwork)?\\z", RegexOptions.CultureInvariant)]   // a service's name, as the speed limit's, and the rule's own end
    private static partial Regex PlainName();
}
