using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    static readonly string[] chapterNames = { "", "第一章", "第二章", "第三章", "第四章", "第五章" };
    static readonly Dictionary<string,string> chapterContact = new Dictionary<string,string> {
        { "e1PracticeHug", "e1PracticeHugHug:" }, { "e2Prize", "e2PrizeHop" },
        { "e2Pitch", "e2PitchFlight" }, { "e2Stool", "e2StoolLeap" },
        { "e4GroupHug", "e4GroupHugNuzzle:" }, { "e4FirstCake", "e4FirstCakeBite:" },
        { "e4WaterfallTea", "e4WaterfallTeaReach:" }, { "e5LeaveCake", "e5LeaveCakeLook:" },
        { "e5FlowerbedWake", "e5FlowerbedWakeHop" },
        { "e1HealingPrayer", "e1HealingPrayerCast:3" }, { "e2ButlerGreeting", "butlerPose:" },
        { "e2Victory", "e2VictoryPose:4" }, { "e2HealingPrayer", "e2HealingPrayerCast:4" },
        { "e2Lullaby", "e2LullabySing:1" },
        { "e4InkMustache", "e4InkMustacheInk:6" },
        { "e4Nuzzle", "e4NuzzleSolo:5" }, { "e5NuzzleIt", "e5NuzzleItPlush:2" },
        { "e3FunnyPhoto", "e3FunnyPhotoSnap:" }, { "e5JuiceSmile", "e5JuiceSmileSmile:" },
        { "e5TowelLook", "onsenClean0:" }
    };

    static ToolStripMenuItem ChapterGroup(int chapter)
    {
        var scenes = (ToolStripMenuItem)menu.Items["events"];
        scenes.ShowDropDown();
        var group = Find(scenes.DropDownItems, chapterNames[chapter]);
        group.ShowDropDown();
        return group;
    }
    static void PickScene(PetEvent scene)
    {
        EventMenu();
        var group = ChapterGroup(PetConfig.MenuChapterFor(scene));
        var item = group.DropDownItems.OfType<ToolStripMenuItem>().Single(i => (string)i.Tag == scene.action);
        Check(item.Enabled && item.Available, scene.action + " is available in the correct chapter menu");
        int index = group.DropDownItems.IndexOf(item);
        if (index >= 10 && index < 36)
        {
            char key = (char)('A' + index - 10);
            MethodInfo process = typeof(ToolStripDropDown).GetMethod("ProcessDialogChar", BindingFlags.Instance | BindingFlags.NonPublic);
            bool handled = (bool)process.Invoke(group.DropDown, new object[] { key });
            Check(handled, scene.action + " handles its chapter menu letter " + key);
        }
        else item.PerformClick();
        menu.Close();
        Check(Read<string>("action") == scene.action, scene.action + " starts from its menu item");
    }
    static bool FullPose(string name)
    {
        return Read<string>("action") == name && Pose != null && !Pose.Contains(":mix");
    }
    static void CheckChapterMenu(PetConfig config, string form)
    {
        EventMenu();
        var rootItem = (ToolStripMenuItem)menu.Items["events"];
        Check(rootItem.Text == "场景动画(&I)", "Scene animations keeps the I shortcut");
        rootItem.ShowDropDown();
        var top = rootItem.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is string).ToArray();
        Check(top.Length == 0, "Scene catalog lists animations inside chapters");
        menu.Close();
        StopCurrentAnimation();
        for (int chapter = 1; chapter <= 5; chapter++)
        {
            EventMenu();
            var items = ChapterGroup(chapter).DropDownItems.OfType<ToolStripMenuItem>().ToArray();
            Check(items.Select(i => (string)i.Tag).SequenceEqual(config.MenuAnimations(chapter).Select(s => s.action)) &&
                items.All(i => i.Enabled == config.CanPlay((string)i.Tag, form)),
                chapterNames[chapter] + " lists each scene in order and gates the " + form + " form");
            string keys = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            for (int i = 0; i < Math.Min(items.Length, keys.Length); i++)
                Check(Control.IsMnemonic(keys[i], items[i].Text) && items.Count(item => Control.IsMnemonic(keys[i], item.Text)) == 1,
                    chapterNames[chapter] + "/" + form + " has a unique shortcut " + keys[i]);
            menu.Close(); Pump(25);
        }
    }

    sealed class Capture : IDisposable
    {
        public string key;
        public double seconds;
        public Bitmap image;
        public void Dispose() { if (image != null) image.Dispose(); }
    }
    static byte[] Pixels(Bitmap image)
    {
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            if (data.Stride != image.Width * 4) throw new InvalidDataException("Unexpected DIB stride");
            var pixels = new byte[data.Stride * image.Height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally { image.UnlockBits(data); }
    }
    static void DrawOriginal(Graphics g, string sprite, int frame, int x, int y, bool mirror, int tint = 0xffffff, int opacity = 255)
    {
        string dir = Path.Combine(root, "assets", "sprites", sprite);
        var meta = Json.Read<SpriteMetadata>(Path.Combine(dir, "metadata.json"));
        using (var source = new Bitmap(Path.Combine(dir, frame.ToString("00") + ".png")))
        {
            if (mirror) source.RotateFlip(RotateFlipType.RotateNoneFlipX);
            var bounds = new Rectangle(AssetBank.SceneLeft + x - meta.origin[0], AssetBank.SceneTop + y - meta.origin[1], source.Width, source.Height);
            if (tint == 0xffffff && opacity == 255) g.DrawImageUnscaled(source, bounds.Location);
            else using (var tinted = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
            {
                Color multiplier = Color.FromArgb(opacity, Color.FromArgb(tint));
                for (int iy = 0; iy < source.Height; iy++) for (int ix = 0; ix < source.Width; ix++)
                {
                    Color src = source.GetPixel(ix, iy);
                    if (src.A > 0)
                        tinted.SetPixel(ix, iy, Color.FromArgb((int)Math.Round(src.A * multiplier.A / 255.0),
                            (int)Math.Round(src.R * multiplier.R / 255.0), (int)Math.Round(src.G * multiplier.G / 255.0),
                            (int)Math.Round(src.B * multiplier.B / 255.0)));
                }
                g.DrawImageUnscaled(tinted, bounds.Location);
            }
        }
    }
    // Build a reference from original PNGs and origins using GDI+, independently of AssetBank's pixel compositor.
    static bool MatchesOriginal(PetConfig config, Capture cap)
    {
        string[] key = cap.key.Split(':');
        Clip clip = config.animations[key[0]];
        int frameKey = Int32.Parse(key[1]);
        Prop[] props = clip.props ?? new Prop[0];
        int seq = props.Any(p => p.frames != null) ? frameKey : Array.IndexOf(clip.frames, frameKey);
        using (var reference = new Bitmap(AssetBank.SceneWidth, AssetBank.SceneHeight, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(reference))
            {
                foreach (bool behind in new[] { true, false })
                {
                    if (!behind) DrawOriginal(g, clip.sprite, clip.frames[seq], 6 + clip.offsetX, 2 + clip.offsetY, clip.mirrorX);
                    foreach (var p in props.Where(p => p.behind == behind))
                        DrawOriginal(g, p.sprite, p.frames == null ? p.frame : p.frames[seq], p.x, p.y, p.mirrorX, p.tint, p.opacity);
                }
            }
            if (cap.key.Contains(":mirror")) reference.RotateFlip(RotateFlipType.RotateNoneFlipX);
            if (cap.image.Width != reference.Width * scale || cap.image.Height != reference.Height * scale) return false;
            byte[] expected = Pixels(reference), actual = Pixels(cap.image);
            for (int y = 0; y < cap.image.Height; y++) for (int x = 0; x < cap.image.Width; x++)
            {
                int source = ((y / scale) * reference.Width + x / scale) * 4;
                int dest = (y * cap.image.Width + x) * 4;
                // GDI+ and the release compositor can round a premultiplied channel differently at translucent edges.
                for (int c = 0; c < 4; c++)
                    if (Math.Abs(expected[source + c] - actual[dest + c]) > 2) return false;
            }
        }
        return true;
    }

    static void DrawChapterRow(Graphics g, int row, PetEvent scene, List<Capture> frames, double seconds)
    {
        int w = AssetBank.SceneWidth * scale, h = AssetBank.SceneHeight * scale;
        int top = row * (h + 40);
        using (var font = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel))
            g.DrawString(scene.label + "   " + seconds.ToString("0.00") + " s", font, Brushes.White, 6, top + 2);
        int middle = frames.Count / 2;
        string contact;
        if (chapterContact.TryGetValue(scene.action, out contact))
        {
            int target = frames.FindIndex(c => c.key.StartsWith(contact, StringComparison.Ordinal));
            if (target > 0 && target < frames.Count - 1) middle = target;
        }
        int[] indices = { 0, middle, frames.Count - 1 };
        using (var font = new Font(FontFamily.GenericMonospace, 10, FontStyle.Regular, GraphicsUnit.Pixel))
            for (int i = 0; i < Math.Min(3, frames.Count); i++)
            {
                int index = frames.Count < 3 ? i : indices[i];
                var cap = frames[index];
                g.DrawImageUnscaled(cap.image, i*w, top + 19);
                g.DrawString(cap.key, font, Brushes.Gainsboro, i*w+6, top+19+h);
            }
    }
    static object PlayChapterScene(PetConfig config, PetEvent scene, Graphics sheet, int row)
    {
        string name = scene.action;
        Point start = Feet;
        int priorCues = EventTrace(name, "scene-sound").Length;
        PickScene(scene);
        ActionPlayback playback = Read<ActionPlayback>("animation");
        var clock = Stopwatch.StartNew();
        var seen = new HashSet<string>();
        var captures = new List<Capture>();
        try
        {
            while (Read<string>("action") == name && clock.Elapsed.TotalSeconds < playback.totalSeconds + 2)
            {
                string pose = Pose;
                if (!pose.Contains(":mix") && seen.Add(pose))
                {
                    using (var actual = PresentedBitmap(pose))
                        captures.Add(new Capture { key = pose, seconds = clock.Elapsed.TotalSeconds,
                            image = actual.Clone(new Rectangle(Point.Empty, actual.Size), PixelFormat.Format32bppPArgb) });
                }
                Pump(3);
            }
            Check(captures.Count > 0 && Pose == scene.form + "Idle:0" && pet.OwnedForms.Length == 0 &&
                Feet == start && pet.Size == new Size(AssetBank.Width*scale, AssetBank.Height*scale),
                name + " presents full scene ink and restores the original idle window, size and feet");
            var completion = EventTrace(name, "action-complete").Last();
            double observed = Convert.ToDouble(completion.data["elapsed"]);
            Check(Math.Abs(observed - playback.totalSeconds) < .3, name + " ends on its scheduled clock");
            string[] cues = config.actions[name].Select(stage => config.animations[stage].sound).Where(sound => sound != null).ToArray();
            var played = EventTrace(name, "scene-sound").Skip(priorCues).ToArray();
            Check(played.Select(entry => (string)entry.data["cue"]).SequenceEqual(config.sceneSoundsEnabled ? cues : new string[0]) &&
                played.All(entry => (bool)entry.data["playingSound"]) && !Read<bool>("playingSound"),
                name + " plays exactly the configured cues and releases sound on completion");
            var traceFrames = EventTrace(name, "frame");
            Check(traceFrames.Length > 0 && traceFrames.All(r => {
                var expected = playback.Sample(playback.startedAt + Convert.ToDouble(r.data["scheduled"]) + .000001);
                return expected.clip == (string)r.data["clip"] && expected.sourceFrame == (int)r.data["frame"] &&
                    expected.sequenceIndex == (int)r.data["sequence"];
            }), name + " shows source frames and stages in their scheduled order");
            foreach (var cap in captures)
                if (!MatchesOriginal(config, cap)) throw new Exception(name + " rendered pixels differ from original layers at " + cap.key);
            Check(true, name + " " + captures.Count + " unique fully visible poses match the original layers at integer scale");
            DrawChapterRow(sheet, row, scene, captures, observed);
            return new { scene.action, scene.form, scene.label, scene.chapter, expectedSeconds = playback.totalSeconds,
                observedSeconds = observed, presented = traceFrames.Length, verifiedOriginalComposites = captures.Count,
                poses = captures.Select(c => c.key).ToArray() };
        }
        finally { foreach (var cap in captures) cap.Dispose(); }
    }
    static void PlayThroughMenu(PetEvent scene)
    {
        PickScene(scene);
        Until(() => FullPose(scene.action), scene.action + " reaches a visible frame before opening the menu");
        var active = Read<ActionPlayback>("animation");
        int finished = EventTrace(scene.action, "action-complete").Length;
        EventMenu();
        Check(menu.Visible && Read<ActionPlayback>("animation") == active, scene.action + " keeps its clock and stage when right-clicked");
        Until(() => Read<ActionPlayback>("animation") != active, scene.action + " reaches its end while the menu is open",
            (int)(active.totalSeconds * 1000) + 1000);
        Check(Pose == scene.form + "Idle:0" && pet.Size == new Size(AssetBank.Width*scale, AssetBank.Height*scale) &&
            pet.OwnedForms.Length == 0 && menu.Visible && EventTrace(scene.action, "action-complete").Length == finished + 1,
            scene.action + " completes naturally, clears the scene and keeps the menu open");
        menu.Close(); Pump(25);
    }
    static void InterruptChapter(PetEvent scene, string reason)
    {
        Point start = pet.Location;
        PickScene(scene);
        string contact;
        chapterContact.TryGetValue(scene.action, out contact);
        var playback = Read<ActionPlayback>("animation");
        var clock = Stopwatch.StartNew();
        Until(() => FullPose(scene.action) && (contact == null ? clock.Elapsed.TotalSeconds >= playback.totalSeconds * .45 :
            Pose.StartsWith(contact, StringComparison.Ordinal)), scene.action + " reaches the interruption pose for " + reason,
            (int)(playback.totalSeconds * 1000) + 1000);
        string interruptedPose = Pose;
        Point ink = EventInk();
        string idle = scene.form + "Idle:0";
        if (reason == "drag")
        {
            Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x200, 1, ink.X + 18, ink.Y + 8); Mouse(0x202, 0, ink.X, ink.Y);
            Until(() => Pose == idle, scene.action + " returns to idle after release");
            CheckInterrupt(scene.action, "drag");
            Check(pet.Location == new Point(start.X+18, start.Y+8) && pet.OwnedForms.Length == 0,
                scene.action + " clears all scene layers and keeps the drop position");
        }
        else if (reason == "form-switch")
        {
            for (int i=0; i<2; i++) { Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x202, 0, ink.X, ink.Y); }
            CheckInterrupt(scene.action, "form-switch");
            string other = scene.form == "black" ? "white" : "black";
            Until(() => Pose == other+"Idle:0", scene.action + " reaches the other form", 6000);
            Check(pet.Location == start && pet.OwnedForms.Length==0, scene.action + " leaves a clean stationary form");
            Command("切换形态",scene.form=="black"?"黑羊":"白羊");
            Until(() => Pose == idle, scene.action + " restores its presentation form", 6000);
        }
        else
        {
            SendMessage(pet.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            CheckInterrupt(scene.action, "exit");
            Check(pet.IsDisposed && !pet.IsHandleCreated && Application.OpenForms.Count==0 && new Point(State.x,State.y)==start,
                scene.action + " closes at the original saved location with no windows");
        }
        checks.Add(scene.action + " cleared " + interruptedPose + " on " + reason);
        Check(!Read<bool>("playingSound"), scene.action + " cancels sound on " + reason);
    }
    static void CheckChapterLarge(PetConfig config, PetEvent scene)
    {
        scale = 8;
        SeedEventState(scene.form); Open(() => pointer);
        Point start = Feet;
        var poses = new HashSet<string>();
        int frameBytes = AssetBank.SceneWidth * AssetBank.SceneHeight * scale * scale * 4;
        int capacity = Math.Max(2, 24 * 1024 * 1024 / frameBytes);
        for (int n=0; n<2; n++)
        {
            PickScene(scene);
            var playback = Read<ActionPlayback>("animation");
            var timer = Stopwatch.StartNew();
            bool compared = false;
            while (Read<string>("action")==scene.action && timer.Elapsed.TotalSeconds<playback.totalSeconds+2)
            {
                if (FullPose(scene.action))
                {
                    poses.Add(Pose);
                    if (!compared)
                    {
                        using (var actual = PresentedBitmap(Pose))
                            Check(MatchesOriginal(config, new Capture {key=Pose, image=actual}), "8x layered HWND duplicates each source pixel in both axes");
                        compared = true;
                    }
                    if (Read<Queue<string>>("sceneSurfaces").Count > capacity) throw new Exception("Expanded DIBs exceeded the 24 MiB cache budget");
                }
                Pump(3);
            }
            Check(compared && Feet==start && Pose==scene.form+"Idle:0", "8x scene completes and restores its logical anchor");
        }
        var cache=Read<Queue<string>>("sceneSurfaces");
        Check(poses.Count>capacity && cache.Count==capacity, "Repeated 8x previews evict prior scene surfaces within the 24 MiB budget");
        pet.Close(); pet.Dispose(); scale=2;
    }
    static void CheckChapterEdge(PetEvent scene)
    {
        SeedEventState(scene.form, false, false, true);
        Open(() => pointer);
        Point origin = Feet;
        PickScene(scene);
        Until(() => FullPose(scene.action), "Right-edge chapter event reaches a visible pose");
        WinRect bounds;
        if (!GetWindowRect(pet.Handle, out bounds)) throw new Exception("Could not inspect chapter HWND bounds");
        using (var actual = PresentedBitmap(Pose))
        {
            bool inkInside = true;
            for (int y=0; y<actual.Height; y+=scale) for(int x=0; x<actual.Width; x+=scale)
                if (actual.GetPixel(x,y).A>0)
                    inkInside &= bounds.left+x>=work.Left && bounds.left+x+scale<=work.Right &&
                        bounds.top+y>=work.Top && bounds.top+y+scale<=work.Bottom;
            Check(inkInside && bounds.right-bounds.left==AssetBank.SceneWidth*scale &&
                bounds.bottom-bounds.top==AssetBank.SceneHeight*scale, "Wide scene at the right edge fits all visible DIB pixels inside the monitor");
        }
        Point ink = EventInk();
        Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x200, 1, ink.X-32, ink.Y); Mouse(0x202, 0, ink.X, ink.Y);
        Until(() => Pose == scene.form + "Idle:0", "Right-edge scene returns to clean idle after dragging");
        Check(Feet == new Point(origin.X-32, origin.Y) && State.x == pet.Left && State.y == pet.Top,
            "Expanded window offsets never enter drag distance or the saved position");
        CheckInterrupt(scene.action, "drag");
        PickScene(scene);
        Until(() => FullPose(scene.action), "Wide scene is visible for double-click");
        ink = EventInk();
        for (int i=0; i<2; i++) { Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x202, 0, ink.X, ink.Y); }
        CheckInterrupt(scene.action, "form-switch");
        string other = scene.form == "black" ? "white" : "black";
        Until(() => Pose == other+"Idle:0", "Wide scene exits cleanly into the other form", 6000);
        Command("切换形态",scene.form=="black"?"黑羊":"白羊");
        Until(() => Pose == scene.form+"Idle:0", "Restored the scene's form", 6000);
        Point stored = pet.Location;
        PickScene(scene);
        Until(() => FullPose(scene.action), "Wide scene is visible for window close");
        SendMessage(pet.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
        CheckInterrupt(scene.action,"exit");
        Check(pet.IsDisposed && Application.OpenForms.Count==0 && new Point(State.x,State.y)==stored,
            "Closing the wide scene saves its logical position and leaves no windows");
    }
    static void TestChapters(string report, string[] selected)
    {
        var config = PetConfig.Load(root);
        var allScenes = config.events.Where(s => s.chapter>0).ToArray();
        var scenes = selected.Length == 0 ? allScenes : allScenes.Where(s => selected.Contains(s.action)).ToArray();
        if (selected.Except(scenes.Select(s => s.action)).Any()) throw new Exception("Unknown chapter action in test filter");
        if (scenes.Length == 0) throw new Exception("No chapter scenes configured");
        var results = new List<object>();
        var sheets = new List<string>();
        string openForm = null;
        var checkedForms = new HashSet<string>();
        work = Screen.PrimaryScreen.WorkingArea; scale = 2;
        foreach (var chapter in scenes.GroupBy(s=>s.chapter).OrderBy(c=>c.Key))
        {
            string file = "chapter-" + chapter.Key + ".png";
            using (var canvas = new Bitmap(AssetBank.SceneWidth*scale*3, (AssetBank.SceneHeight*scale + 40)*chapter.Count()))
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.FromArgb(50,54,60));
                int row = 0;
                foreach (var scene in chapter.OrderBy(s=>s.form))
                {
                    if (openForm!=scene.form)
                    {
                        if (openForm!=null) { pet.Close(); pet.Dispose(); }
                        SeedEventState(scene.form); Open(()=>pointer); openForm=scene.form;
                        if (checkedForms.Add(openForm)) CheckChapterMenu(config, openForm);
                    }
                    results.Add(PlayChapterScene(config,scene,g,row++));
                    PlayThroughMenu(scene);
                    foreach (var reason in new[] { "drag", "form-switch", "exit" })
                        InterruptChapter(scene, reason);
                    openForm=null;
                }
                canvas.Save(Path.Combine(Path.GetDirectoryName(report),file),ImageFormat.Png);
                sheets.Add(file);
            }
        }
        if (openForm!=null) { pet.Close(); pet.Dispose(); }
        var wide = allScenes.FirstOrDefault(s=>s.action=="e1DeepBow") ?? scenes[0];
        CheckChapterEdge(wide);
        CheckChapterLarge(config,wide);
        Json.WriteAtomic(report,new { passed=true, checks, scenes=results, sheets, edgeScene=wide.action, scale, maxScale=8,
            input="Real layered HWNDs, nested chapter menus, targeted mouse messages; separate temporary save and configuration." });
    }
}
