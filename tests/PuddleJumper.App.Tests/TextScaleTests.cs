// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Windows' Settings &gt; Accessibility &gt; Text size, in Puddle Jumper's windows: every window's text, boxes and mark follow the setting, at
/// once, while the app runs. The setting itself (what is read, how it is held, the watcher) is the library's, tested in Sgc.Shell.Tests.
/// </summary>
[Collection("TextScale")]
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed partial class TextScaleTests
{
    private static readonly PuddleJumper.Core.SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    [Fact]
    public void AllTextScalesWithTheSetting() => Sta.Run(() =>
    {
        foreach ((string name, Func<Window> make) in AllWindows())
        {
            Window plain = make();
            List<double> designed = [.. Looks.Walk(plain).OfType<FrameworkElement>().Select(e => TextElementSize(e))];
            plain.Close();
            using (TextScale.Force(225))
            {
                Window big = make();
                List<double> now = [.. Looks.Walk(big).OfType<FrameworkElement>().Select(e => TextElementSize(e))];
                Assert.Equal(designed.Count, now.Count);
                for (int i = 0; i < now.Count; i++)
                {
                    Assert.True(Math.Abs(now[i] - (designed[i] * 2.25)) < 0.02, name + ": element " + i + " has text " + now[i] + " but " + (designed[i] * 2.25) + " was expected");
                }
                big.Close();
            }
        }
    });

    private static double TextElementSize(FrameworkElement e) => (double)e.GetValue(System.Windows.Documents.TextElement.FontSizeProperty);

    internal static IEnumerable<(string Name, Func<Window> Make)> AllWindows()
    {
        yield return ("Main", () => ShownMain());
        yield return ("Connections", () => ConnectionsScenes.With(ConnectionsScenes.Full));
        yield return ("Settings", () => new PjSettings(Now, 0));
        yield return ("About", () => new PjAbout(_ => null, System.IO.Path.GetTempPath(), () => true));
        yield return ("Progress", () => new ProgressWindow());
        yield return ("Question", () => new Sgc.Shell.ConfirmWindow(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.ConfirmWords.RemoveApp()));
    }

    [Fact]
    public void TheTrayMenuFollowsTheSettingToo() => Sta.Run(() =>
    {
        using PuddleJumper.App.PjTrayIcon tray = PuddleJumper.App.PjTrayIcon.Real();
        tray.SetMenu([new PuddleJumper.Core.TrayMenuItem("Open Puddle Jumper", PuddleJumper.Core.TrayCommand.Open), new PuddleJumper.Core.TrayMenuItem("Close Puddle Jumper", PuddleJumper.Core.TrayCommand.Exit)], _ => { });
        ContextMenu menu = tray.MenuNow();
        double body = (double)menu.FindResource("Brand.Size.Body");
        foreach (MenuItem entry in menu.Items.OfType<MenuItem>())
        {
            Assert.Equal(body, entry.FontSize);
            using (TextScale.Force(150)) { Assert.Equal(body * 1.5, entry.FontSize); }
            using (TextScale.Force(225)) { Assert.Equal(body * 2.25, entry.FontSize); }
        }
    });
}
