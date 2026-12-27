// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of a newer version being out: the real main window with its line at every step of the update, and About after its button found one. With <c>PJ_DESIGN_OUT</c> set
/// they are written as <c>main-new-version-*.png</c>, <c>about-new-version-*.png</c> and, for the button's other answers, <c>about-check-*.png</c>, at 100% and 150%, in the three colour sets.
/// </summary>
public sealed class NewVersionPicturesTests
{
    private static readonly UpdateStep[] AboutSteps = [UpdateStep.Downloading, UpdateStep.Ready, UpdateStep.FailedCheck, UpdateStep.NotStarted];

    private static DateTimeOffset Taken => new(new DateTime(2026, 12, 2, 10, 42, 0, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 2, 10, 42, 0)));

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
    public void TheMainWindowWithANewerVersionsLineIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        foreach (UpdateStep step in Enum.GetValues<UpdateStep>().Where(s => s != UpdateStep.None))
        {
            using UpdateStandIn update = PjUpdates.StandIn();   // some steps leave a setup file that goes with it
            Draw(mode, step == UpdateStep.Found ? "main-new-version" : "main-new-version-" + step.ToString().ToLowerInvariant(), () =>
            {
                update.GoTo(step);
                MainWindow w = new(new ProxyStatus(), new ReleaseNews(update.Update));
                w.Apply(Helping, Taken);
                Assert.Equal(Visibility.Visible, w.AStrip.Visibility);
                return w;
            });
        }
        using UpdateStandIn noPage = PjUpdates.StandIn();
        Draw(mode, "main-new-version-nopage", () =>
        {
            noPage.GoTo(UpdateStep.PageOnly);
            MainWindow w = new(new ProxyStatus(), new ReleaseNews(noPage.Update)) { OpenDownloadPage = () => throw new InvalidOperationException("no browser") };
            w.Apply(Helping, Taken);
            PjUpdates.Settle();
            w.AStrip.Line.First.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            return w;
        });
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutAfterItsButtonFoundANewerVersionIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        Draw(mode, "about-new-version", () => Pressed(PjUpdates.StandIn(ThisVersion, NextVersion), w => w.AGetNew.Visibility == Visibility.Visible));
        Draw(mode, "about-new-version-pageonly", () =>
        {
            UpdateStandIn update = PjUpdates.StandIn(ThisVersion, NextVersion);
            update.CanInstall = false;   // a copy that cannot install over itself: the page, and no Update
            AboutWindow w = Pressed(update, w => w.AGetNew.Visibility == Visibility.Visible);
            Assert.Equal("Get newer version " + NextVersion, w.AGetNew.Content);
            return w;
        });
    });

    /// <summary>About while it updates, and when that went wrong: what the button and the line under it say at each step.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutWhileItUpdatesIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        foreach (UpdateStep step in AboutSteps)
        {
            using UpdateStandIn update = PjUpdates.StandIn(ThisVersion, NextVersion);
            Draw(mode, "about-update-" + step.ToString().ToLowerInvariant(), () =>
            {
                update.GoTo(step);
                AboutWindow w = new(_ => null, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));
                Assert.Equal(Visibility.Visible, w.ANewRow.Visibility);
                Assert.Contains("Version " + ThisVersion, w.AVersion.Text, StringComparison.Ordinal);   // the version offered is above the one the picture shows
                return w;
            });
        }
    });

    /// <summary>The button's other answers: while it asks, when this is the newest, and, each with the download page, when it could not check and when this version was withdrawn.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void AboutsOtherAnswersAreDrawn(BrandMode mode) => Sta.Run(() =>
    {
        Draw(mode, "about-check-asking", () =>
        {
            UpdateStandIn update = PjUpdates.StandIn();
            update.Answering = new TaskCompletionSource().Task;   // never answers
            return Pressed(update, w => !w.ACheckNew.IsEnabled);
        });
        Draw(mode, "about-check-newest", () =>
        {
            AboutWindow w = Pressed(PjUpdates.StandIn(ThisVersion, ThisVersion), w => w.ACheckNew.IsEnabled);
            Assert.Equal(Visibility.Collapsed, w.AOpenPage.Visibility);
            return w;
        });
        Draw(mode, "about-check-failed", () =>
        {
            UpdateStandIn update = PjUpdates.StandIn();
            update.Newest = null;
            AboutWindow w = Pressed(update, w => w.ACheckNew.IsEnabled);
            Assert.Equal(Visibility.Visible, w.AOpenPage.Visibility);
            Assert.Equal(Visibility.Collapsed, w.AGetNew.Visibility);
            return w;
        });
        Draw(mode, "about-check-installed", () =>
        {
            UpdateStandIn update = PjUpdates.StandIn(ThisVersion, NextVersion);
            update.Installed = NextVersion;   // another account updated the app
            AboutWindow w = Pressed(update, w => w.ACheckNew.IsEnabled);
            Assert.Equal(Visibility.Visible, w.AOpenNew.Visibility);
            return w;
        });
        Draw(mode, "about-check-withdrawn", () =>
        {
            UpdateStandIn update = PjUpdates.StandIn(newest: "0.8.9");
            update.Withdrawn = true;
            AboutWindow w = Pressed(update, w => w.ACheckNew.IsEnabled);
            Assert.Equal("This version was withdrawn.", w.ANewState.Text);
            return w;
        });
    });

    // the program's own version, which About shows, and the next one: a picture never offers an older version, whatever this one is
    private static string ThisVersion { get; } = typeof(AboutWindow).Assembly.GetName().Version!.ToString(3);

    private static string NextVersion { get; } = Next(new Version(ThisVersion));

    private static string Next(Version now) => new Version(now.Major, now.Minor, now.Build + 1).ToString();

    private static AboutWindow Pressed(UpdateStandIn update, Func<AboutWindow, bool> until)
    {
        AboutWindow w = new(_ => null, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));
        w.ACheckNew.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => until(w)));
        if (w.AGetNew.Visibility == Visibility.Visible) { Assert.Contains("Version " + ThisVersion, w.AVersion.Text, StringComparison.Ordinal); }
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
            BitmapSource shot = Looks.Picture(w, scale, Scenes.Backdrop(mode));   // the whole window, its title bar too
            Assert.True(shot.PixelWidth > 100 && shot.PixelHeight > 100, name);
            if (Scenes.OutFolder is { } folder) { Scenes.Save(shot, Path.Join(folder, $"{name}-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
        w.Close();
    }
}
