// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>What a tor service on the PC means for a new Snowflake proxy: a bridge refuses it, and the ports tor uses are not taken.</summary>
public sealed class TorOnPcTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\Tor\\tor.exe\" -nt-service -f \"C:\\Program Files\\Tor\\torrc\"", @"C:\Program Files\Tor\tor.exe", @"C:\Program Files\Tor\torrc")]
    [InlineData(@"C:\Tor Bridge\tor.exe -nt-service -f C:\Tor\torrc", @"C:\Tor Bridge\tor.exe", @"C:\Tor\torrc")]
    [InlineData(@"C:\Tor\tor.exe", @"C:\Tor\tor.exe", "")]
    [InlineData("", "", "")]
    public void ACommandLineIsSplitIntoTheProgramAndItsTorrc(string image, string exe, string torrc) =>
        Assert.Equal((exe, torrc), TorOnPc.SplitImagePath(image));

    [Theory]
    [InlineData("\"C:\\Program Files\\Tor\\tor.exe\" --nt-service -f \"C:\\Program Files\\Tor\\torrc\"", false)]
    [InlineData("\"C:\\Tor\\tor.exe\" \"--nt-service\" \"-f\" \"C:\\Tor\\torrc\"", false)]
    [InlineData(@"C:\Tor Bridge\tor.exe -nt-service -f C:\Tor\torrc ", false)]
    [InlineData(@"C:\Tor\tor.exe", false)]
    [InlineData(@"C:\Tor\tor.exe --nt-service -f C:\Tor\torrc BridgeRelay 1", true)]
    [InlineData(@"C:\Tor\tor.exe --nt-service --defaults-torrc C:\Tor\more -f C:\Tor\torrc", true)]
    [InlineData(@"C:\Tor\tor.exe --nt-service -f C:\Tor\torrc -f C:\Tor\other", true)]
    public void ACommandLineThatGivesTorMoreThanATorrcIsNotTheWholeStory(string image, bool more)
    {
        Assert.Equal(more, TorOnPc.SaysMore(image));
        Assert.Equal(more ? TorYes.NotChecked : TorYes.None, TorOnPc.YesNeeded([new("T", "t", "ORPort 9001", SaysMore: TorOnPc.SaysMore(image))]));
        Assert.Equal(TorYes.Bridge, TorOnPc.YesNeeded([new("T", "t", "BridgeRelay 1", SaysMore: TorOnPc.SaysMore(image))]));
    }

    [Theory]
    [InlineData("BridgeRelay 1", "bridge")]
    [InlineData("bridgerelay 1  # a bridge", "bridge")]
    [InlineData("ORPort 9001\nBridgeRelay 1\n", "bridge")]
    [InlineData("ORPort 9001\nExitRelay 0\n", "")]
    [InlineData("# BridgeRelay 1", "")]
    [InlineData("BridgeRelay 0", "")]
    [InlineData("BridgeRelay \"1\"", "bridge")]
    [InlineData("BridgeRelay \"1\"  # a bridge", "bridge")]
    [InlineData("BridgeRelay \"\\x31\"", "bridge")]
    [InlineData("BridgeRelay \\\n1\n", "bridge")]
    [InlineData("BridgeRelay\\\r\n1\r\n", "bridge")]
    [InlineData("BridgeRelay \\\n# a word between\n1", "bridge")]
    [InlineData("BridgeRelay 1#a bridge", "bridge")]
    [InlineData("+BridgeRelay 1", "bridge")]
    [InlineData("BridgeRel 1", "bridge")]                 // tor still takes the start of a name
    [InlineData("BridgeRelay \"0\"", "")]
    [InlineData("Bridge 1", "")]
    [InlineData("BridgeRecordUsageByCountry 1", "")]
    [InlineData("BridgeRelay 10", "unknown")]             // tor takes 0 and 1 only: a value it does not take is never "no bridge"
    [InlineData("BridgeRelay yes", "unknown")]
    [InlineData("BridgeRelay", "unknown")]
    [InlineData("BridgeRelay \"1", "unknown")]
    [InlineData("ORPort \"9001\" x\nBridgeRelay 1", "unknown")]   // tor stops at the first line it cannot read, and so does this
    [InlineData("BridgeRelay 1\nORPort \"9001", "bridge")]
    [InlineData("BridgeRelay 0\n%include C:\\other.torrc", "unknown")]
    [InlineData("%include C:\\other.torrc", "unknown")]
    public void ATorrcIsABridgeOnlyWhenItSaysSo(string text, string kind) => Assert.Equal(kind, TorOnPc.BridgeKind(text));

    [Fact]
    public void ATorrcThatCannotBeReadMayBeABridge() => Assert.Equal("unknown", TorOnPc.BridgeKind(null));

    [Fact]
    public void OnlyABridgeOrUnreadTorGetsAWarning()
    {
        Assert.Null(TorOnPc.Warning([new("Quiet", "a", "ORPort 9001")]));
        Assert.Null(TorOnPc.Warning([]));
        Assert.Contains("bridge", TorOnPc.Warning([new("Quiet", "a", "ORPort 9001"), new("Bridge", "b", "BridgeRelay 1")]), StringComparison.Ordinal);
        Assert.Contains("could not be fully checked", TorOnPc.Warning([new("Odd", "c", null)]), StringComparison.Ordinal);
        Assert.Equal(TorYes.None, TorOnPc.YesNeeded([new("Quiet", "a", "ORPort 9001")]));
        Assert.Equal(TorYes.None, TorOnPc.YesNeeded([]));
        Assert.Equal(TorYes.Bridge, TorOnPc.YesNeeded([new("Odd", "c", null), new("Bridge", "b", "BridgeRelay 1")]));
        Assert.Equal(TorYes.NotChecked, TorOnPc.YesNeeded([new("Quiet", "a", "ORPort 9001"), new("Odd", "c", null)]));
        Assert.All([TorOnPc.Warning([new("B", "b", "BridgeRelay 1")]), TorOnPc.Warning([new("O", "c", null)])], s => Assert.DoesNotContain("service", s!, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EachWarningsHeadingSaysWhatWasFoundAndItsLineRecommendsNotStartingSharing()
    {
        // a stopped tor service still counts (TorServices lists stopped ones), so "runs" would be false for it: the heading says the PC has a bridge
        string bridge = TorOnPc.Warning([new("B", "b", "BridgeRelay 1")])!;
        Assert.Equal("This PC has a Tor bridge", TorOnPc.Headline(bridge));
        Assert.StartsWith("A bridge's address should stay secret,", bridge, StringComparison.Ordinal);
        Assert.DoesNotContain("already gives", bridge, StringComparison.Ordinal);   // a stopped bridge is not helping anyone now
        string unknown = TorOnPc.Warning([new("O", "c", null)])!;
        Assert.Equal("Tor is set up on this PC", TorOnPc.Headline(unknown));
        Assert.StartsWith("Its settings could not be fully checked, so it may be a bridge.", unknown, StringComparison.Ordinal);
        Assert.Equal("Puddle Jumper could not check for Tor", TorOnPc.Headline(TorOnPc.CouldNotCheckWarning));
        Assert.Equal("Tor is set up on this PC after all", TorOnPc.Headline(TorOnPc.FoundAfterAllWarning));
        Assert.Throws<ArgumentException>(() => TorOnPc.Headline("something else"));   // every warning the app shows is one of the four
        string[] all = [bridge, unknown, TorOnPc.CouldNotCheckWarning, TorOnPc.FoundAfterAllWarning];
        Assert.All(all, s => Assert.DoesNotContain("runs", TorOnPc.Headline(s), StringComparison.Ordinal));
        // the buttons carry the choice (Start sharing anyway, Do not start sharing), so no warning offers going ahead as well
        Assert.All(all, s => Assert.DoesNotContain("go ahead", s, StringComparison.Ordinal));
        Assert.All(all, s => Assert.Contains("do not share here.", s, StringComparison.Ordinal));
        Assert.All(all, s => Assert.DoesNotContain("set Puddle Jumper up", s, StringComparison.Ordinal));
    }

    [Fact]
    public void EveryWarningThatSaysBridgeSaysBehindLearnMoreWhatOneIs()
    {
        // a person who has Tor may not know "bridge" or "relay": the one word is used, and what it is comes in plain words behind Learn more under every warning
        string bridge = TorOnPc.Warning([new("B", "b", "BridgeRelay 1")])!;
        string unknown = TorOnPc.Warning([new("O", "c", null)])!;
        string[] all = [bridge, unknown, TorOnPc.CouldNotCheckWarning, TorOnPc.FoundAfterAllWarning];
        Assert.All(all, s => Assert.DoesNotContain("relay", s, StringComparison.OrdinalIgnoreCase));
        Assert.All(all, s => Assert.Contains("bridge", s, StringComparison.Ordinal));
        Assert.Equal("A Tor bridge gives people whose internet is censored a private way into Tor.", TorOnPc.LearnMore);
        Assert.All(all, s => Assert.Contains("should stay secret, and everyone you help can see this PC's address.", s, StringComparison.Ordinal));
    }

    [Fact]
    public void AnIncludingTorrcGetsTheUnreadableWarning()
    {
        // BridgeKind is "unknown" for a torrc that was read but includes others (not followed), as well as for one that could not be read: the warning is true of both
        string included = TorOnPc.Warning([new("O", "c", @"%include C:\other.torrc")])!;
        Assert.Equal("unknown", TorOnPc.BridgeKind(@"%include C:\other.torrc"));
        Assert.StartsWith("Its settings could not be fully checked, so it may be a bridge.", included, StringComparison.Ordinal);
        Assert.Equal(included, TorOnPc.Warning([new("O", "c", null)]));
    }

    [Fact]
    public void CouldNotCheckWarningDoesNotSayTorIsHere()
    {
        Assert.NotEqual(TorOnPc.UnreadableWarning, TorOnPc.CouldNotCheckWarning);
        Assert.DoesNotContain("Tor is set up", TorOnPc.CouldNotCheckWarning, StringComparison.Ordinal);
        Assert.StartsWith("If this PC has a Tor bridge", TorOnPc.CouldNotCheckWarning, StringComparison.Ordinal);
        Assert.Contains("If you are not sure, do not share here.", TorOnPc.CouldNotCheckWarning, StringComparison.Ordinal);
        Assert.DoesNotContain("relay", TorOnPc.CouldNotCheckWarning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FoundAfterAllWarningSaysNothingChanged()
    {
        Assert.Equal("Tor is set up on this PC after all", TorOnPc.Headline(TorOnPc.FoundAfterAllWarning));
        Assert.Contains("Nothing was changed.", TorOnPc.FoundAfterAllWarning, StringComparison.Ordinal);
        Assert.Contains("If you are not sure, do not share here", TorOnPc.FoundAfterAllWarning, StringComparison.Ordinal);
        Assert.DoesNotContain("relay", TorOnPc.FoundAfterAllWarning, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("This may be a Tor bridge.", TorOnPc.FoundAfterAllWarning, StringComparison.Ordinal);   // it is shown for TorFoundNotChecked, and for an older helper's TorBridgeNotConfirmed when the app's second look still cannot see a bridge, so it never says that there is one
    }

    [Fact]
    public void AYesCoversOnlyWhatItsWarningSaid()
    {
        Assert.Equal(TorYes.Bridge, TorOnPc.YesTo(TorOnPc.BridgeWarning));
        Assert.Equal(TorYes.NotChecked, TorOnPc.YesTo(TorOnPc.UnreadableWarning));      // never a yes to a bridge
        Assert.Equal(TorYes.NotChecked, TorOnPc.YesTo(TorOnPc.FoundAfterAllWarning));
        Assert.Equal(TorYes.None, TorOnPc.YesTo(TorOnPc.CouldNotCheckWarning));         // never a yes to Tor being here
        Assert.Equal(TorYes.None, TorOnPc.YesTo(null));
        Assert.Equal(TorYes.None, TorOnPc.YesTo("something else"));
    }

    [Fact]
    public void EveryPortOptionOfTorsCounts()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], TorOnPc.Ports("ORPort 1\nDirPort 2\nExtORPort 3\nSocksPort 4\nHTTPTunnelPort 5\nControlPort 6\nMetricsPort 7\nTransPort 8\nNATDPort 9\nDNSPort 10"));
        Assert.Equal([9001, 10500], TorOnPc.Ports("HTTPTunnelPort \"127.0.0.1:10500 IPv6Traffic\"\nORPort \\\n9001\nORPort \"9002 NoListen\""));
    }

    [Fact]
    public void AFileOfDefaultsInTheServiceAccountsFolderIsSeen()
    {
        using TestFolder temp = new();
        string? asked = null;
        bool? Look(string? account) => WindowsPcInventory.DefaultsAreThere(account, sid => { asked = sid; return temp.Path; });
        Assert.Null(Look(@"NT AUTHORITY\LocalService"));   // no roaming app data: tor would look somewhere else
        Assert.Equal("S-1-5-19", asked);
        _ = Directory.CreateDirectory(temp.Combine("AppData", "Roaming"));
        Assert.False(Look(@"NT AUTHORITY\LocalService"));   // no tor folder in it
        string folder = Directory.CreateDirectory(temp.Combine("AppData", "Roaming", "tor")).FullName;
        Assert.False(Look(@"NT AUTHORITY\NetworkService"));
        Assert.Equal("S-1-5-20", asked);
        File.WriteAllText(Path.Combine(folder, "torrc-defaults"), "BridgeRelay 1");
        foreach (string? account in new[] { @"nt authority\localservice", @"NT AUTHORITY\NetworkService", "LocalSystem", null, string.Empty })
        {
            Assert.True(Look(account));
        }
        Assert.Equal("S-1-5-18", asked);
        Assert.Null(Look(@".\someone"));      // not looked up: whose folder it is cannot be told
        Assert.Null(Look(@"NT SERVICE\tor"));
        Assert.Null(Look("?"));                // the account could not be read
        Assert.Null(WindowsPcInventory.DefaultsAreThere("LocalSystem", _ => null));
        Assert.Null(WindowsPcInventory.DefaultsAreThere("LocalSystem", _ => "profile"));
        Assert.Equal(TorYes.NotChecked, TorOnPc.YesNeeded([new("T", "t", "ORPort 9001", SaysMore: true)]));
    }

    [Fact]
    public void ATorrcOthersCanChangeIsReadButNotTrusted()
    {
        using TestFolder temp = new();   // the person's own folder
        string torrc = temp.Combine("torrc");
        File.WriteAllText(torrc, "BridgeRelay 1");
        Assert.Equal(("BridgeRelay 1", false), WindowsPcInventory.ReadTorrc(torrc));
        Assert.Equal((null, false), WindowsPcInventory.ReadTorrc(temp.Combine("missing")));
        Assert.Equal((null, false), WindowsPcInventory.ReadTorrc("relative.txt"));
        Assert.Equal((null, false), WindowsPcInventory.ReadTorrc(string.Empty));
        // a text file every Windows has, in a folder only administrators and Windows can change
        (string? text, bool adminOnly) = WindowsPcInventory.ReadTorrc(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini"));
        Assert.True(adminOnly);
        Assert.NotNull(text);
    }

    [Fact]
    public void OnlyASmallDashFNamesTheTorrcAsInTor()
    {
        const string Image = @"C:\T\tor.exe -nt-service -F C:\T\torrc";
        Assert.Equal((@"C:\T\tor.exe", string.Empty), TorOnPc.SplitImagePath(Image));
        Assert.True(TorOnPc.SaysMore(Image));
    }

    [Fact]
    public void ReadTextDropsTheMarkAndRefusesOddFiles()
    {
        using TestFolder temp = new();
        string plain = temp.Combine("plain");
        File.WriteAllBytes(plain, [0xEF, 0xBB, 0xBF, .. "BridgeRelay 1\r\n"u8.ToArray()]);
        Assert.Equal("bridge", TorOnPc.BridgeKind(WindowsPcInventory.ReadText(plain)));   // a leading mark must not hide the first line
        string wide = temp.Combine("wide");
        File.WriteAllBytes(wide, System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("BridgeRelay 1")).ToArray());
        Assert.Null(WindowsPcInventory.ReadText(wide));
        Assert.Null(WindowsPcInventory.Decode([0x42, 0, 0x72, 0]));
        Assert.Null(WindowsPcInventory.ReadText(temp.Combine("missing")));
        Assert.Null(WindowsPcInventory.ReadText("relative.txt"));
        string big = temp.Combine("big");
        File.WriteAllBytes(big, new byte[(1024 * 1024) + 1]);
        Assert.Null(WindowsPcInventory.ReadText(big));
    }

    [Fact]
    public void ThePortsATorrcUsesAreFoundAndOnesNeverBoundAreNot()
    {
        string text = "ORPort 443\nORPort [::]:9002 IPv6Only\nORPort 8443 NoListen\nDirPort 9030\nMetricsPort 127.0.0.1:9035\nControlPort 127.0.0.1:9051\n"
            + "ServerTransportListenAddr obfs4 0.0.0.0:4444\nSocksPort auto\n# ORPort 1234\n";
        Assert.Equal([443, 4444, 9002, 9030, 9035, 9051], TorOnPc.Ports(text));
        Assert.Empty(TorOnPc.Ports(null));
    }

    // ---- inside the setup

    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";

    private static async Task<(ElevatedResult Result, FakePc Pc)> SetUpAsync(Action<FakePc> arrange, bool accepted = false, bool notCheckedAccepted = false)
    {
        FakePc pc = new();
        arrange(pc);
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, "SgcSnowflake", delay: (_, _) => Task.CompletedTask, random: n => 5, inventory: pc);
        Dictionary<string, JsonElement> args = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10),
            ["capGB"] = JsonSerializer.SerializeToElement(0), ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false),
        };
        if (accepted) { args["torWarningAccepted"] = JsonSerializer.SerializeToElement(true); }
        if (notCheckedAccepted) { args["torNotCheckedAccepted"] = JsonSerializer.SerializeToElement(true); }
        ElevatedResult result = await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        return (result, pc);
    }

    [Fact]
    public async Task ASetupRefusesBesideATorBridgeAndChangesNothing()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => p.Tors.Add(new("tor", @"C:\Tor\torrc", "BridgeRelay 1")));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.TorBridgeFound, r.Why);   // says what it found, so the app can ask again naming the bridge
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.TorBridgeFound), r.Reason);
        Assert.True(ElevatedReasons.FoundTor(r.Why));
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
    }

    /// <summary>The Tor services a setup can find, and the kind of refusal each gives when the person has not said yes to a warning about Tor.</summary>
    public static TheoryData<string?[], ElevatedWhy> TorFound() => new()
    {
        { ["BridgeRelay 1"], ElevatedWhy.TorBridgeFound },
        { [null], ElevatedWhy.TorFoundNotChecked },                                // no torrc that could be read
        { [@"%include C:\Tor\more"], ElevatedWhy.TorFoundNotChecked },             // a torrc that includes others, which are not followed
        { [null, "BridgeRelay 1"], ElevatedWhy.TorBridgeFound },                   // a bridge is named even beside Tor that could not be checked, as the app's own warning names it
        { ["SocksPort 9050", null], ElevatedWhy.TorFoundNotChecked },
        { [@"%include C:\Tor\more", "BridgeRelay 1"], ElevatedWhy.TorBridgeFound },  // a bridge beside a torrc that includes others
        { [@"%include C:\Tor\more" + "\nBridgeRelay 1"], ElevatedWhy.TorBridgeFound },  // a torrc that says it is a bridge and also includes others is a bridge
    };

    [Theory]
    [MemberData(nameof(TorFound))]
    public async Task ASetupBesideTorNamesWhatItFoundAndChangesNothing(string?[] torrcs, ElevatedWhy expected)
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => { for (int i = 0; i < torrcs.Length; i++) { p.Tors.Add(new("tor" + i, @"C:\Tor\torrc" + i, torrcs[i])); } });
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(expected, r.Why);
        Assert.Equal(ElevatedReasons.Say(expected), r.Reason);
        Assert.Equal(expected == ElevatedWhy.TorBridgeFound ? TorOnPc.BridgeWarning : TorOnPc.UnreadableWarning, TorOnPc.Warning(pc.Tors));   // the same split as the warning the app shows
        Assert.Equal(expected == ElevatedWhy.TorBridgeFound ? TorYes.Bridge : TorYes.NotChecked, TorOnPc.YesNeeded(pc.Tors));   // decided from the torrcs, never from the sentence: a bridge never needs only the not-checked yes
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(EventSourceKind.None, pc.Source);
    }

    [Fact]
    public async Task ASetupBesideANonBridgeTorGoesAhead()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => p.Tors.Add(new("tor", @"C:\Tor\torrc", "SocksPort 9050")));
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task ASetupRunsBesideABridgeOnceTheWarningIsAccepted()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => p.Tors.Add(new("tor", @"C:Tor	orrc", "BridgeRelay 1")), accepted: true);
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Theory]
    [MemberData(nameof(TorFound))]
    public async Task ASetupRunsBesideAnyTorOnceTheBridgeYesIsGiven(string?[] torrcs, ElevatedWhy found)
    {
        Assert.True(ElevatedReasons.FoundTor(found));   // without the yes, each of these is refused (above)
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => { for (int i = 0; i < torrcs.Length; i++) { p.Tors.Add(new("tor" + i, @"C:\Tor\torrc" + i, torrcs[i])); } }, accepted: true);
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    /// <summary>
    /// A yes to Tor whose settings could not be read or fully checked covers only that: the helper reads with administrator rights and may read a torrc the app could not, and a bridge it then finds is
    /// refused with its own kind, so the app asks about the bridge (sgc-labs/PuddleJumper#2: a yes given to an unknown is never taken as a yes to a known bridge).
    /// </summary>
    [Theory]
    [MemberData(nameof(TorFound))]
    public async Task TheNotCheckedYesNeverCoversABridge(string?[] torrcs, ElevatedWhy found)
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => { for (int i = 0; i < torrcs.Length; i++) { p.Tors.Add(new("tor" + i, @"C:\Tor\torrc" + i, torrcs[i])); } }, notCheckedAccepted: true);
        if (found == ElevatedWhy.TorBridgeFound)
        {
            Assert.False(r.Done);
            Assert.True(r.Undone);
            Assert.Equal(ElevatedWhy.TorBridgeFound, r.Why);
            Assert.Null(pc.ServiceState);
            Assert.Null(pc.FolderRoot);
            Assert.Equal(EventSourceKind.None, pc.Source);
        }
        else
        {
            Assert.True(r.Done);
            Assert.Equal("RUNNING", pc.ServiceState);
        }
    }

    [Fact]
    public async Task ASetupRefusesWhenATorrcCannotBeReadInFull()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => p.Tors.Add(new("tor", @"C:\Tor\torrc", null)));
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.TorFoundNotChecked, r.Why);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task ASetupRefusesWhenAnotherSnowflakeProxyIsOnThePc()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => p.OtherProxies.Add("SomeoneElsesProxy"));
        Assert.False(r.Done);
        Assert.Null(pc.ServiceState);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]   // a yes to the Tor question does not cover another proxy the look could not see
    [InlineData(true, "tor")]
    [InlineData(true, "proxies")]   // each of the three looks on its own: none of them may be left out of the refusal
    [InlineData(true, "ports")]
    public async Task UnreadableServicesStopASetupBeforeChangesYesOrNo(bool accepted, string? only)
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p => { p.InventoryThrows = new UnauthorizedAccessException("services"); p.InventoryThrowsOnly = only; }, accepted);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedWhy.CouldNotCheckPc, r.Why);   // its own reason, not "Tor is set up here" or "another program is sharing", which could both be untrue
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.CouldNotCheckPc), r.Reason);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(EventSourceKind.None, pc.Source);
    }

    public static TheoryData<Exception> UnreadableKey() => new() { new System.Security.SecurityException("denied"), new UnauthorizedAccessException("denied"), new IOException("marked for deletion") };

    [Theory]
    [MemberData(nameof(UnreadableKey))]
    public void OneUnreadableServiceFailsTheWholeLook(Exception e)
    {
        UnauthorizedAccessException thrown = Assert.Throws<UnauthorizedAccessException>(() =>
            WindowsPcInventory.ImagePaths(() => ["one", "locked", "tor"], name => name == "locked" ? throw e : @"C:\Tor\tor.exe", s => s));
        Assert.Same(e, thrown.InnerException);
        Assert.Same(e, Assert.Throws<UnauthorizedAccessException>(() => WindowsPcInventory.ImagePaths(() => throw e, _ => null, s => s)).InnerException);
    }

    [Fact]
    public void AServicePathThatCannotBeExpandedFailsTheWholeLook()
    {
        System.ComponentModel.Win32Exception e = new(122);   // ERROR_INSUFFICIENT_BUFFER
        UnauthorizedAccessException thrown = Assert.Throws<UnauthorizedAccessException>(() =>
            WindowsPcInventory.ImagePaths(() => ["one", "tor"], _ => @"%ProgramFiles%\Tor\tor.exe", s => throw e));
        Assert.Same(e, thrown.InnerException);
    }

    [Fact]
    public void EmptyServicesAreSkippedAndListsJoined()
    {
        Dictionary<string, object?> values = new() { ["gone"] = null, ["empty"] = string.Empty, ["number"] = 4, ["tor"] = @"C:\Tor\tor.exe -f C:\Tor\torrc", ["list"] = new[] { @"C:\Tor\tor.exe", "-f", @"C:\Tor\torrc" } };
        Assert.Equal([("tor", @"C:\Tor\tor.exe -f C:\Tor\torrc"), ("list", @"C:\Tor\tor.exe -f C:\Tor\torrc")], WindowsPcInventory.ImagePaths(() => [.. values.Keys], name => values[name], s => s));
    }

    [Fact]
    public void ServicePathsAreExpandedBeforeTheyAreLookedAt()
    {
        Dictionary<string, object?> values = new()
        {
            ["tor"] = @"""%ProgramFiles%\Tor\tor.exe"" -nt-service -f ""%ProgramData%\Tor\torrc""",
            ["list"] = new[] { @"%ProgramFiles%\Tor\tor.exe", "-f", @"%ProgramData%\Tor\torrc" },
        };
        static string Expand(string s) => s.Replace("%ProgramFiles%", @"C:\Program Files", StringComparison.Ordinal).Replace("%ProgramData%", @"C:\ProgramData", StringComparison.Ordinal);
        List<(string Name, string Image)> paths = WindowsPcInventory.ImagePaths(() => [.. values.Keys], name => values[name], Expand);
        Assert.Equal(@"""C:\Program Files\Tor\tor.exe"" -nt-service -f ""C:\ProgramData\Tor\torrc""", paths[0].Image);
        Assert.Equal(@"C:\Program Files\Tor\tor.exe -f C:\ProgramData\Tor\torrc", paths[1].Image);
        (string exe, string torrc) = TorOnPc.SplitImagePath(paths[0].Image);   // full paths, so its settings and ports are read
        Assert.True(Path.IsPathFullyQualified(exe) && Path.IsPathFullyQualified(torrc));
        Assert.Equal((@"C:\Program Files\Tor\tor.exe", @"C:\ProgramData\Tor\torrc"), (exe, torrc));
    }

    [Fact]
    public void SystemNamesAreExpandedWithThePcsOwnValues()
    {
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\Tor\tor.exe", SystemEnvironment.Expand(@"%ProgramFiles%\Tor\tor.exe"));
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + @"\Tor\torrc", SystemEnvironment.Expand(@"%ProgramData%\Tor\torrc"));
        Assert.Equal(@"C:\Tor\tor.exe", SystemEnvironment.Expand(@"C:\Tor\tor.exe"));
        Assert.Equal("%NoSuchNameOnAnyPc_264%", SystemEnvironment.Expand("%NoSuchNameOnAnyPc_264%"));   // left as written, as Windows leaves it
        const string mine = "PJ_TEST_ONLY_IN_THIS_PROCESS_264";
        Environment.SetEnvironmentVariable(mine, @"C:\Elsewhere");
        try { Assert.Equal($"%{mine}%", SystemEnvironment.Expand($"%{mine}%")); }   // a name of this process alone is not the PC's: never taken from the caller
        finally { Environment.SetEnvironmentVariable(mine, null); }
    }

    [Fact]
    public async Task ASetupLeavesARelayAloneAndKeepsOffItsPorts()
    {
        (ElevatedResult r, FakePc pc) = await SetUpAsync(p =>
        {
            p.Tors.Add(new("tor", @"C:\Tor\torrc", "ORPort 10005\nMetricsPort 127.0.0.1:10006"));
            p.OtherProxyPorts.Add(10007);
        });
        Assert.True(r.Done);
        string conf = System.Text.Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]);
        Assert.True(SnowflakeConf.TryParse(conf, out SnowflakeSettings? settings, out _));
        Assert.Equal(10008, settings!.MetricsPort);
    }
}
