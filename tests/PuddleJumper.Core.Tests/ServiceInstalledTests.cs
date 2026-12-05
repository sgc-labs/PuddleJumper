// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The check that skips the real-service cases where a service is not installed (issue #77).</summary>
public sealed class ServiceInstalledTests
{
    [Fact]
    public void AMadeUpServiceIsNotInstalled()
    {
        Assert.False(ServiceInstalled.Is("SgcNoSuchService-" + Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void AServiceThatIsAlwaysThereIsInstalled()
    {
        Assert.True(ServiceInstalled.Is("EventLog"));
        Assert.True(ServiceInstalled.Is("eventlog"));   // Windows' registry does not mind the case
    }

    [Fact]
    public void ARowForAMadeUpServiceIsSkippedWithAReason()
    {
        string name = "SgcNoSuchService-" + Guid.NewGuid().ToString("N");
        ServiceDataAttribute row = new(name);
        Assert.NotNull(row.Skip);
        Assert.Contains(name, row.Skip);
    }

    [Fact]
    public void ARowForAServiceThatIsThereIsNotSkipped()
    {
        Assert.Null(new ServiceDataAttribute("EventLog").Skip);
    }
}
