using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using static RalseiPet.WindowSupport;

namespace RalseiPet;

internal static class UpdateChecks
{
    static int count;
    static void Check(bool ok, string message)
    {
        ++count;
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        Check(config.defaultScale == 5 && config.sceneVolumePercent == 100 && config.ScarfStepHundredths == 6000 &&
            config.scarfGradient == "length" && !config.desktopOnly, "Bundled defaults");
        config.sceneSoundsEnabled = false;
        config.obsEnabled = false;
        var scratch = Directory.CreateTempSubdirectory("ralsei-update-");
        try
        {
            Login(scratch.FullName);
            Sound(root);
            Gallery(root, config);
            Clock();
            Geometry();
            Gestures(root, config);
            Desktop(root, config, scratch.FullName);
            Console.WriteLine($"Update passed · {count} checks for gallery, storage, timers, rendering, ledges, sound, startup and recovery");
        }
        finally { scratch.Delete(true); }
    }

    static void Login(string folder)
    {
        string target = Path.Combine(folder, "autostart", "ralsei.desktop");
        var login = new DesktopLogin(target, "/home/Desk pets/100% pet/Ralsei.Desktop");
        Check(!login.Enabled && !File.Exists(target), "Startup opt-in");
        Check(login.Save(true) && File.ReadAllText(target).Contains("100%% pet") &&
            login.Enabled && login.OtherPath == null, "XDG quoted path");
        var moved = new DesktopLogin(target, "/home/new/Ralsei.Desktop");
        Check(moved.OtherPath != null && moved.Save(true) && moved.OtherPath == null, "XDG move");
        File.WriteAllText(target, "unrelated");
        bool rejected = false;
        try { moved.Save(false); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected && File.ReadAllText(target) == "unrelated", "XDG conflict");
        moved.Refresh();
        Check(moved.Error != null, "Foreign startup file");
        File.Delete(target);
        moved.Refresh();
        Check(moved.Save(true) && moved.Save(false) && !File.Exists(target), "Startup opt-out");
        if (!OperatingSystem.IsWindows()) return;
        string command = null;
        byte[] approval = null;
        var fake = new LoginStartup(@"C:\test folder\Ralsei.exe", _ => command, (_, value) => command = value, _ => approval);
        var win = new DesktopLogin(fake);
        Check(win.Save(true) && command == "\"C:\\test folder\\Ralsei.exe\"" && win.Enabled, "Windows direct enable");
        approval = BitConverter.GetBytes(3);
        win.Refresh();
        Check(win.Denied && !win.Enabled && !win.Save(true), "Windows denial must survive retry");
        approval = BitConverter.GetBytes(2);
        win.Refresh();
        Check(win.Enabled && win.Save(false) && command == null, "Windows external approval and opt-out");
    }

