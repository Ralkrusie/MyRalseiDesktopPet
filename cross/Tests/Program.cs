using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace RalseiPet;

internal static class Tests
{
    static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--benchmark") || args.Contains("--soak"))
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires a Windows desktop");
            return Program.ConfigurePlatform<FollowBenchmark>(args).StartWithClassicDesktopLifetime(args);
        }
        if (args.Contains("--native-game"))
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires a Windows desktop");
            return Program.ConfigurePlatform<GameWindowChecks>(args).StartWithClassicDesktopLifetime(args);
        }
        if (OperatingSystem.IsWindows() && args.Contains("--native-window"))
            return Program.ConfigurePlatform<WindowChecksApp>(args).StartWithClassicDesktopLifetime(args);
        if (OperatingSystem.IsWindows() && args.Contains("--native"))
            return Program.ConfigurePlatform<NativeChecks>(args).StartWithClassicDesktopLifetime(args);
        string root = AppContext.BaseDirectory;
        bool measure = args.Contains("--motion-benchmark");
        if (!measure)
        {
            CoreChecks.Run(root);
            WinInputChecks.Run();
            ObsChecks.Run();
            SessionChecks(PetConfig.Load(root));
        }
        AppBuilder.Configure<DesktopApp>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        if (measure) { SoakChecks.MeasureMotion(root); return 0; }
        Check(Program.UseSoftware([]) && Program.UseSoftware(["--fleet"]) &&
            Program.UseSoftware(["--software-renderer"]) && !Program.UseSoftware(["--default-renderer"]) &&
            !Program.UseSoftware(["--software-renderer", "--default-renderer"]),
            "Windows renderer defaults and explicit override");
        EffectChecks.Run(root);
        SettingsChecks.Run(root);
        RendererChecks.Run(root);
        UpdateChecks.Run(root);
        WindowChecks(root);
        SoakChecks.Run(root);
        ScatterChecks.Run();
        GestureChecks.Run(root);
        GameSessionChecks.Run(root);
        MotionChecks.Run(root);
        MenuChecks.Run(root);
        TrayChecks.Run(root);
        FleetChecks.Run(root);
        return 0;
    }

    static void SessionChecks(PetConfig config)
    {
        var work = new Rectangle(-1600, 0, 1600, 900);
        var state = new PetState { scale = 2, form = "white", windEnabled = false };
        var session = new PetSession(config, state, work, _ => work, new Random(123));
        Check(session.Tick(0, null).Clip == "whiteIdle", "Idle");
        double time = 0;
        foreach (int x in new[] { 8, 21, 8, 21 })
            session.Tick(time += .03, new Point(session.Origin.X + x * state.scale, session.Origin.Y + 10 * state.scale));
        Check(session.CurrentAction == "ears", "Head stroke");
        session.Click(.13);
        Check(session.Tick(.15, null).Action == "wave", "Click");
        session.SwitchForm(.2);
        Check(session.Tick(.3, null).Clip == "watchHat" && state.form == "black", "Hat");
        session.SwitchForm(.5);
        Check(session.Tick(.6, null).Clip == "pullHat" && state.form == "white", "Reveal");

        var next = new Point(-900, 400);
        session.Drag(next, 1);
        Check(session.Tick(1, null).Clip.Contains("Held") && session.Feet == next, "Drag");
        session.SetMode(Walking.Nearby, 2);
        var range = Walking.Range(Walking.Nearby, next, work, state.scale, config.movement);
        for (int i = 0; i < 150; ++i)
        {
            session.Tick(2 + i / 30d, null);
            Check(Walking.Clamp(session.Feet, range) == session.Feet, "Nearby");
        }
        session.SetMode(Walking.Edge, 8);
        var bounds = Walking.Bounds(work, state.scale);
        for (int i = 0; i < 3000; ++i)
        {
            var pose = session.Tick(8 + i / 30d, null);
            Check(config.animations.ContainsKey(pose.Clip) &&
                Walking.Dock(session.Feet, bounds) == session.Feet, "Edge");
        }
        foreach (var style in Enum.GetValues<FollowStyle>())
        {
            session.Place(next, 110);
            session.StartFollow(style, 110);
            for (int i = 0; i < 120; ++i)
                session.Tick(110 + i / 60d, new Point(-250, 600));
            Check(session.Following && session.Feet.X > next.X, "Following " + style);
            session.Tick(113, null);
            Check(!session.Following && state.movementMode == Walking.Still, "Tracking loss");
        }
        foreach (var scene in Enumerable.Range(1, 5).SelectMany(config.MenuAnimations))
        {
            state.form = scene.form;
            session.RequestScene(scene.action, 115);
            Check(session.Tick(115, null).Action == scene.action && state.form == scene.form, scene.label);
        }
        state.form = "white";
        session.SetMode(Walking.Still, 116);
        session.Play("wave", 117);
        session.ToggleFavorite("wave", 117);
        session.Tick(130, null);
        Check(session.Tick(131 + config.ambient.intervalSecondsMax, null).Action == "wave", "Favorite");
        session.ToggleFavorite("wave", 300);
        Check(state.favoriteAnimations.Count == 0, "Remove favorite");
        Console.WriteLine("Session passed · gestures, walks, follow fallback, scene forms and favorites");
    }

    static void WindowChecks(string root)
    {
        var temp = Directory.CreateTempSubdirectory("ralsei-ui-");
        try
        {
            string file = Path.Combine(temp.FullName, "state.json");
            Json.WriteAtomic(file, new PetState { form = "white", scale = 3, windEnabled = false });
            var view = new PetView(root, PetConfig.Load(root), file, new DesktopPointer());
            view.Show();
            Dispatcher.UIThread.RunJobs();
            using var frame = view.CaptureRenderedFrame();
            Check(frame?.PixelSize.Width > 0 && frame.PixelSize.Height > 0, "Empty Avalonia window");
            using (var buffer = frame.Lock())
            {
                int transparent = 0, visible = 0;
                for (int y = 0; y < buffer.Size.Height; ++y)
                    for (int x = 0; x < buffer.Size.Width; ++x)
                        if (Marshal.ReadByte(buffer.Address, y * buffer.RowBytes + 4 * x + 3) == 0) ++transparent;
                        else ++visible;
                Check(transparent > 0 && visible > 0, "Missing transparency or sprite");
            }
            var cache = new HashSet<int>();
            using var first = JsonDocument.Parse(view.CaptureObs(null, cache, true));
            using var again = JsonDocument.Parse(view.CaptureObs(null, cache, false));
            using var missing = JsonDocument.Parse(view.CaptureObs("999", cache, false));
            var png = first.RootElement.GetProperty("images").EnumerateObject().Single().Value.GetString();
            Check(png.StartsWith("iVBORw0KGgo") && first.RootElement.GetProperty("sprites").GetArrayLength() == 1 &&
                !again.RootElement.GetProperty("images").EnumerateObject().Any() &&
                missing.RootElement.GetProperty("sprites").GetArrayLength() == 0, "OBS frames and monitor selection");
            var p = new Avalonia.Point(view.Width / 2, view.Height / 2);
            var before = view.Position;
            view.MouseDown(p, MouseButton.Left);
            view.MouseMove(new Avalonia.Point(p.X - 30, p.Y - 35), RawInputModifiers.LeftMouseButton);
            view.MouseUp(p, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Check(view.Position != before && PetState.Load(file, 3).form == "white", "Drag moved or switched form incorrectly");
            view.Recall();
            Dispatcher.UIThread.RunJobs();
            p = new Avalonia.Point(view.Width / 2, view.Height / 2);
            view.MouseMove(p);
            for (int i = 0; i < 2; ++i)
            {
                view.MouseDown(p, MouseButton.Left);
                view.MouseUp(p, MouseButton.Left);
            }
            Check(PetState.Load(file, 3).form == "black", "Double-click should switch form");
            view.MouseDown(p, MouseButton.Right);
            view.MouseUp(p, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(view.Session.Switching && !view.ContextMenu.IsOpen, "Menu interrupted a form switch");
            view.Session.Rest(0);
            view.MouseDown(p, MouseButton.Right);
            view.MouseUp(p, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(view.ContextMenu.IsOpen, "Right-click menu did not open");
            var items = view.ContextMenu.Items.OfType<MenuItem>().ToArray();
            var chapters = items.Single(i => Equals(i.Header, "场景动画"));
            Check(chapters.Items.OfType<MenuItem>().Sum(i => i.Items.Count) == 68, "Scene menu");
            Check(items.Any(i => Equals(i.Header, "退出桌宠")), "Missing exit");
            view.ContextMenu.Close();
            view.ShowAccessMenu();
            Dispatcher.UIThread.RunJobs();
            Check(view.ContextMenu.IsOpen, "Tray and hotkey menu did not open");
            view.ContextMenu.Close();
            var settings = new SettingsWindow(root, Path.Combine(temp.FullName, "pet.config.json"),
                (_, persist) => persist(), view);
            settings.Show();
            settings.OpenPage("OBS 浏览器源");
            Dispatcher.UIThread.RunJobs();
            var selection = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settings).OfType<ComboBox>()
                .Single(c => c.Name == "obsDisplay");
            selection.SelectedIndex = 1;
            Check(settings.SaveDraft() && PetState.Load(file, 3).obsDisplayName == "1", "OBS monitor save");
            settings.Close();
            view.Recall();
            view.Close();
            Check(PetState.Load(file, 3).positioned, "Missing position on close");
            Console.WriteLine("Window passed · alpha, drag, double-click, context menu, OBS frames, recall and close");
        }
        finally { temp.Delete(recursive: true); }
    }
}
