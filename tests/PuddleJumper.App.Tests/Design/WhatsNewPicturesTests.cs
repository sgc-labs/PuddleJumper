// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of what is new after an update (#266): the real main window with its note, and About with What's new open as the note's button leaves it, in the
/// three colour sets at 100% and 225% text. With <c>PJ_DESIGN_OUT</c> set they are written as <c>real-main-whats-new-*.png</c> and
/// <c>about-whats-new-*.png</c>, named as the audit pictures' index reads them: <c>-225</c> the text size, <c>-150</c> the scaling.
/// </summary>
public sealed class WhatsNewPicturesTests
{
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    private static ReleaseVersion V(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

    /// <summary>A real version's: what 0.9.1 added, from the changelog built into the app, which keeps it.</summary>
    private static WhatsNew Entry => WhatsNew.For(WhatsNew.Embedded()!, V("0.9.1")) ?? throw new InvalidOperationException("the built-in changelog has nothing 0.9.1 added");

    private static readonly SnowflakeReading Helping = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        DayConnections = 5,
        DayKB = 350,
        PeriodConnections = 41,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
    };

    public static TheoryData<BrandMode, int> Cases()
    {
        TheoryData<BrandMode, int> cases = [];
        foreach (int text in new[] { 100, 225 })
        {
            foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast }) { cases.Add(mode, text); }
        }
        return cases;
    }

    private static string Size(int text) => text > 100 ? $"-{text}" : string.Empty;

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheMainWindowWithItsNoteIsDrawn(BrandMode mode, int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        ReleaseNews news = new(UpdateStandIn.Nothing(ReleaseCheck.Source)) { Updated = V("0.9.1"), Added = Entry };
        MainWindow w = new(new ProxyStatus(), news);
        try
        {
            w.Apply(Helping, Taken);
            PjLooks.Dress(w, mode);
            Looks.ShowOutOfSight(w);
            w.MaxHeight = Scenes.LaptopWorkHeight;
            w.UpdateLayout();
            Assert.True(w.AChanged.IsVisible);
            string file = $"whats-new{Size(text)}-{Scenes.Slug(mode)}";
            BitmapSource picture = Looks.Picture(w, 1, Scenes.Backdrop(mode));
            PictureChecks.AssertDrawnAndLegible(w, picture, file);
            if (Scenes.OutFolder is { } folder) { Scenes.SaveWindow(w, picture, Path.Combine(folder, $"real-main-{file}.png"), Scenes.Backdrop(mode)); }
        }
        finally
        {
            w.Close();
        }
    });

    /// <summary>About as the note's What's new leaves it, on a laptop's screen: What's new open, brought into view by the disclosure itself, the keyboard on its header.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void AboutWithWhatsNewOpenIsDrawn(BrandMode mode, int text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(text);
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 1366, Scenes.LaptopWorkHeight));
        AboutWindow w = new(_ => null, Path.GetTempPath(), () => true);
        try
        {
            w.ShowChanges(Entry);
            PjLooks.Dress(w, mode);
            w.MaxHeight = Scenes.LaptopWorkHeight;
            Looks.ShowOutOfSight(w);
            w.OpenWhatsNew();
            Looks.Settle(w);
            Assert.True(w.ANews.IsExpanded);
            string file = $"about-whats-new{Size(text)}-{Scenes.Slug(mode)}";
            foreach (double scale in Scenes.Scales)
            {
                BitmapSource picture = Looks.Picture(w, scale, Scenes.Backdrop(mode));
                if (Scenes.At(scale).Length == 0) { PictureChecks.AssertDrawnAndLegible(w, picture, file); }
                if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, Path.Combine(folder, $"{file}{Scenes.At(scale)}.png")); }
            }
        }
        finally
        {
            w.Close();
        }
    });
}
