using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using RalseiPet;

// Target only the candidate's HWND. The OS cursor and the personal profile stay independent.
internal static partial class MovementCheck
{
    // Each key frame is checked against the source sheets when adding a shipped scene.
    static readonly Dictionary<string, string> eventContact = new Dictionary<string, string> {
        { "pourTea", "teaPour:4" }, { "cheese", "cheeseBite:2" }, { "treeStar", "treeLiftStar:4" },
        { "lullaby", "lullabyNotes:1" }, { "pirouette", "twirlTurn:3" }, { "soloPose", "soloPose5:0" },
    };

    sealed class TraceRow
    {
        public string type { get; set; }
        public Dictionary<string, object> data { get; set; }
    }
    static TraceRow[] EventTrace(string name, string type)
    {
        var rows = new List<TraceRow>();
        var json = new JavaScriptSerializer();
        string path = Path.Combine(root, "verification", "runtime-trace.jsonl");
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var input = new StreamReader(stream))
        {
            string line;
            while ((line = input.ReadLine()) != null)
            {
                TraceRow row = json.Deserialize<TraceRow>(line);
                object actionName;
                if (row.type == type && row.data.TryGetValue("action", out actionName) && (string)actionName == name)
                    rows.Add(row);
            }
        }
        return rows.ToArray();
    }
    static void CheckInterrupt(string name, string reason)
    {
        var rows = EventTrace(name, "action-interrupted");
        Check(rows.Length > 0 && (string)rows.Last().data["reason"] == reason, name + " interrupted by " + reason);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Dib
    {
        public int type, width, height, stride;
        public ushort planes, bitsPerPixel;
        public IntPtr pixels;
    }
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    static extern int ReadDib(IntPtr handle, int size, out Dib dib);
    [StructLayout(LayoutKind.Sequential)]
    struct WinRect { public int left, top, right, bottom; }
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr handle, out WinRect rect);
    static Bitmap PresentedBitmap(string key)
    {
        object surface = Read<IDictionary>("surfaces")[key];
        IntPtr handle = (IntPtr)surface.GetType().GetField("bitmap", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(surface);
        Dib dib;
        if (ReadDib(handle, Marshal.SizeOf(typeof(Dib)), out dib) == 0 || dib.pixels == IntPtr.Zero || dib.bitsPerPixel != 32)
            throw new InvalidOperationException("Cannot read the layered window surface for " + key);
        return new Bitmap(dib.width, Math.Abs(dib.height), dib.stride, PixelFormat.Format32bppPArgb, dib.pixels);
    }
    // Pick visible body ink near the middle of this actual frame at the current integer scale.
    static Point EventInk()
    {
        using (var image = PresentedBitmap(Pose))
        {
            Point nearest = Point.Empty;
            int distance = Int32.MaxValue;
            int center = Pose.Contains(":mirror") ? AssetBank.Width - 1 - AssetBank.Center : AssetBank.Center;
            for (int y = 0; y < image.Height; y += scale) for (int x = 0; x < image.Width; x += scale)
            {
                int d = Math.Abs(x - center * scale) + Math.Abs(y - 27 * scale);
                if (d < distance && image.GetPixel(x, y).A != 0) { distance = d; nearest = new Point(x + scale / 2, y + scale / 2); }
            }
            if (distance == Int32.MaxValue) throw new Exception("No visible pixels on " + Pose);
            return nearest;
        }
    }
    static void EventMenu()
    {
        Point p = EventInk();
        Mouse(0x204, 2, p.X, p.Y); Mouse(0x205, 0, p.X, p.Y);
        if (!menu.Visible) throw new Exception("Right-click on visible ink did not open the menu");
    }
    static ToolStripMenuItem EventItem(string name)
    {
        var group = (ToolStripMenuItem)menu.Items["events"];
        if (group == null) throw new Exception("Missing events menu");
        group.ShowDropDown();
        var top = group.DropDownItems.OfType<ToolStripMenuItem>().ToArray();
        var direct = top.SingleOrDefault(i => (string)i.Tag == name);
        if (direct != null) return direct;
        var chapter = top.Single(i => i.DropDownItems.OfType<ToolStripMenuItem>().Any(item => (string)item.Tag == name));
        chapter.ShowDropDown();
        return chapter.DropDownItems.OfType<ToolStripMenuItem>().Single(i => (string)i.Tag == name);
    }
    static void SelectEvent(string name)
    {
        ToolStripMenuItem item = EventItem(name);
        Check(item.Enabled && item.Available, name + " can be selected on visible event menu");
        item.PerformClick(); menu.Close();
        Check(Read<string>("action") == name, name + " starts from menu");
    }
    static void PlayToContact(string name)
    {
        EventMenu(); SelectEvent(name);
        string pose = eventContact[name];
        Until(() => AtContact(name), name + " reached contact frame " + pose, 12000);
    }
    static bool AtContact(string name) { return Pose == eventContact[name] || Pose.StartsWith(eventContact[name] + ":"); }
    static void SeedEventState(string form, bool follower = false, bool automatic = false, bool rightEdge = false, string favorite = null)
    {
        Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        if (rightEdge) start.X = work.Right - AssetBank.BodyWidth * scale;
        pointer = follower ? new Point(start.X + 16 * scale, start.Y + 25 * scale) : work.Location;
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new PetState {
            scale = scale, form = form, positioned = true, x = start.X, y = start.Y,
            windEnabled = false, automaticIdle = automatic, hasHome = true, homeX = start.X, homeY = start.Y,
            fleetSlots = follower ? new List<int> { 0 } : new List<int>(), fleetClickThrough = follower,
            favoriteAnimations = favorite == null ? new List<string>() : new List<string> { favorite } });
    }
    static void OpenThroughEventMenu(string form)
    {
        Until(() => Pose.StartsWith(form + "Rest"), form + " parks with left click-through enabled");
        Point screen = pet.PointToScreen(EventInk());
        IntPtr pointData = Marshal.AllocHGlobal(8);
        try
        {
            Marshal.WriteInt32(pointData, screen.X); Marshal.WriteInt32(pointData, 4, screen.Y);
            var hook = typeof(PetWindow).GetMethod("OnThroughMouse", BindingFlags.NonPublic | BindingFlags.Instance);
            foreach (int msg in new[] { 0x204, 0x205 })
                Check((IntPtr)hook.Invoke(pet, new object[] { 0, (IntPtr)msg, pointData }) == (IntPtr)1, "Right gesture on parked follower targets its visible pixels");
        }
        finally { Marshal.FreeHGlobal(pointData); }
        Until(() => menu.Visible, "Click-through follower opens its own menu");
    }
    static List<string> WatchToRest(string name, string idle, double duration)
    {
        var seen = new HashSet<string>();
        var poses = new List<string>();
        var clock = Stopwatch.StartNew();
        while (Read<string>("action") == name && clock.Elapsed.TotalSeconds <= duration + 1.5)
        {
            // Blend steps are short-lived surfaces. Keep fully rendered source poses for the sheet.
            if (!Pose.Contains(":mix") && seen.Add(Pose)) poses.Add(Pose);
            Pump(8);
        }
        Check(Read<string>("action") == idle, name + " naturally returns to rest");
        return poses;
    }
    static void SaveDisplayedFrames(string path, List<string> poses)
    {
        // Sample the actual 2x premultiplied DIBs supplied to UpdateLayeredWindow.
        int cellWidth, cellHeight;
        using (var first = PresentedBitmap(poses[0]))
        {
            cellWidth = first.Width + 8;
            cellHeight = first.Height + 22;
        }
        int columns = Math.Min(6, poses.Count);
        using (var sheet = new Bitmap(columns * cellWidth, (poses.Count + columns - 1) / columns * cellHeight))
        using (Graphics g = Graphics.FromImage(sheet))
        using (var font = new Font(FontFamily.GenericMonospace, 9, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            g.Clear(Color.FromArgb(53, 54, 65));
            for (int i = 0; i < poses.Count; i++)
            {
                int x = (i % columns) * cellWidth + 4, y = (i / columns) * cellHeight + 2;
                using (var frame = PresentedBitmap(poses[i]))
                {
                    g.DrawImageUnscaled(frame, x, y);
                    g.DrawString(poses[i], font, Brushes.White, x, y + frame.Height);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            sheet.Save(path, ImageFormat.Png);
        }
    }
    static void SetAutoplayInterval()
    {
        string path = Path.Combine(root, "pet.config.json");
        PetConfig settings = PetConfig.Load(root);
        settings.ambient.intervalSecondsMin = settings.ambient.intervalSecondsMax = 1;
        settings.interaction.followFinishIdleAnimation = false;
        Json.WriteAtomic(path, settings);
    }
    static void TestAutomaticEvent(string name, string form, string baselineConfig)
    {
        SetAutoplayInterval();
        SeedEventState(form, favorite: name);
        Open(() => pointer);
        ChangeOutsidePlayback(true);
        Until(() => Read<string>("action") == name, name + " starts via the actual idle scheduler", 2500);
        Check(EventTrace(name, "action-request").Any(row => (bool)row.data["automatic"]), name + " has a verified automatic request");
        Until(() => AtContact(name), name + " reaches the same contact pose when automatic", 10000);
        ChangeOutsidePlayback(false);
        StopCurrentAnimation(); Pump(1300);
        Check(Read<string>("action") == form + "Idle" && EventTrace(name, "action-request").Length == 1,
            name + " remains stopped with favorite autoplay disabled");
        Command("退出"); pet.Dispose();
        File.WriteAllText(Path.Combine(root, "pet.config.json"), baselineConfig);
    }
    static void TestFollowerWake(string name, string form, string baselineConfig)
    {
        SetAutoplayInterval();
        SeedEventState(form, true, true, true, name);
        Open(() => pointer);
        Until(() => Pose.StartsWith(form + "Rest"), "A fleet member parks before automatic " + name);
        Point parked = Feet;
        Until(() => AtContact(name), "Parked follower reaches automatic contact pose for " + name, 15000);
        Check(EventTrace(name, "action-request").Any(row => (bool)row.data["automatic"]), "Parked preview starts via the actual scheduler");
        Point offset = Read<Point>("eventOffset");
        Check(pet.Left - offset.X + AssetBank.Center * scale == parked.X && State.x == parked.X - AssetBank.Center * scale,
            "Right-edge follower holds the same feet and saved logical position during its event");
        pointer.X -= 135 * scale;
        Until(() => Pose.StartsWith(form + "Float") && Feet.X < parked.X, "Moving the cursor away interrupts automatic " + name + " and resumes pursuit", 900);
        Check(EventTrace(name, "action-interrupted").Length == 1 && EventTrace(name, "action-complete").Length == 0,
            "The parked ambient event ends exactly once on wake");
        Check(State.fleetClickThrough && State.isFollowingMouse, "Automatic follower wake preserves follow and click-through preferences");
        pet.Close(); pet.Dispose();
        File.WriteAllText(Path.Combine(root, "pet.config.json"), baselineConfig);
    }
    static void TestRightEdge(string name)
    {
        SeedEventState("white");
        Open(() => pointer);
        int targetX = work.Right - (AssetBank.BodyWidth - AssetBank.Center) * scale;
        DragBy(targetX - Feet.X, 0);
        Until(() => Pose == "whiteIdle:0", "Pet stands at the right work area boundary before " + name);
        Point before = Feet;
        PlayToContact(name);
        WinRect native;
        if (!GetWindowRect(pet.Handle, out native)) throw new Exception("Could not inspect the layered window bounds");
        int expected = before.X - (AssetBank.Width - 1 - AssetBank.Center) * scale;
        bool wideCanvas = PetConfig.Load(root).animations[Pose.Split(':')[0]].sceneCanvas;
        bool anchored = native.left - Read<Point>("eventOffset").X == before.X - AssetBank.Center * scale;
        Check(anchored && (wideCanvas || (Pose.Contains(":mirror") && native.left == expected)),
            name + " fits the scene about its logical foot column (pose " + Pose + ", WinForms " + pet.Left +
            ", native " + native.left + ", expected " + expected + ", work " + work + ")");
        using (Bitmap scene = PresentedBitmap(Pose))
        {
            bool inside = true;
            for (int y = 0; y < scene.Height; y += scale) for (int x = 0; x < scene.Width; x += scale)
                if (scene.GetPixel(x, y).A > 0)
                    inside &= native.left + x >= work.Left && native.left + x + scale <= work.Right;
            Check(inside, name + " has every visible contact pixel inside the right edge");
        }
        Point ink = EventInk();
        Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x200, 1, ink.X - 32, ink.Y);
        Mouse(0x202, 0, ink.X, ink.Y);
        Until(() => Pose == "whiteIdle:0", name + " lands after dragging its mirrored pose");
        Check(Feet == new Point(before.X - 32, before.Y) && State.x == pet.Left && State.y == pet.Top,
            name + " right-edge drag preserves the gesture distance and saves the original coordinate system");
        DragBy(32, 0); Until(() => Pose == "whiteIdle:0", "Release at right edge before second " + name);
        PlayToContact(name);
        SendMessage(pet.Handle, 0x10, IntPtr.Zero, IntPtr.Zero);
        Check(State.x == before.X - AssetBank.Center * scale && State.y == before.Y - AssetBank.Ground * scale,
            name + " saves the logical position when closing the mirrored window");
    }
    static void TestEvents(string report)
    {
        var config = PetConfig.Load(root);
        var baseEvents = config.events.Where(scene => scene.chapter == 0).ToArray();
        string baselineConfig = File.ReadAllText(Path.Combine(root, "pet.config.json"));
        var timelines = new List<object>();
        work = Screen.PrimaryScreen.WorkingArea;
        scale = 2;
        if (baseEvents.Length == 0) throw new Exception("No configured events");
        foreach (string wide in new[] { "pourTea", "treeStar" })
            if (baseEvents.Any(scene => scene.action == wide)) TestRightEdge(wide);
        foreach (var scene in baseEvents)
        {
            string form = scene.form, name = scene.action, idle = form + "Idle:0";
            string other = form == "white" ? "black" : "white";
            SeedEventState(form);
            Open(() => pointer);
            Point origin = Feet;
            EventMenu(); SelectEvent(name);
            double duration = Read<ActionPlayback>("animation").totalSeconds;
            var presented = WatchToRest(name, form + "Idle", duration);
            Check(Pose == idle && Feet == origin && pet.OwnedForms.Length == 0, name + " leaves a clean idle frame at the original feet");
            var frames = EventTrace(name, "frame");
            string[] stages = config.actions[name];
            for (int i = 0; i < stages.Length; i++)
            {
                string clip = stages[i];
                var rows = frames.Where(row => (int)row.data["stage"] == i).ToArray();
                var pose = config.animations[clip];
                int loops = rows.Length == 0 ? 0 : 1 + rows.Max(row => (int)row.data["loop"]);
                var expected = Enumerable.Range(0, loops).SelectMany(loop => pose.frames);
                Check(loops >= pose.minLoops && loops <= pose.maxLoops &&
                    rows.Select(row => (int)row.data["frame"]).SequenceEqual(expected),
                    name + " presented the complete source frame sequence in stage " + i + " (" + clip + ")");
            }
            var completion = EventTrace(name, "action-complete").Single();
            double observed = Convert.ToDouble(completion.data["elapsed"]);
            Check(Math.Abs(observed - duration) <= 0.25, name + " completed within 250 ms of its configured end");
            string sheet = "frames-" + (timelines.Count + 1) + ".png";
            SaveDisplayedFrames(Path.Combine(Path.GetDirectoryName(report), sheet), presented);
            timelines.Add(new { action = name, form, contact = eventContact[name], frameSheet = sheet, scheduledSeconds = duration,
                observedSeconds = observed,
                presented = frames.Select(row => new { clip = row.data["clip"], frame = row.data["frame"],
                    seconds = row.data["elapsed"], scheduled = row.data["scheduled"] }).ToArray() });

            PlayToContact(name);
            Point ink = EventInk();
            Mouse(0x201, 1, ink.X, ink.Y);
            Mouse(0x200, 1, ink.X + 36, ink.Y + 12);
            Check(Pose.StartsWith(form + "Held") && !menu.Visible, name + " immediately replaces the contact frame on drag");
            Mouse(0x202, 0, ink.X, ink.Y);
            Until(() => Pose == idle, name + " lands and returns to clean idle");
            Check(Feet == new Point(origin.X + 36, origin.Y + 12) && pet.OwnedForms.Length == 0, name + " drag leaves only the pet at the drop point");
            CheckInterrupt(name, "drag");

            PlayToContact(name);
            var active = Read<ActionPlayback>("animation");
            EventMenu();
            Check(menu.Visible && Read<ActionPlayback>("animation") == active, name + " keeps playing when the context menu opens");
            StopCurrentAnimation();
            menu.Close(); Pump(100);
            Check(Pose == idle && Read<string>("action") == form + "Idle", name + " clears the prop on explicit return to idle");
            CheckInterrupt(name, "manual-rest");

            PlayToContact(name);
            ink = EventInk();
            for (int click = 0; click < 2; click++) { Mouse(0x201, 1, ink.X, ink.Y); Mouse(0x202, 0, ink.X, ink.Y); }
            Check(State.form == other, name + " switches form immediately on double-click");
            CheckInterrupt(name, "form-switch");
            Until(() => Pose == other + "Idle:0", name + " restores the other form's idle after its transition", 6000);
            EventMenu();
            var group = (ToolStripMenuItem)menu.Items["events"];
            group.ShowDropDown();
            Check(EventItem(name).Enabled && EventItem(name).ToolTipText.Contains("临时"),
                name + " offers a temporary form change");
            menu.Close();
            Command("切换形态", form == "white" ? "白羊" : "黑羊");
            Until(() => Pose == idle, name + " can be previewed again after switching back", 6000);

            PlayToContact(name);
            SendMessage(pet.Handle, 0x10, IntPtr.Zero, IntPtr.Zero);
            Check(pet.IsDisposed && !pet.IsHandleCreated && Application.OpenForms.Count == 0, name + " closes every window during the contact frame");
            CheckInterrupt(name, "exit");
            Open(() => pointer);
            Check(Pose == idle && State.form == form && State.hasHome && State.scale == scale, name + " reopens at clean idle with its saved preferences");
            Command("退出"); pet.Dispose();
            TestAutomaticEvent(name, form, baselineConfig);
        }

        PetConfig movement = PetConfig.Load(root);
        movement.movement.nearbyPauseMin = movement.movement.nearbyPauseMax = 1;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), movement);
        var first = baseEvents[0];
        SeedEventState(first.form);
        Open(() => pointer);
        Move("附近散步"); EventMenu(); SelectEvent(first.action);
        Until(() => AtContact(first.action), "Nearby walking gives way to the event contact frame", 12000);
        Until(() => Pose.StartsWith(first.form + "Walk"), "Nearby walking resumes after the complete event", 15000);
        Check(State.movementMode == "nearby" && State.hasHome, "Event preserves the walking mode and saved home");
        Command("退出"); pet.Dispose();
        File.WriteAllText(Path.Combine(root, "pet.config.json"), baselineConfig);
        foreach (var scene in baseEvents.GroupBy(item => item.form).Select(group => group.First()))
        {
            SeedEventState(scene.form, true);
            // A known HWND underneath makes the OS z-order check deterministic.
            using (Form below = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(pointer.X - 60, pointer.Y - 60, 170, 170), ShowInTaskbar = false, TopMost = true })
            {
                below.Show();
                Open(() => pointer);
                OpenThroughEventMenu(scene.form);
                SelectEvent(scene.action);
                Until(() => AtContact(scene.action), "Parked follower previews " + scene.action, 12000);
                pointer.X += 135 * scale;
                Until(() => Read<string>("action") != scene.action, "FleetMember's manual preview finishes while pointer stays far away", 10000);
                Check(EventTrace(scene.action, "action-complete").Length == 1, "Moving the pointer preserves the manually requested event");
                Until(() => Pose.StartsWith(scene.form + "Rest"), "Continuous follow parks again after " + scene.action, 15000);
                Check(State.isFollowingMouse && State.fleetClickThrough, "Continuous follow and click-through choices survive " + scene.action);
                OpenThroughEventMenu(scene.form);
                Find(menu.Items, "退出").PerformClick(); pet.Dispose();
            }
        }
        var ambientScene = baseEvents.FirstOrDefault();
        if (ambientScene != null) TestFollowerWake(ambientScene.action, ambientScene.form, baselineConfig);
        Json.WriteAtomic(report, new { passed = true, checks, events = timelines, scale,
            input = "Real layered HWND and context menus, targeted button messages and an isolated saved profile" });
    }
}
