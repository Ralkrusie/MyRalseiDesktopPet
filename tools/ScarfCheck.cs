using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using RalseiPet;

// FleetCheck creates a private Win32 desktop and a disposable profile. Only the
// test pet receives messages; no modifier key is sent to the user's desktop.
internal static partial class MovementCheck
{
    static bool scarfShift;
    static string scarfReport;
    static bool Pulling { get { return Preference<bool>(pet, "PullingScarf"); } }
    static bool Outlined { get { return Preference<bool>(pet, "ScarfOutlined"); } }
    static bool Counting { get { return Preference<bool>(pet, "ScarfTimerRunning"); } }
    static bool Finished { get { return Preference<bool>(pet, "ScarfTimerFinished"); } }
    static int Extension { get { return Preference<int>(pet, "ScarfExtension"); } }
    static Point ScarfFeet { get { return Preference<Point>(pet, "Feet"); } }
    static double Deadline { get { return Read<double>("scarfDeadline"); } }
    static double TimeLeft { get { return Deadline - Preference<double>(pet, "Now"); } }

    static void ScarfMouse(int message, Point screen)
    {
        Point local = pet.PointToClient(screen);
        Mouse(message, message == 0x202 ? 0 : 1, local.X, local.Y);
    }

    static Point BeginPull(int dx, int dy)
    {
        Point p = ScarfFeet;
        p.Y -= 13 * scale;
        scarfShift = true;
        try
        {
            ScarfMouse(0x201, p);
            p.Offset(dx, dy);
            ScarfMouse(0x200, p);
            return p;
        }
        finally { scarfShift = false; } // Release Shift first.
    }

    static void ScarfSettings(decimal seconds, string gradient)
    {
        UseGlobalSettings(delegate(Form dialog) {
            var unit = (ComboBox)dialog.Controls.Find("scarfSecondsPerStep", true).Single();
            var basis = (ComboBox)dialog.Controls.Find("scarfGradient", true).Single();
            Check(unit.Visible && unit.Enabled && basis.Visible && basis.Enabled &&
                unit.Items.Contains("0.01") && unit.Items.Contains("0.1") && unit.Items.Contains("0.5") && unit.Items.Contains("60") &&
                basis.Items.Count == 2, "The scarf shortcut opens directly on the shared time step and both color rules");
            if (seconds == .25m)
            {
                foreach (string invalid in new[] { "0", "0.001", "300.01", "-1", "abc" })
                {
                    unit.Text = invalid;
                    dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
                    Check(unit.AccessibleDescription.Contains("0.01") && PetConfig.Load(root).scarfSecondsPerStep == 60,
                        "Settings reject an invalid time step without writing it: " + invalid);
                }
            }
            unit.Text = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            basis.SelectedIndex = gradient == "length" ? 0 : 1;
            if (seconds == .25m)
                Check(unit.AccessibleDescription.Contains("2.5 秒"), "The live calculation keeps fractional seconds");
            Control group = basis;
            while (!group.Contains(unit)) group = group.Parent;
            using (var card = new Bitmap(group.Width, group.Height))
            {
                group.DrawToBitmap(card, new Rectangle(Point.Empty, group.Size));
                card.Save(Path.ChangeExtension(scarfReport, seconds == .25m ? ".fraction-settings.png" : ".settings.png"),
                    System.Drawing.Imaging.ImageFormat.Png);
            }
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
        }, "hangingScarf", "globalScarfSettings");
        var disk = PetConfig.Load(root);
        Check(disk.scarfSecondsPerStep == seconds && disk.scarfGradient == gradient &&
            Read<PetConfig>("config").scarfSecondsPerStep == seconds && Read<PetConfig>("config").scarfGradient == gradient,
            "Global settings persist and apply " + seconds + " seconds per step, " + gradient);
    }

    // Inspect the actual layered surface instead of reconstructing the sprite.
    static Bitmap ScarfImage()
    {
        var surface = Read<object>("displayedSurface");
        var encode = surface.GetType().GetMethod("ObsPng", BindingFlags.Instance | BindingFlags.NonPublic);
        using (var stream = new MemoryStream(Convert.FromBase64String((string)encode.Invoke(surface, null))))
        using (var image = new Bitmap(stream)) return new Bitmap(image);
    }

