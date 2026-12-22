// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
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
        string state = Path.Combine(data, "state.json");
        File.WriteAllBytes(state, Month);
        ProxyTotalsFiles totals = new();
        using (new FileStream(state, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            IOException held = Assert.ThrowsAny<IOException>(() => totals.Read(temp.Path));
            Assert.True(KeptSharing.IsHeld(held), held.ToString());
        }
        KeyValuePair<string, byte[]> found = Assert.Single(totals.Read(temp.Path));
        Assert.Equal(("state.json", "{}"), (found.Key, Encoding.ASCII.GetString(found.Value)));
        Assert.Empty(totals.Read(temp.Combine("nowhere")));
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
