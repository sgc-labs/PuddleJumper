// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using Sgc.Shell.Design;
using PuddleJumper.App;

namespace PjAboutCpu;

/// <summary>
/// Measures the CPU Puddle Jumper's About window uses (release checklist step 7; Chappa'ai's own measure is sgc-labs/Chappaai#136):
/// the CPU this process uses, all its threads (WPF's UI and render threads among them), as a percentage of one core, while the window
/// is shown with its mark moving, minimised, hidden, shown with the still mark (as with Windows' animation effects off) and closed.
/// Each state settles for two seconds before it is measured, and every run measures them all; the last line is the median of the runs.
/// </summary>
/// <remarks>
/// <para>dotnet run -c Release --project tools\PjAboutCpu -- [--seconds 20] [--runs 5] [--offscreen] [--any-cpu]</para>
/// <para>
/// The window has the app's own look: the family's styles and tokens from Sgc.Shell's Brand.xaml, followed in Windows' light, dark or
/// high contrast colours, as App.xaml and App.xaml.cs give it. The buttons it has open nothing: the program it would start is never started.
/// </para>
/// <para>
/// The CPU is counted in processor cycles (QueryProcessCycleTime), which Windows counts exactly, and turned into time at the processor's
/// rated speed. The processor time Task Manager shows is sampled at each 15.6 ms clock tick instead, too coarse for a thread that works
/// for a millisecond 30 times a second (Chappa'ai's measure saw a hidden window's 1.3% shown as 0.2% or less).
/// </para>
/// <para>
/// The process runs on logical processors 2 and 3 only, unless --any-cpu is given (or the PC has fewer than four). Left to Windows, its
/// threads move between fast and slow cores and clock speeds, and one build measured from 4.5% to 7.7% over five runs; on two fixed
/// processors, from 4.4% to 4.9%.
/// </para>
/// <para>
/// The window is shown without taking the focus, in the middle of the screen, or far off screen with --offscreen (where Windows does not
/// draw it, so it costs less). Nothing is saved and no setting is changed.
/// </para>
/// </remarks>
internal static class Program
{
    private static readonly string[] States = ["moving", "minimised", "hidden", "still", "closed"];

    [STAThread]
    private static int Main(string[] args)
    {
        int seconds = Option(args, "--seconds", 20);
        int runs = Option(args, "--runs", 5);
        bool offScreen = args.Contains("--offscreen", StringComparer.OrdinalIgnoreCase);
        bool anyCpu = args.Contains("--any-cpu", StringComparer.OrdinalIgnoreCase);
        if (seconds < 1 || runs < 1)
        {
            Console.Error.WriteLine("--seconds and --runs take a whole number from 1");
            return 2;
        }
        double hz = CyclesPerSecond();
        if (!anyCpu && Environment.ProcessorCount >= 4)
        {
            using Process me = Process.GetCurrentProcess();
            me.ProcessorAffinity = 0b1100;                // logical processors 2 and 3
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // the app's look, as App.xaml and App.xaml.cs give it
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml") });
        BrandTheme.Follow(app.Resources);
        var results = new List<double[]>();
        app.Startup += async (_, _) =>
        {
            try
            {
                string where = anyCpu || Environment.ProcessorCount < 4 ? "any processor" : "processors 2 and 3";
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Puddle Jumper's About window CPU, % of one core at {hz / 1e6:0} MHz, on {where} of {Environment.ProcessorCount}, {seconds} s a state, {runs} run(s){(offScreen ? ", off screen" : "")}"));
                Console.WriteLine("run  " + string.Join("", States.Select(s => s.PadLeft(11))));
                for (int r = 1; r <= runs; r++)
                {
                    double[] row = await OneRun(seconds, offScreen, hz);
                    results.Add(row);
                    Console.WriteLine(Row(r.ToString(CultureInfo.InvariantCulture), row));
                }
                if (runs > 1)
                {
                    Console.WriteLine(Row("med", [.. Enumerable.Range(0, States.Length).Select(i => Median(results.Select(x => x[i])))]));
                }
            }
            finally
            {
                app.Shutdown();
            }
        };
        return app.Run();
    }

    private static async Task<double[]> OneRun(int seconds, bool offScreen, double hz)
    {
        var row = new double[States.Length];
        AboutWindow w = Place(new AboutWindow(NeverStarts, AppContext.BaseDirectory, static () => false), offScreen);
        w.Show();
        row[0] = await Measure(seconds, hz);
        w.WindowState = WindowState.Minimized;
        row[1] = await Measure(seconds, hz);
        w.WindowState = WindowState.Normal;
        w.Hide();
        row[2] = await Measure(seconds, hz);
        w.Close();

        AboutWindow still = Place(new AboutWindow(NeverStarts, AppContext.BaseDirectory, static () => true), offScreen);
        still.Show();
        row[3] = await Measure(seconds, hz);
        still.Close();
        row[4] = await Measure(seconds, hz);
        return row;
    }

    /// <summary>What the window's buttons would start: nothing, so a click during a measure opens no page or file.</summary>
    private static Process? NeverStarts(ProcessStartInfo _) => null;

    private static AboutWindow Place(AboutWindow w, bool offScreen)
    {
        w.ShowActivated = false;                          // never takes the focus from what you are doing
        if (offScreen)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.Left = -20000;
            w.Top = -20000;
        }
        return w;
    }

    /// <summary>Lets the window settle for two seconds, then measures this process's CPU for <paramref name="seconds"/>.</summary>
    private static async Task<double> Measure(int seconds, double hz)
    {
        await Task.Delay(2000);
        ulong c0 = Cycles();
        long t0 = Stopwatch.GetTimestamp();
        await Task.Delay(TimeSpan.FromSeconds(seconds));
        ulong cycles = Cycles() - c0;
        return 100 * cycles / hz / Stopwatch.GetElapsedTime(t0).TotalSeconds;
    }

    // GetCurrentProcess gives a pseudo-handle that needs no closing, so no Process object is left to dispose.
    private static ulong Cycles() =>
        QueryProcessCycleTime(GetCurrentProcess(), out ulong n) ? n : throw new InvalidOperationException("QueryProcessCycleTime failed");

    /// <summary>The processor's rated speed, as Windows measured it at start-up.</summary>
    private static double CyclesPerSecond()
    {
        object? mhz = Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", null);
        return mhz is int m && m > 0 ? m * 1e6 : throw new InvalidOperationException("the processor's speed is not in the registry");
    }

    private static string Row(string label, double[] values) =>
        label.PadRight(5) + string.Join("", values.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture).PadLeft(11)));

    private static double Median(IEnumerable<double> values)
    {
        double[] v = [.. values.Order()];
        return v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
    }

    private static int Option(string[] args, string name, int fallback)
    {
        int i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : fallback;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr GetCurrentProcess();
}
