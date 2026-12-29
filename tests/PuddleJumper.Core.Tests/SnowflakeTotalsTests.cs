// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Security.AccessControl;
using System.Text;
using Sgc.Core.Tests;

namespace PuddleJumper.Core.Tests;

/// <summary>The totals as they are read from real files before sharing is made again.</summary>
public sealed class SnowflakeTotalsTests
{
    private static readonly byte[] Month = Encoding.ASCII.GetBytes("{}");

    [Fact]
    public void AFileThatIsHeldIsAnErrorAndOneThatIsGoneIsLeftOut()
    {
        using TestFolder temp = new();
        string data = Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName;
        string state = Path.Join(data, "state.json");
        File.WriteAllBytes(state, Month);
        Assert.Empty(new ProxyTotalsFiles().Read(temp.Path));   // this account can change the folder, so what is in it is not carried over
        ProxyTotalsFiles totals = new() { OpenToRead = root => SafeFs.OpenRoot(root, directory: true) };
        using (new FileStream(state, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            IOException held = Assert.ThrowsAny<IOException>(() => totals.Read(temp.Path));
            Assert.True(KeptSharing.IsHeld(held), held.ToString());
        }
        KeyValuePair<string, byte[]> found = Assert.Single(totals.Read(temp.Path));
        Assert.Equal(("state.json", "{}"), (found.Key, Encoding.ASCII.GetString(found.Value)));
        Assert.Empty(totals.Read(temp.Combine("nowhere")));
    }

    /// <summary>Every file the sharing program keeps its totals in is carried over, and nothing else of the folder.</summary>
    [Fact]
    public void EveryFileOfTotalsIsCarriedOver()
    {
        using TestFolder temp = new();
        string data = Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName;
        foreach (string name in new[] { "state.json", "totals-since.json", "past-months.json", "past-days.json", "sharing.log" }) { File.WriteAllBytes(Path.Join(data, name), Month); }
        Assert.Equal(["past-days.json", "past-months.json", "state.json", "totals-since.json"], new ProxyTotalsFiles { OpenToRead = root => SafeFs.OpenRoot(root, directory: true) }.Read(temp.Path).Keys.Order(StringComparer.Ordinal));
    }

    /// <summary>A field this app does not know, such as the days' <c>ownTo</c>, goes with the file: it is carried over byte for byte.</summary>
    [Fact]
    public void AFileOfTotalsIsCarriedOverAsItIs()
    {
        using TestFolder temp = new();
        byte[] days = System.Text.Encoding.UTF8.GetBytes("{\"version\": 1, \"ownTo\": \"2026-12-20\", \"days\": []}\n");
        File.WriteAllBytes(Path.Join(Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName, "past-days.json"), days);
        Assert.Equal(days, new ProxyTotalsFiles { OpenToRead = root => SafeFs.OpenRoot(root, directory: true) }.Read(temp.Path)["past-days.json"]);
    }

    /// <summary>A totals file longer than any the sharing program writes is damaged. It is carried over cut, so the program finds the damage; left out, it would look like a first start.</summary>
    [Fact]
    public void ATotalsFileThatIsTooLongIsCarriedOverCutAndNotLeftOut()
    {
        using TestFolder temp = new();
        string data = Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName;
        byte[] whole = new byte[1024 * 1024];
        Array.Fill(whole, (byte)'1');
        File.WriteAllBytes(Path.Join(data, "state.json"), whole);
        byte[] carried = new ProxyTotalsFiles { OpenToRead = root => SafeFs.OpenRoot(root, directory: true) }.Read(temp.Path)["state.json"];
        Assert.InRange(carried.Length, 1, whole.Length - 1);
        Assert.Equal(whole[..carried.Length], carried);
    }

    /// <summary>With no content the sharing program finds the month damaged, so a data limit does not start again unsaid.</summary>
    [Theory]
    [InlineData("folder")]
    [InlineData("second name")]
    public void AMonthThatIsThereAndCannotBeReadIsCarriedOverWithNoContent(string what)
    {
        using TestFolder temp = new();
        string data = Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName;
        foreach (string name in new[] { "state.json", "past-days.json" })
        {
            string path = Path.Join(data, name);
            if (what == "folder") { _ = Directory.CreateDirectory(path); }
            else
            {
                File.WriteAllBytes(path, Month);
                Host.MakeHardLink(Path.Join(data, "second " + name), path);
            }
        }
        ProxyTotalsFiles totals = new() { OpenToRead = root => SafeFs.OpenRoot(root, directory: true) };
        KeyValuePair<string, byte[]> found = Assert.Single(totals.Read(temp.Path));
        Assert.Equal("state.json", found.Key);
        Assert.Empty(found.Value);
        Dictionary<string, byte[]> carried = new() { [found.Key] = found.Value };
        KeptSharing kept = KeptSharing.Nothing(limitLost: false) with { Totals = carried };
        Assert.Empty(KeptSharing.From(kept.ToBytes())!.Totals["state.json"]);
    }

    /// <summary>A held marker says nothing about whose the folder is; one that is gone, or that others could write, is none.</summary>
    [Fact]
    public void AMarkerThatIsHeldIsAnErrorAndOneThatIsGoneIsNone()
    {
        using TestFolder temp = new();
        ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
        Assert.Null(folder.ReadMarker(temp.Path));
        string marker = temp.Combine(SnowflakeLayout.MarkerName);
        File.WriteAllText(marker, "app=PuddleJumper");
        using (new FileStream(marker, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(KeptSharing.IsHeld(Assert.ThrowsAny<IOException>(() => folder.ReadMarker(temp.Path))));
        }
        Assert.Null(folder.ReadMarker(temp.Path));   // this account can write it, so it decides nothing
    }

    /// <summary>Its rules let administrators in, so a refusal is another program's doing and worth another try.</summary>
    [NotElevatedFact]
    public void AMarkerThatWindowsRefusesToOpenIsHeldToo()
    {
        using TestFolder temp = new();
        FileInfo marker = new(temp.Combine(SnowflakeLayout.MarkerName));
        File.WriteAllText(marker.FullName, "app=PuddleJumper");
        FileSecurity nobody = new();
        nobody.SetSecurityDescriptorSddlForm("D:P", AccessControlSections.Access);
        FileSecurity everybody = new();
        everybody.SetSecurityDescriptorSddlForm("D:(A;;FA;;;WD)", AccessControlSections.Access);
        marker.SetAccessControl(nobody);
        try
        {
            ProxyFolder folder = new(delay: (_, _) => Task.CompletedTask);
            Assert.True(KeptSharing.IsHeld(Assert.ThrowsAny<IOException>(() => folder.ReadMarker(temp.Path))));
        }
        finally { marker.SetAccessControl(everybody); }   // or the test's folder cannot be taken away
    }

    /// <summary>What a stop's file says, read from a real one. A stop with no time is a person's from before; one that is empty is the setup program's own.</summary>
    [Theory]
    [InlineData("stopped\n", null, false, true)]
    [InlineData("settings-reset\n", null, true, false)]
    [InlineData("", null, false, false)]
    [InlineData("stopped", null, false, false)]
    [InlineData("1767225600", 1_767_225_600L, false, false)]   // the first second of 2026
    [InlineData("1767225599\n", null, false, false)]           // the PC's clock was wrong
    [InlineData("4102444800\n", null, false, false)]           // still to come
    [InlineData("totals-lost\n", null, false, false, true)]
    [InlineData("totals-lost", null, false, false)]            // cut short: a stop all the same
    public void AStopsFileIsReadAsWhatItSays(string content, long? since, bool reset, bool timeNotKnown, bool totalsLost = false)
    {
        using TestFolder temp = new();
        Assert.Equal(new StopFound(false), StopFound.Read(temp.Path));
        string data = Directory.CreateDirectory(temp.Combine(ProxyStop.DataFolder)).FullName;
        File.WriteAllText(Path.Join(data, ProxyStop.FileName), content);
        Assert.Equal(new StopFound(true, since is { } s ? DateTimeOffset.FromUnixTimeSeconds(s) : null, reset, timeNotKnown, totalsLost), StopFound.Read(temp.Path));
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, true)]
    [InlineData(2, false)]
    [InlineData(5, false)]     // refused is not held: trying again would not help
    [InlineData(1392, false)]  // nor is a damaged file
    public void OnlyAHeldFileIsWorthTryingAgain(int error, bool held)
    {
        Assert.Equal(held, KeptSharing.IsHeld(new IOException("x", new Win32Exception(error))));
        Assert.Equal(held, KeptSharing.IsHeld(new IOException("x", unchecked((int)0x80070000) | error)));
    }
}
