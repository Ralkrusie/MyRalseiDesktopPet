using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using RalseiPet;

// Drive a real layered window from the release assembly with its own profile.
// Messages are sent only to its HWND and never move the user's system cursor.
internal static partial class MovementCheck
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    static readonly List<string> checks = new List<string>();
    static readonly List<Point> arrivals = new List<Point>();
    static readonly string root = AppDomain.CurrentDomain.BaseDirectory;
    static PetWindow pet;
    static ContextMenuStrip menu;
    static int scale;
    static Rectangle work;
    static Point Feet
    {
        get
        {
#if WINDOW_CHECK || SCARF_CHECK || RECOVERY_CHECK || DESKTOP_CHECK
            // While hanging, the surface can include a halo, ribbon or extra scarf rows.
            if (Preference<bool>(pet, "HangingFromWindow")) return Preference<Point>(pet, "Feet");
#endif
            return new Point(pet.Left + AssetBank.Center * scale, pet.Top + AssetBank.Ground * scale);
        }
    }
    static Point HoverCenter(PetWindow target)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var assets = (AssetBank)typeof(PetWindow).GetField("assets", flags).GetValue(target);
        var state = (PetState)typeof(PetWindow).GetField("saved", flags).GetValue(target);
        Rectangle ink = Rectangle.Union(assets.BoundsOf(state.form + "FloatLeft"), assets.BoundsOf(state.form + "FloatRight"));
        return new Point(target.Left + (2 * ink.Left + ink.Width) * state.scale / 2,
            target.Top + (2 * ink.Top + ink.Height) * state.scale / 2);
    }
    static PetState State { get { return PetState.Load(Path.Combine(root, "data", "state.json"), scale); } }

    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message + " (at " + Feet + ")");
        checks.Add(message);
    }
    static void Pump(int milliseconds, Action sample = null)
    {
        Stopwatch time = Stopwatch.StartNew();
        do { Application.DoEvents(); if (sample != null) sample(); Thread.Sleep(8); } while (time.ElapsedMilliseconds < milliseconds);
    }
    static void Until(Func<bool> condition, string message, int timeout = 4000)
    {
        Stopwatch time = Stopwatch.StartNew();
        while (!condition() && time.ElapsedMilliseconds < timeout) Pump(8);
        Check(condition(), message);
    }
    static void Mouse(int msg, int keys, int x, int y)
    {
        SendMessage(pet.Handle, msg, (IntPtr)keys, (IntPtr)((y << 16) | (x & 65535)));
    }
    static ToolStripMenuItem Find(ToolStripItemCollection items, string prefix)
    {
        ToolStripMenuItem match = FindCommand(items, prefix);
        if (match == null) throw new Exception("Missing menu command " + prefix);
        var parents = new Stack<ToolStripMenuItem>();
        for (var parent = match.OwnerItem as ToolStripMenuItem; parent != null; parent = parent.OwnerItem as ToolStripMenuItem)
            parents.Push(parent);
        foreach (var parent in parents) parent.ShowDropDown();
        return match;
    }
    static ToolStripMenuItem FindCommand(ToolStripItemCollection items, string prefix)
    {
        var options = items.OfType<ToolStripMenuItem>();
        var direct = options.FirstOrDefault(i => i.Text.StartsWith(prefix, StringComparison.Ordinal));
        if (direct != null) return direct;
        foreach (var group in options.Where(i => i.HasDropDownItems))
        {
            var match = FindCommand(group.DropDownItems, prefix);
            if (match != null) return match;
        }
        return null;
    }
    static ToolStripMenuItem MenuRow(params string[] names)
    {
        if (!menu.Visible) { Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28); }
        if (!menu.Visible) throw new Exception("The pet menu did not open");
        ToolStripItemCollection items = menu.Items;
        ToolStripMenuItem row = null;
        for (int i = 0; i < names.Length; i++)
        {
            row = items[names[i]] as ToolStripMenuItem;
            if (row == null) throw new Exception("Missing menu row " + names[i]);
            if (i < names.Length - 1) { row.ShowDropDown(); items = row.DropDownItems; }
        }
        return row;
    }
    static void NamedCommand(params string[] names)
    {
        ToolStripMenuItem row = MenuRow(names);
        if (!row.Enabled) throw new Exception("Disabled menu row " + row.Name);
        row.PerformClick();
        if (!menu.IsDisposed) menu.Close();
    }
    static void UseGlobalSettings(Action<Form> change, params string[] route)
    {
        Exception error = null;
        using (var timer = new System.Windows.Forms.Timer { Interval = 40 })
        {
            timer.Tick += delegate {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.GetType().Name == "ConfigEditor");
                if (dialog == null) return;
                timer.Stop();
                try { change(dialog); }
                catch (Exception ex) { error = ex; }
                finally { if (!dialog.IsDisposed && dialog.Visible) dialog.Close(); }
            };
            timer.Start();
            NamedCommand(route.Length == 0 ? new[] { "settings" } : route);
        }
        if (error != null) throw error;
    }
    static void ChangeOutsidePlayback(bool enabled)
    {
        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav收藏播放", true).Single()).PerformClick();
            ((CheckBox)dialog.Controls.Find("playOutsideFleet", true).Single()).Checked = enabled;
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(dialog, null);
        });
    }
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint relation);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string windowClass, string title);
    static void ConfirmDialog(ToolStripMenuItem command, string title, bool accept)
    {
        bool responded = false;
        using (var answer = new System.Windows.Forms.Timer { Interval = 45 })
        {
            answer.Tick += delegate {
                IntPtr popup = FindWindow("#32770", title);
                if (popup == IntPtr.Zero || GetWindow(popup, 4) != pet.Handle) return;
                PostMessage(popup, 0x111, (IntPtr)(accept ? 1 : 2), IntPtr.Zero);
                responded = true;
                answer.Stop();
            };
            answer.Start();
            command.PerformClick();
            if (!menu.IsDisposed) menu.Close();
            Application.DoEvents();
        }
        Check(responded, "The " + title + " command requests confirmation");
    }

    static void Command(string group, string child = null)
    {
        Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28);
        if (!menu.Visible) throw new Exception("Right mouse release did not open the menu");
        ToolStripMenuItem item = Find(menu.Items, group);
        if (child != null) { item.ShowDropDown(); item = Find(item.DropDownItems, child); }
        if (!item.Enabled) throw new Exception("Disabled menu command " + item.Text);
        item.PerformClick();
        if (!menu.IsDisposed) menu.Close();
    }
    static void Move(string child) { Command("活动与落点", child); }
    static void DragBy(int dx, int dy)
    {
#if WINDOW_CHECK || SCARF_CHECK || RECOVERY_CHECK || DESKTOP_CHECK
        if (Preference<bool>(pet, "HangingFromWindow"))
        {
            // Grab the body at any scale, even when a stretched scarf shifts its origin.
            Point grab = new Point(Feet.X, Feet.Y - 13 * scale);
            Point start = pet.PointToClient(grab);
            Mouse(0x201, 1, start.X, start.Y);
            Mouse(0x200, 1, start.X + dx, start.Y + dy);
            Point release = pet.PointToClient(new Point(grab.X + dx, grab.Y + dy));
            Mouse(0x202, 0, release.X, release.Y);
            return;
        }
#endif
        Mouse(0x201, 1, 18, 28);
        Mouse(0x200, 1, 18 + dx, 28 + dy);
        Mouse(0x202, 0, 18, 28);
    }
    static ContextMenuStrip PetMenuFor(PetWindow target)
    {
        return (ContextMenuStrip)typeof(PetWindow).GetMethod("GetPetMenu",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }

    static void Open(Func<Point> pointer = null, bool trace = true)
    {
        pet = pointer == null ? new PetWindow(root, true, false) :
            (PetWindow)Activator.CreateInstance(typeof(PetWindow), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { root, trace, false, pointer }, null);
        menu = PetMenuFor(pet);
        pet.Show(); Pump(80);
    }
    [STAThread]
    internal static int Main(string[] args)
    {
        try
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
#if FAVORITES_CHECK
            if (args.Length > 1 && args[1] == "favorites") { TestFavorites(args[0]); return 0; }
#endif
#if EVENT_CHECK
            if (args.Length > 1 && args[1] == "events") { TestEvents(args[0]); return 0; }
            if (args.Length > 1 && args[1] == "chapters") { TestChapters(args[0], args.Skip(2).ToArray()); return 0; }
#endif
#if SCHEDULE_CHECK
            if (args.Length > 1 && args[1] == "schedule") { TestSchedule(args[0], args.Skip(2).ToArray()); return 0; }
#endif
            if (args.Length > 1 && args[1] == "through") { TestClickThrough(args[0]); return 0; }
            if (args.Length > 1 && args[1] == "ghost") { TestGhost(args[0]); return 0; }
            if (args.Length > 1 && args[1] == "interaction") { TestInteractions(args[0]); return 0; }
            PetConfig config = PetConfig.Load(root);
            config.movement.pixelsPerSecond = 90;
            config.movement.nearbyPauseMin = config.movement.nearbyPauseMax = config.movement.edgePause = 1;
            config.windIntervalSeconds = 60; config.windCalmProbability = 0;
            Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
            Screen screen = Screen.AllScreens.OrderBy(s => s.Primary).First(s => s.WorkingArea.Width >= 650);
            work = screen.WorkingArea;
            scale = 2;
            Point start = new Point(work.Right - 290, work.Top + work.Height / 2);
            Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new PetState {
                x = start.X - AssetBank.Center * scale, y = start.Y - AssetBank.Ground * scale,
                scale = scale, form = "white", positioned = true, automaticIdle = false, windEnabled = false });
            Open(() => work.Location);
            Check(Feet == start && pet.TopMost && pet.FormBorderStyle == FormBorderStyle.None, "Opened the saved position on the selected monitor");
            config.defaultScale = config.defaultScale == 6 ? 5 : 6;
            Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
            UseGlobalSettings(dialog => ((Button)dialog.Controls.Find("reloadConfig", true).Single()).PerformClick());
            Move("把这里");
            Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28);
            var sizes = FindCommand(menu.Items, "调整大小").DropDownItems.OfType<ToolStripMenuItem>();
            Check(sizes.All(item => item.Text.Contains("（默认）") == ((int)item.Tag == config.defaultScale) &&
                item.Checked == ((int)item.Tag == scale)), "Reload updates the default size label and keeps the active scale checked");
            var movement = Find(menu.Items, "活动与落点");
            Check(movement.DropDownItems.OfType<ToolStripMenuItem>().Count() == 5 &&
                movement.DropDownItems["hangingScarf"] == null &&
                movement.DropDownItems["windowSnap"] == null &&
                movement.DropDownItems["windowPin"] == null &&
                !movement.DropDownItems.Cast<ToolStripItem>().Any(i => i.Text.Contains("几步") || i.Text.Contains("悬浮")),
                "Movement keeps just the three activity modes and two landing commands");
            var scarf = MenuRow("hangingScarf");
            Check(scarf.Text.StartsWith("围巾设置") && scarf.Available && scarf.Enabled &&
                menu.Items.IndexOf(scarf) == menu.Items.IndexOf(movement) + 1 && scarf.ShortcutKeyDisplayString == "普通",
                "The solo menu shows the current scarf mode next to movement before opening the submenu");
            scarf.ShowDropDown();
            var visible = scarf.DropDownItems.Cast<ToolStripItem>().Where(row => row.Available)
                .Select(row => row is ToolStripSeparator ? "|" : row.Name);
            Check(visible.SequenceEqual(new[] { "windowSnap", "windowPin", "|", "scarfPlain", "scarfSpring",
                "scarfTimer", "scarfColor", "|", "globalScarfSettings" }) &&
                scarf.DropDownItems["scarfColor"].Text.StartsWith("围巾颜色") &&
                scarf.DropDownItems["rainbowScarf"] == null && scarf.DropDownItems["scarfElasticColor"] == null,
                "The plain scarf menu offers one shared color palette without separate spring or rainbow controls");
            menu.Close();
            Move("附近散步");
            var activeLeg = Read<object>("leg");
            Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28);
            Check(activeLeg != null && Read<object>("leg") == activeLeg && menu.Visible, "Opening the menu preserves the current walking leg");
            Point destination = (Point)activeLeg.GetType().GetField("target").GetValue(activeLeg);
            Until(() => Feet == destination, "The pet reaches its destination while the menu stays open");
            menu.Close();
            Move("回到固定落点");
            Until(() => Feet == start, "The walking pet flies back to its pin");
            Command("切换形态", "黑羊"); Until(() => Pose == "blackIdle:0", "Hat landing completes before roaming");
            Move("附近散步"); Point initial = Feet; bool inside = true;
            Pump(2600, delegate {
                inside &= Math.Abs(Feet.Y - initial.Y) <= config.movement.nearbyRadius * scale && Math.Abs(Feet.X - initial.X) <= config.movement.nearbyRadius * scale && work.Contains(pet.Bounds);
            });
            Check(inside, "Nearby mode kept every sampled window inside its two-dimensional range");
            Mouse(0x201, 1, 18, 28); Point beforeDrag = Feet;
            Mouse(0x200, 1, 58, 48); Mouse(0x202, 0, 18, 28);
            Point dropped = Feet;
            Check(dropped == new Point(beforeDrag.X + 40, beforeDrag.Y + 20) && State.centerX == dropped.X &&
                State.centerY == dropped.Y && State.form == "black", "Dragging interrupts a walk and recenters the next outing");
            Mouse(0x201, 1, 18, 28); Mouse(0x202, 0, 18, 28);
            Check(State.form == "black", "First click after the drag leaves the form alone");
            Mouse(0x201, 1, 18, 28); Mouse(0x202, 0, 18, 28);
            Check(State.form == "white", "Stationary double-click switches form in nearby mode");
            int right = work.Right - (33 - AssetBank.Center) * scale;
            int left = work.Left + AssetBank.Center * scale, top = work.Top + AssetBank.Ground * scale, bottom = work.Bottom;
            Point wall = new Point(right, top + 140);
            DragBy(wall.X - Feet.X, wall.Y - Feet.Y);
            Until(() => Pose == "whiteIdle:0", "Reveal completes at the dragged wall position");
            bool clockwise = false, counter = false, side = false, back = false;
            for (int i = 0; i < 80 && !(clockwise && counter && side && back); i++)
            {
                Move("桌边漫游");
                int y = Feet.Y;
                if (State.edgeClockwise)
                {
                    Until(() => Feet.Y > y && Pose.StartsWith("whiteSlide"), "Clockwise route descends on the right");
                    clockwise = true;
                }
                else
                {
                    Until(() => Feet.Y < y && Pose.StartsWith("whiteClimb"), "Counterclockwise route ascends on the right");
                    counter = true;
                    side |= Pose.StartsWith("whiteClimbSideRight"); back |= Pose.StartsWith("whiteClimb:");
                }
            }
            Check(clockwise && counter && side && back, "Separate outings selected both directions and both climbing sprites");
            bool windyClimb = false;
            SetTestWind(true);
            for (int i = 0; i < 80 && !windyClimb; i++)
            {
                Move("桌边漫游");
                windyClimb = Pose.StartsWith("climbLeftHandWind");
            }
            Check(windyClimb, "A wall climb starts with the left-hand wind sheet");
            Until(() => Pose.StartsWith("climbRightHandWind") && Feet.X == right,
                "The opposite wind grip appears as the pet advances along the wall");
            arrivals.Add(Feet);
            Point drop = new Point(right - 120, top + 200);
            DragBy(drop.X - Feet.X, drop.Y - Feet.Y);
            Check(Feet == drop && State.movementMode == "still", "Dragging off a wall exits roaming at the drop position");
            Pump(1400); Check(Feet == drop, "Former edge timer does not pull the pet back");
            Screen other = Screen.AllScreens.FirstOrDefault(s => s.DeviceName != screen.DeviceName);
            if (other != null)
            {
                Move("桌边漫游");
                Rectangle next = other.WorkingArea;
                Point across = new Point(next.Left + next.Width / 2, next.Bottom - 20);
                DragBy(across.X - Feet.X, across.Y - Feet.Y);
                Check(Feet == across && State.movementMode == "still", "Cross-monitor drag exits roaming at the actual destination");
            }
            Command("调整大小", "&1 "); scale = 1;
            Move("回到固定落点");
            Until(() => Feet == start && State.movementMode == "still", "Recall after a scale change flies to the original physical feet and stops roaming", 15000);
            Move("附近散步"); Pump(120);
            Command("退出"); Check(!pet.Visible, "Exit from the actual context menu closed the window");
            pet.Dispose();
            string tracePath = Path.Combine(root, "verification", "runtime-trace.jsonl");
            string[] trace = File.ReadAllLines(tracePath);
            Check(trace.Count(line => line.Contains("\"type\":\"walk-start\"") && line.Contains("\"mode\":\"nearby\"")) >= 3,
                "Nearby mode scheduled multiple successive walks");
            Open(() => work.Location);
            Check(State.hasHome && State.homeX == start.X && State.homeY == start.Y && State.movementMode == "nearby",
                "Restart recovered the pinned spot and selected mode");
            Point restored = Feet;
            Until(() => Feet != restored, "Restart resumes nearby walking from saved settings");
            Move("回到固定落点"); Until(() => Feet == start, "Recall after restart returns to the same pinned point");
            Command("退出"); pet.Dispose();
            Json.WriteAtomic(args[0], new { passed = true, checks, screen = screen.DeviceName, work, pin = start, edge = arrivals[0] });
            return 0;
        }
        catch (Exception ex)
        {
            if (pet != null && !pet.IsDisposed) pet.Dispose();
            Json.WriteAtomic(args[0], new { passed = false, checks, error = ex.ToString() });
            return 1;
        }
    }
}
