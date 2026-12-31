// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>A test that needs a person's desktop: skipped in every ordinary run, and run by hand with <c>PJ_REAL_DESKTOP=1</c>.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RealDesktopFactAttribute : FactAttribute
{
    /// <summary>The variable that turns the test on.</summary>
    public const string Variable = "PJ_REAL_DESKTOP";

    /// <summary>Skips the test unless <see cref="Variable"/> is 1.</summary>
    public RealDesktopFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(Variable) != "1")
        {
            Skip = "Needs a real desktop and switches Windows to high contrast for a few seconds. Run by hand: set " + Variable + "=1 and PJ_REAL_DESKTOP_OUT to a folder, then dotnet test --filter RealDesktopTests (never part of tests\\check.ps1).";
        }
    }
}

/// <summary>
/// What a person at this PC would see, checked on this PC: Windows' own high contrast switched on for a few seconds
/// through <c>SystemParametersInfo(SPI_SETHIGHCONTRAST)</c> (the same call Windows' own setting makes), each Puddle Jumper window and the
/// tray icons and menu drawn and photographed in it, and then, in a <c>finally</c> that cannot be skipped, the exact previous state put back
/// and checked (flags, scheme, and every colour Windows keeps) with a loud failure if it did not come back. Never run by check.ps1.
/// <para>
/// Windows' own call turns high contrast off again, but leaves four values that record which scheme was last used
/// (<c>HKCU\Control Panel\Accessibility\HighContrast</c>), so the test puts those back itself.
/// </para>
/// </summary>
[Collection("TextScale")]
public sealed class RealDesktopTests
{
    private const uint SpiGetHighContrast = 0x0042;
    private const uint SpiSetHighContrast = 0x0043;
    private const uint SendChange = 0x0002;   // SPIF_SENDCHANGE: tell the windows; do not write the settings file (a crash cannot leave it on)
    private const uint UpdateIniFile = 0x0001;   // SPIF_UPDATEINIFILE: also keep the change in the settings (used only if the plain change did not take effect)
    private const uint HcfOn = 0x1;

