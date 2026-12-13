using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Point = System.Drawing.Point;

namespace RalseiPet;

// Opt-in Windows probe. All pets use an in-memory profile and a simulated
// cursor. A real platform handle is still needed for transparency and routing.
internal sealed class FollowBenchmark : Application
{
    readonly Stopwatch clock = new();
    readonly List<double> gaps = [];
    readonly Process process = Process.GetCurrentProcess();
    PetView main;
    Point center;
    PixelPoint previous;
    int phase, moves, count;
    double start, last, nextSample, cpu, ram;
    int samples, cycle;
    bool soak;
    static readonly FollowStyle[] soakStyles =
        [FollowStyle.Spring, FollowStyle.Direct, FollowStyle.Path, FollowStyle.Spring, FollowStyle.Spring];
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process, uint flags);
    static readonly (string Name, double From, double To)[] periods =
        [("parked", 3, 11), ("moving", 13, 29), ("parked", 32, 40)];

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var app = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        soak = app.Args.Contains("--soak");
        count = soak || app.Args.Contains("--fleet") ? 8 : 1;
        int scale = count == 1 ? 5 : 3;
        string root = AppContext.BaseDirectory;
        var config = PetConfig.Load(root);
        config.defaultScale = scale;
        config.multiplayerEnabled = count > 1;
        config.sceneSoundsEnabled = config.obsEnabled = false;
        PetView Create(int slot)
        {
            var state = new PetState { form = "white", scale = scale, automaticIdle = false, windEnabled = false,
                favoriteAnimations = [], ghostMode = true, fleetGhostMode = true, fleetClickThrough = true,
                fleetFollowStyle = FollowStyle.Spring, soloFollowEnabled = true, syncMouse = true,
                isFollowingMouse = true, fleetSlots = [0] };
            return new PetView(root, config, null, DesktopPointer.Open(Cursor), main, slot, state);
        }
        main = Create(0);
        app.MainWindow = main;
        var screen = soak ? main.Screens.All.FirstOrDefault(s => !s.IsPrimary) ?? main.Screens.Primary : main.Screens.Primary;
        var area = screen.WorkingArea;
        center = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
        main.Opened += (_, _) =>
        {
            for (int i = 1; i < count; i++)
            {
                var child = Create(i);
                main.Party.Windows.Add(child);
                main.State.fleetSlots.Add(i);
                child.Show();
            }
            main.Party.Reconcile(true);
            Console.WriteLine("pets,phase,seconds,cpu_pct,working_set_MiB,ticks_s,moves_s,p95_ms" +
                (soak ? ",cycle,style,private_MiB,managed_MiB,handles,gdi,user" : ""));
            clock.Start();
            DispatcherTimer.RunOnce(() =>
            {
                if (phase < periods.Length) app.Shutdown(1);
            }, TimeSpan.FromSeconds(soak ? soakStyles.Length * 45 : 45));
        };
        app.Exit += (_, _) => process.Dispose();
        base.OnFrameworkInitializationCompleted();
    }

    // Roster samples one global cursor per tick. Read the previous completed
    // window position, including OS rounding. Do not count a tick as a move.
    Point? Cursor()
    {
        double t = clock.Elapsed.TotalSeconds;
        if (phase < periods.Length && t >= periods[phase].From)
        {
            var pos = main.Position;
            if (samples == 0)
            {
                start = nextSample = t;
                cpu = process.TotalProcessorTime.TotalMilliseconds;
            }
            else
            {
                gaps.Add((t - last) * 1000);
                if (pos != previous) moves++;
            }
            last = t;
            previous = pos;
            if (t >= nextSample)
            {
                // This benchmark uses normal uncropped follow poses with no
                // props. Validate every member, not just the leading window.
                foreach (var view in main.Party.Windows)
                {
                    var origin = view.Session.Origin;
                    if (view.Position != new PixelPoint(origin.X, origin.Y))
                        throw new InvalidOperationException("Native window diverged from simulated position");
                }
                process.Refresh();
                ram += process.WorkingSet64 / 1048576d;
                samples++;
                nextSample = t + .5;
            }
            if (t >= periods[phase].To) Report(t);
        }
        double u = t >= 11 && t < 29 ? (t - 11) * Math.PI : 0;
        return new Point(center.X + (int)(355 * Math.Sin(u)), center.Y + (int)(36 * Math.Sin(2 * u)));
    }

    void Report(double now)
    {
        double elapsed = now - start;
        double percent = (process.TotalProcessorTime.TotalMilliseconds - cpu) / (10 * elapsed * Environment.ProcessorCount);
        var period = periods[phase++];
        if (gaps.Count < 2 || (period.Name == "moving" && moves == 0) ||
            main.Party.Windows.Count != count || main.Party.Windows.Any(v => !v.Session.Following))
            throw new InvalidOperationException("Incomplete follow measurement");
        gaps.Sort();
        string summary = FormattableString.Invariant(
            $"{count},{period.Name},{elapsed:F2},{percent:F3},{ram / samples:F1},{gaps.Count / elapsed:F2},{moves / elapsed:F2},{gaps[(int)(gaps.Count * .95)]:F2}");
        if (soak)
        {
            process.Refresh();
            summary += FormattableString.Invariant(
                $",{cycle + 1},{soakStyles[cycle]},{process.PrivateMemorySize64 / 1048576d:F1},{GC.GetTotalMemory(false) / 1048576d:F1},{process.HandleCount},{GetGuiResources(process.Handle, 0)},{GetGuiResources(process.Handle, 1)}");
        }
        Console.WriteLine(summary);
        samples = moves = 0;
        ram = 0;
        gaps.Clear();
        if (phase != periods.Length) return;
        if (!soak || ++cycle == soakStyles.Length) Dispatcher.UIThread.Post(main.Close);
        else Dispatcher.UIThread.Post(() =>
        {
            main.ApplyFleetPreferences(soakStyles[cycle], true);
            clock.Restart();
            phase = 0;
        });
    }
}
