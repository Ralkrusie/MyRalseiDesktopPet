using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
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
            Rainbow(root, config);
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
        var favorite = state.favoriteAnimations;
        state.scarfColor = "#55FFFF";
        var gallery = new AnimationGallery(config, bank, state, history, id => played = id,
            id => { if (!favorite.Remove(id)) favorite.Add(id); }, () => 0);
        try
        {
            gallery.Show();
            Dispatcher.UIThread.RunJobs();
            T Field<T>(string key) where T : Control => gallery.GetVisualDescendants().OfType<T>().Single(c => c.Name == key);
            var results = Field<ListBox>("results");
            Check(results.ItemCount == 68 && Field<Image>("preview").Source != null, "Gallery preview");
            static bool HasDye(Image image, int rgb)
            {
                using var pixels = ((Avalonia.Media.Imaging.WriteableBitmap)image.Source).Lock();
                for (int y = 0; y < pixels.Size.Height; y++)
                    for (int x = 0; x < pixels.Size.Width; x++)
                        if (Marshal.ReadInt32(pixels.Address, y * pixels.RowBytes + 4 * x) == (rgb | (255 << 24))) return true;
                return false;
            }
            Field<TextBox>("query").Text = "pourTea";
            Dispatcher.UIThread.RunJobs();
            var row = (ListBoxItem)results.SelectedItem;
            var poster = ((Grid)row.Content).Children.OfType<Image>().Single();
            Check(HasDye(Field<Image>("preview"), 0x55ffff) && HasDye(poster, 0x55ffff),
                "Gallery preview and poster should use their pet's scarf");
            state.scarfColor = "#BA47AE";
            Field<TextBox>("query").Text = "B9";
            Dispatcher.UIThread.RunJobs();
            Check(HasDye(Field<Image>("preview"), 0xba47ae), "The open gallery ignored the new scarf color");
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

    static void Rainbow(string root, PetConfig config)
    {
        Check(new PetState().scarfColor == PetState.AutoColor && PetState.ScarfColors.SequenceEqual(new[] {
            "auto", "#5060EB", "#55FFFF", "#BA47AE", "#A4F85F", "#F9784D", "#FFFF44", "#FF8A90", "#FEE502", "length", "rainbow", "omega" }) &&
            PetState.ScarfColorNames[3] == "Purple" && PetState.ScarfColorNames[8] == "Gold", "Palette or default changed");
        foreach (var (old, index) in new[] { ("#64b5ff", 1), ("#BC91FF", 3), ("#FF647D", 7), ("#FFAD58", 5), ("#4BE4C1", 2) })
        {
            var saved = Json.Decode<PetState>($$"""{"scarfMode":"spring","scarfElasticColor":"{{old}}"}""");
            saved.Normalize(5);
            Check(saved.scarfColor == PetState.ScarfColors[index], "Legacy spring swatch migration " + old);
        }
        foreach (var old in new[] { "#a349a4", "#BC91FF" })
        {
            var saved = Json.Decode<PetState>($$"""{"scarfMode":"timer","scarfColor":"{{old}}"}""");
            saved.Normalize(5);
            Check(saved.scarfMode == "timer" && saved.scarfColor == "#BA47AE" &&
                JsonSerializer.Serialize(saved).Contains("#BA47AE"), "Saved Purple migration " + old);
        }
        var legacy = Json.Decode<PetState>("""{"rainbowScarf":true,"scarfElasticColor":"#BC91FF"}""");
        legacy.Normalize(5);
        Check(legacy.scarfColor == PetState.RainbowColor && !JsonSerializer.Serialize(legacy).Contains("rainbowScarf"),
            "Legacy toggle should migrate only once");
        using var bank = new SpriteBank(root, config);
        SpriteFrame output = null, second = null;
        var blush = new Pose("blackBlush", 0);
        int Rgb(SpriteFrame frame, int x, int y) => (int)((uint)frame.At(x, y) & 0xffffff);
        try
        {
            var source = bank.Get("blackBlush", 0);
            var frame = bank.ForPet(blush, "black", false, RainbowScarf.Color(0), ref output);
            Check(frame != source && Rgb(frame, 10, 21) == 0xf60e97 && Rgb(frame, 10, 29) == RainbowScarf.Color(0) &&
                Rgb(source, 10, 29) == 0xf60e97 && frame.Ink == source.Ink, "Blush mask or shared source changed");
            var other = bank.ForPet(blush, "black", false, RainbowScarf.Color(3), ref second);
            Check(other != frame && Rgb(other, 10, 29) == RainbowScarf.Color(3) && Rgb(frame, 10, 29) == RainbowScarf.Color(0),
                "Shared bank leaked a pet's tint");
            int firstId = frame.Id;
            string firstPng = frame.ObsPng();
            var texture = frame.Bitmap;
            var same = bank.ForPet(blush, "black", false, RainbowScarf.Color(.04), ref output);
            Check(same.Id == firstId && same.ObsPng() == firstPng, "Redundant upload within one hue");
            var next = bank.ForPet(blush, "black", false, RainbowScarf.Color(1), ref output);
            Check(next == frame && next.Bitmap == texture && next.Id != firstId && next.ObsPng() != firstPng,
                "Reuse the texture but invalidate the OBS image and desktop paint on a hue change");
            var cycle = bank.ForPet(blush, "black", false, RainbowScarf.Color(12), ref output);
            Check(cycle.ObsPng() == firstPng, "Twelve-second cycle did not return to its starting hue");
            Check(bank.ForPet(blush, "black", false, -1, ref output) == source, "Disabled tint changed original art");
            var state = new PetState { scarfColor = PetState.OmegaColor };
            int omega = RainbowScarf.Paint(state, 0);
            var patterned = bank.ForPet(blush, "black", false, omega, ref output);
            int patternId = patterned.Id;
            var patternPng = patterned.ObsPng();
            Check(omega > 0xffffff && Rgb(patterned, 10, 21) == 0xf60e97 &&
                Rgb(patterned, 10, 29) == RainbowScarf.Pigment(omega, 10, 29) &&
                patterned.Argb().Zip(source.Argb()).Where(p => p.First != p.Second).Select(p => p.First).Distinct().Count() > 1,
                "Omega should give one scarf several colors without changing the cheeks");
            var later = bank.ForPet(blush, "black", false, RainbowScarf.Paint(state, .5), ref output);
            Check(later.Bitmap == texture && later.Id != patternId && later.ObsPng() != patternPng,
                "Omega should advance on a static pose without allocating another texture");
            var scene = new Pose("lullabyNotes", 0, Action: "lullaby");
            var original = bank.Get(scene.Clip, scene.Image);
            foreach (var color in PetState.ScarfColors)
            {
                state.scarfColor = color;
                int paint = RainbowScarf.Paint(state, 0);
                var song = bank.ForPet(scene, "black", false, paint, ref output);
                Check(paint < 0 ? song == original : song.Argb().Zip(original.Argb()).Count(p => p.First != p.Second) == 58,
                    "Wrong scarf pixels on the singing pose for " + color);
                if (!color.StartsWith('#')) continue;
                var solid = bank.ForPet(blush, "black", false, paint, ref output);
                Check(Rgb(solid, 10, 29) == Convert.ToInt32(color[1..], 16), "Wrong solid color " + color);
            }
            SceneScarves(bank, config);
            HangingPattern(bank);
            foreach (var clip in new[] { "windowFalling", "windowSplat" })
            {
                var fall = bank.Get(clip, 0);
                using var painted = fall.TintScarf(omega);
                bool matched = false;
                for (int y = 0; y < painted.Height; y++)
                    for (int x = 0; x < painted.Width; x++)
                    {
                        if (Rgb(fall, x, y) != ScarfMotion.OriginalPink) continue;
                        matched = true;
                        Check(Rgb(painted, x, y) == RainbowScarf.Pigment(omega, x - AssetBank.SceneLeft, y - AssetBank.SceneTop),
                            "Incorrect Omega offset in " + clip);
                    }
                Check(matched, "No scarf in " + clip);
            }
            var wave = bank.ForPet(new Pose("waveLoop", 0), "white", false, RainbowScarf.Color(5), ref output);
            Check(wave == frame && Rgb(wave, 17, 23) == 0xee1126 && wave.Ink == bank.Get("waveLoop", 0).Ink,
                "Pose switch kept old pixels or recolored the mouth");
            var reveal = bank.ForPet(new Pose("reveal", 3), "white", false, RainbowScarf.Color(6), ref output);
            Check(Rgb(reveal, 20, 28) == RainbowScarf.Color(6), "A single scarf pixel disappeared while taking off the hat");
            var pose = new Pose("watchHat", 0, StartedAt: 7);
            var body = bank.ForPet(pose, "white", false, RainbowScarf.Color(7), ref output);
            using var effects = new PetEffects(root);
            var flight = effects.Update(config, pose, 7, false, body, Point.Empty, new Point(200, 240), new Rectangle(0, 0, 1280, 720), 4);
            Check(flight.Frame.Argb().Any(c => (c & 0xffffff) == RainbowScarf.Color(7)), "Hat composition lost the body tint");
        }
        finally { output?.Dispose(); second?.Dispose(); }
    }

    static void SceneScarves(SpriteBank bank, PetConfig config)
    {
        SpriteFrame output = null, second = null;
        const int aqua = 0x55ffff, omega = RainbowScarf.Omega + 73;
        static int Rgb(SKColor c) => (int)((uint)c & 0xffffff);
        try
        {
            var uncolored = new HashSet<string>();
            foreach (var entry in AnimationGallery.Catalog(config))
            {
                var scene = entry.Scene;
                bool changed = false;
                foreach (string name in config.actions[scene.action].Distinct())
                {
                    var clip = config.animations[name];
                    for (int i = 0; i < clip.frames.Length; i++)
                    {
                        var pose = new Pose(name, clip.ImageIndex(i), Action: scene.action);
                        var source = bank.Get(name, pose.Image);
                        var dyed = bank.ForPet(pose, scene.form, false, aqua, ref output);
                        if (source != dyed && !source.Argb().SequenceEqual(dyed.Argb())) changed = true;
                    }
                }
                if (!changed) uncolored.Add(scene.action);
            }
            Check(uncolored.SetEquals(["e3RockEncore", "e3Vocal", "e3WestRide", "e5DressSpin", "e5CourtPsychic"]),
                "Only the five costumes without scarves should keep every frame unchanged: " + string.Join(", ", uncolored));

            // The song notes, blush, waist trim and sleeping toy share the scarf palette.
            foreach (var (clip, image, changed, pink) in new[] {
                ("lullabyNotes", 1, 60, 19), ("e1PracticeHugHug", 2, 24, 2), ("e4GroupHugNuzzle", 0, 13, 0),
                ("e3PanStep", 0, 29, 0), ("e3CoolChat", 0, 20, 6), ("e3Channel1", 0, 20, 6),
                ("e3Channel2", 0, 31, 0), ("e5FlowerbedWakeSleep", 0, 29, 14) })
            {
                var source = bank.Get(clip, image);
                var dyed = bank.ForPet(new Pose(clip, image), "white", false, aqua, ref output);
                int actual = 0, preserved = 0;
                bool exact = true;
                for (int y = 0; y < source.Height; y++)
                for (int x = 0; x < source.Width; x++)
                {
                    var a = source.At(x, y);
                    var b = dyed.At(x, y);
                    if (a == b)
                    {
                        if (Rgb(a) is 0xff3eb7 or 0xf60e97) preserved++;
                        continue;
                    }
                    actual++;
                    exact &= a.Alpha == b.Alpha && Rgb(a) is 0xff3eb7 or 0xf60e97 or 0xff3e8e or 0xca3eb7 &&
                        Rgb(b) == (Rgb(a) == 0xca3eb7 ? 0x43caca : aqua);
                }
                Check(exact && actual == changed && preserved == pink, $"{clip} dyed {actual}, preserved {preserved}");
            }
            foreach (string clip in new[] { "e5LovelyBoyAt25", "e5LovelyBoyAt85" })
            {
                var source = bank.Get(clip, 0);
                var dyed = bank.ForPet(new Pose(clip, 0), "white", false, aqua, ref output);
                var shades = new HashSet<SKColor>();
                bool alpha = true;
                for (int y = 0; y < source.Height; y++)
                for (int x = 0; x < source.Width; x++)
                {
                    var a = source.At(x, y);
                    var b = dyed.At(x, y);
                    alpha &= a.Alpha == b.Alpha;
                    if (a.Alpha == 255 && a.Red > a.Green && b.Green > b.Red) shades.Add(b);
                }
                Check(alpha && shades.Count > 12, "Spotlight transparency or shaded scarf flattened in " + clip);
            }

            var lift = new Pose("e5HelpSethThanks", 0, Action: "e5HelpSeth");
            var original = bank.Get(lift.Clip, 0).Argb();
            var first = bank.ForPet(lift, "white", false, aqua, ref output);
            var saved = first.Argb();
            var purple = bank.ForPet(lift, "white", false, 0xba47ae, ref second);
            Check(first != purple && saved.SequenceEqual(first.Argb()) && original.SequenceEqual(bank.Get(lift.Clip, 0).Argb()) &&
                original.Zip(purple.Argb()).Count(p => (p.First & 0xffffff) == 0xff3eb7 && (p.Second & 0xffffff) == 0xba47ae) > 0 &&
                original.Zip(purple.Argb()).All(p => (p.First & 0xffffff) == 0xff3eb7 || p.First == p.Second),
                "Seth's own colors or a second pet's scarf changed");

            // Construct the fade independently from the two original images. Omega
            // must use body coordinates before mirroring, including the tea table's extra rows.
            var idle = bank.Get("whiteIdle", 0);
            var tea = bank.Get("teaReachCup", 0);
            int top = AssetBank.SceneTop - config.animations["teaReachCup"].sceneBelow;
            foreach (int mix in new[] { 0, 8, 15, 16 })
            foreach (bool mirror in new[] { false, true })
            {
                var pose = new Pose("teaReachCup", 0, mix, "pourTea");
                var painted = bank.ForPet(pose, "white", mirror, omega, ref output);
                bool exact = true;
                for (int y = 0; y < tea.Height; y++)
                for (int x = 0; x < tea.Width; x++)
                {
                    int xx = x - AssetBank.SceneLeft, yy = y - top;
                    SKColor Dye(SKColor c) => Rgb(c) == 0xff3eb7 ?
                        new SKColor(0xff000000u | (uint)RainbowScarf.Pigment(omega, xx, yy)) : c;
                    var a = Dye(idle.At(xx, yy));
                    var b = Dye(tea.At(x, y));
                    int wa = (16 - mix) * a.Alpha, wb = mix * b.Alpha, total = wa + wb;
                    byte Blend(int u, int v) => (byte)((u * wa + v * wb) / total);
                    SKColor expected = total == 0 ? default : new SKColor(Blend(a.Red, b.Red), Blend(a.Green, b.Green),
                        Blend(a.Blue, b.Blue), (byte)((total + 8) / 16));
                    exact &= painted.At(mirror ? tea.Width - 1 - x : x, y) == expected;
                }
                Check(exact, $"Scarf must be dyed before scene blending and mirroring, mix={mix}, mirror={mirror}");
            }
        }
        finally { output?.Dispose(); second?.Dispose(); }
    }

    static void HangingPattern(SpriteBank bank)
    {
        var source = bank.Get("windowHangRight", 0);
        using var stretched = bank.LongPose(12, 16);
        static SpriteFrame Render(SpriteFrame pose, int paint, int scale = 1, int extra = 0, int left = 0) =>
            ScarfRenderer.Render(pose, scale, extra, left, paint, -1, null, 0, 0, 500, 500, out _);
        static int Rgb(SpriteFrame frame, int x, int y) => (int)((uint)frame.At(x, y) & 0xffffff);
        foreach (int paint in new[] { RainbowScarf.Omega, RainbowScarf.Omega + 73, 0xFEE502 })
        {
            SpriteFrame preview = null;
            using var knot = bank.KnotPreview(paint, ref preview);
            using var folded = Render(source, paint);
            using var horizontal = Render(stretched, paint, left: 12);
            bool matched = false;
            for (int y = 0; y < knot.Height; y++)
                for (int x = 0; x < knot.Width; x++)
                {
                    if (Rgb(source, x + 9, y) != ScarfMotion.OriginalPink) continue;
                    matched = true;
                    int expected = Rgb(folded, x + 9, y);
                    Check(Rgb(knot, x, y) == expected && Rgb(horizontal, x + 9 + 12, y) == expected,
                        "Preview, hanging and horizontal poses should agree at the knot");
                }
            Check(matched, "No pink pixels in the knot");
        }

        // The hue advances both rightward and downward, so the bands rise to
        // the right. Measure hue instead of brightness to ignore the glint.
        static double Delta(double from, double to) => (to - from + 540) % 360 - 180;
        foreach (int scale in new[] { 2, 5 })
        foreach (int phase in new[] { 0, 37, 120, 207 })
        {
            double HueSpan(int rows)
            {
                using var mask = Render(source, ScarfMotion.OriginalPink, scale, rows * scale);
                using var cloth = Render(source, RainbowScarf.Omega + phase, scale, rows * scale);
                double Hue(int x, int y) => Color.FromArgb(Rgb(cloth, x * scale, y * scale)).GetHue();
                Check(Delta(Hue(14, 17), Hue(18, 17)) > 5 && Delta(Hue(16, 17), Hue(16, 23)) > 1,
                    $"Omega bands should slope up to the right at {rows} rows, phase {phase}");

                // Track separated runs down the center, unwrapping the hue
                // through red so a second sweep is counted even between pixels.
                var bands = new Dictionary<int, int>();
                int last = -1;
                double previous = 0, span = 0;
                for (int y = 0; y < cloth.Height; y += scale)
                {
                    if (Rgb(mask, 16 * scale, y) != ScarfMotion.OriginalPink) continue;
                    int rgb = Rgb(cloth, 16 * scale, y);
                    if (rgb == last) continue;
                    bands[rgb] = bands.GetValueOrDefault(rgb) + 1;
                    double hue = Color.FromArgb(rgb).GetHue();
                    if (last >= 0) span += Delta(previous, hue);
                    previous = hue;
                    last = rgb;
                }
                Check(bands.Values.Max() <= 2, $"A third Omega band repeated at {rows} rows, phase {phase}");
                return span;
            }
            double foldedSpan = HueSpan(0), longSpan = HueSpan(160);
            Check(foldedSpan is > 0 and < 360 && longSpan is > 360 and < 720,
                $"Omega should allow a second sweep only when stretched, saw {foldedSpan:F1} and {longSpan:F1} degrees");
        }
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
        foreach (string choice in PetState.ScarfColors)
        {
            state.scarfColor = choice;
            int paint = RainbowScarf.Paint(state, 12.34);
            Check(s.Display(state, "ratio", 207, 12.34) == "00:01" && s.Remaining(12.34) == 100 &&
                s.Color == (paint < 0 ? 0x50E3C0 : paint), "Color changed the countdown or lost priority " + choice);
        }
        state.scarfColor = PetState.AutoColor;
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
        Check(s.Extension == 940 && s.Color == 0x5060eb, "Elastic cap or default tint");
        s.Release(21, true);
        s.Display(state, "length", 940, 21.294);
        Check(s.Extension is > 245 and < 300, "Elastic rebound");
        s.Display(state, "length", 940, 23);
        Check(s.Extension == 0, "Elastic settle");

        state.scarfColor = PetState.RainbowColor;
        s.Display(state, "length", 200, 23);
        Check(s.Color == RainbowScarf.Color(23), "Rainbow did not override a fixed spring tint");
        state.scarfColor = PetState.LengthGradient;
        state.Normalize(5);
        s.Display(state, "ratio", 0, 23);
        Check(s.Color == ScarfMotion.OriginalPink, "Length color at rest or with no room");
        s.Begin("spring", Point.Empty, 24, true);
        s.Move(new Point(0, 100), 200, 500, 5, 1);
        s.Display(state, "ratio", 200, 24);
        Check(s.Color == 0xFFE278, "Spring gradient must use length even with the timer set to ratio");
        s.Display(state, "ratio", 400, 24);
        Check(s.Color == 0xFF9959, "Spring gradient did not adapt to available space");
        s.Move(new Point(0, 499), 200, 500, 5, 1);
        s.Display(state, "length", 200, 24);
        Check(s.Color == 0x50E3C0, "Full spring tint");
        s.Release(24, true);
        s.Display(state, "length", 200, 24.294);
        Check(s.Extension > 0 && s.Color == ScarfMotion.ScarfGradient(s.Extension / 200d),
            "Rebound did not tint the current length");
        s.Display(state, "length", 200, 26);
        Check(s.Extension == 0 && s.Color == ScarfMotion.OriginalPink, "Spring settled without restoring pink");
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
        Check(edges.TrySlide(first, -1400, 3, 1.1, out var moved) && moved.X == -1400 &&
            first.Pinned && frames.Unpinned == 0, "Slide lost the pin");
        var saved = first.Fraction;
        Check(!edges.TrySlide(first, -800, 3, 1.2, out _) && first.Fraction == saved, "Slide crossed the host");
        frames.Frames.Insert(0, new HostFrame(42, 49, new Rectangle(-1350, 150, 90, 50)));
        Check(!edges.TrySlide(first, -1300, 3, 1.3, out _) && first.Fraction == saved, "Slide crossed an occluder");
        Check(!edges.TrySlide(first, -1300, 3, 1.4, out _, true) && first.Fraction == saved,
            "Locked slide crossed an occluder");
        Check(edges.TrySlide(first, -2500, 3, 1.5, out moved, true) && moved.X == -1600 + 16 * 3 &&
            edges.TrySlide(first, 1200, 3, 1.6, out moved, true) && moved.X == -900 - 22 * 3,
            "Locked slide did not clamp to both host ends");
        frames.Frames.RemoveAt(0);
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
            IPointer pointer = null;
            view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Bubble, true);
            view.MouseDown(p, MouseButton.Right);
            view.MouseUp(new Avalonia.Point(p.X + 1, p.Y), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(view.ContextMenu.IsOpen && view.Hanging && !view.PendingClick, "Right click with slight jitter lost its menu");
            var top = view.ContextMenu.Items.OfType<MenuItem>().ToList();
            var activity = top.Single(i => Equals(i.Header, "活动与落点"));
            var menu = top.Single(i => i.InputGesture?.Key == Key.W);
            Check(top.IndexOf(menu) == top.IndexOf(activity) + 1 && Equals(menu.Header, "围巾设置  ·  弹性") &&
                !activity.Items.OfType<MenuItem>().Any(i => i.InputGesture?.Key is Key.W or Key.T or Key.S),
                "Scarf controls should follow activity at the top level only");
            var commands = menu.Items.OfType<MenuItem>().ToArray();
            Check(commands[0].InputGesture.Key == Key.W && commands[1].InputGesture.Key == Key.T &&
                commands[^1].InputGesture.Key == Key.G && Equals(commands[^1].Header, "全局围巾设置…"),
                "Window switches and global link should bracket the scarf choices");
            var colors = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "围巾颜色"));
            Check(colors.Items.OfType<MenuItem>().Select(i => i.Header.ToString().Replace("✓  ", ""))
                .SequenceEqual(PetState.ScarfColorNames) && colors.Items.OfType<MenuItem>().All(i => i.Icon is Border),
                "Scarf menu must show a swatch for every color");
            Check(colors.InputGesture?.Key == Key.C && !commands.Any(i => i.InputGesture?.Key == Key.R) &&
                colors.Items.OfType<MenuItem>().Select(i => i.InputGesture.Key).SequenceEqual(
                    new[] { Key.D, Key.D1, Key.D2, Key.D3, Key.D4, Key.D5, Key.D6, Key.D7, Key.D8, Key.L, Key.R, Key.O }),
                "Color shortcuts must belong to a single submenu");
            var gold = colors.Items.OfType<MenuItem>().Single(i => i.InputGesture.Key == Key.D8);
            gold.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(Equals(gold.Header, "Gold") && view.State.scarfColor == "#FEE502" && view.State.scarfMode == "spring",
                "Gold shortcut should select the eighth swatch without changing the scarf mode");
            var length = colors.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "按长度渐变"));
            Check(length.Icon is Border { Background: Avalonia.Media.LinearGradientBrush },
                "Length tint should have a gradient swatch");
            length.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(view.State.scarfColor == PetState.LengthGradient && view.State.scarfMode == "spring", "Length tint selection");
            view.ContextMenu.Close();
            Dispatcher.UIThread.RunJobs();

            int upperY = view.Session.Origin.Y + 17 * view.State.scale;
            int gripX = view.Session.Feet.X;
            foreach (bool right in new[] { true, false })
            {
                var button = right ? MouseButton.Right : MouseButton.Left;
                var key = right ? RawInputModifiers.None : RawInputModifiers.Shift;
                view.MouseDown(AtScreen(gripX, upperY), button, key);
                view.MouseMove(AtScreen(gripX, upperY + 35),
                    key | (right ? RawInputModifiers.RightMouseButton : RawInputModifiers.LeftMouseButton));
                Check(view.Hanging && view.Scarf.Pulling && view.Scarf.Extension == 35 &&
                    view.Scarf.Color != ScarfMotion.OriginalPink, "Upper slide lock swallowed a spring pull");
                view.MouseUp(AtScreen(gripX, upperY + 35), button, key);
                view.Scarf.ResetGrip();
                view.Party.Tick();
            }
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Right);
            view.MouseMove(new Avalonia.Point(p.X, p.Y + 35), RawInputModifiers.RightMouseButton);
            Check(view.Hanging && !view.Session.Dragging && view.Scarf.Pulling && view.Scarf.Extension == 35 &&
                view.PreviewAnchor == null, "Right drag did not stretch the spring");
            view.MouseUp(new Avalonia.Point(p.X, p.Y + 35), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(view.Hanging && !view.ContextMenu.IsOpen && !view.Scarf.Pulling && !view.PendingClick,
                "Right spring release triggered the menu");
            view.Scarf.ResetGrip();
            view.Party.Tick();
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Right, RawInputModifiers.Shift);
            var before = view.Session.Feet;
            view.MouseMove(new Avalonia.Point(p.X + 35, p.Y), RawInputModifiers.RightMouseButton | RawInputModifiers.Shift);
            Check(!view.Hanging && view.Session.Dragging && !view.Scarf.Pulling && view.Session.Feet.X == before.X + 35 &&
                view.PreviewAnchor == null, "Horizontal right drag failed to detach");
            pointer.Capture(null);
            view.MouseUp(p, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(!view.Session.Dragging && !view.ContextMenu.IsOpen && !view.PendingClick, "Lost capture opened a menu or stuck in drag");
            Check(view.TryHang(new Point(x, y), 0), "Cannot reattach after capture loss");

            p = PointOnBody();
            view.MouseDown(p, MouseButton.Right);
            view.MouseDown(p, MouseButton.Left, RawInputModifiers.RightMouseButton);
            view.MouseUp(p, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            view.MouseMove(new Avalonia.Point(p.X + 45, p.Y), RawInputModifiers.LeftMouseButton);
            view.MouseUp(p, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Check(view.Hanging && !view.Session.Dragging && !view.ContextMenu.IsOpen && !view.PendingClick,
                "A second mouse button inherited an interrupted right press");

            p = PointOnBody();
            before = view.Session.Feet;
            view.MouseDown(p, MouseButton.Right);
            view.MouseUp(new Avalonia.Point(p.X + 55, p.Y), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(!view.Hanging && !view.ContextMenu.IsOpen && view.Session.Feet.X == before.X + 55 &&
                !view.PendingClick && !view.Session.Dragging, "Quick right drag snapped back to the same ledge");
            Check(view.TryHang(new Point(x, y), 0), "Right drag permanently disabled snapping");
            p = PointOnBody();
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
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Right);
            view.MouseUp(new Avalonia.Point(p.X, p.Y + 50), MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            Check(view.Hanging && view.TimerText == "10:00" && !view.Scarf.Pulling &&
                !view.ContextMenu.IsOpen && !view.PendingClick, "Right drag did not add time or opened the menu");
            p = PointOnBody();
            view.MouseDown(p, MouseButton.Right, RawInputModifiers.Shift);
            view.MouseUp(new Avalonia.Point(p.X, p.Y - 50), MouseButton.Right, RawInputModifiers.Shift);
            Check(view.Hanging && view.TimerText == "05:00" && !view.ContextMenu.IsOpen && !view.PendingClick,
                "Shift + right drag did not shorten the existing timer");
            stepTime = view.Scarf.Remaining(0);
            view.State.windowPinEnabled = true;
            Check(view.TryHang(new Point(x, y), 0), "Cannot hang for sliding");
            view.Party.Tick();
            Check(view.Outlined, "Cannot pin for sliding");
            int pins = hosts.Unpinned, slideX = view.Session.Feet.X - 40;
            Avalonia.Point AtScreen(int sx, int sy) => new(sx - view.Position.X + .5, sy - view.Position.Y + .5);
            p = PointOnBody();
            int startX = view.Position.X + (int)p.X, startY = view.Position.Y + (int)p.Y;
            view.MouseDown(p, MouseButton.Left);
            view.MouseMove(AtScreen(startX - 40, startY + 4), RawInputModifiers.LeftMouseButton);
            Check(view.Hanging && view.Outlined && view.Session.Feet.X == slideX &&
                !view.Session.Dragging && view.PreviewAnchor == null, "Horizontal slide detached, unpinned or showed a preview");
            view.MouseUp(AtScreen(startX - 40, startY), MouseButton.Left);
            Check(view.Hanging && view.Outlined && view.Session.Feet.X == slideX && !view.PendingClick &&
                view.Scarf.Remaining(0) == stepTime && hosts.Unpinned == pins, "Slide release changed the timer or pin");

            // A press on the shaft stays on this host even below the body or past either edge.
            int shaftY = view.Session.Origin.Y + 20 * view.State.scale - 1;
            view.MouseDown(AtScreen(slideX, shaftY), MouseButton.Left);
            view.MouseMove(AtScreen(slideX, shaftY + 160), RawInputModifiers.LeftMouseButton);
            Check(view.Hanging && view.Session.Feet.X == slideX && !view.Session.Dragging && !view.Scarf.Pulling,
                "A vertical shaft drag detached the pet or adjusted the timer");
            view.MouseMove(AtScreen(slideX + 500, shaftY + 180), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            Check(view.Hanging && view.Session.Feet.X == x + 220 - 22 * view.State.scale && view.PreviewAnchor == null,
                "Shaft drag left the right edge or switched gestures on Shift");
            view.MouseUp(AtScreen(slideX - 500, shaftY - 160), MouseButton.Left);
            Check(view.Hanging && view.Outlined && view.Session.Feet.X == x - 220 + 16 * view.State.scale &&
                !view.PendingClick && view.Scarf.Remaining(0) == stepTime && hosts.Unpinned == pins,
                "Shaft release ignored the left boundary, timer or pin");

            // Use the topmost visible knot pixels to exercise the same lock on a fast drag.
            var knot = view.DisplayedFrame;
            int knotY = knot.Ink.Top + 5 * view.State.scale;
            int knotX = Enumerable.Range(knot.Ink.Left, knot.Ink.Width).First(i => knot.ContainsInk(i, knotY));
            p = new Avalonia.Point(knotX - knot.Ink.Left + .5, knotY - knot.Ink.Top + .5);
            view.MouseDown(p, MouseButton.Left);
            view.MouseUp(new Avalonia.Point(p.X + slideX - view.Session.Feet.X, p.Y + 260), MouseButton.Left);
            Check(view.Hanging && view.Session.Feet.X == slideX && view.Outlined && !view.PendingClick &&
                view.Scarf.Remaining(0) == stepTime && hosts.Unpinned == pins, "Knot mouse-up changed the binding");

            // One pixel below the shaft boundary belongs to the body.
            view.MouseDown(AtScreen(slideX, shaftY + 1), MouseButton.Left);
            view.MouseMove(AtScreen(slideX, shaftY + 20), RawInputModifiers.LeftMouseButton);
            Check(!view.Hanging && view.Session.Dragging && view.Scarf.Remaining(0) == stepTime,
                "Upper slide lock leaked into the body");
            view.MouseUp(AtScreen(slideX, y), MouseButton.Left);
            Check(view.Hanging && view.Outlined && view.Session.Feet.X == slideX, "Reattachment after a short body drag");

            // Move straight to a second host while the timer is running.
            int y2 = y + 270;
            hosts.Frames.Add(new HostFrame(2, 3, new Rectangle(x - 220, y2, 440, 140)));
            p = PointOnBody();
            int targetX = view.Position.X + (int)p.X;
            view.MouseDown(p, MouseButton.Left);
            view.MouseMove(AtScreen(targetX, y2), RawInputModifiers.LeftMouseButton);
            Check(!view.Hanging && view.PreviewAnchor is Point landing && landing.X == slideX &&
                landing.Y == y2 + (AssetBank.Ground - 7) * 5 && !hosts.Frames[1].Above,
                "Missing or inaccurate preview before changing windows");
            view.MouseMove(AtScreen(targetX + 1, y2), RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
            Check(view.PreviewAnchor == null, "Shift did not hide preview");
            view.MouseMove(AtScreen(targetX, y2), RawInputModifiers.LeftMouseButton);
            var preview = view.PreviewAnchor;
            view.MouseUp(AtScreen(targetX, y2), MouseButton.Left);
            Check(view.Hanging && view.Outlined && view.PreviewAnchor == null && preview ==
                new Point(view.Session.Feet.X, view.Session.Feet.Y - view.Scarf.Extension) && view.Scarf.Remaining(0) == stepTime &&
                !hosts.Frames[0].Above && hosts.Frames[1].Above, "Quick window change did not match preview, pin or timer");
            view.State.windowPinEnabled = false;
            Check(view.TryHang(new Point(x, y), 1), "Timer drag prevented reattachment");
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

    static void ScarfSettingsLink(PetView main, PetView child)
    {
        SettingsWindow editor = null;
        int opens = 0;
        using var observe = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((window, _) =>
        {
            editor = window;
            opens++;
        });
        void Open(PetView pet)
        {
            pet.BuildMenu();
            var menu = pet.ContextMenu.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.W);
            var link = menu.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.G);
            link.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
        }
        try
        {
            Open(child);
            Check(editor?.IsVisible == true && editor.GetVisualDescendants().OfType<TextBox>()
                .Any(c => c.Name == "scarfSecondsPerStep"), "Companion did not open the global scarf page");
            editor.OpenPage("外观与声音");
            Dispatcher.UIThread.RunJobs();
            var draft = editor.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "opacityPercent");
            draft.Text = "73";
            Open(main);
            Check(opens == 1 && draft.Text == "73" && editor.GetVisualDescendants().OfType<ComboBox>()
                .Any(c => c.Name == "scarfGradient"), "Scarf shortcut must reuse the existing editor and preserve drafts");
        }
        finally { editor?.Close(); }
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
            view.Session.Place(new Point(x, work.Top + 350), 0);
            view.Scarf.Start(9006100, 6000, 0);
            view.Party.Tick();
            view.BuildMenu();
            var timer = view.ContextMenu.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.W);
            Check(Equals(timer.Header, "围巾设置  ·  " + view.TimerText) &&
                timer.Items.OfType<MenuItem>().Any(i => i.InputGesture?.Key == Key.X),
                "Detached timer needs a live status and cancellation in the scarf menu");
            var detached = view.DisplayedFrame;
            var tag = ScarfRenderer.DetachedRibbon(view.TimerText, view.Session.Feet, view.State.scale, work);
            Check(view.TimerText.StartsWith("25:") && tag.Bottom == view.Session.Origin.Y && work.Contains(tag),
                "Long detached clock was clipped or misplaced");
            using (var obs = JsonDocument.Parse(view.CaptureObs(null, new HashSet<int>(), true)))
            {
                var sprite = obs.RootElement.GetProperty("sprites")[0];
                var screen = view.Screens.Primary.Bounds;
                int tx = tag.X - screen.X - sprite.GetProperty("x").GetInt32();
                int ty = tag.Y - screen.Y - sprite.GetProperty("y").GetInt32();
                Check(sprite.GetProperty("w").GetInt32() == detached.Width &&
                    detached.At(tx + 3, ty).Alpha == 255 && !detached.ContainsInk(tx + 3, ty),
                    "Detached timer must be visible in OBS but outside the click target");
            }
            var corner = new Point(work.Right - 90, work.Top + 225);
            var side = ScarfRenderer.DetachedRibbon(view.TimerText, corner, 5, work);
            Check(work.Contains(side) && side.Right < corner.X - 80, "Near the top, the clock should avoid the face");
            view.StopTimer();
            view.Party.Tick();
            Check(Equals(timer.Header, "围巾设置  ·  普通"), "Clearing the timer must restore the selected scarf name");
            Check(view.TimerText == "" && view.DisplayedFrame != detached &&
                view.DisplayedFrame.Height < detached.Height, "Cancelling did not remove the detached ribbon");
            var palette = timer.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.C);
            var rainbow = palette.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Key.R);
            rainbow.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(view.State.scarfMode == "plain" && view.State.scarfColor == PetState.RainbowColor &&
                PetState.Load(file, config).scarfColor == PetState.RainbowColor, "Selecting rainbow changed mode or was not saved");
            view.Session.Place(new Point(x, y + 180), 0);
            Check(view.TryHang(release, 1), "Drop missed ledge");
            view.AdvanceWindow(1.1, release);
            Check(view.Outlined && view.Hanging, "Pin did not light up");
            bool HasRainbow(double now) => view.DisplayedFrame.Argb().Any(c => (c & 0xffffff) == RainbowScarf.Color(now));
            Check(HasRainbow(1.1), "Rainbow did not tint the pinned scarf");
            view.State.scarfMode = "timer";
            view.Scarf.Start(100, 10, 1.1);
            view.AdvanceWindow(1.2, release);
            Check(view.TimerText == "00:01" && view.Scarf.Extension == 90, "Timer and attachment");
            Check(HasRainbow(1.2) && view.Scarf.Color == RainbowScarf.Color(1.2), "Timer blocked the selected rainbow");
            int w = view.DisplayedFrame.Width;
            Check(w == 66 * 5 && view.DisplayedFrame.Argb().Any(v => (v & 0xffffff) == 0x555555),
                "Fractional time should be stitched with a gray separator");
            using (var json = JsonDocument.Parse(view.CaptureObs(null, new HashSet<int>(), true)))
                Check(json.RootElement.GetProperty("sprites")[0].GetProperty("w").GetInt32() == w, "OBS applied scale twice");
            bool HasOmega(double now)
            {
                var colors = view.DisplayedFrame.Argb().Select(c => c & 0xffffff).ToHashSet();
                int paint = RainbowScarf.Paint(view.State, now);
                int scale = view.State.scale;
                return Enumerable.Range(16, 4).All(x => colors.Contains(
                    RainbowScarf.HangingPigment(paint, x, 5 * scale, scale, view.Scarf.Extension)));
            }
            view.State.scarfColor = PetState.OmegaColor;
            view.AdvanceWindow(1.3, release);
            Check(HasOmega(1.3) && view.Scarf.Extension == 80 && view.TimerText == "00:01" &&
                view.DisplayedFrame.Argb().Any(v => (v & 0xffffff) == 0x555555), "Omega hid the clock or lost its pattern");
            view.State.scarfColor = "#BA47AE";
            view.AdvanceWindow(1.4, release);
            Check(view.Scarf.Color == 0xBA47AE && view.DisplayedFrame.Argb().Any(v => (v & 0xffffff) == 0xe2e2ef),
                "Dark fixed cloth should keep a light clock");
            view.State.scarfColor = PetState.OmegaColor;
            view.AdvanceWindow(2.11, release);
            Check(view.Scarf.Finished && view.ShowingLong(2.11), "Missing timer finale");
            view.AdvanceWindow(3.1, release);
            Check(view.DisplayedFrame.Width > w && HasOmega(3.1), "Omega shifted during horizontal stretch");
            view.State.scarfColor = PetState.RainbowColor;
            view.AdvanceWindow(3.2, release);
            Check(view.DisplayedFrame.Width > w && HasRainbow(3.2), "Finale did not stretch or regain the rainbow");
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
            Check(HasRainbow(5.01), "Rainbow froze while falling");
            view.AdvanceWindow(6, release);
            Check(view.OnEdge && view.Session.Feet.Y == y + 310, "Passed through lower window");
            Check(HasRainbow(6), "Rainbow froze on impact");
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
            Check(view.State.scarfColor == PetState.RainbowColor && child.State.scarfColor == PetState.AutoColor, "Rainbow setting should be per companion");
            ScarfSettingsLink(view, child);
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
