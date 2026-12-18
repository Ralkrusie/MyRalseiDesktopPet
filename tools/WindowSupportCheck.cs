using System;
using System.Drawing;
using System.IO;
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

    static ToolStripMenuItem WindowSnapOption()
    {
        MenuRow("soloFollow");
        var movement = Find(menu.Items, "活动与落点");
        movement.ShowDropDown();
        var item = movement.DropDownItems["windowSnap"] as ToolStripMenuItem;
        if (item == null || !item.Available || !item.Enabled)
            throw new Exception("Missing or disabled window snap switch");
        if (item != movement.DropDownItems[movement.DropDownItems.Count - 1])
            throw new Exception("Window snapping must be the last activity option");
        return item;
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

    static void CheckSuspended(object binding, string reason)
    {
        Until(() => !pet.Visible, reason + " hides the pet");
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

    static void OpenSoloTrayMenu()
    {
        typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(TrayOf(pet), new object[] { new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
        Until(() => menu.Visible, "The tray exposes the single pet menu without clicking the pet");
    }

    static void CheckHomeAfterLoss(Point home, string reason)
    {
        Until(() => pet.Visible && !OnWindow && Read<object>("landingFlight") != null,
            reason + " detaches the pet and starts a return flight");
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
        // A pre-feature save intentionally omits windowSnapEnabled and has no pin.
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
            object binding = Read<object>("windowSupport");
            host.Hide();
            CheckSuspended(binding, "Hiding the target without a pin");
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

            host.Location = new Point(host.Left - work.Width / 10, host.Top + work.Height / 12);
            Until(() => HangingAt(ScarfAnchor(host)), "The scarf moves horizontally and vertically with the host");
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
            host.Top = top;
            Until(() => HangingAt(ScarfAnchor(host)), "Moving down restores the full knot above the edge");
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
            CheckSuspended(binding, "Minimizing the target");
            host.WindowState = FormWindowState.Normal;
            CheckResumed(host, binding, "Restoring the minimized target");
            Check(State.hasHome && new Point(State.homeX, State.homeY) == home, "Suspension keeps the original pin");
            CompanionCommand("inviteCompanion");
            SelectPet(Member(1));
            Check(!WindowSnapOption().Checked && !Profile(pet).windowSnapEnabled,
                "An invited pet starts with its own preference, independent of the primary pet");
            menu.Close();
            Command("调整大小", "&1");
            scale = Profile(pet).scale;
            ClickRow(WindowSnapOption());
            frame = VisibleFrame(host);
            Point guestEdge = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
            DragFeetTo(guestEdge);
            Until(() => HangingAt(guestEdge), "A second pet can hang on the same window");
            var primary = Member(0);
            object guestBinding = Read<object>("windowSupport");
            host.WindowState = FormWindowState.Minimized;
            CheckSuspended(guestBinding, "Minimizing a shared target");
            Until(() => !primary.Visible && Field<object>(primary, "windowSupport") == binding &&
                Field<object>(primary, "landingFlight") == null, "The primary waits independently on the same target");
            host.WindowState = FormWindowState.Normal;
            Until(() => primary.Visible && HangingAt(guestEdge) && Read<object>("windowSupport") == guestBinding,
                "Restoring the shared target brings both pets back");
            host.Top -= 28;
            guestEdge.Y -= 28;
            Until(delegate {
                Point anchor = ScarfAnchor(host);
                Point primaryFeet = CompanionFeet(primary);
                return HangingAt(guestEdge) && Field<object>(primary, "windowSupport") != null &&
                    Math.Abs(primaryFeet.X - anchor.X) <= 2 && primaryFeet.Y == anchor.Y + 38 * Profile(primary).scale;
            }, "Different-sized pets track their own anchors on a shared window");
            ClickRow(WindowSnapOption());
            Check(!OnWindow && !Profile(pet).windowSnapEnabled, "A guest can turn off snapping by itself");
            SelectPet(primary);
            Check(HangingAt(ScarfAnchor(host)) && State.windowSnapEnabled, "A guest changing its preference does not release the primary pet");
            host.Hide();
            CheckSuspended(binding, "Hiding the target before it closes");
            host.Close();
            CheckHomeAfterLoss(home, "Closing an already hidden target");
            CloseTestCompanions();
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