    static void Sound(string root)
    {
        var wave = File.ReadAllBytes(Path.Combine(root, "assets", "sounds", "snd_bell.wav"));
        string path = null;
        using var audio = new SceneAudio(root, file => { if (file != null) path = file; return true; });
        Check(!audio.PlayCue("snd_bell", 0, true) && path == null, "Silent preview");
        Check(audio.PlayCue("snd_bell", 25, true) && File.Exists(path), "Attenuated preview");
        var quieter = File.ReadAllBytes(path);
        Check(!wave.SequenceEqual(quieter) && SceneSounds.ScalePcm16(wave, 25) && wave.SequenceEqual(quieter), "Preview PCM");
        audio.Stop();
        Check(!File.Exists(path), "Preview left an audio copy");
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "assets", "sounds"), "*.wav"))
            Check(SceneSounds.ScalePcm16(File.ReadAllBytes(file), 10), Path.GetFileName(file));
    }

    static void Gallery(string root, PetConfig config)
    {
        var catalog = AnimationGallery.Catalog(config).ToList();
        Check(catalog.Count == 68 && catalog.Count(e => e.Search.Contains("蹭鼻子")) == 2 &&
            catalog.Any(e => e.Title.StartsWith("BD ") && e.Scene.action == "dailyWhiteGiggle"), "Gallery search keys");
        var state = new PetState(config) { form = "white", windEnabled = false, automaticIdle = false };
        var work = new Rectangle(0, 0, 1600, 900);
        var pet = new PetSession(config, state, work, _ => work, new Random(1));
        var history = new List<string>();
        pet.OnManualScene = id => history.Add(id);
        var other = catalog.First(e => e.Scene.form == "black");
        pet.RequestScene(other.Scene.action, 0);
        Check(pet.Tick(0, null).Clip == "watchHat" && pet.Switching && history.Count == 0 &&
            state.form == "white", "Cross-form intro");
        bool scene = false, back = false;
        for (int i = 1; i < 2400; ++i)
        {
            var next = pet.Tick(i / 30d, null);
            scene |= next.Action == other.Scene.action && pet.DisplayForm == "black";
            back |= scene && next.Clip == "pullHat";
            if (back && !pet.Switching) break;
        }
        Check(scene && back && history.SequenceEqual([other.Scene.action]) && pet.DisplayForm == state.form &&
            state.form == "white" && !pet.Switching, "Cross-form restore");
        pet.RequestScene(other.Scene.action, 100);
        pet.Rest(100.1);
        pet.Tick(105, null);
        Check(history.Count == 1 && pet.DisplayForm == "white", "Unplayed scene in history");
        pet.Greet(110);
        Check(pet.Tick(109.8, null).Clip != pet.Tick(110, null).Clip, "Reply began before the greeting delay");
        using var bank = new SpriteBank(root, config);
        var held = config.animations.Take(128).Select(pair => bank.Get(pair.Key, pair.Value.ImageIndex(0))).ToList();
        foreach (var frame in held) ++frame.Viewers;
        var nextClip = config.animations.ElementAt(128);
        var extra = bank.Get(nextClip.Key, nextClip.Value.ImageIndex(0));
        Check(extra != null, "Frame cache stalled under simultaneous gallery and pet previews");
        foreach (var frame in held) --frame.Viewers;
        string played = null;
        var favorite = new List<string>();
        var gallery = new AnimationGallery(config, bank, favorite, history, id => played = id,
            id => { if (!favorite.Remove(id)) favorite.Add(id); });
        try
        {
            gallery.Show();
            Dispatcher.UIThread.RunJobs();
            T Field<T>(string key) where T : Control => gallery.GetVisualDescendants().OfType<T>().Single(c => c.Name == key);
            var results = Field<ListBox>("results");
            Check(results.ItemCount == 68 && Field<Image>("preview").Source != null, "Gallery preview");
            Field<TextBox>("query").Text = "蹭鼻子";
            Dispatcher.UIThread.RunJobs();
            Check(results.ItemCount == 2, "Gallery aliases");
            Field<Button>("toggleFavorite").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Field<CheckBox>("favoritesOnly").IsChecked = true;
            Check(results.ItemCount == 1 && favorite.Count == 1, "Favorite filter");
            Field<CheckBox>("favoritesOnly").IsChecked = false;
            Field<TextBox>("query").Text = "";
            Dispatcher.UIThread.RunJobs();
            Field<CheckBox>("soundOnly").IsChecked = true;
            Check(results.ItemCount == catalog.Count(e => e.Sound), "Sound filter");
            Field<CheckBox>("soundOnly").IsChecked = false;
            Field<CheckBox>("recentOnly").IsChecked = true;
            Check(results.ItemCount == 1, "Recent filter");
            Field<Button>("playAnimation").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(played == history[0], "Gallery launched wrong scene");
        }
        finally { if (gallery.IsVisible) gallery.Close(); }
    }

    static void Clock()
    {
        var s = new ScarfTimeline();
        var state = new PetState { scale = 5, scarfMode = "timer" };
        s.Begin("plain", new Point(50, 60), 0, true);
        Check(!s.Move(new Point(50, 70), 200, 600, 5, 10), "Plain scarf pulled");
        s.Begin("timer", new Point(50, 60), 0, false);
        Check(!s.Move(new Point(50, 90), 200, 600, 5, 10), "Pulled without Shift");
        s.Begin("timer", new Point(50, 60), 0, true);
        Check(!s.Move(new Point(70, 70), 200, 600, 5, 10), "Sideways drag mistaken for a pull");
        s.Begin("timer", new Point(50, 60), 0, true);
        Check(s.Move(new Point(50, 160), 207, 600, 5, 10), "Start pull");
        Check(s.Display(state, "length", 207, 0) == "00:01" && s.Extension == 100 && s.Color == 0xFFE278, "Half gradient");
        s.Release(12.34, true);
        Check(s.Remaining(12.34) == 100 && s.Status(13.339) == "00:01" && !s.Expired(13.339), "Fraction precision");
        Check(s.Display(state, "ratio", 207, 12.34) == "00:01" && s.Color == 0x50E3C0, "Ratio gradient");
        s.Begin("timer", new Point(50, 60), 12.34, true);
        s.Move(new Point(50, 160), 207, 600, 5, 30000);
        Check(s.RulerStep == 10 && s.Display(state, "length", 207, 12.34) == "00:02" &&
            s.Extension == 200 && s.Color == 0x50E3C0, "Captured step or last complete step");
        s.Release(12.35, false);
        Check(s.Remaining(12.35) == 99 && s.Expired(13.34) && !s.Expired(14) && s.Finished, "Escape and single expiry");
        s.Start(360000 * 29 + 1, 30000, 20);
        Check(s.Status(20) == "29:00:01" && s.Display(state, "length", 0, 20) == "29:00:01", "Long preset");
        s.Display(state, "length", 500, 20);
        s.Begin("timer", new Point(0, 600), 20, true);
        s.Move(new Point(0, 100), 500, 700, 5, 1);
        s.Release(20, true);
        Check(!s.Running && !s.Finished, "Upward cancellation");
        state.scarfMode = "spring";
        s.Begin("spring", new Point(0, 0), 21, true);
        s.Move(new Point(0, 999), 940, 1000, 5, 1);
        s.Display(state, "length", 940, 21);
        Check(s.Extension == 940 && s.Color == 0x64b5ff, "Elastic cap or default tint");
        s.Release(21, true);
        s.Display(state, "length", 940, 21.294);
        Check(s.Extension is > 245 and < 300, "Elastic rebound");
        s.Display(state, "length", 940, 23);
        Check(s.Extension == 0, "Elastic settle");
    }

    sealed class Hosts : IEdgeSource
    {
        internal List<HostFrame> Frames = [];
        internal int Unpinned;
        public bool SupportsPin => true;
        public IReadOnlyList<HostFrame> Read() => Frames.ToArray();
        public bool Above(HostFrame host, bool enabled)
        {
            int i = Frames.FindIndex(f => f.Id == host.Id && f.Owner == host.Owner);
            if (i < 0) return false;
            Frames[i] = Frames[i] with { Above = enabled };
            if (!enabled) Unpinned++;
            return true;
        }
        public void Desktop(nint window, bool enabled) { }
        public void Dispose() { }
    }

    static void Geometry()
    {
        var work = new Rectangle(-1900, -50, 1900, 1000);
        var frames = new Hosts { Frames = [
            new HostFrame(1, 5, new Rectangle(-1600, 180, 700, 100)),
            new HostFrame(2, 6, new Rectangle(-1700, 200, 1200, 600)),
            new HostFrame(3, 7, new Rectangle(-1700, 480, 1200, 450)),
            new HostFrame(4, 8, new Rectangle(-1700, 810, 1200, 50))] };
        using var edges = new DesktopEdges(_ => work, _ => false, false, frames);
        var p = new Point(-1200, 200);
        var first = edges.Find(p, p, 3, 0);
        Check(first?.Host.Id == 1, "Covered edge accepted");
        Check(edges.Land(new Point(p.X, 300), 900, 3, 0, out _) == null, "Landed behind another app");
        frames.Frames.RemoveAt(1);
        Check(edges.Land(new Point(p.X, 300), 900, 3, 1, out int hit)?.Host.Id == 3 && hit == 480, "Nearest landing");
        edges.Pin(first, true, null);
        var second = edges.Find(p, p, 3, 2);
        edges.Pin(second, true, first);
        edges.Pin(first, false, second);
        Check(frames.Unpinned == 0 && second.Lit, "Shared pin lost");
        edges.Pin(second, false, null);
        Check(frames.Unpinned == 1 && !frames.Frames[0].Above, "Shared pin not restored");
        frames.Frames[0] = frames.Frames[0] with { Owner = 100 };
        Check(edges.Track(first, 3, 3, true, out _) == AnchorState.Closed, "Reused handle");
    }

    static void Gestures(string root, PetConfig config)
    {
        var view = new PetView(root, config, null, new DesktopPointer());
        try
        {
            view.State.automaticIdle = false;
            view.State.windowPinEnabled = false;
            view.Show();
            Dispatcher.UIThread.RunJobs();
            var work = view.Session.Work;
            int x = work.Left + work.Width / 2, y = work.Top + 60;
            var hosts = new Hosts { Frames = [new HostFrame(1, 2, new Rectangle(x - 220, y, 440, 250))] };
            view.Party.UseEdges(new DesktopEdges(_ => work, _ => false, false, hosts));
            view.Session.Place(new Point(x, y + 190), 0);
            Check(view.TryHang(new Point(x, y), 0), "Gesture attachment");
            Avalonia.Point PointOnBody()
            {
                var frame = view.DisplayedFrame;
                for (int py = frame.Height - 30; py > 0; --py)
                    for (int px = frame.Ink.Left + 2; px < frame.Ink.Right - 2; ++px)
                        if (frame.ContainsInk(px, py))
                            return new Avalonia.Point(px - frame.Ink.X + .5, py - frame.Ink.Y + .5);
                throw new InvalidOperationException("No visible pixels for scarf gestures");
            }

            view.State.scarfMode = "spring";
            view.Party.Tick();
            var p = PointOnBody();
            view.MouseDown(p, MouseButton.Left, RawInputModifiers.Shift);
            var q = new Avalonia.Point(p.X, p.Y + 90);
            view.MouseMove(q, RawInputModifiers.LeftMouseButton);
            Check(view.Scarf.Pulling && view.Scarf.Extension == 90 && view.Hanging, "Shift down, then release Shift while pulling");
            view.MouseUp(q, MouseButton.Left);
            Check(view.Hanging && !view.Scarf.Pulling && !view.PendingClick && !view.Scarf.Running, "Elastic release");
            view.Scarf.ResetGrip();
            view.State.scarfMode = "timer";
            view.Party.Tick();
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Left, RawInputModifiers.Shift);
            view.MouseUp(new Avalonia.Point(p.X, p.Y + 50), MouseButton.Left);
            Check(view.Hanging && view.Scarf.Running && view.TimerText == "05:00", "Quick timer editing without pointer move");
            int stepTime = view.Scarf.Remaining(0);
            var next = PetConfig.Load(root);
            next.scarfSecondsPerStep = .01m;
            next.scarfGradient = "ratio";
            view.ApplyConfig(next, () => { });
            Check(view.Hanging && view.Scarf.Remaining(0) == stepTime && view.Scarf.Extension == 50,
                "Changing timer settings moved the existing deadline");
            view.StopTimer();
            view.State.scarfMode = "plain";
            view.Party.Tick();
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Left, RawInputModifiers.Shift);
            view.MouseUp(new Avalonia.Point(p.X + 55, p.Y), MouseButton.Left, RawInputModifiers.Shift);
            Check(!view.Hanging && !view.Scarf.Running && !view.Scarf.Pulling, "One-shot bypass");
            Check(view.TryHang(new Point(x, y), 1), "Bypass permanently disabled snapping");
            next = PetConfig.Load(root);
            next.desktopOnly = true;
            view.ApplyConfig(next, () => { });
            Check(!view.WindowBound && !view.TryHang(new Point(x, y), 1.2), "Desktop-only mode accepted a window");
        }
        finally { view.Close(); }
    }

    static void Desktop(string root, PetConfig config, string scratch)
    {
        string file = Path.Combine(scratch, "state.json");
        config.multiplayerEnabled = true;
        var view = new PetView(root, config, file, new DesktopPointer());
        try
        {
            view.Show();
            Dispatcher.UIThread.RunJobs();
            Check(view.State.favoriteAnimations.Count == 6 && view.State.windowSnapEnabled && view.State.windowPinEnabled, "First use");
            var work = view.Session.Work;
            int x = work.Left + work.Width / 2, y = work.Top + 75;
            var hosts = new Hosts { Frames = [
                new HostFrame(10, 12, new Rectangle(x - 180, y, 360, 150)),
                new HostFrame(11, 13, new Rectangle(x - 180, y + 310, 360, 170))] };
            view.Party.UseEdges(new DesktopEdges(_ => work, _ => false, false, hosts));
            var release = new Point(x, y);
            view.State.automaticIdle = false;
            view.Session.Place(new Point(x, y + 180), 0);
            Check(view.TryHang(release, 1), "Drop missed ledge");
            view.AdvanceWindow(1.1, release);
            Check(view.Outlined && view.Hanging, "Pin did not light up");
            view.State.scarfMode = "timer";
            view.Scarf.Start(100, 10, 1.1);
            view.AdvanceWindow(1.2, release);
            Check(view.TimerText == "00:01" && view.Scarf.Extension == 90, "Timer and attachment");
            int w = view.DisplayedFrame.Width;
            Check(w == 66 * 5 && view.DisplayedFrame.Argb().Any(v => (v & 0xffffff) == 0x555555),
                "Fractional time should be stitched with a gray separator");
            using (var json = JsonDocument.Parse(view.CaptureObs(null, new HashSet<int>(), true)))
                Check(json.RootElement.GetProperty("sprites")[0].GetProperty("w").GetInt32() == w, "OBS applied scale twice");
            view.AdvanceWindow(2.11, release);
            Check(view.Scarf.Finished && view.ShowingLong(2.11), "Missing timer finale");
            view.AdvanceWindow(3.2, release);
            Check(view.DisplayedFrame.Width > w, "Finale did not stretch");
            hosts.Frames[0] = hosts.Frames[0] with { Hidden = true };
            view.AdvanceWindow(4.4, release);
            Check(view.HiddenGrip && view.DisplayedFrame == null && view.Hanging, "Minimize should suspend");
            hosts.Frames[0] = hosts.Frames[0] with { Hidden = false };
            view.AdvanceWindow(4.7, release);
            Check(!view.HiddenGrip && view.DisplayedFrame != null, "Restore failed");
            hosts.Frames.RemoveAt(0);
            view.AdvanceWindow(4.9, release);
            int start = view.Session.Feet.Y;
            view.AdvanceWindow(5.01, release);
            Check(view.Session.Feet.Y > start && !view.Hanging, "Slow fall");
            view.AdvanceWindow(6, release);
            Check(view.OnEdge && view.Session.Feet.Y == y + 310, "Passed through lower window");
            hosts.Frames[0] = hosts.Frames[0] with { Bounds = new Rectangle(x - 180, y + 330, 360, 150) };
            view.AdvanceWindow(6.5, release);
            Check(view.Session.Feet.Y == y + 330, "Standing did not track movement");
            hosts.Frames.Clear();
            view.AdvanceWindow(7, release);
            view.AdvanceWindow(9, release);
            Check(!view.OnEdge && view.Session.Feet.Y == work.Bottom, "Missed desktop bottom");
            view.AdvanceWindow(12, release);
            view.State.hasHome = true;
            view.State.homeX = 7;
            var child = view.Party.Invite(view, false);
            Check(child.State.scale == 5 && child.State.windowSnapEnabled, "New companion defaults");
            var safe = new Point(x, work.Bottom - 5);
            view.Session.Place(safe, 12);
            child.Session.Place(new Point(x + 200, safe.Y), 12);
            Check(view.Party.Greet(view), "Near greeting");
            view.Party.RecoverAll(work);
            Check(view.Session.Feet.Y == work.Bottom && view.Session.Feet != child.Session.Feet &&
                view.State.homeX == 7 && view.State.hasHome, "Recover all");
            foreach (var entry in AnimationGallery.Catalog(config).Where(e => e.Scene.form == "white").Take(15))
                child.Session.RequestScene(entry.Scene.action, 14);
            Check(view.State.recentAnimations?.Distinct().Count() == 12 && PetState.Load(file, config).recentAnimations.Count == 12,
                "Manual history should be unique, shared and bounded");
        }
        finally { view.Close(); }
    }
}
