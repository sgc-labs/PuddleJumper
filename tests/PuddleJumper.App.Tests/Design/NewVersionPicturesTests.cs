// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of a newer version being out (#111): the real main window with its card, and About after its button found one. With <c>PJ_DESIGN_OUT</c> set
/// they are written as <c>main-new-version-*.png</c>, <c>about-new-version-*.png</c> and, for the button's other answers, <c>about-check-*.png</c>, at 100% and 150%, in the three colour sets.
/// </summary>
public sealed class NewVersionPicturesTests
{
    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

    private static ReleaseVersion V(string text) => ReleaseVersion.TryParse(text, out ReleaseVersion? v) ? v! : throw new ArgumentException(text, nameof(text));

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

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheMainWindowWithANewerVersionsCardIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        Draw(mode, "main-new-version", () =>
        {
            ReleaseNews news = new(V("0.9.0"));
            Assert.True(news.Offer(V("0.9.1")));
            MainWindow w = new(new ProxyStatus(), news);
            w.Apply(Helping, Taken);
            Assert.Equal(Visibility.Visible, w.ARelease.Visibility);
            return w;
        });
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutAfterItsButtonFoundANewerVersionIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Draw(mode, "about-new-version", () =>
        {
            AboutWindow w = new(_ => null, Path.GetTempPath(), () => true)
            {
                News = new ReleaseNews(V("0.9.0")),
                CheckReleases = _ => Task.FromResult<ReleaseVersion?>(V("0.9.1")),
            };
            w.ACheckNew.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled && w.AGetNew.Visibility == Visibility.Visible));
            return w;
        });
    });

    /// <summary>The button's other three answers: while it asks, when this is the newest, and when GitHub could not be asked.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutWhileItsButtonAsksAndWithItsOtherAnswersIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<ReleaseVersion?> never = new();
        Draw(mode, "about-check-asking", () => Pressed(_ => never.Task, answered: false));
        Draw(mode, "about-check-newest", () => Pressed(_ => Task.FromResult<ReleaseVersion?>(V("0.9.1")), answered: true));
        Draw(mode, "about-check-failed", () => Pressed(_ => Task.FromResult<ReleaseVersion?>(null), answered: true));
    });

    private static AboutWindow Pressed(Func<CancellationToken, Task<ReleaseVersion?>> check, bool answered)
    {
        AboutWindow w = new(_ => null, Path.GetTempPath(), () => true) { News = new ReleaseNews(V("0.9.1")), CheckReleases = check };
        w.ACheckNew.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        if (answered) { Assert.True(Sta.Until(() => w.ACheckNew.IsEnabled)); }
        else { Assert.False(w.ACheckNew.IsEnabled); }
        Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
        return w;
    }

    private static void Draw(BrandMode mode, string name, Func<Window> make)
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        Window w = make();
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        Looks.ShowOutOfSight(w);
        w.UpdateLayout();
        foreach (double scale in Scenes.Scales)
        {
            RenderTargetBitmap shot = Scenes.ShotOf(w, scale);
            Assert.True(shot.PixelWidth > 100 && shot.PixelHeight > 100, name);
            if (Scenes.OutFolder is { } folder) { Scenes.Save(shot, Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
        w.Close();
    }
}
