using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    static Point pointer;
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    static void SendFollowHotkey(Keys key)
    {
        SendMessage(pet.Handle, 0x0312, (IntPtr)3, (IntPtr)(((int)key << 16) | 3)); // WM_HOTKEY, Ctrl+Alt
    }

    static void TrayClick(ContextMenuStrip expected = null)
    {
        if (expected == null) expected = menu;
        var primaryCompanion = Application.OpenForms.OfType<PetWindow>().Single(p => TrayOf(p) != null);
        var target = Application.OpenForms.OfType<PetWindow>().Single(p =>
            typeof(PetWindow).GetField("menu", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(p) == expected);
        NotifyIcon tray = TrayOf(primaryCompanion);
        Check(tray.Visible && tray.Icon != null && tray.ContextMenuStrip.Items["chooseFleetHead"] != null, "Tray exposes the desktop-wide fleet menu");
        typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(tray, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
        ContextMenuStrip desktop = tray.ContextMenuStrip;
        Check(desktop.Visible, "Tray left-click opens the desktop menu");
        var members = (ToolStripMenuItem)desktop.Items["companionManagement"];
        members.ShowDropDown();
        var list = (ToolStripMenuItem)members.DropDownItems["companionMenus"];
        Check(members.Text.StartsWith("伙伴管理") && list.Text.StartsWith("伙伴菜单"), "Companion management provides access to every individual companion menu");
        list.ShowDropDown();
        list.DropDownItems.OfType<ToolStripMenuItem>().Single(r => r.Tag == target).PerformClick();
        Until(() => expected.Visible, "The selected pet menu is reachable through the tray");
    }
    static NotifyIcon TrayOf(PetWindow window)
    {
        return (NotifyIcon)typeof(PetWindow).GetField("trayIcon", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
    }
    static void TestTrayFleetControls()
    {
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new PetState { scale = 2, form = "white" });
        var settings = PetConfig.Load(root);
        // Registration is process-external. The running user build or a parallel
        // window suite may legitimately own the default G chord.
        string initialKey = "Ctrl+Alt+F7";
        settings.fleetHotkey = initialKey;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), settings);
        Open(() => pointer);
        var tray = TrayOf(pet).ContextMenuStrip;
        tray.Show(pet, new Point(5, 5));
        var choose = (ToolStripMenuItem)tray.Items["chooseFleetHead"];
        var toggle = (ToolStripMenuItem)tray.Items["trayToggleFleetGathering"];
        Check(choose.Available && choose.HasDropDownItems && !toggle.Available && Read<string>("fleetShortcut") == null,
            "The empty desktop tray offers a fleet head picker and leaves the gather shortcut free");
        choose.ShowDropDown();
        choose.DropDownItems[0].PerformClick(); tray.Close();
        Check(new PetConfig().fleetHotkey == "Ctrl+Alt+G" && State.isFollowingMouse && Read<string>("fleetShortcut") == initialKey,
            "The default fleet chord is Ctrl+Alt+G; choosing the head registers the configured chord");
        SendFollowHotkey(Keys.F7);
        Until(() => State.fleetDispersed, "The global shortcut disperses the active fleet");
        tray.Show(pet, new Point(5, 5));
        Check(!choose.Available && toggle.Available && toggle.Text == "重新集合", "The same tray row now offers gathering");
        toggle.PerformClick(); tray.Close();
        Check(!State.fleetDispersed && State.isFollowingMouse, "Tray gathering resumes the saved fleet");

        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav快捷键", true).Single()).PerformClick();
            var keys = dialog.Controls.Find("fleetHotkey", true).Single().Controls.OfType<ComboBox>().ToArray();
            keys[1].SelectedItem = "F8";
            ((Button)dialog.Controls.Find("nav跟随参数", true).Single()).PerformClick();
            ((ComboBox)dialog.Controls.Find("fleetFollowStyle", true).Single()).SelectedIndex = (int)FollowStyle.Path;
            var through = (CheckBox)dialog.Controls.Find("fleetClickThrough", true).Single();
            through.Checked = true;
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
        });
        Check(State.fleetFollowStyle == FollowStyle.Path && State.fleetClickThrough && Read<string>("fleetShortcut") == "Ctrl+Alt+F8",
            "The global settings form applies fleet style, pass-through and the rebound shortcut");
        Check(RegisterHotKey(pet.Handle, 77, 3, (uint)Keys.F7), "Rebinding releases the previous global key");
        UnregisterHotKey(pet.Handle, 77);
        SendFollowHotkey(Keys.F8);
        Until(() => State.fleetDispersed, "The rebound shortcut disperses");
        SendFollowHotkey(Keys.F8);
        Until(() => State.isFollowingMouse, "The same rebound shortcut gathers");
        pet.Close(); pet.Dispose();
    }
    internal static void TestGhost(string report)
    {
        var config = PetConfig.Load(root);
        work = Screen.PrimaryScreen.WorkingArea; scale = 2;
        Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new { x = start.X, y = start.Y, positioned = true, scale, form = "white" });
        pointer = work.Location;
        using (Form below = new Form { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(start, new Size(200, 180)), ShowInTaskbar = false, TopMost = true })
        {
            bool left = false, right = false;
            below.MouseUp += delegate(object sender, MouseEventArgs e) { left |= e.Button == MouseButtons.Left; right |= e.Button == MouseButtons.Right; };
            below.Show();
            Open(() => pointer);
            Point ink = pet.PointToScreen(new Point(16 * scale, 25 * scale));
            Check(!State.ghostMode && WindowFromPoint(ink) == pet.Handle, "Legacy profile starts with ordinary mouse input");
            Mouse(0x204, 2, 16 * scale, 25 * scale); Mouse(0x205, 0, 16 * scale, 25 * scale);
            Check(menu.Visible && menu.Items[0].Name == "identity" && !menu.Items[0].Enabled && menu.Items[1].Name == "dismissMenu" && menu.Items[1].Text == "什么也不做" && menu.Items[1].Enabled, "Companion identity is first and dismissal is second");
            using (Bitmap preview = new Bitmap(menu.Width, menu.Height))
            {
                menu.DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.Combine(Path.GetDirectoryName(report), "menu.png"));
            }
            menu.Items["dismissMenu"].PerformClick();
            Check(!menu.Visible && !State.ghostMode, "The dismissal command closes the menu");
            TrayClick();
            var scenes = (ToolStripMenuItem)menu.Items["events"];
            scenes.ShowDropDown();
            var chapter = Find(scenes.DropDownItems, "第一章");
            chapter.ShowDropDown();
            PostMessage(chapter.DropDown.Handle, 0x0100, (IntPtr)Keys.Escape, IntPtr.Zero);
            Pump(80);
            Check(!menu.Visible && !chapter.DropDown.Visible, "One Escape closes the full menu from a chapter");
            NamedCommand("appearance", "ghostMode");
            int low = (255 * config.opacityPercent * config.interaction.followHoverOpacityPercent + 5000) / 10000;
            Until(() => Read<byte>("shownAlpha") == low, "Ghost uses the configured follow opacity while idle away from the pointer");
            pointer = ink; Pump(600);
            IntPtr target = WindowFromPoint(ink);
            Check(target == below.Handle && Read<IntPtr>("hookHandle") == IntPtr.Zero && Read<byte>("shownAlpha") == low,
                "Ghost passes both buttons through its visible pixels without a right-button hook");
            Point local = below.PointToClient(ink);
            IntPtr coords = (IntPtr)((local.Y << 16) | local.X);
            SendMessage(target, 0x201, (IntPtr)1, coords); SendMessage(target, 0x202, IntPtr.Zero, coords);
            SendMessage(target, 0x204, (IntPtr)2, coords); SendMessage(target, 0x205, IntPtr.Zero, coords);
            Check(left && right && !menu.Visible, "Underlying window receives both clicks and the pet stays passive");
            string shortcut = Read<string>("menuShortcut");
            if (shortcut != null)
            {
                PostMessage(pet.Handle, 0x0312, (IntPtr)1, (IntPtr)(((int)Keys.R << 16) | (shortcut.Contains("Shift") ? 7 : 3)));
                Until(() => menu.Visible, "Registered " + shortcut + " opens the shared menu");
            }
            else TrayClick();
            Check(MenuRow("appearance", "ghostMode").Checked, "Open menu shows the active ghost mode");
            Find(menu.Items, "白羊 · 推眼镜").PerformClick(); menu.Close(); Pump(70);
            Check(Read<string>("action") == "glasses" && Read<byte>("shownAlpha") == low, "Manual actions stay dim in ghost mode");
            TrayClick();
            Find(Find(menu.Items, "切换形态").DropDownItems, "黑羊").PerformClick(); menu.Close();
            Until(() => Read<Form>("flyingHat") != null, "Flying hat appears during a ghost form change");
            var hat = Read<Form>("flyingHat");
            // The non-activating overlay base now draws both hats and timer notifications.
            var alpha = hat.GetType().BaseType.GetField("shownAlpha", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(alpha != null && (byte)alpha.GetValue(hat) == low,
                "The independent flying hat shares the ghost opacity");
            Until(() => Pose == "blackIdle:0", "Black form finishes transforming in ghost mode");
            TrayClick(); Find(Find(menu.Items, "切换形态").DropDownItems, "白羊").PerformClick(); menu.Close();
            Until(() => Read<string>("action") == "whiteIdle" && Read<byte>("shownAlpha") == low,
                "White form finishes transforming in ghost mode");
            TrayClick();
            MenuRow("joinFleet").PerformClick(); menu.Close();
            TrayClick(); MenuRow("fleetManagement", "followThrough").PerformClick(); menu.Close();
            Check(State.ghostMode && State.fleetGhostMode != true, "Personal ghosting does not enable a newly formed fleet ghost");
            TrayClick(); MenuRow("fleetManagement", "fleetGhost").PerformClick(); menu.Close();
            pointer.X += 160;
            Until(() => Pose.StartsWith("whiteFloat") && Read<byte>("shownAlpha") == low && Read<IntPtr>("hookHandle") == IntPtr.Zero,
                "Ghost stays dim and fully transparent to input during continuous follow");
            TrayClick(); MenuRow("fleetManagement", "fleetGhost").PerformClick(); menu.Close();
            Check(State.fleetGhostMode == false && State.isFollowingMouse && State.fleetClickThrough && Read<IntPtr>("hookHandle") != IntPtr.Zero,
                "Leaving ghost mode restores ordinary follow-through and its right-click hook");
            TrayClick(); MenuRow("toggleFleetGatheringFirst").PerformClick(); menu.Close();
            Check(State.ghostMode && State.fleetDispersed, "Dispersing returns to the saved personal ghost preference");
            pet.Close(); pet.Dispose();

            // Reserve the chord before restarting to exercise recovery when another app owns it.
            bool reserved = RegisterHotKey(below.Handle, 7, 3, (uint)Keys.R);
            bool reservedFallback = RegisterHotKey(below.Handle, 8, 7, (uint)Keys.R);
            try
            {
                Open(() => pointer);
                Check(State.ghostMode && Read<string>("menuShortcut") == null && Read<byte>("shownAlpha") == low,
                    "Restart restores ghost mode even when the global shortcut is occupied");
                TrayClick(); MenuRow("appearance", "ghostMode").PerformClick(); menu.Close();
                Until(() => !Read<bool>("clickThrough") && Read<byte>("shownAlpha") == (255 * config.opacityPercent + 50) / 100,
                    "Tray restores full opacity and mouse input with the shortcut unavailable");
                NamedCommand("toggleFleetGatheringFirst");
                object session = Read<object>("follow");
                TrayClick(); menu.Items["dismissMenu"].PerformClick();
                Check(session != null && Read<object>("follow") == session, "Dismissing the menu preserves the active follow session");
                pet.Close(); pet.Dispose();
            }
            finally
            {
                if (reserved) UnregisterHotKey(below.Handle, 7);
                if (reservedFallback) UnregisterHotKey(below.Handle, 8);
            }
        }
        TestTrayFleetControls();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
    internal static void TestClickThrough(string report)
    {
        PetConfig config = PetConfig.Load(root);
        config.opacityPercent = 80;
        config.interaction.followHoverOpacityPercent = 30;
        config.interaction.followHoverFadeSeconds = .18;
        config.interaction.followHoverHoldSeconds = .4;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
        work = Screen.PrimaryScreen.WorkingArea; scale = 2;
        Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new PetState {
            positioned = true, x = start.X, y = start.Y, scale = scale, form = "white",
            automaticIdle = false, windEnabled = false, fleetSlots = new System.Collections.Generic.List<int> { 0 }, fleetFollowStyle = FollowStyle.Direct });
        using (Form below = new Form { StartPosition = FormStartPosition.Manual, FormBorderStyle = FormBorderStyle.None,
            Bounds = new Rectangle(start, new Size(200, 180)), ShowInTaskbar = false, TopMost = true })
        {
            Button button = new Button { Dock = DockStyle.Fill };
            below.Controls.Add(button); below.Show();
            int received = 0; button.Click += delegate { received++; };
            pointer = new Point(start.X + 16 * scale, start.Y + 25 * scale);
            Open(() => pointer);
            Until(() => Pose.StartsWith("whiteRest"), "Continuous follow parks over the test button");
            Check(WindowFromPoint(pointer) == pet.Handle, "Opaque sprite initially receives input");
            NamedCommand("fleetManagement", "followThrough");
            Check(State.isFollowingMouse, "Changing pass-through keeps the follow session enabled");
            Until(() => Read<byte>("shownAlpha") == 61, "Sprite fades under the pointer");
            IntPtr target = WindowFromPoint(pointer);
            Check(target == button.Handle, "Windows hit testing selects the underlying button");
            Point p = button.PointToClient(pointer);
            IntPtr coords = (IntPtr)((p.Y << 16) | p.X);
            SendMessage(target, 0x201, (IntPtr)1, coords); SendMessage(target, 0x202, IntPtr.Zero, coords);
            Check(received == 1 && State.isFollowingMouse && State.fleetClickThrough, "Underlying button receives the click");
            Point ink = pointer;
            PointAt(0, 25, 200);
            Check(Read<byte>("shownAlpha") == 61, "Leaving holds the hover opacity");
            pointer = ink; Pump(100);
            PointAt(0, 25, 230);
            Check(Read<byte>("shownAlpha") == 61, "Re-entry restarts the hold on the next departure");
            Until(() => Read<byte>("shownAlpha") > 61 && Read<byte>("shownAlpha") < 204, "Recovery fades after the hold");
            Until(() => Read<byte>("shownAlpha") == 204, "Transparent margins restore full opacity");
            pointer = ink;
            pet.BringToFront();
            Until(() => Read<byte>("shownAlpha") == 61, "Restored pointer is over a visible sprite pixel");
            IntPtr pointData = Marshal.AllocHGlobal(8);
            try
            {
                Marshal.WriteInt32(pointData, pointer.X); Marshal.WriteInt32(pointData, 4, pointer.Y);
                MethodInfo hook = typeof(PetWindow).GetMethod("OnThroughMouse", BindingFlags.NonPublic | BindingFlags.Instance);
                foreach (int msg in new[] { 0x204, 0x205 })
                    Check((IntPtr)hook.Invoke(pet, new object[] { 0, (IntPtr)msg, pointData }) == (IntPtr)1, "Right gesture belongs to the pet");
            }
            finally { Marshal.FreeHGlobal(pointData); }
            Until(() => menu.Visible, "Right gesture opens the pet menu");
            MenuRow("toggleFleetGatheringFirst").PerformClick(); menu.Close();
            Until(() => Read<byte>("shownAlpha") == 204, "Opacity recovers after disabling continuous follow");
            Check(State.fleetClickThrough && !State.isFollowingMouse && !Read<bool>("clickThrough") &&
                Read<byte>("shownAlpha") == 204, "Ending continuous follow restores normal input and opacity");
            pointer = new Point(Feet.X, Feet.Y - 20 * scale);
            NamedCommand("toggleFleetGatheringFirst");
            Until(() => Read<byte>("shownAlpha") == 61, "A parked follower fades before the cursor departs");
            pointer.X += 140 * scale;
            Pump(220);
            Check(Pose.StartsWith("whiteFloat") && Read<byte>("shownAlpha") == 61,
                "Waking to pursue the cursor preserves the configured opacity hold");
            Until(() => Read<byte>("shownAlpha") > 61 && Read<byte>("shownAlpha") < 204,
                "Opacity fades back after the hold while following");
            Until(() => Read<byte>("shownAlpha") == 204, "Follow restores global opacity away from the sprite");
            pet.Close(); pet.Dispose();
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
    static void StopCurrentAnimation()
    {
        var scenes = MenuRow("events");
        scenes.ShowDropDown();
        scenes.DropDownItems.OfType<ToolStripMenuItem>().Single(row => row.Text.Contains("(&T)") &&
            (row.Text.StartsWith("停止本次动画") || row.Text.StartsWith("回到站姿"))).PerformClick();
        menu.Close();
    }

    static void SetTestWind(bool enabled)
    {
        typeof(PetWindow).GetMethod("SetWindEnabled", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(pet, new object[] { enabled });
    }

    static T Read<T>(string name)
    {
        return (T)typeof(PetWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(pet);
    }
    static string Pose { get { return Read<string>("shownKey"); } }
    static void PointAt(int x, int y, int wait)
    {
        pointer = new Point(pet.Left + x * scale, pet.Top + y * scale); Pump(wait);
    }
    static void ClickBody()
    { Mouse(0x201, 1, 16 * scale, 32 * scale); Mouse(0x202, 0, 16 * scale, 32 * scale); }
    static void StrokeHead()
    { foreach (int x in new[] { 8, 14, 22, 14, 8, 16 }) PointAt(x, 14, 45); }
    static void CheckParkedTurns(string form, string style)
    {
        Point parked = Feet, savedPointer = pointer;
        pointer = new Point(parked.X - 14 * scale, parked.Y - 20 * scale);
        Until(() => Pose.StartsWith(form + "RestLeft") && Feet == parked, style + " turns left without waking");
        pointer.X = parked.X + scale;
        Pump(100);
        Check(Pose.StartsWith(form + "RestLeft") && Feet == parked, style + " holds facing over the sprite");
        pointer.X = parked.X + 14 * scale;
        Until(() => Pose.StartsWith(form + "RestRight") && Feet == parked, style + " turns right without waking");
        pointer = savedPointer;
    }
    internal static void TestInteractions(string report)
    {
        PetConfig config = PetConfig.Load(root);
        config.windIntervalSeconds = 60; config.windCalmProbability = 0;
        config.movement.pixelsPerSecond = 60;
        // Set the stop and restart thresholds used by the scripted short approaches.
        config.interaction.followGap = 14;
        config.interaction.followResumeMargin = 14;
        config.interaction.followHaltDelaySeconds = .2;
        // The orbit assertions below measure the default spring response.
        config.interaction.followSpringHz = 8;
        config.interaction.followSpringDamping = .9;
        config.interaction.followSpringPassSpeed = 650;
        // Use a distinct slot and a short bob cycle to make the path settings observable.
        config.interaction.followPathHorizontalDistance = 26;
        config.interaction.followPathVerticalOffset = -2;
        config.interaction.followPathBobAmplitude = 2.25;
        config.interaction.followPathBobPeriodSeconds = 1.2;
        config.interaction.followPathFastCursorSpeed = 650;
        config.interaction.followPathSlowDelaySeconds = .06;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
        work = Screen.PrimaryScreen.WorkingArea; scale = 2;
        Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new PetState {
            scale = scale, positioned = true, x = start.X, y = start.Y, form = "white", automaticIdle = false, windEnabled = false });
        pointer = work.Location;
        Open(() => pointer);
        Point feet = Feet;
        int doubleClick = SystemInformation.DoubleClickTime;
        ClickBody(); Pump(doubleClick / 2);
        Check(Pose == "whiteIdle:0", "Single-click waits for the Windows double-click interval");
        Until(() => Read<string>("action") == "wave", "White single-click plays the original wave");
        ClickBody(); ClickBody();
        Check(Pose == "watchHat:0" && State.form == "black", "Double-click starts the chapter five transformation during a greeting");
        Form hat = Read<Form>("flyingHat");
        Check(hat != null && hat.Visible && hat.Owner == pet, "The original hat appears as a separate owned window");
        Point arrival = hat.Location;
        Until(() => Pose == "watchHat:1" && hat.Left < arrival.X && hat.Top > arrival.Y && Feet == feet,
            "The hat approaches from above while the white form looks up with planted feet");
        for (int frame = 2; frame <= 10; frame++)
            Until(() => Pose == "hatLands:" + frame && Feet == feet && Read<Form>("flyingHat") == null,
                "The separate hat gives way to original landing frame " + frame);
        Until(() => Pose == "blackIdle:0", "Chapter five landing settles into the black standing pose");
        Pump(doubleClick + 70);
        Check(Pose == "blackIdle:0", "Double-click leaves no queued single-click");
        ClickBody(); Until(() => Pose == "blackBlush:0", "Black single-click shows the hat-form blush");
        StopCurrentAnimation();
        ClickBody(); Pump(doubleClick + 50); ClickBody(); Pump(doubleClick + 50);
        if (doubleClick < 900)
        {
            Check(Pose == "blackHeld:0", "Repeated singles produce one puzzled reaction during cooldown");
            Until(() => Pose == "blackBlush:0", "The puzzled reaction relaxes into a blush");
        }
        StopCurrentAnimation();
        PointAt(-5, 20, 80); Check(Pose == "blackIdle:0", "Passing near the head does not cause an immediate turn");
        Until(() => Pose == "blackWalkLeft:0", "Dwelling beside transparent space turns the pet left");
        PointAt(39, 21, 80); Until(() => Pose == "blackWalkRight:0", "The gaze can turn toward the opposite side");
        PointAt(16, 0, 80); Until(() => Pose == "blackLookUp:0", "The hat form uses its up-facing pose above the head");
        PointAt(140, 75, 100); Check(Pose == "blackIdle:0", "Moving away releases the gaze without moving the pet");
        StrokeHead(); Check(Pose == "blackBlush:0", "Button-free head strokes trigger the black-form blush");
        StopCurrentAnimation(); StrokeHead();
        Check(Read<string>("action") == "blackIdle", "Head strokes respect their cooldown");
        Command("切换形态", "白羊");
        Check(Pose == "pullHat:0" && Feet == feet, "The short edit opens on the brim grasp");
        Stopwatch revealTime = Stopwatch.StartNew();
        for (int frame = 2; frame <= 5; frame++)
            Until(() => Pose == "reveal:" + frame && Feet == feet, "Chapter one reveal keeps the feet planted on frame " + frame);
        Stopwatch revealHold = Stopwatch.StartNew();
        Until(() => Pose == "whiteIdle:0" && State.form == "white", "The reveal completes in the saved white form");
        revealTime.Stop(); revealHold.Stop();
        PointAt(140, 75, (int)Math.Ceiling(config.interaction.petCooldownSeconds * 1000) + 50);
        StrokeHead();
        Check(Read<string>("action") == "ears", "The white form responds to head strokes with the original ear animation");
        Check(!menu.Items.Cast<ToolStripItem>().Any(item => item.Text != null && item.Text.Contains("看看书")), "Retired reading preview is absent from the menu");
        Command("白羊 · 挥挥手"); PointAt(-5, 20, 650);
        Check(Read<string>("action") == "wave", "Passive attention does not interrupt a previewed action");
        Mouse(0x201, 1, 32, 64); Mouse(0x200, 1, 72, 76); Pump(80);
        Check(Pose == "whiteHeld:0" && Feet == new Point(feet.X + 40, feet.Y + 12), "Dragging interrupts the hand wave and displays the lifted white pose");
        Mouse(0x202, 0, 32, 64);
        Check(Pose == "whiteIdle:0" && Feet == new Point(feet.X + 40, feet.Y + 12), "Rightward release stands immediately at the drop point");
        Mouse(0x201, 1, 32, 64); Mouse(0x200, 1, 65, 64); Pump(40);
        Mouse(0x200, 1, 8, 64); Pump(40);
        Point leftDrop = Feet;
        Check(Pose == "whiteHeldLeft:0", "Reversing mid-drag changes to the original left-facing raised-leg frame");
        Mouse(0x202, 0, 32, 64);
        Check(Pose == "whiteIdle:0" && Feet == leftDrop, "Release after reversing stands immediately at the drop point");
        ClickBody(); Pump(doubleClick + 60); Check(State.form == "white", "A single click following a drop cannot switch form");
        Command("切换形态", "黑羊");
        Point beforeSwitchDrag = Feet;
        ClickBody(); ClickBody();
        Mouse(0x204, 2, 32, 64); Mouse(0x205, 0, 32, 64);
        Check(!menu.Visible && State.form == "black", "Double-click and context menu are ignored during hat flight");
        Mouse(0x201, 1, 32, 64); Mouse(0x200, 1, 52, 64); Pump(50);
        Check(Feet == new Point(beforeSwitchDrag.X + 20, beforeSwitchDrag.Y) && Read<Form>("flyingHat") != null &&
            Pose.StartsWith("watchHat:"), "Dragging moves the pet while the original hat flight continues");
        pet.Capture = false;
        Until(() => Pose == "hatLands:10", "Capture loss leaves the landing sequence playing");
        Until(() => Pose == "blackIdle:0", "Hat flight finishes at the dragged position");
        Command("切换形态", "白羊");
        Mouse(0x201, 1, 32, 64); Mouse(0x200, 1, 48, 64);
        Until(() => Pose == "whiteIdle:0", "The reveal finishes even while a drag is still held");
        Mouse(0x202, 0, 32, 64); Pump(doubleClick + 70);
        Check(Pose == "whiteIdle:0", "Releasing a transition drag produces no landing or queued greeting");
        Move("把这里"); Point pin = Feet;
        Check(State.fleetFollowStyle == FollowStyle.Spring, "Existing profiles default to spring following");
        Move("附近散步"); NamedCommand("joinFleet");
        NamedCommand("fleetManagement", "fleetFollowStyle", "fleetFollowStyleDirect");
        Check(State.fleetFollowStyle == FollowStyle.Direct, "The style menu persists direct follow");
        Point departure = Feet;
        int gap = config.interaction.followGap * scale;
        int directGap = gap + 14 * scale;
        int resumeRadius = gap + (config.interaction.followResumeMargin + 30) * scale;
        pointer = new Point(departure.X + resumeRadius + 32, departure.Y - 20 * scale + 22);
        Until(() => Feet.X > departure.X + 40 && Feet.Y > departure.Y + 6 && Pose.StartsWith("whiteFloatRight"),
            "Real follow window glides at a shallow angle toward the cursor");
        Until(() => Feet.X >= departure.X + 43, "Reached the first hover gap");
        Pump(100);
        Point first = Feet;
        int step = 3 * config.movement.nearbyRadius * scale;
        pointer = new Point(first.X - step - directGap, first.Y - 20 * scale);
        Until(() => Feet.X < first.X - 2 * config.movement.nearbyRadius * scale && Pose.StartsWith("whiteFloatLeft"),
            "Pure horizontal pursuit crosses the old nearby radius to the left");
        Until(() => Feet == new Point(first.X - step, first.Y), "Leftward pursuit arrives at the actual cursor gap");
        Pump(90);
        Check(Pose.StartsWith("whiteFloat"), "Brief proximity keeps the hovering pose");
        pointer = new Point(first.X + step + directGap, first.Y - 20 * scale);
        Until(() => Feet.X > first.X + 2 * config.movement.nearbyRadius * scale && Pose.StartsWith("whiteFloatRight"),
            "Moving away during the buffer immediately restarts rightward pursuit");
        Until(() => Feet == new Point(first.X + step, first.Y), "Pure horizontal pursuit reaches the right target");
        Stopwatch dwell = Stopwatch.StartNew();
        for (int frame = 0; frame < 3; frame++)
        {
            Until(() => Pose == "whiteHaltRight:" + frame, "Reached original halt frame " + frame);
            if (frame == 0) Check(dwell.ElapsedMilliseconds >= 160 && dwell.ElapsedMilliseconds < 300, "Halt starts after the 0.2-second proximity buffer");
        }
        Point resting = Feet;
        Until(() => Pose.StartsWith("whiteRestRight"), "A right-facing halt settles into the original side-on idle");
        string heldFrame = Pose;
        Until(() => Pose != heldFrame && Pose.StartsWith("whiteRestRight") && Feet == resting, "Right-facing idle frames advance with planted feet");
        CheckParkedTurns("white", "Direct follow");
        pointer = new Point(resting.X + resumeRadius - 1, resting.Y - 20 * scale);
        Pump(240);
        Check(Feet == resting && Pose.StartsWith("whiteRestRight"), "Small cursor movements preserve the right-facing standing animation");
        pointer.X += 2;
        Until(() => Feet.X > resting.X + 2 && Pose.StartsWith("whiteFloatRight"), "Leaving the restart radius resumes pursuit toward the usual gap");
        Check(State.isFollowingMouse && State.homeX == pin.X && State.homeY == pin.Y,
            "Following across the nearby range preserves the fixed landing");
        Screen second = Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        if (second != null)
        {
            Rectangle other = second.WorkingArea;
            pointer = new Point(other.Left + other.Width / 2, other.Top + other.Height / 2);
            Until(() => other.Contains(Feet) && Math.Abs(Feet.X - pointer.X) <= directGap + 2 &&
                Math.Abs(Feet.Y - 20 * scale - pointer.Y) <= directGap + 2, "Follows the cursor onto a second monitor", 8500);
        }
        Pump(100); ClickBody(); ClickBody();
        Check(Read<object>("follow") == null && State.form == "black", "A double-click can interrupt following and switch form");
        Until(() => !Read<string>("action").Contains("hat"), "The transformation finishes while follow is enabled");
        NamedCommand("toggleFleetGatheringFirst");
        pointer = new Point(Feet.X - directGap - 12, Feet.Y - 20 * scale);
        NamedCommand("toggleFleetGatheringFirst");
        Until(() => Pose.StartsWith("blackHaltLeft"), "The hat form stops after a short leftward pursuit");
        Until(() => Pose.StartsWith("blackRestLeft"), "The hat form keeps its left-facing standing pose");
        heldFrame = Pose; resting = Feet;
        Until(() => Pose != heldFrame && Pose.StartsWith("blackRestLeft") && Feet == resting, "The hat form's standing frames advance without moving its feet");
        Move("这只离队并回到固定落点");
        Until(() => Read<object>("follow") == null && Feet == pin && State.movementMode == "still", "A context menu command cancels follow and flies back to the pinned feet", 20000);
        pointer = new Point(Feet.X, Feet.Y - 20 * scale);
        NamedCommand("joinFleet");
        NamedCommand("fleetManagement", "fleetFollowStyle", "fleetFollowStyleSpring");
        Check(State.fleetFollowStyle == FollowStyle.Spring, "Spring follow can be selected for the active fleet");
        Pump((int)(config.interaction.followSeconds * 1000) + 500);
        Check(State.isFollowingMouse && Read<object>("follow") != null, "Follow stays enabled past the former time limit");
        resting = Feet;
        Stopwatch smallCircle = Stopwatch.StartNew();
        CheckParkedTurns("black", "Spring follow");
        bool stayedParked = true;
        Pump(650, delegate {
            double a = 4 * Math.PI * smallCircle.Elapsed.TotalSeconds;
            pointer = new Point(resting.X + (int)Math.Round((gap - 1) * Math.Cos(a)),
                resting.Y - 20 * scale + (int)Math.Round((gap - 1) * Math.Sin(a)));
            stayedParked &= Feet == resting && Pose.StartsWith("blackRest");
        });
        Check(stayedParked, "Fast near-field circles leave the resting window in place");
        pointer.X += 100 * scale;
        Until(() => Feet != resting, "Continuous follow pursues again after waiting near the cursor");
        Stopwatch orbit = Stopwatch.StartNew();
        Point previous = Feet;
        double orbitAngle = 0, radiusSum = 0, lagSum = 0;
        int orbitSamples = 0;
        int orbitRadius = 2 * gap;
        Pump(3000, delegate {
            double t = orbit.Elapsed.TotalSeconds, phase = 2 * Math.PI * t;
            pointer = new Point(resting.X + (int)Math.Round(orbitRadius * Math.Cos(phase)),
                resting.Y - 20 * scale + (int)Math.Round(orbitRadius * Math.Sin(phase)));
            Point current = Feet;
            if (t >= 1)
            {
                double rx = current.X - resting.X, ry = current.Y - resting.Y;
                radiusSum += Math.Sqrt(rx * rx + ry * ry);
                lagSum += Math.Abs(Math.Atan2(Math.Sin(phase) * rx - Math.Cos(phase) * ry,
                    Math.Cos(phase) * rx + Math.Sin(phase) * ry));
                orbitSamples++;
                orbitAngle += Math.Atan2((previous.X-resting.X)*(current.Y-resting.Y) - (previous.Y-resting.Y)*(current.X-resting.X),
                    (previous.X-resting.X)*(current.X-resting.X) + (previous.Y-resting.Y)*(current.Y-resting.Y));
            }
            previous = current;
        });
        Check(orbitAngle > 3.5 * Math.PI, "The layered window keeps turning with a one-revolution-per-second pointer");
        double radiusRatio = radiusSum / (orbitSamples * orbitRadius);
        double lagMs = lagSum / orbitSamples * 1000 / (2 * Math.PI);
        Check(radiusRatio > .55 && radiusRatio < .95 && lagMs > 65 && lagMs < 200,
            "The spring window traces a smaller circle behind the cursor at medium distance");
        Point middle = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        pointer = middle;
        Until(() => Pose.StartsWith("blackRest"), "Spring settles before the facing checks");
        foreach (int flickDirection in new[] { 1, -1 })
        {
            string towardCursor = flickDirection > 0 ? "Left" : "Right";
            string travel = flickDirection > 0 ? "Right" : "Left";
            pointer = new Point(middle.X + flickDirection * 180, middle.Y);
            Until(() => Pose.StartsWith("blackHalt") && Pose.EndsWith(":0"), "Spring pass starts its halt");
            Check(Pose == "blackHalt" + travel + ":0" && flickDirection * (Feet.X - pointer.X) > 0,
                "First spring halt frame follows travel after passing the pointer " + flickDirection +
                " (pose " + Pose + ", pointer " + pointer + ")");
            Point halted = Feet;
            Until(() => Pose.StartsWith("blackRest" + towardCursor) && Feet == halted,
                "After a pass the pet turns to face the pointer at rest with planted feet " + flickDirection);
        }
        NamedCommand("toggleFleetGatheringFirst"); Pump(180);
        Check(!State.isFollowingMouse && Read<object>("follow") == null, "Dispersing the fleet stops continuous follow");
        Move("回到固定落点");
        NamedCommand("fleetManagement", "fleetFollowStyle", "fleetFollowStylePath");
        Until(() => Feet == pin, "The dispersed pet finishes its flight home before gathering");
        Check(State.fleetFollowStyle == FollowStyle.Path, "The third style is saved through the menu");
        Point pathStart = Feet;
        pointer = new Point(pathStart.X, pathStart.Y - 20 * scale);
        NamedCommand("toggleFleetGatheringFirst");
        pointer.X += 160;
        int hoverCenterY = pointer.Y + (20 + config.interaction.followPathVerticalOffset) * scale;
        int radius = config.interaction.followPathHorizontalDistance * scale;
        Until(() => Pose.StartsWith("blackFloat") && Feet.X == pointer.X - radius && Math.Abs(Feet.Y - hoverCenterY) <= 6,
            "Moving right parks the lone follower in its configured left slot");
        resting = Feet;
        bool alwaysFloating = true;
        int highest = Feet.Y, lowest = highest;
        int upwardCrossings = 0, previousY = highest;
        Pump(3000, delegate {
            alwaysFloating &= Pose.StartsWith("blackFloat") && Feet.X == resting.X;
            int currentY = Feet.Y;
            highest = Math.Min(highest, currentY);
            lowest = Math.Max(lowest, currentY);
            if (previousY >= hoverCenterY && currentY < hoverCenterY) upwardCrossings++;
            previousY = currentY;
        });
        Check(alwaysFloating && highest <= hoverCenterY - 4 && lowest >= hoverCenterY + 4 &&
            highest >= hoverCenterY - 5 && lowest <= hoverCenterY + 5 && upwardCrossings >= 2 && upwardCrossings <= 3,
            "The stationary pet bobs at the configured amplitude and period around its raised slot (center " + hoverCenterY +
                ", range " + highest + " to " + lowest + ", upward crossings " + upwardCrossings + ", held X " + alwaysFloating + ")");
        pointer.Y -= 140;
        hoverCenterY = pointer.Y + (20 + config.interaction.followPathVerticalOffset) * scale;
        Until(() => Pose.StartsWith("blackFloat") && Feet.X == pointer.X-radius && Math.Abs(Feet.Y-hoverCenterY) <= 6,
            "Moving vertically preserves the same horizontal slot");
        pointer.X -= 2*radius+10; pointer.Y += 110;
        hoverCenterY = pointer.Y + (20 + config.interaction.followPathVerticalOffset) * scale;
        Until(() => Pose.StartsWith("blackFloat") && Feet.X == pointer.X+radius && Math.Abs(Feet.Y-hoverCenterY) <= 6,
            "Diagonal leftward travel selects the right horizontal slot");
        NamedCommand("toggleFleetGatheringFirst");
        Move("回到固定落点");
        Command("切换形态", "白羊");
        Until(() => Pose == "whiteIdle:0", "White form ready for a gust");
        pointer = work.Location;
        SetTestWind(true);
        Until(() => Pose.StartsWith("frontWind"), "A global gust animates the front-facing original idle");
        string direction = Pose.Substring("frontWind".Length, 1);
        PointAt(-4, 20, 60);
        Until(() => Pose.StartsWith("leftWind" + direction), "Turning toward the pointer preserves the gust direction");
        pointer = new Point(Feet.X, Feet.Y - 20 * scale);
        NamedCommand("fleetManagement", "fleetFollowStyle", "fleetFollowStyleDirect");
        NamedCommand("toggleFleetGatheringFirst");
        Until(() => Pose.StartsWith("restRightWind") || Pose.StartsWith("restLeftWind"), "Parked follow picks up the active gust");
        SetTestWind(false);
        Until(() => Pose.StartsWith("whiteRest") && !State.windEnabled, "Disabling weather restores calm standing and saves the setting", 6000);
        Command("退出"); pet.Dispose();
        string[] trace = File.ReadAllLines(Path.Combine(root, "verification", "runtime-trace.jsonl"));
        Check(trace.Count(s => s.Contains("\"reason\":\"head-stroke\"")) == 2, "Exactly two accepted petting gestures across both forms");
        Json.WriteAtomic(report, new { passed = true, checks, doubleClickMilliseconds = doubleClick,
            revealSeconds = revealTime.Elapsed.TotalSeconds, revealHoldSeconds = revealHold.Elapsed.TotalSeconds,
            followOrbitTurnsInTwoSeconds = orbitAngle / (2 * Math.PI),
            springOrbitRadiusRatio = radiusRatio, springOrbitLagMs = lagMs,
            input = "Real layered HWND, targeted mouse messages, deterministic screen cursor samples" });
    }
}
