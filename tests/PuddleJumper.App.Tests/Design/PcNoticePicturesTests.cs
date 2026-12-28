// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of the main window's notices about this PC, in the three colour sets, at 100% and 225% text and at 150% scaling. With <c>PJ_DESIGN_OUT</c> set they are written as
/// <c>real-main-pc-*.png</c>.
/// </summary>
[Collection("TextScale")]
public sealed class PcNoticePicturesTests
{
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    public static TheoryData<string, BrandMode, int> Cases()
    {
        TheoryData<string, BrandMode, int> cases = [];
        foreach (string what in new[] { "firewall-off", "another-firewall", "offline", "blocked", "name-blocked", "earlier-program" })
        {
            foreach (int text in new[] { 100, 225 })
            {
                foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast }) { cases.Add(what, mode, text); }
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ANoticeIsDrawn(string what, BrandMode mode, int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        PcState pc = what switch
        {
            "firewall-off" => new() { Firewall = FirewallOff.Off },
            "another-firewall" => new() { Firewall = FirewallOff.AnotherIsOn },
            "offline" => new() { Offline = true },
            "name-blocked" or "earlier-program" => PcState.None,
            _ => new() { Blocked = new("Block unknown programs", null) },
        };
        bool earlier = what == "earlier-program", well = pc.Firewall != FirewallOff.No || earlier;
        PcWatch watch = new(_ => pc);
        _ = watch.Look(true, Taken);
        watch.Looking!.Wait();
        ProxyStatus status = new() { Pc = watch };
        if (earlier) { _ = status.NoteProgram(SharingProgramState.UpdateReady); }
        MainWindow w = new(status, new ReleaseNews());
        try
        {
            w.Apply(new SnowflakeReading
            {
                State = ProxyState.Running, ClientsNow = well ? 3 : 0, NatType = "open", BrokerOk = well, BridgeOk = true, BrokerNameBlocked = what == "name-blocked", DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600,
                PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            }, Taken);
            PjLooks.Dress(w, mode);
            Looks.ShowOutOfSight(w);
            w.MaxHeight = Scenes.LaptopWorkHeight;
            w.AHero.IsOpen = what is "another-firewall" or "blocked" or "name-blocked";
            Looks.Settle(w);
            // no button for a name: what blocks it is not known
            Assert.Equal(what is not ("name-blocked" or "earlier-program"), w.ShowsFirewall() || w.ASecond.IsVisible);
            Assert.Equal(earlier, w.Notice() == NoticeRules.EarlierProgram.Text);
            // the foot must not make a text scroll that fits
            if (what is "name-blocked") { Assert.False(ScrollAccess.GetFootShown(w.AScroll) || w.AScroll.IsTabStop); }
            if (what is "blocked") { Assert.Equal(text > 100, ScrollAccess.GetMoreBelow(w.AScroll)); }
            string file = $"pc-{what}{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
            foreach (double scale in Scenes.Scales)
            {
                BitmapSource picture = Looks.Picture(w, scale, Scenes.Backdrop(mode));
                if (scale is 1) { PictureChecks.AssertDrawnAndLegible(w, picture, file); }
                if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, Path.Join(folder, $"real-main-{file}{Scenes.At(scale)}.png")); }
            }
        }
        finally { w.Close(); }
    });
}