    static void CheckScarfInk(int rgb, string reason)
    {
        using (var frame = ScarfImage())
        {
            Point point = pet.PointToClient(new Point(ScarfFeet.X, new InkFrame(pet).bounds.Top + 17 * scale));
            int actual = frame.GetPixel(point.X, point.Y).ToArgb() & 0xffffff;
            Check(actual == rgb, reason + " (expected " + rgb.ToString("X6") + ", got " + actual.ToString("X6") + ")");
            frame.Save(Path.ChangeExtension(scarfReport, "." + rgb.ToString("X6") + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static void CheckLegacyScarfColors()
    {
        string path = Path.Combine(root, "data", "legacy-scarf.json");
        var replacements = new Dictionary<string, string> {
            { "#64B5FF", "#5060EB" }, { "#BC91FF", "#BA47AE" }, { "#FF647D", "#FF8A90" },
            { "#FFAD58", "#F9784D" }, { "#4BE4C1", "#55FFFF" }, { "length", "length" }
        };
        foreach (var pair in replacements)
        {
            Json.WriteAtomic(path, new { scarfMode = "spring", scarfElasticColor = pair.Key });
            var loaded = PetState.Load(path, scale);
            Check(loaded.scarfMode == "spring" && loaded.scarfColor == pair.Value,
                "Legacy spring color " + pair.Key + " loads as " + pair.Value);
        }
        Json.WriteAtomic(path, new { scarfMode = "timer", scarfColor = "#a349a4" });
        var purple = PetState.Load(path, scale);
        Check(purple.scarfColor == "#BA47AE" && purple.scarfMode == "timer",
            "Existing Purple profiles use Seth's bright coat color without changing mode");
        foreach (string blue in new[] { "#64B5FF", "#5060EB" })
        {
            Json.WriteAtomic(path, new { scarfMode = "plain", scarfElasticColor = blue });
            Check(PetState.Load(path, scale).scarfColor == "auto", "An unused legacy blue keeps the plain scarf automatic");
        }
        Json.WriteAtomic(path, new { scarfMode = "timer", scarfElasticColor = "#BC91FF" });
        Check(PetState.Load(path, scale).scarfColor == "#BA47AE", "An explicit legacy color survives outside spring mode");
        Json.WriteAtomic(path, new { scarfMode = "plain", scarfElasticColor = "length" });
        Check(PetState.Load(path, scale).scarfColor == "length", "A stored length gradient survives outside spring mode");
        Json.WriteAtomic(path, new { scarfMode = "spring", scarfElasticColor = "length", rainbowScarf = true });
        Check(PetState.Load(path, scale).scarfColor == "rainbow", "Legacy rainbow takes priority over a remembered gradient");
    }

    static void ChooseScarfColor(string color)
    {
        string mode = Profile(pet).scarfMode;
        double deadline = Deadline;
        var palette = ScarfRow("scarfColor");
        palette.ShowDropDown();
        var choice = palette.DropDownItems.OfType<ToolStripMenuItem>().Single(row => (string)row.Tag == color);
        ClickRow(choice);
        Check(Profile(pet).scarfColor == color && Profile(pet).scarfMode == mode && Deadline == deadline,
            "Choosing " + color + " preserves " + mode + " mode and its deadline");
    }

    static void CheckScarfPalette(string selected)
    {
        var palette = ScarfRow("scarfColor");
        palette.ShowDropDown();
        var choices = palette.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        string[] names = { "Blue", "Aqua", "Purple", "Green", "Orange", "Yellow", "Pink", "Gold" };
        string[] colors = { "auto", "#5060EB", "#55FFFF", "#BA47AE", "#A4F85F", "#F9784D", "#FFFF44",
            "#FF8A90", "#FEE502", "length", "rainbow", "omega" };
        Check(choices.Select(row => (string)row.Tag).SequenceEqual(colors) &&
            choices.All(row => row.Available && row.Enabled && !row.HasDropDownItems && row.Checked == ((string)row.Tag == selected)) &&
            names.Select((name, i) => choices[i + 1].Text.StartsWith(name)).All(ok => ok) &&
            choices[8].Text.Contains("&8") && choices[9].Text.StartsWith("按长度渐变") && choices[9].Image != null &&
            choices[10].Text.Contains("炫彩") && choices[11].Text.Contains("Omega"),
            "One palette offers automatic, eight swatches, length and both rainbow effects with only " + selected + " checked");
        menu.Close();
    }

    static void CheckRainbowMotion(string mode)
    {
        Pump(100);
        int initial = Read<int>("scarfRgb");
        Until(() => Read<int>("scarfRgb") != initial && Read<int>("scarfRgb") <= 0xffffff,
            mode + " continuously changes scarf color", 1000);
        CheckScarfInk(Read<int>("scarfRgb"), mode + " renders the current rainbow color");
    }

    static int[] IdleScarfPixels(AssetBank art)
    {
        int index = Read<PetConfig>("config").animations["whiteIdle"].frames[0];
        FleetAction(pet, "PresentIdleFrame", "whiteIdle", index, true);
        var original = art.Get("whiteIdle", index);
        var pixels = new List<int>();
        using (var painted = ScarfImage())
        for (int y = 0; y < original.Height; ++y)
        for (int x = 0; x < original.Width; ++x)
            if (original.GetPixel(x, y).ToArgb() == unchecked((int)0xffff3eb7))
                pixels.Add(painted.GetPixel(x * scale, y * scale).ToArgb() & 0xffffff);
        return pixels.ToArray();
    }

    static void CheckRainbowBody()
    {
        var art = Read<AssetBank>("assets");
        CheckScarfPalette("auto");
        ChooseScarfColor("#55FFFF");
        Check(IdleScarfPixels(art).Distinct().SequenceEqual(new[] { 0x55ffff }), "A free pet wears its fixed Aqua color");
        ChooseScarfColor("omega");
        var omega = IdleScarfPixels(art);
        Check(omega.Distinct().Count() > 1, "Omega shows several colors on one idle scarf");
        using (var image = ScarfImage())
            image.Save(Path.ChangeExtension(scarfReport, ".omega-idle.png"), System.Drawing.Imaging.ImageFormat.Png);
        int phase = Read<int>("shownRainbowColor");
        Until(() => Read<int>("shownRainbowColor") != phase, "Omega advances on a free pet", 1000);
        Check(!IdleScarfPixels(art).SequenceEqual(omega), "Omega flows through the same idle scarf pixels");
        ChooseScarfColor("rainbow");
        Until(() => Read<int>("shownRainbowColor") >= 0 && Read<int>("shownRainbowColor") <= 0xffffff,
            "Selecting single-color rainbow updates a free pet");
        var cache = Read<IDictionary>("surfaces");
        var known = new HashSet<int>();
        var capture = typeof(PetWindow).GetMethod("CaptureObs", BindingFlags.Instance | BindingFlags.NonPublic);
        int first = Read<int>("shownRainbowColor");
        object output = Read<object>("displayedSurface");
        capture.Invoke(pet, new object[] { null, known });
        int ids = known.Count;
        Until(() => Read<int>("shownRainbowColor") != first, "A standing pet changes hue without a pose change");
        capture.Invoke(pet, new object[] { null, known });
        Check(ids == 1 && known.Count == 2 && output == Read<object>("displayedSurface"),
            "OBS receives a fresh frame id for the same reused rainbow output");
        foreach (string clip in new[] { "blackBlush", "whiteIdle", "whiteFloatRight", "blackWalkUp", "reveal" })
        {
            int index = clip == "reveal" ? 3 : Read<PetConfig>("config").animations[clip].frames[0];
            FleetAction(pet, "PresentIdleFrame", clip, index, true);
            var original = art.Get(clip, index);
            int tint = Read<int>("shownRainbowColor"), dyed = 0, cheeks = 0;
            bool exact = true;
            using (var painted = ScarfImage())
            for (int y = 0; y < original.Height; ++y)
            for (int x = 0; x < original.Width; ++x)
            {
                Color expected = original.GetPixel(x, y);
                int rgb = expected.ToArgb() & 0xffffff;
                if (expected.A == 255 && (rgb == 0xff3eb7 || rgb == 0xf60e97))
                {
                    if (clip == "blackBlush" && y == 21) ++cheeks;
                    else { expected = Color.FromArgb(unchecked((int)0xff000000) | tint); ++dyed; }
                }
                int pixel = painted.GetPixel(x * scale, y * scale).ToArgb();
                exact &= expected.A == 0 ? (pixel >> 24) == 0 : expected.ToArgb() == pixel;
            }
            Check(exact && dyed > 0 && (clip != "blackBlush" || (dyed == 64 && cheeks == 4)) &&
                (clip != "reveal" || dyed == 1), clip + " recolors only scarf pixels in the displayed surface");
        }
        int frames = cache.Count;
        for (int i = 0; i < 24; i++) FleetAction(pet, "PresentIdleFrame", "blackBlush", 0, true);
        Check(output == Read<object>("displayedSurface") && cache.Count == frames,
            "Repeated poses do not add color variants to the shared cache");
        CheckSceneScarves(art);
        ChooseScarfColor("auto");
        Until(() => Read<object>("rainbowLayer") == null && Read<object>("displayedSurface") == cache[Pose],
            "Choosing automatic releases the private frame and restores the shared pose");
    }

    // Compare the OBS image of the actual layered window with the untouched
    // source. A mirrored scene must use the same source pixels in reverse.
    static void CheckSceneInk(AssetBank art, string clip, int frame, int expected, int preserved, bool mirror = false)
    {
        var original = art.Get(clip, frame);
        FleetAction(pet, "PresentFrame", clip, frame, true, 16);
        int changed = 0, pink = 0;
        bool exact = true;
        using (Bitmap painted = ScarfImage())
        for (int y = 0; y < original.Height; y++)
        for (int x = 0; x < original.Width; x++)
        {
            Color before = original.GetPixel(x, y);
            Color after = painted.GetPixel((mirror ? original.Width - 1 - x : x) * scale, y * scale);
            int originalRgb = before.ToArgb() & 0xffffff;
            if (before.A == 0 && after.A == 0) continue;
            if (after.ToArgb() == before.ToArgb())
            {
                if (originalRgb == 0xff3eb7 || originalRgb == 0xf60e97) pink++;
                continue;
            }
            changed++;
            int dye = originalRgb == 0xca3eb7 ? 0x43caca : 0x55ffff;
            exact &= before.A == after.A && (after.ToArgb() & 0xffffff) == dye &&
                (originalRgb == 0xff3eb7 || originalRgb == 0xf60e97 || originalRgb == 0xff3e8e || originalRgb == 0xca3eb7);
        }
        Check(exact && changed == expected && pink == preserved,
            clip + ":" + frame + (mirror ? " mirrored" : "") + " paints " + expected + " cloth pixels and preserves " +
            preserved + " unrelated pink pixels (saw " + changed + " and " + pink + ")");
    }

    static void CheckSceneScarves(AssetBank art)
    {
        var cache = Read<IDictionary>("surfaces");
        FleetAction(pet, "PlayAction", "pourTea");
        Until(() => Read<string>("action") == "pourTea" && !Pose.Contains(":mix"), "The tea scene reaches a full pose");
        int phase = Read<int>("shownRainbowColor");
        Until(() => Read<int>("shownRainbowColor") != phase && Read<string>("action") == "pourTea",
            "A running scene continues the pet's rainbow clock", 1000);
        Check(Read<int>("shownRainbowColor") >= 0 && Read<object>("displayedSurface") != cache[Pose],
            "Scene playback uses private cloth colors on the shared base frame");
        FleetAction(pet, "StopManualAnimation");
        ChooseScarfColor("#55FFFF");
        CheckSceneInk(art, "lullabyNotes", 0, 58, 19);
        CheckSceneInk(art, "lullabyNotes", 1, 60, 19);
        CheckSceneInk(art, "lullabyNotes", 2, 58, 19);
        CheckSceneInk(art, "e1PracticeHugHug", 2, 24, 2);
        CheckSceneInk(art, "e4GroupHugNuzzle", 0, 13, 0);
        CheckSceneInk(art, "e3PanStep", 0, 29, 0);
        CheckSceneInk(art, "e3CoolChat", 0, 20, 6);
        CheckSceneInk(art, "e3Channel1", 0, 20, 6);
        CheckSceneInk(art, "e3Channel2", 0, 31, 0);
        CheckSceneInk(art, "e5FlowerbedWakeSleep", 0, 29, 14);
        CheckSceneInk(art, "e5DressSpinSpin", 0, 0, 0);
        foreach (string id in new[] { "e5LovelyBoyAt25", "e5LovelyBoyAt85" })
        {
            FleetAction(pet, "PresentFrame", id, 0, true, 16);
            Bitmap source = art.Get(id, 0);
            using (Bitmap output = ScarfImage())
            {
                bool alpha = true;
                var shades = new HashSet<int>();
                for (int y = 0; y < source.Height; ++y)
                for (int x = 0; x < source.Width; ++x)
                {
                    Color a = source.GetPixel(x, y), b = output.GetPixel(x * scale, y * scale);
                    alpha &= a.A == b.A;
                    if (a.A == 255 && a.R > a.G && b.G > b.R) shades.Add(b.ToArgb());
                }
                Check(alpha && shades.Count > 12, id + " keeps the plush shading and composited spotlight alpha");
            }
        }
        var mirrored = typeof(PetWindow).GetField("eventMirrored", BindingFlags.Instance | BindingFlags.NonPublic);
        mirrored.SetValue(pet, true);
        try { CheckSceneInk(art, "lullabyNotes", 1, 60, 19, true); }
        finally { mirrored.SetValue(pet, false); }

        var clip = Read<PetConfig>("config").animations["teaReachCup"];
        using (var idle = (Bitmap)art.Get("whiteIdle", 0).Clone())
        using (var tea = (Bitmap)art.Get("teaReachCup", 0).Clone())
        {
            foreach (var image in new[] { idle, tea })
            for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                if (image.GetPixel(x, y).ToArgb() == unchecked((int)0xffff3eb7))
                    image.SetPixel(x, y, Color.FromArgb(85, 255, 255));
            foreach (int mix in new[] { 0, 8, 15 })
            {
                FleetAction(pet, "PresentFrame", "teaReachCup", 0, true, mix);
                using (Bitmap reference = AssetBank.BlendScene(idle, tea, mix, clip.sceneBelow))
                {
                    // Compare the actual premultiplied DIB before a PNG decoder
                    // unpremultiplies and rounds translucent edge colors.
                    byte[] expected = AssetBank.ScalePixels(reference, scale);
                    byte[] pixels = new byte[expected.Length];
                    object surface = Read<object>("displayedSurface");
                    var bits = surface.GetType().GetField("bits", BindingFlags.Instance | BindingFlags.NonPublic);
                    System.Runtime.InteropServices.Marshal.Copy((IntPtr)bits.GetValue(surface), pixels, 0, pixels.Length);
                    Check(expected.SequenceEqual(pixels) && cache.Keys.Cast<string>().Count(key => key.Contains(":mix")) == 1,
                        "The transition at " + mix + "/16 blends both colored poses in a single cache slot");
                }
            }
        }
        FleetAction(pet, "PresentIdleFrame", "whiteIdle", 0, true);
    }

    static Point? ScarfDecoration(bool rim)
    {
        var ink = new InkFrame(pet);
        using (var frame = ScarfImage())
        {
            for (int y = 0; y < frame.Height; ++y)
            for (int x = 0; x < frame.Width; ++x)
            {
                Color c = frame.GetPixel(x, y);
                if (c.A == 0 || (rim ? c.G != 255 || c.R != c.B || c.R < 150 : (c.ToArgb() & 0xffffff) != 0x1e162a)) continue;
                Point p = pet.PointToScreen(new Point(x, y));
                if (!ink.HasInk(p)) return p;
            }
        }
        return null;
    }

    static void CheckDecoration(bool rim)
    {
        Point? p = ScarfDecoration(rim);
        Check(p.HasValue && WindowFromPoint(p.Value) != pet.Handle, (rim ? "Pinned outline" : "Timer ribbon") +
            " is visible without expanding the clickable body");
    }

    static Point PullToBottom()
    {
        return BeginPull(0, work.Bottom - 1 - (ScarfFeet.Y - 13 * scale));
    }

    static void CheckScarfBottom(int gap, string name)
    {
        using (var image = ScarfImage())
        {
            int last = image.Height - 1;
            while (last >= 0)
            {
                int x = 0;
                while (x < image.Width && image.GetPixel(x, last).A == 0) x++;
                if (x < image.Width) break;
                last--;
            }
            Check(last >= 0 && pet.Top + last + 1 == work.Bottom - gap,
                name + " keeps all painted rows inside the working area, including glow and marks");
            image.Save(Path.ChangeExtension(scarfReport, "." + name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    static void RightPull(int dy)
    {
        Point p = new Point(ScarfFeet.X, ScarfFeet.Y - 13 * scale);
        Point local = pet.PointToClient(p);
        Mouse(0x204, 2, local.X, local.Y);
        Mouse(0x200, 2, local.X, local.Y + dy);
        Check(Pulling && OnWindow && Read<Form>("snapPreview") == null, "Right drag controls the hanging scarf without Shift");
        local = pet.PointToClient(new Point(p.X, p.Y + dy));
        Mouse(0x205, 0, local.X, local.Y);
        Check(!Pulling && OnWindow && !menu.Visible && !Read<ClickTracker>("clicks").Pending,
            "A right pull never opens the menu or queues a click");
    }

    static void RightDragOffScarf(Form host)
    {
        Point start = ScarfFeet;
        bool pinned = HostPinned(host);
        double deadline = Deadline;
        int extension = Extension;
        int dx = 8 * scale;
        Point pointer = new Point(start.X, start.Y - 13 * scale);
        Point local = pet.PointToClient(pointer);
        Mouse(0x204, 2, local.X, local.Y);
        Mouse(0x200, 2, local.X + dx, local.Y);
        Check(!Pulling && !OnWindow && !HostPinned(host) && ScarfFeet.X == start.X + dx,
            "Horizontal right drag detaches the pet without sliding or pulling the scarf");
        local = pet.PointToClient(new Point(pointer.X + dx, pointer.Y));
        Mouse(0x205, 0, local.X, local.Y);
        Check(!OnWindow && !menu.Visible && Extension == 0 && Deadline == deadline && !Read<ClickTracker>("clicks").Pending,
            "Right drop leaves the timer and click state alone");
        Point anchor = ScarfAnchor(host);
        DragFeetTo(new Point(anchor.X, anchor.Y + 2));
        Until(() => OnWindow && Extension == extension && Deadline == deadline && HostPinned(host) == pinned,
            "Next left drop restores the grip, pin preference and original deadline");
    }

    static void CheckScarfPinAndSpring(Form host)
    {
        Check(!Outlined && !HostPinned(host), "Ordinary hanging starts with no highlight");
        ChooseScarfColor("#F9784D");
        CheckScarfInk(0xf9784d, "An ordinary hanging pet can wear Orange");
        ChooseScarfColor("#FEE502");
        CheckScarfInk(0xfee502, "Gold uses the Flowery petal color");
        Check(State.scarfColor == "#FEE502", "Gold survives a profile reload");
        ChooseScarfColor("rainbow");
        Check(State.scarfColor == "rainbow", "The shared color choice survives a profile reload");
        CheckScarfPalette("rainbow");
        CheckRainbowMotion("A plain hanging pet");
        ChooseScarfColor("auto");
        CheckScarfInk(0xff3eb7, "Automatic restores ordinary hanging pink");
        Point cursor = BeginPull(0, 60 * scale);
        Check(!OnWindow && !Pulling, "Shift can still take a plain scarf off its host");
        ScarfMouse(0x202, cursor);
        DropOnWindow(host);
        host.TopMost = true;
        Pump(80);
        Check(HostPinned(host) && !Outlined, "An externally topmost host does not light an unpinned pet");
        host.TopMost = false;
        ClickRow(WindowPinOption());
        Until(() => HostPinned(host) && Outlined, "A successful pet pin turns the outline on");
        Pump(80);
        CheckDecoration(true);
        ClickRow(ScarfRow("scarfSpring"));
        Check(State.scarfMode == "spring" && State.scarfColor == "auto", "Switching to spring retains automatic color");
        CheckScarfPalette("auto");
        RightPull(10 * scale);
        Check(Extension > 0 && !Counting && Outlined, "Right release bounces a spring without losing the pin");
        Pump(1200);
        RightDragOffScarf(host);
        Point origin = ScarfFeet;
        cursor = BeginPull(1, 40 * scale);
        Pump(70);
        Check(Pulling && OnWindow && Outlined && pet.Capture && Extension == 40 * scale &&
            ScarfFeet.Y == origin.Y + Extension && new InkFrame(pet).HasInk(ScarfAnchor(host)),
            "Vertical drag stretches the scarf below the fixed knot after Shift is released");
        CheckScarfInk(0x5060eb, "Automatic spring stretch uses Blue");
        ScarfMouse(0x202, cursor);
        Check(!Pulling && !Read<ClickTracker>("clicks").Pending && OnWindow, "Stretch release cannot trigger a click or detach");
        int previous = Extension, rebounds = 0;
        bool rising = false;
        Pump(1250, delegate {
            int now = Extension;
            if (now > previous && !rising) { rising = true; ++rebounds; }
            if (now < previous) rising = false;
            previous = now;
        });
        Check(rebounds >= 2 && Extension == 0 && ScarfFeet == origin && Read<object>("windowLongAt") == null,
            "The spring rebounds repeatedly and settles at its original height without rolling the Easter egg");
        cursor = PullToBottom();
        int limit = work.Bottom - origin.Y - 2 * scale;
        Check(Pulling && Extension == limit && ScarfFeet.Y == work.Bottom - 2 * scale,
            "Dragging to the last reachable cursor row extends the spring by " + limit + " px");
        CheckScarfBottom(0, "spring");
        ScarfMouse(0x200, new Point(cursor.X, work.Bottom + 200));
        Check(Extension == limit, "Dragging across the bottom edge cannot pull the body onto another display");
        pet.Capture = false;
        Until(() => !Pulling && Extension == 0 && OnWindow, "Loss of capture safely resets the spring");
        foreach (int zoom in new[] { 1, 5, 8 })
        {
            Command("调整大小", "&" + zoom);
            scale = Profile(pet).scale;
            Check(scale == zoom && OnWindow && Outlined, "Pinned spring resizes to " + zoom + "x");
            PullToBottom();
            Check(Pulling && ScarfFeet.Y + 2 * zoom == work.Bottom, "The " + zoom + "x spring reaches the bottom");
            CheckScarfBottom(0, "spring" + zoom);
            pet.Capture = false;
        }
        Command("调整大小", "&4");
        scale = Profile(pet).scale;
        int hostTop = host.Top;
        host.Top = work.Bottom - 39 * scale;
        Until(() => ScarfFeet.Y == work.Bottom - scale && Outlined && pet.Visible,
            "The lowest valid hanging position has space for the ordinary halo only");
        PullToBottom();
        Check(Pulling && Extension == 0, "The spring stays at rest with no room to stretch");
        CheckScarfBottom(0, "no-room");
        pet.Capture = false;
        host.Top = hostTop;
        Until(() => ScarfFeet == origin && OnWindow, "The grip returns with the host");
        ChooseScarfColor("rainbow");
        CheckRainbowMotion("A rainbow spring");
        CheckOmegaStretch(host);
        CheckSpringGradient(host);
        ChooseScarfColor("#BA47AE");
        CheckScarfInk(0xba47ae, "Selecting Purple replaces the spring length gradient");
        ClickRow(WindowPinOption());
        Until(() => !HostPinned(host) && !Outlined && OnWindow, "Removing a pin clears only the highlight");
    }

    static double OmegaSweep(int rows)
    {
        int span = 10 * scale + Extension;
        Check(Pulling == (rows > 10) && span == rows * scale, "Omega displays " + rows + " rows");
        Point anchor = Read<Point>("scarfAnchor");
        Point start = pet.PointToClient(new Point(anchor.X, anchor.Y + (14 - AssetBank.Ground) * scale));
        using (var image = ScarfImage())
        {
            image.Save(Path.ChangeExtension(scarfReport, ".omega-" + rows + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            // On a diagonal, crossing the shaft to the right advances the same
            // gradient as moving down it. Compare hue to ignore the passing glint.
            int y = start.Y + 3 * scale;
            double left = image.GetPixel(start.X - 2 * scale, y).GetHue();
            double right = image.GetPixel(start.X + 2 * scale, y).GetHue();
            double tilt = (right - left + 360) % 360;
            Check(tilt > 10 && tilt < 110, "Omega bands slope up to the right (" + rows + " rows)");
            // Unwrap the hue angle at red to count turns along the cloth.
            double sweep = 0, previous = image.GetPixel(start.X, start.Y + scale).GetHue();
            bool forward = true;
            for (int i = 2; i < rows; i++)
            {
                double hue = image.GetPixel(start.X, start.Y + i * scale).GetHue();
                double delta = (hue - previous + 540) % 360 - 180;
                if (delta < -1 || delta > 20) forward = false;
                sweep += delta;
                previous = hue;
            }
            Check(forward && sweep > 0 && sweep < 720, "Omega shows a hue at most twice (" + rows + " rows)");
            return sweep;
        }
    }

    static void CheckOmegaStretch(Form host)
    {
        int top = host.Top;
        host.Top = work.Bottom - 130 * scale;
        Until(() => ScarfFeet.Y == host.Top + 38 * scale, "Leave space to compare two lengths of Omega");
        ChooseScarfColor("omega");
        var clock = Read<Stopwatch>("clock");
        clock.Stop();
        try
        {
            double folded = OmegaSweep(10);
            Point cursor = BeginPull(0, 10 * scale);
            double shortBand = OmegaSweep(20);
            cursor.Y = work.Bottom - 1; // Pull through the soft end to the full 90-row extension.
            ScarfMouse(0x200, cursor);
            double longBand = OmegaSweep(100);
            Check(folded < shortBand && shortBand < 175 && longBand > shortBand + 55,
                "Omega broadens gradually as the spring stretches without packing a rainbow into the folded scarf");
        }
        finally
        {
            clock.Start();
            pet.Capture = false;
            host.Top = top;
        }
        // Extension also crosses zero between bounces. The next check needs
        // the settled state, regardless of the machine's timer granularity.
        Until(() => ScarfFeet.Y == top + 38 * scale && Extension == 0 && Read<double>("springRows") == 0,
            "Omega can return to its folded length");
    }

    static void CheckSpringGradient(Form host)
    {
        ChooseScarfColor("length");
        Check(State.scarfColor == "length", "Selecting the length gradient replaces rainbow");
        CheckScarfInk(0xff3eb7, "A folded gradient spring stays pink");
        int top = host.Top;
        host.Top = work.Bottom - 120 * scale;
        Until(() => ScarfFeet.Y == work.Bottom - 82 * scale, "Allow exactly 80 art pixels of spring travel");
        Point cursor = BeginPull(0, 40 * scale);
        CheckScarfInk(0xffe278, "Half the available spring length is yellow");
        cursor.Y = work.Bottom - 1;
        ScarfMouse(0x200, cursor);
        CheckScarfInk(0x50e3c0, "A fully extended gradient spring reaches mint");
        ScarfMouse(0x202, cursor);
        Until(() => Extension > 0 && Extension < 40 * scale &&
            Read<int>("scarfRgb") != 0x50e3c0 && Read<int>("scarfRgb") != 0xff3eb7,
            "Spring tint follows the current length during recoil");
        Until(() => Extension == 0 && Read<int>("scarfRgb") == 0xff3eb7, "Recoil returns the spring to pink");
        host.Top = top;
        Until(() => ScarfFeet.Y == top + 38 * scale && Extension == 0, "Repositioning keeps the spring folded");
    }

    static void CheckFullTimer(Form host)
    {
        int start = ScarfFeet.Y;
        int room = work.Bottom - start - scale;
        int steps = room / (2 * scale);
        Point cursor = PullToBottom();
        Check(Pulling && Extension == steps * 2 * scale && Read<int>("draftHundredths") == steps * 6000,
            "The pull uses all " + steps + " complete timer steps available below the window");
        CheckScarfBottom(room - Extension, "timer");
        if (steps >= 45)
        {
            using (var image = ScarfImage())
            {
                int row = start + 90 * scale - pet.Top;
                Check(Enumerable.Range(0, image.Width).Any(x => (image.GetPixel(x, row).ToArgb() & 0xffffff) == 0x272430),
                    "The timer ruler continues past the old 40-step limit");
            }
        }
        CheckScarfInk(0x50e3c0, "The last complete step reaches mint even if a partial step remains");
        ScarfMouse(0x202, cursor);
        Check(Counting && Math.Abs(TimeLeft - 60 * steps) < .01, "Release keeps the full timer duration");
        int top = host.Top;
        double deadline = Deadline;
        host.Top = work.Bottom - 50 * scale;
        Until(() => Extension == 11 * scale && ScarfFeet.Y == work.Bottom - scale && Deadline == deadline,
            "Moving the host near the taskbar compresses the visible scarf only");
        host.Top = top;
        Until(() => Extension == steps * 2 * scale && Deadline == deadline,
            "Moving the host back restores the full stretch");
        FleetAction(pet, "CancelScarfTimer");
    }

    static void CheckWovenTime(string reason)
    {
        using (var frame = ScarfImage())
        {
            int gray = 0, dark = 0, lightGray = 0, light = 0, ribbon = 0;
            for (int y = 0; y < frame.Height; ++y)
            for (int x = 0; x < frame.Width; ++x)
            {
                int rgb = frame.GetPixel(x, y).ToArgb() & 0xffffff;
                if (rgb == 0x555555) ++gray;
                if (rgb == 0xe2e2ef) ++lightGray;
                if (rgb == 0xffffff) ++light;
                if (rgb == 0x241a30) ++dark;
                if (rgb == 0x1e162a) ++ribbon;
            }
            int unit = (5 * scale - 2) / 7;
            int area = 4 * unit * unit;
            bool lightInk = lightGray == area && light > 0 && gray == 0;
            bool darkInk = gray == area && dark > 0 && lightGray == 0;
            string color = Profile(pet).scarfColor;
            Check((color == "#BA47AE" ? lightInk : color == "rainbow" ? lightInk || darkInk : darkInk) &&
                ribbon == 0, reason);
        }
    }

    static void CheckFractionalTimer(Stopwatch clock)
    {
        ScarfSettings(.25m, "length");
        Point cursor = BeginPull(0, 10 * scale);
        Check(Pulling && Read<string>("shownScarfLabel") == "00:02" && Extension == 10 * scale,
            "Five quarter-second steps keep their length with a whole-second preview");
        CheckWovenTime("The fractional drag preview has embroidered digits and no ribbon");
        using (var image = ScarfImage())
            image.Save(Path.ChangeExtension(scarfReport, ".fraction.png"), System.Drawing.Imaging.ImageFormat.Png);
        ScarfMouse(0x202, cursor);
        Check(Counting && Math.Abs(TimeLeft - 1.25) < .0001 && Preference<string>(pet, "ScarfTimerStatus") == "00:02",
            "The tray rounds the readout up without changing the 1.25-second deadline");
        CheckWovenTime("The fractional countdown stays woven on release");
        double end = Deadline;
        ScarfSettings(.01m, "length");
        Check(Deadline == end, "Changing to hundredths preserves the current fractional timer");
        ScarfMouse(0x202, BeginPull(0, 2 * scale));
        Check(Math.Abs(TimeLeft - 1.5) < .0001, "Adding a step still adds the original quarter second");
        ScarfMouse(0x202, BeginPull(0, -2 * scale));
        Check(Math.Abs(Deadline - end) < .0001, "Removing the same step preserves the fractional remainder");
        FleetAction(pet, "CancelScarfTimer");
        ScarfMouse(0x202, BeginPull(0, 2 * scale));
        Check(Math.Abs(TimeLeft - .01) < .0001 && Read<string>("shownScarfLabel") == "00:01",
            "The minimum step is ten milliseconds and never displays zero early");
        CheckDecoration(false);
        clock.Start();
        try
        {
            Until(() => Finished && !Counting && Read<object>("windowLongAt") != null,
                "A subsecond deadline triggers the hanging completion animation", 750);
            Check(Read<string>("shownScarfLabel") == "00:00", "Zero appears at the actual deadline");
            Until(() => Read<object>("windowLongAt") == null, "The subsecond completion returns to the normal pose");
        }
        finally { clock.Stop(); }
        ScarfSettings(.1m, "length");
        ScarfMouse(0x202, BeginPull(0, 20 * scale));
        Check(Math.Abs(TimeLeft - 1) < .0001 && Read<string>("shownScarfLabel") == "00:01",
            "Ten tenths make exactly one second without rounding artifacts");
        CheckWovenTime("Tenths stay embroidered even during the last second");
        FleetAction(pet, "CancelScarfTimer");
        ClickRow(ScarfRow("scarfMinutes5"));
        Check(Math.Abs(TimeLeft - 300) < .0001, "A five-minute preset remains five minutes with subsecond steps");
        FleetAction(pet, "CancelScarfTimer");
    }

    static void CheckAdaptiveGradient(Form host)
    {
        int top = host.Top, originalScale = scale;
        ScarfSettings(1, "length");
        // Leave 80 full steps and half a step below the pressed sprite.
        int zoom = Math.Max(1, Math.Min(5, work.Height / 208));
        Command("调整大小", "&" + zoom);
        scale = Profile(pet).scale;
        host.Top = work.Bottom - 200 * scale;
        Until(() => ScarfFeet.Y == work.Bottom - 162 * scale, "The long test host leaves 80 complete steps at " + scale + "x");
        CheckScarfInk(0xff3eb7, "The folded scarf starts pink");
        Point start = ScarfFeet;
        start.Y -= 13 * scale;
        BeginPull(0, 20 * scale);
        CheckScarfInk(0xff647d, "10 of 80 steps is coral");
        ScarfMouse(0x200, new Point(start.X, start.Y + 40 * scale));
        CheckScarfInk(0xff9959, "20 of 80 steps is orange");
        ScarfMouse(0x200, new Point(start.X, start.Y + 80 * scale));
        CheckScarfInk(0xffe278, "40 of 80 steps is yellow, not the end of the gradient");
        ScarfMouse(0x200, new Point(start.X, start.Y + 120 * scale));
        CheckScarfInk(0xa8e29c, "60 of 80 steps is halfway from yellow to mint");
        var bottom = new Point(start.X, work.Bottom - 1);
        ScarfMouse(0x200, bottom);
        CheckScarfInk(0x50e3c0, "80 of 80 steps reaches mint");
        ScarfMouse(0x202, bottom);
        Check(Counting && Math.Abs(TimeLeft - 80) < .01, "The color rule preserves one-second steps");
        // Sample an exact instant on the return trip with the test clock paused.
        typeof(PetWindow).GetField("scarfDeadline", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(pet, Deadline - 20);
        Until(() => Extension == 120 * scale, "The timer shrinks back to 60 steps");
        CheckScarfInk(0xa8e29c, "The return trip matches the drag color beyond step 40");
        FleetAction(pet, "StartScarfTimer", 10);
        double end = Deadline;
        CheckScarfInk(0xff647d, "A short timer uses only the start of the available gradient");
        host.Top = work.Bottom - 80 * scale;
        Until(() => ScarfFeet.Y == work.Bottom - 22 * scale && Extension == 20 * scale && Deadline == end,
            "A lower host leaves 20 steps and preserves the current 10 steps");
        CheckScarfInk(0xffe278, "10 of 20 steps now reaches yellow");
        host.Top = work.Bottom - 39 * scale;
        Until(() => Extension == 0 && Deadline == end, "With no room the same timer continues");
        CheckScarfInk(0xff3eb7, "Zero available length stays pink");
        host.Top = top;
        Until(() => Extension == 20 * scale && Deadline == end, "Restoring the host restores the active length");
        Command("调整大小", "&" + originalScale);
        scale = Profile(pet).scale;
        Check(Extension == 20 * scale && Deadline == end, "Resizing changes neither the step count nor the deadline");
        FleetAction(pet, "CancelScarfTimer");
        ScarfSettings(60, "length");
    }

    static int[] TimerShaftPixels()
    {
        // Sample the straight section above the digits, without either black edge.
        Point anchor = Read<Point>("scarfAnchor");
        var pixels = new List<int>();
        using (var frame = ScarfImage())
        for (int row = 15; row < 23; row++)
        for (int col = -2; col <= 2; col++)
        {
            Point p = pet.PointToClient(new Point(anchor.X + col * scale, anchor.Y + (row - AssetBank.Ground) * scale));
            pixels.Add(frame.GetPixel(p.X, p.Y).ToArgb() & 0xffffff);
        }
        return pixels.ToArray();
    }

    static void CheckScarfCountdown(Form host)
    {
        ClickRow(ScarfRow("scarfTimer"));
        Check(State.scarfMode == "timer" && State.scarfColor == "#BA47AE" && !Counting,
            "Selecting a timer scarf preserves Purple without starting a timer");
        CheckScarfPalette("#BA47AE");
        CheckScarfInk(0xba47ae, "The previously selected spring color carries over to an idle timer scarf");
        ChooseScarfColor("rainbow");
        CheckRainbowMotion("An idle timer scarf");
        Point preview = BeginPull(0, 20 * scale);
        CheckRainbowMotion("A timer preview with rainbow selected");
        CheckWovenTime("The rainbow preview retains readable digits");
        ScarfMouse(0x202, preview);
        CheckRainbowMotion("A running rainbow countdown");
        double originalDeadline = Deadline;
        ChooseScarfColor("#FFFF44");
        CheckScarfInk(0xffff44, "A fixed color overrides the timer gradient");
        CheckWovenTime("The fixed color leaves the running countdown visible");
        ChooseScarfColor("omega");
        int phase = Read<int>("scarfRgb");
        var omegaPixels = TimerShaftPixels();
        Check(phase > 0xffffff && omegaPixels.Distinct().Count() > 1, "Omega paints several colors on a single timer shaft");
        Until(() => Read<int>("scarfRgb") != phase, "Omega advances while counting down", 1000);
        Check(!omegaPixels.SequenceEqual(TimerShaftPixels()), "The colored bands move along the hanging scarf");
        CheckWovenTime("Omega keeps the digits and colon intact");
        using (var image = ScarfImage())
            image.Save(Path.ChangeExtension(scarfReport, ".omega-timer.png"), System.Drawing.Imaging.ImageFormat.Png);
        ChooseScarfColor("#BA47AE");
        CheckWovenTime("Purple uses light lettering on the dark cloth");
        Until(() => Counting && Deadline == originalDeadline &&
            Read<string>("shownScarfLabel") == Preference<string>(pet, "ScarfTimerStatus"),
            "Changing the timer color keeps its original deadline and live readout", 1000);
        ChooseScarfColor("rainbow");
        ClickRow(ScarfRow("cancelScarfTimer"));
        CheckRainbowMotion("The timer scarf after cancellation");
        ChooseScarfColor("auto");
        var clock = Read<Stopwatch>("clock");
        clock.Stop(); // Hold the seconds steady while the settings dialog is open.
        try
        {
            CheckFullTimer(host);
            CheckFractionalTimer(clock);
            CheckAdaptiveGradient(host);
            Point cursor = BeginPull(0, 20 * scale);
            Check(Pulling && !Counting && Extension == 20 * scale, "Ten-step preview waits for release");
            int previewColor = Read<int>("scarfRgb");
            ScarfMouse(0x202, cursor);
            Pump(60);
            Check(Counting && Math.Abs(TimeLeft - 600) < .01 && !Read<ClickTracker>("clicks").Pending,
                "Ten default steps start exactly ten minutes");
            Check(MenuRow("hangingScarf").ShortcutKeyDisplayString == "10:00" &&
                ScarfRow("cancelScarfTimer").ShortcutKeyDisplayString == "10:00",
                "The closed scarf submenu and cancel command show the same live countdown");
            menu.Close();
            double deadline = Deadline;
            RightPull(2 * scale);
            Check(Math.Abs(TimeLeft - 660) < .01, "Right pull adds one minute");
            RightPull(-2 * scale);
            Check(Deadline == deadline, "Right push subtracts one minute");
            object grip = Read<object>("windowSupport");
            Point original = ScarfFeet;
            Point shaft = new Point(original.X, original.Y - 26 * scale);
            ScarfMouse(0x201, shaft);
            scarfShift = true;
            try { ScarfMouse(0x200, new Point(shaft.X + 10 * scale, shaft.Y + 50 * scale)); }
            finally { scarfShift = false; }
            Check(Read<object>("windowSupport") == grip && Deadline == deadline && !Pulling &&
                ScarfFeet == new Point(original.X + 10 * scale, original.Y),
                "A shaft grab stays horizontal across the body even when Shift is pressed later");
            ScarfMouse(0x202, new Point(shaft.X, shaft.Y + 30 * scale));
            Check(ScarfFeet == original && Deadline == deadline && !Read<ClickTracker>("clicks").Pending,
                "The timer and grip survive a shaft release away from the window");
            DragBy(20 * scale, 0);
            Check(Read<object>("windowSupport") == grip && Deadline == deadline && Extension == 20 * scale &&
                ScarfFeet.X == original.X + 20 * scale, "Sliding a long timer preserves the original grip and time");
            RightDragOffScarf(host);
            using (var second = FallTarget())
            {
                second.Top = work.Top + work.Height * 3 / 5;
                Point other = ScarfAnchor(second);
                DragFeetTo(new Point(other.X, other.Y + 2));
                Until(() => OnWindow && Read<Point>("scarfAnchor").Y == other.Y + 38 * scale &&
                    Deadline == deadline, "A direct left drag transfers the timer to another window");
                Point back = ScarfAnchor(host);
                DragFeetTo(new Point(back.X, back.Y + 2));
                Until(() => OnWindow && Read<Point>("scarfAnchor").Y == back.Y + 38 * scale &&
                    Deadline == deadline && Extension == 20 * scale, "Dragging back restores the same active countdown");
            }
            CheckScarfInk(previewColor, "Releasing a partially extended scarf preserves the preview color");
            CheckWovenTime("The embroidered time has four gray cells and dark digits without borders");
            ScarfSettings(30, "ratio");
            Pump(80);
            Check(Counting && Deadline == deadline && Extension == 20 * scale, "A new global unit cannot retime an active countdown");
            CheckScarfInk(0x50e3c0, "Changing the gradient immediately uses mint at 100 percent");
            cursor = BeginPull(0, -4 * scale);
            ScarfMouse(0x202, cursor);
            Check(Math.Abs(TimeLeft - 480) < .01, "An upward adjustment uses the original unit");
            BeginPull(0, 6 * scale);
            pet.Capture = false;
            Check(!Pulling && Math.Abs(TimeLeft - 480) < .01, "Abandoned adjustment keeps the previous deadline");
            cursor = BeginPull(0, -20 * scale);
            ScarfMouse(0x202, cursor);
            Check(!Counting && !Finished && Read<object>("windowLongAt") == null, "Pulling back to zero cancels quietly");
            ClickRow(ScarfRow("scarfMinutes5"));
            Check(Counting && Math.Abs(TimeLeft - 300) < .01 && Extension == 20 * scale, "The next timer uses the new global step");
            ClickRow(ScarfRow("scarfPlain"));
            Check(Counting && Extension == 0 && OnWindow, "Plain mode hides the extension while preserving a running reminder");
            ClickRow(ScarfRow("scarfTimer"));
            Check(Extension == 20 * scale && Counting, "Returning to the timer mode restores the remaining length");
            deadline = Deadline;
            Command("调整大小", "&1");
            scale = Profile(pet).scale;
            Check(scale == 1 && Extension == 20 && Deadline == deadline, "Shrinking to 1x rescales only the physical length");
            CheckDecoration(false);
            FleetAction(pet, "StartScarfTimer", 90061);
            Check(Preference<string>(pet, "ScarfTimerStatus") == "25:01:01", "Long scarf clocks show total hours past midnight");
            CheckDecoration(false);
            FleetAction(pet, "StartScarfTimer", 300);
            Command("调整大小", "&4");
            scale = Profile(pet).scale;
            Check(scale == 4 && Extension == 80 && Deadline == deadline, "Returning to 4x restores the previous length");

            FleetAction(pet, "StartScarfTimer", 3661);
            Check(Preference<string>(pet, "ScarfTimerStatus") == "1:01:01" && ScarfFeet.Y <= work.Bottom,
                "An hour-long reminder keeps its duration even when the scarf has no more room");
            CheckDecoration(false);
            using (var image = ScarfImage())
                image.Save(Path.ChangeExtension(scarfReport, ".hours.png"), System.Drawing.Imaging.ImageFormat.Png);
            int compressed = Extension;
            cursor = BeginPull(0, -2 * scale);
            ScarfMouse(0x202, cursor);
            Check(Extension == compressed - 2 * scale && Math.Abs(TimeLeft - 3631) < .01,
                "Shortening a compressed timer moves the body one step and subtracts just one unit");
            FleetAction(pet, "StartScarfTimer", 300);
            deadline = Deadline;
            DragBy(-work.Width / 3, 14 * scale);
            Check(!OnWindow && Extension == 0 && Deadline == deadline, "Detaching clears the stretch but keeps the reminder");
            Until(() => Read<string>("noticeLabel") == "05:00", "The detached clock shows the same five minutes");
            var tag = Read<Form>("scarfNotice");
            Check(tag.Visible && (GetWindowLong(tag.Handle, -20) & 0x20) != 0 && work.Contains(tag.Bounds) &&
                tag.Bottom <= ScarfFeet.Y - 45 * scale, "The standing timer floats above the pet and passes clicks through");
            int previousX = tag.Left;
            DragBy(36, 0);
            Until(() => tag.Left == previousX + 36 && !tag.IsDisposed && Deadline == deadline,
                "Moving a detached pet moves its existing ribbon without retiming");
            Point edge = ScarfAnchor(host);
            DragFeetTo(new Point(edge.X, edge.Y + 2));
            Until(() => OnWindow && Extension == 80 && Deadline == deadline && tag.IsDisposed,
                "Reattaching retires the floating ribbon and restores the reminder at its original length");
        }
        finally { clock.Start(); }
        double target = Deadline;
        host.Hide();
        Until(() => !pet.Visible && OnWindow, "A hidden host also hides its timer");
        OpenSoloTrayMenu();
        Check(ScarfRow("cancelScarfTimer").Enabled && Preference<string>(pet, "ScarfTimerStatus").Length > 0,
            "A hidden timer remains accessible from the tray");
        menu.Close();
        host.Show();
        Until(() => pet.Visible && OnWindow && Extension > 0, "The restored host resumes the countdown");
        Check(Deadline == target, "Suspending the attachment preserves the original deadline");
        ClickRow(ScarfRow("cancelScarfTimer"));
        FleetAction(pet, "StartScarfTimer", 2);
        Pump(100);
        CheckDecoration(false);
        Until(() => Finished && Read<object>("windowLongAt") != null, "Expiry starts Your Long even with scene audio disabled");
        Check(!Read<bool>("playingSound") && !Counting, "The completion effect honors mute");
        Until(() => Pose.StartsWith("windowLong:"), "The completion effect includes horizontal extension");
        Until(() => Read<object>("windowLongAt") == null && Extension == 0, "The completion animation returns to the unextended scarf");
        Pump(180);
        Check(Read<object>("windowLongAt") == null && !Counting, "A completed timer fires only once");
        FleetAction(pet, "StartScarfTimer", 2);
        DragBy(-work.Width / 3, 14 * scale);
        Until(() => !OnWindow && Read<string>("noticeLabel") == "00:02", "Detached countdown is visible before expiry");
        var countdown = Read<Form>("scarfNotice");
        Until(() => Read<string>("noticeLabel") == "00:01" && countdown == Read<Form>("scarfNotice"),
            "The same floating window updates once per second");
        Until(() => Finished && Read<string>("noticeLabel") == "00:00" && countdown == Read<Form>("scarfNotice"),
            "Off-window expiry changes the countdown into a short completion notice");
        DropOnWindow(host);
        Until(() => Read<object>("scarfNotice") == null && !Counting && Finished && Read<object>("windowLongAt") == null,
            "Reattaching dismisses the notification without replaying the animation");
        ClickRow(ScarfRow("cancelScarfTimer"));
        Check(!Finished && Preference<string>(pet, "ScarfTimerStatus") == "", "The finished status can be cleared");
    }

    static void CheckSharedScarves(Form host)
    {
        var primary = pet;
        DropOnWindow(host);
        SetNewPetWindowDefaults(true, true);
        CompanionCommand("inviteCompanion");
        var guest = Member(1);
        SelectPet(guest);
        Command("调整大小", "&2");
        scale = Profile(guest).scale;
        Rectangle frame = VisibleFrame(host);
        Point edge = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
        DragFeetTo(edge);
        Until(() => HangingAt(edge) && HostPinned(host) && Outlined, "The guest pins the shared window");
        Pump(80);
        CheckDecoration(true);
        Check(Profile(primary).scarfColor == "rainbow" && Profile(guest).scarfColor == "auto",
            "The guest starts without inheriting the primary pet's rainbow setting");
        CheckScarfPalette("auto");
        CheckScarfInk(0xff3eb7, "The guest keeps its plain pink scarf on a shared host");
        ChooseScarfColor("#A4F85F");
        CheckScarfInk(0xa4f85f, "A guest can independently change its scarf color on a shared host");
        SelectPet(primary);
        CheckRainbowMotion("The primary pet sharing the guest's window");
        SelectPet(guest);
        ChooseScarfColor("auto");
        ClickRow(ScarfRow("scarfTimer"));
        UseGlobalSettings(delegate(Form dialog) {
            Check(dialog.Controls.Find("defaultWindowSnapEnabled", true).Single().Visible &&
                dialog.Controls.Find("scarfSecondsPerStep", true).Single().Visible,
                "A guest can open the shared hanging and timer settings directly");
        }, "hangingScarf", "globalScarfSettings");
        SelectPet(primary);
        Check(OnWindow && !Outlined && !ScarfDecoration(true).HasValue,
            "The primary hanging on the guest's pinned window has no bright pixels outside its body");
        ClickRow(WindowPinOption());
        Until(() => Outlined && Preference<bool>(guest, "ScarfOutlined"), "Both pets can highlight the same window");
        Pump(80);
        CheckDecoration(true);

        var clock = Read<Stopwatch>("clock");
        var tray = TrayOf(primary).ContextMenuStrip;
        clock.Stop();
        try
        {
            FleetAction(primary, "StartScarfTimer", 300);
            double end = Deadline;
            FleetAction(guest, "StartScarfTimer", 90);
            Check(Extension == 20 * scale && Preference<int>(guest, "ScarfExtension") == 6 * Profile(guest).scale &&
                Deadline == end, "Two scarves on one window display separate timers using the same global unit");
            tray.Show(primary, new Point(5, 5));
            var timers = (ToolStripMenuItem)tray.Items["scarfTimers"];
            timers.ShowDropDown();
            var rows = timers.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
            Check(timers.Visible && rows.Length == 2 &&
                rows.Any(row => row.Tag == primary && row.Enabled && row.ShortcutKeyDisplayString == "05:00") &&
                rows.Any(row => row.Tag == guest && row.Enabled && row.ShortcutKeyDisplayString == "01:30"),
                "The tray lists both reminders with the correct owner and remaining time");
            rows.Single(row => row.Tag == guest).PerformClick();
            Check(!Preference<bool>(guest, "ScarfTimerRunning") && Preference<int>(guest, "ScarfExtension") == 0 &&
                Counting && Deadline == end && Extension == 20 * scale && Outlined && Preference<bool>(guest, "ScarfOutlined"),
                "Cancelling the guest's timer from the tray preserves both highlights and the primary countdown");
        }
        finally { tray.Close(); clock.Start(); }
        FleetAction(primary, "CancelScarfTimer");
        CheckSimultaneousArrival(primary, guest);
    }

    static void CheckSimultaneousArrival(PetWindow primary, PetWindow guest)
    {
        // Silence only the in-memory sample in this test process. Exercise the
        // real WinMM path without changing the system mixer or any WAV file.
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var sounds = typeof(AssetBank).GetField("Sounds", flags).GetValue(Read<AssetBank>("assets"));
        var waves = (Dictionary<string, byte[]>)sounds.GetType().GetField("waves", flags).GetValue(sounds);
        var scaleSample = sounds.GetType().GetMethod("ScalePcm16", BindingFlags.Static | BindingFlags.NonPublic);
        Check((bool)scaleSample.Invoke(null, new object[] { waves["snd_your_long"], 0 }),
            "The Your Long sample is available to the shared volume engine");
        var config = Read<PetConfig>("config");
        config.sceneSoundsEnabled = true;
        try
        {
            FleetAction(primary, "StartScarfTimer", 1);
            FleetAction(guest, "StartScarfTimer", 1);
            Until(() => Finished && Preference<bool>(guest, "ScarfTimerFinished") &&
                Preference<bool>(primary, "PlayingWindowLong") && Preference<bool>(guest, "PlayingWindowLong"),
                "Simultaneous expiries start both horizontal animations");
            Check(Field<bool>(primary, "playingSound") != Field<bool>(guest, "playingSound") &&
                Double.IsNegativeInfinity(Field<double>(primary, "lastLongCue")) !=
                Double.IsNegativeInfinity(Field<double>(guest, "lastLongCue")),
                "Only one shared Your Long voice is requested and started for simultaneous expiries");
        }
        finally { config.sceneSoundsEnabled = false; }
    }

    internal static void TestScarf(string report)
    {
        scarfReport = report;
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        string path = Path.Combine(root, "pet.config.json");
        var settings = Json.Read<Dictionary<string,object>>(path);
        settings.Remove("scarfSecondsPerStep");
        settings.Remove("scarfGradient");
        settings["sceneSoundsEnabled"] = false;
        settings["sceneVolumePercent"] = 37;
        settings["opacityPercent"] = 100;
        settings["gameFramesPerSecond"] = 30;
        Json.WriteAtomic(path, settings);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new {
            form = "white", scale = 4, positioned = true, x = work.Left + 20, y = work.Top + 60,
            movementMode = "still", windEnabled = false, automaticIdle = false, windowSnapEnabled = true, windowPinEnabled = false
        });
        using (Form host = FallTarget())
        {
            OpenTestCompanions();
            typeof(PetWindow).GetField("scarfShiftDown", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(pet, new Func<bool>(() => scarfShift));
            Check(State.scarfMode == "plain" && State.scarfColor == "auto" &&
                Read<PetConfig>("config").scarfSecondsPerStep == 60 && Read<PetConfig>("config").scarfGradient == "length",
                "Old settings and profiles receive compatible scarf defaults");
            CheckLegacyScarfColors();
            CheckRainbowBody();
            DropOnWindow(host);
            CheckScarfPinAndSpring(host);
            CheckScarfCountdown(host);
            ChooseScarfColor("rainbow");
            BeginPull(0, 18 * scale);
            int releaseY = ScarfFeet.Y;
            Check(Pulling && Extension > 0, "The scarf is stretched at host destruction");
            host.Close();
            Until(() => !OnWindow && !Pulling && Pose.StartsWith("windowFalling:"), "Closing a host interrupts the held stretch");
            Check(Read<int>("windowFallStartY") == releaseY && !Counting, "The fall begins at the extended body and never starts a pending timer");
            FleetAction(pet, "StartScarfTimer", 300);
            CloseTestCompanions();
            OpenTestCompanions();
            Check(Profile(pet).scarfMode == "timer" && Profile(pet).scarfColor == "rainbow" && !Counting &&
                !Finished && !OnWindow, "Restart restores each preference without stale reminders or live handles");
            using (Form shared = FallTarget())
            {
                CheckSharedScarves(shared);
                CloseTestCompanions();
            }
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
