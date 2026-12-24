// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>The main window after Start sharing was held back by a folder that others can change, with Learn more open.</summary>
[Collection("TextScale")]
public sealed class FolderToCheckPicturesTests
{
    private static DateTimeOffset Taken => new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(BrandMode.Light, 100)]
    [InlineData(BrandMode.Dark, 100)]
    [InlineData(BrandMode.HighContrast, 100)]
    [InlineData(BrandMode.Light, 225)]
    [InlineData(BrandMode.Dark, 225)]
    [InlineData(BrandMode.HighContrast, 225)]
    public void TheFolderToCheckIsDrawn(BrandMode mode, int text) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(text);
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        MainWindow w = new(new ProxyStatus(), new ReleaseNews()) { Clock = () => Taken, IsFolderOpen = () => Task.FromResult(true) };
        try
        {
            w.Apply(new SnowflakeReading { State = ProxyState.PausedByUser, Stop = new StopFound(true, Taken) }, Taken);
            PjLooks.Dress(w, mode);
            Looks.ShowOutOfSight(w);
            w.MaxHeight = Scenes.LaptopWorkHeight;
            w.AAction.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => !w.IsActing));
            Assert.Equal(MainWindow.FolderNeedsChecking, w.AHero.Line);
            w.AHero.IsOpen = true;
            Looks.Settle(w);
            string file = $"folder{(text > 100 ? $"-{text}" : string.Empty)}-{Scenes.Slug(mode)}";
            foreach (double scale in Scenes.Scales)
            {
                BitmapSource picture = Looks.Picture(w, scale, Scenes.Backdrop(mode));
                if (scale == 1) { PictureChecks.AssertDrawnAndLegible(w, picture, file); }
                if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, Path.Combine(folder, $"real-main-{file}{Scenes.At(scale)}.png")); }
            }
        }
        finally { w.Close(); }
    });
}
