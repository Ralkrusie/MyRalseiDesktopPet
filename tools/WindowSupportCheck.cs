using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

// FleetCheck starts this suite on a private desktop. Both the target and the
// occluding window are ordinary top-level forms, independent of the pet HWND.
internal static partial class MovementCheck
{
    [StructLayout(LayoutKind.Sequential)]
    struct WindowFrame { public int left, top, right, bottom; }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out WindowFrame frame);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out WindowFrame frame, int size);

    // Measure the host through Windows, not through the pet's saved attachment.
    static Rectangle VisibleFrame(Form host)
    {
        const int extendedFrameBounds = 9;
        WindowFrame frame;
        if (DwmGetWindowAttribute(host.Handle, extendedFrameBounds, out frame, Marshal.SizeOf(typeof(WindowFrame))) != 0 ||
            frame.left >= frame.right || frame.top >= frame.bottom)
            if (!GetWindowRect(host.Handle, out frame)) throw new Exception("Cannot measure the host window");
        return Rectangle.FromLTRB(frame.left, frame.top, frame.right, frame.bottom);
    }

    static ToolStripMenuItem WindowSnapOption() { return WindowOption("windowSnap"); }
    static ToolStripMenuItem WindowPinOption() { return WindowOption("windowPin"); }
    static ToolStripMenuItem WindowOption(string name)
    {
        MenuRow("soloFollow");
        var movement = Find(menu.Items, "活动与落点");
        movement.ShowDropDown();
        var items = movement.DropDownItems;
        var item = items[name] as ToolStripMenuItem;
        if (item == null || !item.Available || !item.Enabled)
            throw new Exception("Missing or disabled switch " + name);
        if (items[items.Count - 2].Name != "windowSnap" || items[items.Count - 1].Name != "windowPin")
            throw new Exception("The two window switches must be together at the end of the activity menu");
        return item;
    }

    static void SetNewPetWindowDefaults(bool snap, bool pin)
    {
        var previous = PetConfig.Load(root);
        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav外观与声音", true).Single()).PerformClick();
            var snapping = (CheckBox)dialog.Controls.Find("defaultWindowSnapEnabled", true).Single();
            var pinning = (CheckBox)dialog.Controls.Find("defaultWindowPinEnabled", true).Single();
            Check(snapping.Visible && snapping.Enabled && pinning.Visible && pinning.Enabled &&
                snapping.PointToScreen(Point.Empty).Y < pinning.PointToScreen(Point.Empty).Y &&
                snapping.Checked == previous.defaultWindowSnapEnabled && pinning.Checked == previous.defaultWindowPinEnabled,
                "New-pet defaults show snapping above pinning and reflect the saved preferences");
            snapping.Checked = snap;
            pinning.Checked = pin;
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
        });
        var saved = PetConfig.Load(root);
        Check(saved.defaultWindowSnapEnabled == snap && saved.defaultWindowPinEnabled == pin,
            "New companions get independent snapping and pinning defaults");
    }

    // Read WS_EX_TOPMOST independently of the host Form's cached TopMost property.
    static bool HostPinned(Form host) { return (GetWindowLong(host.Handle, -20) & 8) != 0; }

    static bool BodyInFront(PetWindow member)
    {
        int zoom = Profile(member).scale;
        return WindowFromPoint(member.PointToScreen(new Point(16 * zoom, 32 * zoom))) == member.Handle;
    }

    static bool Above(Form front, Form back)
    {
        // ShowDialog disables the other forms on this thread, so a hit test could
        // skip a covering window. Read the actual top-level Z order instead.
        const uint previous = 3;
        for (IntPtr h = GetWindow(back.Handle, previous); h != IntPtr.Zero; h = GetWindow(h, previous))
            if (h == front.Handle) return true;
        return false;
    }

    static void RaiseHostOver(Form host, Form other)
    {
        const uint keepBoundsAndFocus = 0x0001 | 0x0002 | 0x0010 | 0x0200;
        Check(SetWindowPos(host.Handle, new IntPtr(-1), 0, 0, 0, 0, keepBoundsAndFocus) && Above(host, other),
            "The pinned host can cover " + other.Text + " again");
        Pump(600);
    }

    static void CheckSettingsAboveHost(Form host)
    {
        UseGlobalSettings(delegate(Form dialog) {
            var overlap = Rectangle.Intersect(VisibleFrame(host), VisibleFrame(dialog));
            Check(overlap.Width > 40 && overlap.Height > 40, "The settings dialog and pinned host overlap");
            Until(() => dialog.Visible && HostPinned(dialog) && HostPinned(host) && Above(dialog, host),
                "Settings open above the pinned host without another click", 1000);
            // Raise the host without activating the disabled form or touching the system cursor.
            RaiseHostOver(host, dialog);
            Check(dialog.Visible && HostPinned(dialog) && HostPinned(host) && Above(dialog, host) &&
                Pets().All(member => !member.Visible || Above(dialog, member)),
                "Settings return above the raised host and its pets without interaction");
        });
        Until(() => OnWindow && HostPinned(host) && BodyInFront(pet),
            "Closing settings leaves the host pinned and its pet accessible");
    }

    static void CheckIndependentCompanion(Form host, PetWindow attached)
    {
        var guest = pet;
        host.WindowState = FormWindowState.Maximized;
        DragFeetTo(new Point(work.Left + work.Width / 3, work.Top + work.Height / 2));
        pointer = new Point(work.Left + work.Width * 2 / 3, work.Top + work.Height / 2);
        foreach (bool following in new[] { false, true })
        {
            if (following) ToggleMember(guest);
            host.Activate();
            RaiseHostOver(host, guest);
            // The follower may pass mouse input through, so test native ordering instead of hit-testing.
            Check(GetActiveWindow() == host.Handle && HostPinned(host) && Above(attached, host) &&
                !OnWindow && (Read<object>("follow") != null) == following && guest.Visible &&
                VisibleFrame(host).IntersectsWith(guest.Bounds) && Above(guest, host),
                (following ? "Following" : "Free") + " companion stays above the maximized pinned host without stealing focus");
        }
        SelectPet(attached);
        CheckSettingsAboveHost(host);
        ToggleMember(guest);
        pointer = work.Location;
        host.WindowState = FormWindowState.Normal;
        SelectPet(attached);
        Until(() => HangingAt(ScarfAnchor(host)), "The attached pet keeps its anchor throughout the guest's activity");
    }

    static void CheckSoloPinning(Form host, Point home)
    {
        Check(!HostPinned(host), "Hanging by itself leaves the application at ordinary priority");
        ClickRow(WindowPinOption());
        Until(() => State.windowPinEnabled && HostPinned(host) && BodyInFront(pet),
            "Pinning while attached raises the host and leaves the pet clickable");
        CheckSettingsAboveHost(host);
        ClickRow(WindowPinOption());
        Check(!State.windowPinEnabled && !HostPinned(host) && OnWindow, "Unpinning does not detach the pet");
        ClickRow(WindowPinOption());
        DragFeetTo(home);
        Check(!OnWindow && !HostPinned(host) && State.windowPinEnabled, "Dragging away releases the host but keeps the preference");
        host.TopMost = true;
        DropOnWindow(host);
        ClickRow(WindowPinOption());
        Check(HostPinned(host) && OnWindow, "Switching off pinning preserves a pre-existing topmost host and its attachment");
        DragFeetTo(home);
        Check(HostPinned(host), "Releasing an application that was already topmost preserves its original state");
        host.TopMost = false;
        DropOnWindow(host);
    }

    static void CheckWindowPinOrder()
    {
        // The frames overlap in the center, but all three hanging points stay exposed.
        var bounds = new Rectangle(work.Left + work.Width / 20, work.Top + work.Height / 4, work.Width / 2, work.Height / 2);
        Point overlap = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        using (var first = new Form { Text = "Host A", StartPosition = FormStartPosition.Manual, Bounds = bounds })
        using (var second = new Form { Text = "Host B", StartPosition = FormStartPosition.Manual, Bounds = bounds })
        using (var ordinary = new Form { Text = "Ordinary window", StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(work.Left + work.Width / 3, work.Top + work.Height * 2 / 5, work.Width / 3, work.Height / 2) })
        {
            second.Left += work.Width * 2 / 5;
            ordinary.Show();
            first.Show();
            second.Show();
            SelectPet(Member(0));
            DropOnWindow(first);
            Until(() => HostPinned(first) && WindowFromPoint(overlap) == first.Handle && BodyInFront(pet),
                "A newly pinned host rises above ordinary applications");
            SelectPet(Member(1));
            ClickRow(WindowSnapOption());
            DropOnWindow(second);
            Until(() => HostPinned(first) && HostPinned(second) && WindowFromPoint(overlap) == second.Handle && BodyInFront(pet),
                "The most recently attached host leads the pinned windows");
            first.Activate();
            Pump(1000);
            Check(GetActiveWindow() == first.Handle && WindowFromPoint(overlap) == first.Handle &&
                HostPinned(first) && HostPinned(second) && BodyInFront(Member(0)) && BodyInFront(Member(1)),
                "Activating the earlier host changes the order without a focus fight or hiding the pets");
            // Activate and click the exposed lower area without moving the desktop cursor.
            var exposed = new Point(overlap.X, work.Top + work.Height * 33 / 40);
            Check(WindowFromPoint(exposed) == ordinary.Handle, "Part of the ordinary window remains available to click");
            bool clicked = false;
            ordinary.MouseUp += delegate(object sender, MouseEventArgs e) { clicked = e.Button == MouseButtons.Left; };
            Point local = ordinary.PointToClient(exposed);
            IntPtr point = (IntPtr)((local.Y << 16) | (local.X & 65535));
            ordinary.Activate();
            SendMessage(ordinary.Handle, 0x201, (IntPtr)1, point);
            SendMessage(ordinary.Handle, 0x202, IntPtr.Zero, point);
            Pump(600);
            Check(clicked && GetActiveWindow() == ordinary.Handle && !HostPinned(ordinary) &&
                HostPinned(first) && HostPinned(second) && WindowFromPoint(overlap) == first.Handle,
                "An ordinary window can take focus without changing the order of the pinned hosts");

            CompanionCommand("inviteCompanion");
            SelectPet(Member(2));
            Check(Profile(pet).windowSnapEnabled && WindowSnapOption().Checked &&
                !Profile(pet).windowPinEnabled && !WindowPinOption().Checked,
                "The next guest inherits snapping on and pinning off");
            ClickRow(WindowSnapOption());
            ClickRow(WindowPinOption());
            Check(!Profile(pet).windowSnapEnabled && Profile(pet).windowPinEnabled,
                "The pin preference can be set before enabling snapping");
            Command("调整大小", "&1");
            scale = Profile(pet).scale;
            ClickRow(WindowSnapOption());
            Rectangle frame = VisibleFrame(second);
            Point otherEdge = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
            DragFeetTo(otherEdge);
            Until(() => HangingAt(otherEdge) && WindowFromPoint(overlap) == second.Handle &&
                BodyInFront(Member(1)) && BodyInFront(pet), "Another pet raises an already pinned host with both pets above it");
            SelectPet(Member(1));
            ClickRow(WindowPinOption());
            Check(!Profile(pet).windowPinEnabled && HostPinned(second), "The other pet keeps the shared host pinned");
            CloseTestCompanions();
            Check(!HostPinned(first) && !HostPinned(second), "Exiting restores both hosts including the guest-only pin");
            OpenTestCompanions();
            Check(Profile(Member(0)).windowPinEnabled && !Profile(Member(1)).windowPinEnabled && Profile(Member(2)).windowPinEnabled &&
                !HostPinned(first) && !HostPinned(second), "Restart restores individual preferences without repinning old windows");
        }
    }

    static bool OnWindow { get { return Read<object>("windowSupport") != null; } }

    static Point ScarfAnchor(Form host)
    {
        Rectangle border = VisibleFrame(host);
        // Use a non-central point to distinguish a relative anchor from centering.
        return new Point(border.Left + border.Width * 3 / 8, border.Top);
    }

    static bool HangingAt(Point anchor)
    {
        int top = Math.Max(work.Top, anchor.Y - 7 * scale);
        if (!pet.Visible || !OnWindow || Math.Abs(Feet.X - anchor.X) > 2 || Feet.Y != top + 45 * scale) return false;
        if (Pose != "windowHangLeft:1" && Pose != "windowHangRight:0" && Pose != "windowHangPressed:2") return false;
        // The scarf crosses the visible top edge at column 16, row 7 of all three frames.
        return pet.Top == top && new InkFrame(pet).HasInk(new Point(Feet.X, anchor.Y));
    }

    static void DragFeetTo(Point point)
    {
        DragBy(point.X - Feet.X, point.Y - Feet.Y);
    }

    static void DropOnWindow(Form host, int belowTop = 2)
    {
        Point edge = ScarfAnchor(host);
        DragFeetTo(new Point(edge.X, edge.Y + belowTop));
        Until(() => HangingAt(edge), "Dropping the feet " + belowTop + " px below " + edge +
            " at " + scale + "x hangs the scarf on the visible edge");
    }

    static void CheckSuspended(object binding, string reason, bool immediate = false)
    {
        if (immediate)
        {
            // A real hide or minimize is unambiguous, regardless of timer resolution.
            FleetAction(pet, "TickWindowSupport");
            Check(!pet.Visible, reason + " hides the pet on the first update");
        }
        else Until(() => !pet.Visible, reason + " hides the pet");
        // Stay hidden across another exposure poll. An idle pet at the old position
        // or a new attachment chosen after restoration would both be incorrect.
        Pump(350);
        Check(!pet.Visible && binding != null && Read<object>("windowSupport") == binding &&
            Read<object>("landingFlight") == null && Profile(pet).windowSnapEnabled,
            reason + " retains the original binding without starting a flight");
    }

    static void CheckResumed(Form host, object binding, string reason)
    {
        Until(() => HangingAt(ScarfAnchor(host)) && Read<object>("windowSupport") == binding &&
            Read<object>("landingFlight") == null, reason + " restores the same binding at its relative position");
    }

    static void CheckEdgeExcursion(Form host, int restoredTop)
    {
        object binding = Read<object>("windowSupport");
        int outsideTop = host.Top + work.Top - VisibleFrame(host).Top - 16;
        bool hidden = false;
        EventHandler observe = delegate { if (!pet.Visible) hidden = true; };
        pet.VisibleChanged += observe;
        try
        {
            host.Top = outsideTop;
            Check(VisibleFrame(host).Top < work.Top, "The moving window crosses the top of the working area");
            FleetAction(pet, "TickWindowSupport");
            Pump(48);
            host.Top = restoredTop;
            CheckResumed(host, binding, "Moving back down after a brief excursion");
            Pump(200);
            Check(!hidden && HangingAt(ScarfAnchor(host)), "A brief excursion never hides the pet, even for one frame");
        }
        finally { pet.VisibleChanged -= observe; }
        host.Top = outsideTop;
        CheckSuspended(binding, "Keeping the top edge outside the working area");
        host.Top = restoredTop;
        CheckResumed(host, binding, "Bringing the top edge back on screen");
    }

    static void OpenSoloTrayMenu()
    {
        typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(TrayOf(pet), new object[] { new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
        Until(() => menu.Visible, "The tray exposes the single pet menu without clicking the pet");
    }

    static void CheckHomeAfterLoss(Point home, string reason)
    {
        Until(() => pet.Visible && !OnWindow && Read<object>("landingFlight") != null,
            reason + " detaches the pet and starts a return flight", 800);
        Until(() => Read<object>("landingFlight") == null && Feet == home,
            reason + " takes the pet back to its pin at " + home, 10000);
        Check(State.windowSnapEnabled && State.hasHome && new Point(State.homeX, State.homeY) == home,
            reason + " preserves the snap preference and the original pin");
    }

    static void CheckScarfPoses(Form host, string form)
    {
        Point edge = ScarfAnchor(host);
        Check(Profile(pet).form == form, "Testing the hanging poses in " + form);
        pointer = new Point(edge.X + 80 * scale, edge.Y);
        Until(() => Pose == "windowHangRight:0" && HangingAt(edge), form + " looks right at the cursor", 350);
        pointer = new Point(edge.X - 80 * scale, edge.Y);
        Until(() => Pose == "windowHangLeft:1" && HangingAt(edge), form + " looks left at the cursor", 350);
        ClickBody();
        Until(() => Pose == "windowHangPressed:2" && HangingAt(edge), form + " reacts immediately on release", 150);
        pointer = new Point(edge.X + 80 * scale, edge.Y);
        Pump(250);
        Check(Pose == "windowHangPressed:2" && HangingAt(edge), form + " holds the pressed pose despite cursor motion");
        Until(() => Pose == "windowHangRight:0" && HangingAt(edge),
            form + " resumes looking at the cursor after the brief press", 350);
        pointer = work.Location;
    }

    internal static void TestWindowSupport(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        Point home = new Point(work.Left + work.Width / 4, work.Top + work.Height * 4 / 5);
        // Exercise legacy settings independently of the defaults shipped with a new profile.
        string path = Path.Combine(root, "pet.config.json");
        var settings = Json.Read<Dictionary<string,object>>(path);
        settings.Remove("defaultWindowSnapEnabled");
        settings.Remove("defaultWindowPinEnabled");
        settings.Remove("windowPinEnabled");
        Json.WriteAtomic(path, settings);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new {
            form = "white", scale = 1, positioned = true, x = home.X - AssetBank.Center,
            y = home.Y - AssetBank.Ground, movementMode = "still", windEnabled = false, automaticIdle = false,
            fleetClickThrough = true
        });
        using (var host = new Form { Text = "Window support target", StartPosition = FormStartPosition.Manual,
            Bounds = new Rectangle(work.Left + work.Width / 6, work.Top + work.Height * 2 / 5,
                work.Width / 2, work.Height / 3) })
        {
            host.Show();
            OpenTestCompanions();
            Check(!new PetState().windowSnapEnabled && !State.windowSnapEnabled && !WindowSnapOption().Checked,
                "New and legacy profiles both start with snapping unchecked");
            Check(!PetConfig.Load(root).defaultWindowPinEnabled && !State.windowPinEnabled && !WindowPinOption().Checked,
                "Older settings and profiles leave host pinning off");
            menu.Close();
            Point drop = ScarfAnchor(host);
            drop.Y += 2;
            DragFeetTo(drop);
            host.Left += work.Width / 12;
            Pump(300);
            Check(!OnWindow && Feet == drop, "With snapping off a nearby host cannot carry the pet");

            ClickRow(WindowSnapOption());
            Check(State.windowSnapEnabled, "The activity menu saves the per-pet preference");
            DropOnWindow(host);
            CheckSoloPinning(host, home);
            object binding = Read<object>("windowSupport");
            host.Hide();
            CheckSuspended(binding, "Hiding the target without a pin", immediate: true);
            host.Show();
            CheckResumed(host, binding, "Showing the target without a pin");
            host.Hide();
            CheckSuspended(binding, "Hiding the target again");
            OpenSoloTrayMenu();
            ClickRow(WindowSnapOption());
            Until(() => pet.Visible && !OnWindow && !State.windowSnapEnabled && !Pose.StartsWith("windowHang"),
                "Turning off snapping from the tray frees a hidden pet");
            host.Show();
            Pump(350);
            Check(!OnWindow && pet.Visible && !State.hasHome, "A cancelled binding cannot resume when the target returns");
            ClickRow(WindowSnapOption());

            DragFeetTo(home);
            Move("把这里设为固定落点");
            Move("附近散步");
            DropOnWindow(host);
            Check(State.movementMode == "nearby" && State.hasHome && new Point(State.homeX, State.homeY) == home,
                "A drop during a nearby walk preserves the activity preference and pin");
            Move("原地陪伴");
            Check(!OnWindow && State.movementMode == "still", "Choosing an activity releases the scarf");
            DropOnWindow(host);

            var movementTimer = Read<System.Windows.Forms.Timer>("timer");
            movementTimer.Stop();
            try
            {
                host.Location = new Point(host.Left - work.Width / 10, host.Top + work.Height / 12);
                Until(() => HangingAt(ScarfAnchor(host)), "Window events move the scarf on both axes without a timer tick");
            }
            finally { movementTimer.Start(); }
            host.Width += work.Width / 6;
            Until(() => HangingAt(ScarfAnchor(host)), "Resizing the host keeps the relative horizontal anchor");
            Command("调整大小", "&2");
            scale = Profile(pet).scale;
            Until(() => scale == 2 && HangingAt(ScarfAnchor(host)), "Changing pet size realigns the scarf");
            CheckScarfPoses(host, "white");

            // Drops across the whole body, including the old gap and the top of the head.
            DropOnWindow(host, 25);
            DropOnWindow(host, 29 * scale);
            DropOnWindow(host, 45 * scale + 8);
            Point edge = ScarfAnchor(host);
            Point ink = pet.PointToScreen(new Point(16 * scale, 32 * scale));
            Check(new InkFrame(pet).HasInk(ink) && WindowFromPoint(ink) == pet.Handle,
                "In ordinary mode the hanging pet still receives input at the body");
            NamedCommand("appearance", "ghostMode");
            binding = Read<object>("windowSupport");
            host.WindowState = FormWindowState.Minimized;
            CheckSuspended(binding, "Minimizing a ghost's target");
            host.WindowState = FormWindowState.Normal;
            CheckResumed(host, binding, "Restoring a ghost's target");
            Until(() => HangingAt(edge) && Read<bool>("clickThrough") && WindowFromPoint(ink) == host.Handle &&
                Read<IntPtr>("hookHandle") == IntPtr.Zero, "Ghost mode still passes input through the hanging pet");
            MouseButtons received = MouseButtons.None;
            host.MouseUp += delegate(object sender, MouseEventArgs e) { received |= e.Button; };
            Point client = host.PointToClient(ink);
            IntPtr hit = WindowFromPoint(ink), point = (IntPtr)((client.Y << 16) | (client.X & 65535));
            SendMessage(hit, 0x201, (IntPtr)1, point); SendMessage(hit, 0x202, IntPtr.Zero, point);
            SendMessage(hit, 0x204, (IntPtr)2, point); SendMessage(hit, 0x205, IntPtr.Zero, point);
            Check(received == (MouseButtons.Left | MouseButtons.Right) && !menu.Visible && Pose != "windowHangPressed:2",
                "Both clicks on a ghost's hanging pose reach the application without a reaction");
            OpenSoloTrayMenu();
            NamedCommand("appearance", "ghostMode");
            Until(() => HangingAt(edge) && !Read<bool>("clickThrough"), "Leaving ghost mode restores normal input");

            Command("场景动画", "白羊 · 战斗胜利");
            Until(() => !OnWindow && Read<string>("action") == "e2Victory",
                "Manual playback leaves the window and runs the selected scene");
            Until(() => Read<string>("action") == "whiteIdle" && !OnWindow, "Finishing the scene does not reattach", 6000);
            Command("切换形态", "黑羊");
            Until(() => Read<string>("action") == "blackIdle", "Switching to the black form finishes", 6000);
            DropOnWindow(host);
            CheckScarfPoses(host, "black");
            ClickRow(WindowSnapOption());
            Until(() => !OnWindow && !State.windowSnapEnabled && !Pose.StartsWith("windowHang"),
                "Turning snapping off clears the hanging pose");
            Command("切换形态", "白羊");
            Until(() => Read<string>("action") == "whiteIdle", "Switching back to the white form finishes", 6000);
            ClickRow(WindowSnapOption());

            int top = host.Top;
            host.Top += work.Top + 85 - VisibleFrame(host).Top;
            Command("调整大小", "&5");
            scale = Profile(pet).scale;
            Check(scale == 5 && VisibleFrame(host).Top == work.Top + 85, "Fivefold size with only 85 pixels above the edge");
            DropOnWindow(host, 28 * scale);
            Command("调整大小", "&2");
            scale = Profile(pet).scale;
            host.Top = top;
            Until(() => scale == 2 && HangingAt(ScarfAnchor(host)), "Shrinking the pet restores the original anchor");

            Rectangle frame = VisibleFrame(host);
            Point side = new Point(frame.Left - (AssetBank.BodyWidth - AssetBank.Center) * scale, frame.Top + frame.Height / 2);
            DragFeetTo(side);
            Check(!OnWindow && Feet == side, "Dropping alongside a vertical edge does not attach");
            Point beyond = new Point(edge.X, frame.Top + 45 * scale + 45);
            DragFeetTo(beyond);
            Check(!OnWindow && Feet == beyond, "A drop below the entire capture band stays free");
            DropOnWindow(host);
            Point away = new Point(work.Left + work.Width * 3 / 4, home.Y);
            DragFeetTo(away);
            host.Left += work.Width / 14;
            Pump(300);
            Check(!OnWindow && Feet == away && State.windowSnapEnabled, "Dragging away releases the host without disabling snapping");
            DropOnWindow(host);
            NamedCommand("soloFollow");
            Until(() => !OnWindow && Read<object>("follow") != null && State.soloFollowEnabled &&
                Read<bool>("clickThrough") && Read<IntPtr>("hookHandle") != IntPtr.Zero,
                "Cursor follow takes priority and restores left-button pass-through with its right-click hook");
            NamedCommand("soloFollow");
            Until(() => Feet == home && Read<object>("landingFlight") == null, "Stopping follow still uses the original pin", 10000);

            DropOnWindow(host);
            CloseTestCompanions();
            OpenTestCompanions();
            Check(!OnWindow && State.windowSnapEnabled && WindowSnapOption().Checked,
                "Restart restores the switch but never reuses a live window handle");
            menu.Close();
            Move("回到固定落点");
            Until(() => Feet == home, "Restart also preserves the original pin", 10000);

            DropOnWindow(host);
            host.Top = work.Top;
            Until(() => HangingAt(ScarfAnchor(host)), "The scarf stays visible when the edge touches the top of the screen");
            CheckEdgeExcursion(host, top);
            using (var cover = new Form { Text = "Window support occluder", StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(host.Left - 20, host.Top - 150, host.Width + 40, host.Height + 175) })
            {
                binding = Read<object>("windowSupport");
                cover.Show();
                CheckSuspended(binding, "Fully covering the window");
                host.Bounds = new Rectangle(host.Left + 45, host.Top + 18, host.Width - 50, host.Height - 36);
                CheckSuspended(binding, "Moving and resizing the covered target");
                cover.Hide();
                CheckResumed(host, binding, "Uncovering the resized target");
                CheckScarfPoses(host, "white");
                DragFeetTo(home);
                cover.Show();
                DragFeetTo(ScarfAnchor(host));
                Check(!OnWindow, "A hidden edge cannot be acquired through another application");
                DragFeetTo(home);
            }
            DropOnWindow(host);
            host.WindowState = FormWindowState.Maximized;
            var maximized = new Point(work.Left + work.Width * 3 / 8, work.Top);
            Until(() => HangingAt(maximized), "Maximizing carries the scarf to the top of the working area");
            DragFeetTo(home);
            Check(!OnWindow, "The middle of a maximized window is not an edge");
            DragFeetTo(new Point(maximized.X, maximized.Y + 40 * scale));
            Until(() => HangingAt(maximized), "A manual drop works directly on a maximized window");
            host.WindowState = FormWindowState.Normal;
            Until(() => HangingAt(ScarfAnchor(host)), "Restoring the window retains the grip");
            binding = Read<object>("windowSupport");
            host.WindowState = FormWindowState.Minimized;
            CheckSuspended(binding, "Minimizing the target", immediate: true);
            host.WindowState = FormWindowState.Normal;
            CheckResumed(host, binding, "Restoring the minimized target");
            Check(State.hasHome && new Point(State.homeX, State.homeY) == home, "Suspension keeps the original pin");
            SetNewPetWindowDefaults(false, true);
            Check(State.windowSnapEnabled && !State.windowPinEnabled && !HostPinned(host),
                "Changing both defaults leaves an attached primary pet unchanged");
            CompanionCommand("inviteCompanion");
            SelectPet(Member(1));
            Check(!WindowSnapOption().Checked && !Profile(pet).windowSnapEnabled,
                "An invited pet starts with its own preference, independent of the primary pet");
            Check(WindowPinOption().Checked && Profile(pet).windowPinEnabled, "A new guest inherits the global pin default");
            menu.Close();
            SetNewPetWindowDefaults(true, false);
            Check(!Profile(pet).windowSnapEnabled && Profile(pet).windowPinEnabled &&
                State.windowSnapEnabled && !State.windowPinEnabled, "Reversing the defaults leaves both current pets unchanged");
            Command("调整大小", "&1");
            scale = Profile(pet).scale;
            ClickRow(WindowSnapOption());
            frame = VisibleFrame(host);
            Point guestEdge = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
            DragFeetTo(guestEdge);
            Until(() => HangingAt(guestEdge), "A second pet can hang on the same window");
            var primary = Member(0);
            Until(() => HostPinned(host) && BodyInFront(primary) && BodyInFront(pet), "The guest alone pins the host below both pets");
            ClickRow(WindowPinOption());
            Check(!HostPinned(host) && OnWindow, "The last pin request can end while both pets are still attached");
            ClickRow(WindowPinOption());
            SelectPet(primary);
            ClickRow(WindowPinOption());
            SelectPet(Member(1));
            object guestBinding = Read<object>("windowSupport");
            host.WindowState = FormWindowState.Minimized;
            CheckSuspended(guestBinding, "Minimizing a shared target");
            Until(() => !primary.Visible && Field<object>(primary, "windowSupport") == binding &&
                Field<object>(primary, "landingFlight") == null, "The primary waits independently on the same target");
            host.WindowState = FormWindowState.Normal;
            Until(() => primary.Visible && HangingAt(guestEdge) && Read<object>("windowSupport") == guestBinding,
                "Restoring the shared target brings both pets back");
            host.SetBounds(host.Left + 14, host.Top - 28, host.Width - 48, host.Height);
            Until(delegate {
                Rectangle moved = VisibleFrame(host);
                Point otherEdge = new Point(moved.Left + moved.Width * 3 / 4, moved.Top);
                Point anchor = ScarfAnchor(host);
                Point primaryFeet = CompanionFeet(primary);
                return otherEdge.Y != guestEdge.Y && HangingAt(otherEdge) && Read<object>("windowSupport") == guestBinding &&
                    Field<object>(primary, "windowSupport") == binding &&
                    Math.Abs(primaryFeet.X - anchor.X) <= 2 && primaryFeet.Y == anchor.Y + 38 * Profile(primary).scale;
            }, "Moving and resizing a shared window preserves both pets' separate anchors");
            ClickRow(WindowSnapOption());
            Check(!OnWindow && !Profile(pet).windowSnapEnabled, "A guest can turn off snapping by itself");
            CheckIndependentCompanion(host, primary);
            Check(HostPinned(host) && State.windowPinEnabled, "Removing one of two pin requests preserves the host's topmost style");
            Check(HangingAt(ScarfAnchor(host)) && State.windowSnapEnabled, "A guest changing its preference does not release the primary pet");
            host.Hide();
            CheckSuspended(binding, "Hiding the target before it closes");
            host.Close();
            CheckHomeAfterLoss(home, "Closing an already hidden target");
            CheckWindowPinOrder();
            CloseTestCompanions();
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
