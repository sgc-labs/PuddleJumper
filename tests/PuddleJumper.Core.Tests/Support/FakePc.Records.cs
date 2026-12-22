// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The record on the fake service's key that Puddle Jumper made it; it goes with the service, as the real one does.</summary>
internal sealed partial class FakePc : IServiceRecords
{
    /// <summary>What the record holds, or null when there is none.</summary>
    public string? ServiceRecord { get; set; }

    /// <summary>Writing the record fails.</summary>
    public bool RecordWriteFails { get; set; }

    /// <summary>The service's key cannot be read.</summary>
    public bool RecordUnreadable { get; set; }

    /// <summary>Makes the folder's marker say <paramref name="appLine"/> where it says whose it is (nothing when empty), and the service carry this record.</summary>
    public void NameApp(string appLine, string? record)
    {
        string marker = System.Text.Encoding.ASCII.GetString(Folder![SnowflakeLayout.MarkerName]);
        string named = marker.Replace(SnowflakeLayout.SetUpByPuddleJumperLine + "\r\n", appLine.Length == 0 ? string.Empty : appLine + "\r\n", StringComparison.Ordinal);
        Folder[SnowflakeLayout.MarkerName] = System.Text.Encoding.ASCII.GetBytes(named);
        ServiceRecord = record;
    }

    public void Write(string service)
    {
        Log.Add("record write");
        if (RecordWriteFails || ServiceState is null) { throw new InvalidOperationException("The service's record could not be written."); }
        ServiceRecord = RegistryServiceRecords.RecordValue;
    }

    public bool ProvesPuddleJumper(string service)
    {
        Log.Add("record read");
        return !RecordUnreadable && ServiceState is not null && string.Equals(ServiceRecord, RegistryServiceRecords.RecordValue, StringComparison.Ordinal);
    }

    public bool NamesAnother(string service) => !RecordUnreadable && ServiceState is not null && ServiceRecord is not (null or "" or RegistryServiceRecords.RecordValue);
}