    [RealDesktopFact]
    public void HighContrastWindowsAndTrayUseSystemColoursThenRestore()
    {
        string outDir = Environment.GetEnvironmentVariable("PJ_REAL_DESKTOP_OUT") ?? Path.Join(Path.GetTempPath(), "pj-real-desktop");
        _ = Directory.CreateDirectory(outDir);
        bool dryRun = Environment.GetEnvironmentVariable("PJ_REAL_DESKTOP_DRYRUN") == "1";
        StringBuilder log = new();
        void Say(string line) { log.AppendLine(line); File.WriteAllText(Path.Join(outDir, "real-desktop-log.txt"), log.ToString()); }

        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { Run(outDir, dryRun, Say); }
            catch (Exception e) { failure = e; Say("FAILED: " + e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) { throw new InvalidOperationException("the real desktop run failed; see " + Path.Join(outDir, "real-desktop-log.txt"), failure); }
    }

    private static void Run(string outDir, bool dryRun, Action<string> say)
    {
        TextScale.Reader = TextScale.ReadSetting;   // here the real setting, as the app reads it
        TextScale.Refresh();
        IntPtr oldAwareness = NativeMethods.SetThreadDpiAwarenessContext(new IntPtr(-4));   // per-monitor v2, as the program's manifest makes it
        say("Text size on this PC: " + TextScale.Percent + "%. Thread DPI awareness set to per-monitor v2 (was " + oldAwareness + ").");

        Snapshot before = Snapshot.Take();
        say("BEFORE: high contrast " + (before.On ? "ON" : "off") + ", flags 0x" + before.Flags.ToString("X", CultureInfo.InvariantCulture) + ", scheme '" + before.Scheme + "', "
            + before.Registry.Count + " colour/theme registry values recorded.");

#pragma warning disable WPF0001 // the theme switch the app itself uses (ThemeMode on the Application)
        PuddleJumper.App.App app = new();
        app.InitializeComponent();
        say("Application theme mode: " + app.ThemeMode);
#pragma warning restore WPF0001
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        Color normalWindow = SystemColors.WindowColor;
        bool switched = false;
        string? restoreFailure = null;
        try
        {
            say("--- normal look (for comparison) ---");
            Photograph(outDir, "normal", say);

            if (!dryRun)
            {
                say("Switching Windows to high contrast black through SPI_SETHIGHCONTRAST ...");
                Switch(on: true, "High Contrast Black");
                switched = true;
                Pump(2500);
                if (!SystemParameters.HighContrast || SystemColors.WindowColor == normalWindow)
                {
                    say("The plain switch did not change WPF's view (HighContrast " + SystemParameters.HighContrast + ", window colour " + SystemColors.WindowColor + "); asking again and keeping it in the settings until it is put back.");
                    Switch(on: true, "High Contrast Black", spif: SendChange | UpdateIniFile);
                    Pump(2500);
                }
                say("After the switch: SystemParameters.HighContrast = " + SystemParameters.HighContrast + "; Contrast.IsHigh = " + Contrast.IsHigh);
                say("System colours: window " + SystemColors.WindowColor + ", text " + SystemColors.WindowTextColor + ", gray text " + SystemColors.GrayTextColor
                    + ", highlight " + SystemColors.HighlightColor + ", highlight text " + SystemColors.HighlightTextColor + ", hot track " + SystemColors.HotTrackColor
                    + ", button face " + SystemColors.ControlColor + ", button text " + SystemColors.ControlTextColor);
                say("--- high contrast ---");
                Photograph(outDir, "highcontrast", say);
            }
            else
            {
                say("DRY RUN: high contrast was not switched.");
            }
        }
        finally
        {
            if (switched || dryRun)
            {
                // Put back exactly what was there, whatever happened above. Up to three tries, each checked against the record.
                bool restored = false;
                for (int attempt = 1; attempt <= 3 && !restored && !dryRun; attempt++)
                {
                    try
                    {
                        Switch(before.On, before.Scheme, before.Flags, attempt == 1 ? SendChange : SendChange | UpdateIniFile);
                        Pump(1500);
                        before.PutLastSchemeBack();
                        restored = Snapshot.Take().SameAs(before, out string difference);
                        say("Restore attempt " + attempt + ": " + (restored ? "exactly as before" : "NOT the same: " + difference));
                    }
                    catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                    {
                        say("Restore attempt " + attempt + " threw: " + e.Message);
                    }
                }
                Snapshot after = Snapshot.Take();
                bool same = after.SameAs(before, out string why);
                say("AFTER: high contrast " + (after.On ? "ON" : "off") + ", flags 0x" + after.Flags.ToString("X", CultureInfo.InvariantCulture) + ", scheme '" + after.Scheme + "'; "
                    + (same ? "every recorded value is exactly as before." : "DIFFERENT FROM BEFORE: " + why));
                say("SystemParameters.HighContrast now: " + SystemParameters.HighContrast);
                NativeMethods.SetThreadDpiAwarenessContext(oldAwareness);
                if (!same && !dryRun)
                {
                    File.WriteAllText(Path.Join(outDir, "RESTORE-FAILED.txt"), "High contrast could not be put back exactly: " + why);
                    restoreFailure = "RESTORE FAILED: " + why + ". The desktop may still be in high contrast. Stop and put it back by hand (Settings > Accessibility > Contrast themes > None).";
                }
            }
            app.Shutdown();
        }
        if (restoreFailure is not null) { say(restoreFailure); throw new InvalidOperationException(restoreFailure); }
    }

    // ---- what is drawn ----

    private static void Photograph(string outDir, string tag, Action<string> say)
    {
        SnowflakeReading running = new()
        {
            State = ProxyState.Running, ClientsNow = 3, NatType = "unrestricted", BrokerOk = true, BridgeOk = true, Version = "0.9.0",
            DayConnections = 5, PeriodConnections = 41, DayKB = 350, PeriodKB = 4600,
        };
        SnowflakeSettings settings = new(10, 12345, 0, 1, true, true);

        (string Name, Func<Window> Make)[] windows =
        [
            ("main-running", () => { PjMain w = new(); w.Apply(running, DateTimeOffset.Now); return w; }),
            ("main-not-working", () => { PjMain w = new(); w.Apply(null, DateTimeOffset.Now); return w; }),
            ("settings", () => { PjSettings w = new(settings, 0); w.Say(SettingsScenes.ProblemSaid, isProblem: true); return w; }),
            ("about", () => new PjAbout(_ => null, Path.GetTempPath(), () => true)),
            ("progress", () => { ProgressWindow w = new(); w.End(new ElevatedResult(false, "It could not finish, so nothing was changed.", Undone: true)); return w; }),
        ];
        foreach ((string name, Func<Window> make) in windows)
        {
            Window w = make();
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = 80;
            w.Top = 60;
            w.ShowActivated = false;
            w.Show();
            Pump(900);
            nint hwnd = new WindowInteropHelper(w).Handle;
            string screen = Path.Join(outDir, tag + "-" + name + "-window.png");
            string drawn = Path.Join(outDir, tag + "-" + name + "-wpf.png");
            Gdi.SaveWindow(hwnd, screen);
            SaveVisual(w, drawn);
            Looks.Pixels px = new(Looks.Picture(w, VisualTreeHelper.GetDpi(w).DpiScaleX, Colors.Magenta));
            say(tag + " " + name + ": window " + w.ActualWidth.ToString("0", CultureInfo.InvariantCulture) + "x" + w.ActualHeight.ToString("0", CultureInfo.InvariantCulture)
                + " DIPs at " + (VisualTreeHelper.GetDpi(w).DpiScaleX * 96).ToString("0", CultureInfo.InvariantCulture) + " dpi; text colours: " + Palette(px, 5));
            if (name == "main-running")
            {
                say(tag + " main-running: hero level = " + ((PjMain)w).AHero.Level + ", Contrast.IsHigh = " + Contrast.IsHigh);
                say(tag + " main-running: secondary text opacity = " + ((PjMain)w).AHero.Opacity.ToString(CultureInfo.InvariantCulture));
            }
            w.Close();
        }

        // the tray: its icons for each state, as the app draws them for this look, and its menu opened for real
        TrayLook look = TrayLook.Current();
        say(tag + " tray look: high contrast " + look.HighContrast + ", light taskbar " + look.LightTaskbar + ", size " + look.Size + ", text " + look.Text + ", window " + look.Window);
        TrayStrip(outDir, tag, look, say);
        ShellMenu(outDir, tag, say);
    }

    /// <summary>Every state's tray icon at the four sizes Windows asks for, as the app draws them for this look, enlarged 8 times on the colour Windows paints the taskbar in.</summary>
    private static void TrayStrip(string outDir, string tag, TrayLook look, Action<string> say)
    {
        SummaryLevel[] levels = Enum.GetValues<SummaryLevel>();
        int[] sizes = [16, 20, 24, 32];
        const int zoom = 8, pad = 8;
        DrawingVisual sheet = new();
        Color back = look.HighContrast ? look.Window : look.LightTaskbar ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20);
        int width = pad + (sizes.Sum() * zoom) + (pad * sizes.Length), height = pad + (levels.Length * (32 * zoom + pad));
        using (DrawingContext dc = sheet.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(back), null, new Rect(0, 0, width, height));
            RenderOptions.SetBitmapScalingMode(sheet, BitmapScalingMode.NearestNeighbor);
            const double magnify = zoom;
            const double rowStep = (32 * magnify) + pad;
            for (int row = 0; row < levels.Length; row++)
            {
                double x = pad;
                foreach (int size in sizes)
                {
                    BitmapSource icon = PuddleJumper.App.TrayIconImage.Render(levels[row], look.At(size));
                    double top = pad + (row * rowStep);
                    dc.DrawImage(icon, new Rect(x, top, icon.PixelWidth * magnify, icon.PixelHeight * magnify));
                    if (size == look.Size) { say(tag + " tray icon " + levels[row] + " at " + size + " px: " + PixelPalette(icon)); }
                    x += (size * magnify) + pad;
                }
            }
        }
        RenderTargetBitmap target = new(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(sheet);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(target));
        using FileStream file = File.Create(Path.Join(outDir, tag + "-tray-icons.png"));
        png.Save(file);
    }

    private static string PixelPalette(BitmapSource icon)
    {
        FormatConvertedBitmap converted = new(icon, PixelFormats.Bgra32, null, 0);
        byte[] bytes = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(bytes, converted.PixelWidth * 4, 0);
        Dictionary<string, int> count = [];
        for (int i = 0; i < bytes.Length; i += 4)
        {
            if (bytes[i + 3] == 0) { continue; }
            string c = "#" + bytes[i + 3].ToString("X2", CultureInfo.InvariantCulture) + bytes[i + 2].ToString("X2", CultureInfo.InvariantCulture) + bytes[i + 1].ToString("X2", CultureInfo.InvariantCulture) + bytes[i].ToString("X2", CultureInfo.InvariantCulture);
            count[c] = count.GetValueOrDefault(c) + 1;
        }
        return string.Join(" ", count.OrderByDescending(p => p.Value).Take(4).Select(p => p.Key + "x" + p.Value));
    }

    private static void ShellMenu(string outDir, string tag, Action<string> say)
    {
        PuddleJumper.App.PjTrayIcon tray = PuddleJumper.App.PjTrayIcon.Real();
        try
        {
            tray.SetMenu(
            [
                new TrayMenuItem("Open Puddle Jumper", TrayCommand.Open),
                new TrayMenuItem("Stop sharing", TrayCommand.Stop),
                new TrayMenuItem("Settings", TrayCommand.Settings),
                new TrayMenuItem("About", TrayCommand.About),
                new TrayMenuItem("Close Puddle Jumper", TrayCommand.Exit),
            ],
            _ => { });
            ContextMenu menu = tray.MenuNow();
            say(tag + " tray menu: font size " + menu.Items.OfType<MenuItem>().First().FontSize.ToString(CultureInfo.InvariantCulture) + " (designed " + menu.FindResource("Brand.Size.Body") + " at 100%, text size " + TextScale.Percent + "%)");
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
            menu.HorizontalOffset = 700;
            menu.VerticalOffset = 300;
            menu.IsOpen = true;
            Pump(1800);
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                say(tag + " tray menu item '" + item.Header + "': enabled " + item.IsEnabled + ", text paint " + (item.Foreground is SolidColorBrush f ? f.Color.ToString(CultureInfo.InvariantCulture) : item.Foreground?.GetType().Name) + ", opacity " + item.Opacity.ToString(CultureInfo.InvariantCulture));
            }
            double s =VisualTreeHelper.GetDpi(menu).DpiScaleX;
            Gdi.SaveScreen(new Int32Rect((int)(690 * s), (int)(290 * s), (int)(420 * s), (int)(330 * s)), Path.Join(outDir, tag + "-tray-menu.png"));
            menu.IsOpen = false;
            Pump(200);
        }
        finally
        {
            tray.Dispose();
        }
    }

    private static string Palette(Looks.Pixels px, int top)
    {
        Dictionary<Color, int> count = [];
        for (int y = 0; y < px.Height; y += 1)
        {
            for (int x = 0; x < px.Width; x += 1)
            {
                Color c = px.At(x, y);
                count[c] = count.GetValueOrDefault(c) + 1;
            }
        }
        return string.Join(", ", count.OrderByDescending(p => p.Value).Take(top).Select(p => p.Key + "x" + p.Value));
    }

    private static void SaveVisual(Window w, string path)
    {
        double scale = VisualTreeHelper.GetDpi(w).DpiScaleX;
        BitmapSource bitmap = Looks.Picture(w, scale, Colors.Magenta);   // magenta where the window draws nothing: Windows' own backdrop shows there
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(path);
        png.Save(file);
    }

    private static void Pump(int milliseconds)
    {
        DispatcherFrame frame = new();
        DispatcherTimer timer = new(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Normal, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    // ---- Windows' high contrast ----

    private static void Switch(bool on, string scheme, uint? flags = null, uint spif = SendChange)
    {
        IntPtr text = Marshal.StringToHGlobalUni(scheme);
        try
        {
            NativeMethods.HighContrast hc = new() { Size = (uint)Marshal.SizeOf<NativeMethods.HighContrast>(), Flags = (flags ?? 0x7E) & ~HcfOn | (on ? HcfOn : 0), Scheme = text };
            if (!NativeMethods.SystemParametersInfo(SpiSetHighContrast, hc.Size, ref hc, spif)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
    }

    /// <summary>Everything about the desktop's high contrast state that a restore must bring back.</summary>
    private sealed class Snapshot
    {
        private static readonly string[] Keys =
        [
            @"Control Panel\Colors",
            @"Control Panel\Accessibility\HighContrast",
            @"Control Panel\Desktop\WindowMetrics",
            @"Software\Microsoft\Windows\CurrentVersion\Themes",
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            @"Software\Microsoft\Windows\CurrentVersion\Themes\HighContrast",
        ];

        internal bool On { get; private init; }

        internal uint Flags { get; private init; }

        internal string Scheme { get; private init; } = string.Empty;

        internal Dictionary<string, string> Registry { get; private init; } = [];

        private const string LastScheme = @"Control Panel\Accessibility\HighContrast";

        private static readonly string[] LastSchemeValues =
        [
            "High Contrast Scheme",
            "Previous High Contrast Scheme MUI Value",
            "Previous High Contrast Scheme MUI Ptr",
            "LastUpdatedThemeId",
        ];

        private readonly (string Name, object? Value, RegistryValueKind Kind)[] _lastScheme = ReadLastScheme();

        private static (string Name, object? Value, RegistryValueKind Kind)[] ReadLastScheme()
        {
            using RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(LastScheme);
            return [.. LastSchemeValues.Select(name =>
                key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } value
                    ? (name, value, key.GetValueKind(name))
                    : (name, (object?)null, RegistryValueKind.None))];
        }

        /// <summary>Writes the values that record the last scheme as they were, and deletes one that was not there.</summary>
        internal void PutLastSchemeBack()
        {
            using RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(LastScheme, writable: true);
            foreach ((string name, object? value, RegistryValueKind kind) in _lastScheme)
            {
                if (value is null) { key?.DeleteValue(name, throwOnMissingValue: false); }
                else { key?.SetValue(name, value, kind); }
            }
        }

        /// <summary>The colours windows are drawn with now, not only those Windows has stored.</summary>
        private static Dictionary<string, string> InUse() => new()
        {
            ["in use|window"] = SystemColors.WindowColor.ToString(CultureInfo.InvariantCulture),
            ["in use|window text"] = SystemColors.WindowTextColor.ToString(CultureInfo.InvariantCulture),
            ["in use|button"] = SystemColors.ControlColor.ToString(CultureInfo.InvariantCulture),
            ["in use|button text"] = SystemColors.ControlTextColor.ToString(CultureInfo.InvariantCulture),
            ["in use|selection"] = SystemColors.HighlightColor.ToString(CultureInfo.InvariantCulture),
            ["in use|link"] = SystemColors.HotTrackColor.ToString(CultureInfo.InvariantCulture),
        };

        internal static Snapshot Take()
        {
            IntPtr buffer = Marshal.AllocHGlobal(1024);
            try
            {
                Marshal.WriteInt16(buffer, 0);
                NativeMethods.HighContrast hc = new() { Size = (uint)Marshal.SizeOf<NativeMethods.HighContrast>(), Scheme = buffer };
                if (!NativeMethods.SystemParametersInfo(SpiGetHighContrast, hc.Size, ref hc, 0)) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
                Dictionary<string, string> values = InUse();
                foreach (string path in Keys)
                {
                    using RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(path);
                    if (key is null) { values[path] = "(no key)"; continue; }
                    foreach (string name in key.GetValueNames())
                    {
                        object? v = key.GetValue(name);
                        values[path + "|" + name] = v is byte[] b ? Convert.ToHexString(b) : Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty;
                    }
                }
                return new Snapshot { On = (hc.Flags & HcfOn) != 0, Flags = hc.Flags, Scheme = Marshal.PtrToStringUni(hc.Scheme) ?? string.Empty, Registry = values };
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        internal bool SameAs(Snapshot other, out string difference)
        {
            List<string> differences = [];
            if (On != other.On) { differences.Add("on " + On + " vs " + other.On); }
            if (Flags != other.Flags) { differences.Add("flags 0x" + Flags.ToString("X", CultureInfo.InvariantCulture) + " vs 0x" + other.Flags.ToString("X", CultureInfo.InvariantCulture)); }
            if (On && Scheme != other.Scheme) { differences.Add("scheme '" + Scheme + "' vs '" + other.Scheme + "'"); }
            foreach (string k in Registry.Keys.Union(other.Registry.Keys))
            {
                if (Registry.GetValueOrDefault(k) != other.Registry.GetValueOrDefault(k)) { differences.Add(k + ": '" + Registry.GetValueOrDefault(k) + "' vs '" + other.Registry.GetValueOrDefault(k) + "'"); }
            }
            difference = string.Join("; ", differences);
            return differences.Count == 0;
        }
    }

    private sealed class Win32Exception(int code) : InvalidOperationException("Windows error " + code);

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct HighContrast
        {
            internal uint Size;
            internal uint Flags;
            internal IntPtr Scheme;
        }

        [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfoW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SystemParametersInfo(uint action, uint param, ref HighContrast value, uint flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    }
}

/// <summary>Pictures of what is really on the screen, through Windows' own drawing calls.</summary>
internal static class Gdi
{
    private const uint PrintFullContent = 2;   // PW_RENDERFULLCONTENT: what the desktop compositor shows, even if another window is over it

    /// <summary>Saves one window (frame, title bar and content, as Windows draws it) to a PNG.</summary>
    internal static void SaveWindow(nint window, string path)
    {
        _ = Native.GetWindowRect(window, out Native.Rect r);
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        Save(w, h, path, (dc) => Native.PrintWindow(window, dc, PrintFullContent));
    }

    /// <summary>Saves a part of the screen as it is now to a PNG.</summary>
    internal static void SaveScreen(Int32Rect area, string path)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        try { Save(area.Width, area.Height, path, dc => Native.BitBlt(dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020 | 0x40000000)); }
        finally { _ = Native.ReleaseDC(IntPtr.Zero, screen); }
    }

    private static void Save(int width, int height, string path, Func<IntPtr, bool> draw)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero);
        IntPtr dc = Native.CreateCompatibleDC(screen);
        IntPtr bitmap = Native.CreateCompatibleBitmap(screen, width, height);
        IntPtr old = Native.SelectObject(dc, bitmap);
        try
        {
            _ = draw(dc);
            Native.BitmapInfo info = new() { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            byte[] pixels = new byte[width * height * 4];
            _ = Native.GetDIBits(dc, bitmap, 0, (uint)height, pixels, ref info, 0);
            for (int i = 3; i < pixels.Length; i += 4) { pixels[i] = 255; }
            BitmapSource source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
            PngBitmapEncoder png = new();
            png.Frames.Add(BitmapFrame.Create(source));
            using FileStream file = File.Create(path);
            png.Save(file);
        }
        finally
        {
            _ = Native.SelectObject(dc, old);
            _ = Native.DeleteObject(bitmap);
            _ = Native.DeleteDC(dc);
            _ = Native.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { internal int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        internal struct BitmapInfo
        {
            internal int Size, Width, Height;
            internal short Planes, BitCount;
            internal int Compression, SizeImage, XPels, YPels, ColourUsed, ColourImportant;
            internal int Colour0;
        }

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(nint window, out Rect rect);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool PrintWindow(nint window, IntPtr dc, uint flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int ReleaseDC(IntPtr window, IntPtr dc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr CreateCompatibleDC(IntPtr dc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteDC(IntPtr dc);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, uint operation);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);
    }
}
