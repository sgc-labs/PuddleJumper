// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;

namespace PuddleJumper.Core.Tests;

/// <summary>Making and removing Snowflake's event log source, under a key of the test's own in place of the machine's.</summary>
public sealed class RegistryEventSourcesTests : IDisposable
{
    private const string Name = "SgcSnowflake";
    private const string Sources = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\";
    private readonly string _path = @"Software\PuddleJumperTests-" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _hive;

    public RegistryEventSourcesTests() => _hive = Registry.CurrentUser.CreateSubKey(_path);

    public void Dispose()
    {
        _hive.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
    }

    [Fact]
    public void ASourceIsMadeKnownAndRemoved()
    {
        RegistryEventSources sources = new(_hive);
        Assert.Equal(EventSourceKind.None, sources.KindOf(Name));
        sources.Create(Name);
        Assert.Equal(EventSourceKind.Own, sources.KindOf(Name));
        _ = Assert.Throws<IOException>(() => sources.Create(Name));
        Assert.True(sources.RemoveOwn(Name));
        Assert.Equal(EventSourceKind.None, sources.KindOf(Name));
    }

    /// <summary>Its key was made and nothing could be written in it: it is still ours to take away, and the next set-up is not refused for it.</summary>
    [Fact]
    public void ASourceThatCouldNotBeWrittenAtAllIsStillOurs()
    {
        RegistryEventSources failing = new(_hive, () => throw new UnauthorizedAccessException());
        _ = Assert.Throws<InvalidOperationException>(() => failing.Create(Name));
        RegistryEventSources next = new(_hive);
        Assert.Equal(EventSourceKind.Own, next.KindOf(Name));
        Assert.True(next.RemoveOwn(Name));
        next.Create(Name);
        Assert.Equal(EventSourceKind.Own, next.KindOf(Name));
    }

    [Fact]
    public void AnotherProgramsSourceIsNeverOurs()
    {
        using (RegistryKey key = _hive.CreateSubKey(Sources + Name)) { key.SetValue("EventMessageFile", "theirs.dll"); }
        RegistryEventSources sources = new(_hive);
        Assert.Equal(EventSourceKind.Other, sources.KindOf(Name));
        Assert.False(sources.RemoveOwn(Name));
    }
}
