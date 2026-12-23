// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

public sealed partial class PjClaimsTests
{
    [Fact]
    public void VpnAdviceInLearnMoreNotTheHeadlineAndInTheDesign() => Sta.Run(() =>
    {
        var w = new PuddleJumper.App.MainWindow();
        w.Apply(new SnowflakeReading { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, NatType = "open" }, DateTimeOffset.Now);
        Assert.Contains(SnowflakeSummary.VpnMore, w.ADetails.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("VPN", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);
        w.Close();
        Assert.Contains(SnowflakeSummary.VpnMore, Flat(Read("docs/design/puddle-jumper-design.md")), StringComparison.Ordinal);
    });

    // what a person sees in Resource Monitor or a firewall's log. One string in code (SnowflakeSummary.AddressesMore) is what the window says; the README and the design
    // page say it in their own words, so the parts of the claim are held in each.
    [Fact]
    public void AddressHelpIsUnderLearnMoreOnlyWhileSharing() => Sta.Run(() =>
    {
        var w = new PuddleJumper.App.MainWindow();
        foreach (int people in (int[])[0, 3])
        {
            w.Apply(new SnowflakeReading { State = ProxyState.Running, BrokerOk = true, BridgeOk = true, NatType = "open", ClientsNow = people }, DateTimeOffset.Now);
            Assert.Contains(SnowflakeSummary.AddressesMore, w.ADetails.Text, StringComparison.Ordinal);   // the screen reader reads ADetails.Text, so it reads the same words
            Assert.DoesNotContain("firewall", w.AHero.Headline + w.AHero.Line, StringComparison.Ordinal);   // behind Learn more, not on show (the word budget)
        }
        w.Apply(new SnowflakeReading { State = ProxyState.PausedByUser, BrokerOk = true, BridgeOk = true }, DateTimeOffset.Now);
        Assert.DoesNotContain("firewall", w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void ThePagesSayWhatSharingMeansAsTheWindowsDo()
    {
        string readme = Flat(Readme);
        string privacy = Flat(Read("PRIVACY.md"));
        Assert.Contains("- The Tor Project's servers:", privacy, StringComparison.Ordinal);
        Assert.Contains("one run by Google and one by BlackBerry", privacy, StringComparison.Ordinal);
        Assert.Contains("It goes to the Tor Project's Snowflake server and nowhere else.", privacy, StringComparison.Ordinal);
        // the numbers SetupNotice tells and MainWindow sends
        foreach (string row in new[]
        {
            "| People at once, 1 to 200 or no limit | 10 |", "| Data each month, and spreading it across the month | no limit |", "| Speed | no limit |",
            "| Pause on battery | on |", "| Pause on a connection Windows calls metered (from Windows 10 version 2004) | on, or off on a PC updated from 0.9.0 or 0.8.0 |", "| Keep logs | on |",
        })
        {
            Assert.Contains(row, ItPage, StringComparison.Ordinal);
        }
        Assert.Contains("A bridge added later is not noticed.", readme, StringComparison.Ordinal);
        Assert.Contains("it waits at least 3 minutes from when it stopped", readme, StringComparison.Ordinal);
        Assert.Contains("The app cannot tell one person from another.", readme, StringComparison.Ordinal);
    }
}
