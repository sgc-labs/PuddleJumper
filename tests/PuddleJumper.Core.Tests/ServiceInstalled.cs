// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;
using Xunit;
using Xunit.Sdk;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// Whether a service is installed on this PC, for the tests that read a real built-in service (issue #77). A Windows container has no print
/// service, so Spooler is not there; its cases are skipped with a reason rather than failed.
/// </summary>
internal static class ServiceInstalled
{
    /// <summary>True when the service's registry key exists. Only an absent key says "not installed": a key that cannot be opened for any other reason throws, so a service that is there but unreadable still fails its test.</summary>
    public static bool Is(string name)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name, writable: false);
        return key is not null;
    }
}

/// <summary>One row of a theory about a real service. The row is skipped, with the reason shown in the test run, when that service is not installed here.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class ServiceDataAttribute : DataAttribute
{
    private readonly string _name;

    public ServiceDataAttribute(string name)
    {
        _name = name;
        // A row's Skip has to be set here, at discovery. A key that exists but cannot be opened therefore throws at discovery, which is loud: it is reported as an error, never as a skip.
        if (!ServiceInstalled.Is(name)) { Skip = $"the {name} service is not installed on this PC"; }
    }

    public override IEnumerable<object[]> GetData(System.Reflection.MethodInfo testMethod)
    {
        yield return new object[] { _name };
    }
}
