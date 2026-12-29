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

    static ToolStripMenuItem WindowSnapOption() { return ScarfRow("windowSnap"); }
    static ToolStripMenuItem WindowPinOption() { return ScarfRow("windowPin"); }
    static ToolStripMenuItem ScarfRow(string name)
    {
        var item = MenuRow("hangingScarf", name);
        if (!item.Available || !item.Enabled) throw new Exception("Unavailable scarf command " + name);
        return item;
    }

    static void SetNewPetWindowDefaults(bool snap, bool pin)
    {
        var previous = PetConfig.Load(root);
        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav外观与声音", true).Single()).PerformClick();
            Check(new[] { "defaultWindowSnapEnabled", "defaultWindowPinEnabled", "scarfGradient", "scarfSecondsPerStep" }
                .All(key => dialog.Controls.Find(key, true).Length == 0), "Appearance no longer duplicates scarf settings");
            ((Button)dialog.Controls.Find("nav围巾设置", true).Single()).PerformClick();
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
        SlideOnPinnedHost(host);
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
        if (Pose != "windowHangLeft:1" && Pose != "windowHangRight:0" &&
            Pose != "windowHangUp:0" && Pose != "windowHangPressed:2") return false;
        // The scarf crosses the visible top edge at column 16, row 7.
        int outline = Preference<bool>(pet, "ScarfOutlined") ? scale : 0;
        return pet.Top == top - outline && new InkFrame(pet).HasInk(new Point(Feet.X, anchor.Y));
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

    static void CheckWindowDrop(Point start, string reason)
    {
        Until(() => pet.Visible && !OnWindow && Pose.StartsWith("windowFalling:0"),
            reason + " starts the PLAT fall", 900);
        Rectangle falling = new InkFrame(pet).bounds;
        Check(work.Contains(falling) && falling.Width == 38 * scale && falling.Height == 50 * scale,
            reason + " keeps all falling pixels visible at " + scale + "x");
        Check(Read<object>("landingFlight") == null &&
            Math.Abs(Read<ActionPlayback>("animation").totalSeconds - 2d / 30) < .00001 && !Read<bool>("playingSound"),
            reason + " pauses for two ticks without flying or playing a sound");
        Until(() => Preference<Point>(pet, "Feet").Y > start.Y, reason + " starts moving down promptly", 300);
        Point moving = Preference<Point>(pet, "Feet");
        Check(moving.X == start.X && moving.Y <= work.Bottom && Read<object>("landingFlight") == null,
            reason + " descends vertically");
        Until(() => Pose.StartsWith("windowSplat:0"), reason + " reaches the ground", 12000);
        Rectangle ink = new InkFrame(pet).bounds;
        Check(Preference<Point>(pet, "Feet") == new Point(start.X, work.Bottom) &&
            work.Contains(ink) && ink.Bottom == work.Bottom && ink.Width == 47 * scale && ink.Height == 15 * scale &&
            Read<ActionPlayback>("animation").totalSeconds == 2 && Read<object>("landingFlight") == null,
            reason + " holds the complete 60-tick PLAT splat above the taskbar");
        Check(!Read<bool>("playingSound") && Double.IsNegativeInfinity(Read<double>("lastWindowSplatSound")),
            reason + " respects sound settings");
    }

    static void CheckHomeAfterLoss(Point start, Point home, string reason)
    {
        CheckWindowDrop(start, reason);
        Until(() => Read<object>("landingFlight") != null, reason + " flies back after the splat");
        Until(() => Read<object>("landingFlight") == null && Feet == home,
            reason + " takes the pet back to its pin at " + home, 10000);
        Check(State.windowSnapEnabled && State.hasHome && new Point(State.homeX, State.homeY) == home,
            reason + " preserves the snap preference and the original pin");
    }

    static Form FallTarget()
    {
        var host = new Form { Text = "Window fall target", StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None, Bounds = new Rectangle(work.Left + work.Width / 8,
                work.Top + work.Height / 4, work.Width * 3 / 4, work.Height / 3) };
        host.Show();
        return host;
    }

    static void CheckUnpinnedFall()
    {
        using (Form target = FallTarget())
        {
            DropOnWindow(target);
            Point start = Feet;
            var config = Read<PetConfig>("config");
            bool? playSolo = config.ambient.playSolo;
            var favorites = Profile(pet).favoriteAnimations;
            bool added = !favorites.Contains("wave");
            if (added) favorites.Add("wave");
            var scheduler = Read<IdleScheduler>("scheduler");
            scheduler.SetFavorites(favorites);
            config.ambient.playSolo = true;
            scheduler.DeferAmbient(-100000);
            FleetAction(pet, "StartWindowLong");
            Until(() => Pose.StartsWith("windowLong:"), "An active long pose can lose its host");
            target.Close();
            CheckWindowDrop(start, "Closing a visible window without a home");
            Check(Read<object>("windowLongAt") == null && Read<string>("longSurfaceKey") == null,
                "Host loss discards the temporary pose and restores the original horizontal origin");
            Pump(300);
            Check(Pose.StartsWith("windowSplat:0") && scheduler.NextAmbientAt < 0,
                "An overdue automatic favorite cannot interrupt the drop or splat");
            config.ambient.playSolo = playSolo;
            if (added) favorites.Remove("wave");
            scheduler.SetFavorites(favorites);
            Until(() => Read<string>("action") == "whiteIdle" && Feet == new Point(start.X, work.Bottom),
                "Without a home the white pet resumes at the impact point");
            Check(!State.hasHome && State.windowSnapEnabled && Read<object>("landingFlight") == null,
                "A fall never invents a home or turns off attachment");
        }
    }

    static void CheckInterruptedFall(Point home)
    {
        using (Form target = FallTarget())
        {
            DropOnWindow(target);
            Mouse(0x201, 1, 18, 28);
            target.Close();
            Pump(250);
            Check(OnWindow && Pose.StartsWith("windowHang"), "A held pet waits for the drag even if its host closes");
            Mouse(0x200, 1, 48, 73);
            Mouse(0x202, 0, 18, 28);
            Point dropped = Feet;
            Pump(700);
            Check(!OnWindow && !Pose.StartsWith("window") && Feet == dropped,
                "Dragging the held pet away avoids a delayed fall");
        }
        foreach (bool recall in new[] { false, true })
        using (Form target = FallTarget())
        {
            DropOnWindow(target);
            target.Close();
            Until(() => Pose.StartsWith("windowFalling:0"), "The fall can be interrupted");
            if (recall) Move("回到固定落点");
            else DragBy(30, 45);
            Point destination = recall ? home : Feet;
            Until(() => Feet == destination && Read<object>("landingFlight") == null, "The interruption owns the landing", 10000);
            Pump(750);
            Check(!OnWindow && Feet == destination && !Pose.StartsWith("window") &&
                State.hasHome && Double.IsNegativeInfinity(Read<double>("lastWindowSplatSound")),
                (recall ? "Recall" : "Dragging") + " cancels the fall and its pending sound");
        }
    }

    static void CheckWindowLandings(Point home)
    {
        // The rows are deliberately not in z-order. A late paint will cross
        // the hidden, missed, near and far edges in the same update.
        Command("调整大小", work.Height >= 660 ? "&5" : "&2");
        scale = Profile(pet).scale;
        ClickRow(WindowPinOption());
        using (var near = FallTarget())
        using (var far = FallTarget())
        using (var hidden = FallTarget())
        using (var cover = FallTarget())
        using (var side = FallTarget())
        using (var source = FallTarget())
        {
            int x = ScarfAnchor(source).X;
            int start = VisibleFrame(source).Top + 38 * scale;
            int gap = (work.Bottom - start) / 8;
            near.Top = start + 4 * gap;
            far.Top = start + 6 * gap;
            hidden.Top = start + gap;
            hidden.Height = gap;
            cover.SetBounds(x - 60, start - 12, 120, 2 * gap + 12);
            side.SetBounds(x + 1, start + 3 * gap, 180, 100);
            DropOnWindow(source);
            Point grip = Feet;
            Check(grip.Y == start && HostPinned(source) && !HostPinned(near),
                "Only the original hanging host is pinned");
            source.Close();
            Until(() => Read<string>("action") == "window-fall", "The hanging pet starts falling toward other windows");
            var timer = Read<System.Windows.Forms.Timer>("timer");
            timer.Stop();
            try
            {
                Pump(750 + (work.Bottom - start) * 1000 / (450 * scale));
                FleetAction(pet, "TickAnimation");
            }
            finally { timer.Start(); }
            Point hit = new Point(grip.X, VisibleFrame(near).Top);
            Check(Preference<bool>(pet, "StandingOnWindow") && Read<string>("action") == "window-splat" &&
                Preference<Point>(pet, "Feet") == hit && new InkFrame(pet).bounds.Bottom == hit.Y,
                "A late update catches the first exposed top at the feet, skipping covered and off-axis windows");
            Check(!HostPinned(near) && State.windowPinEnabled && State.windowSnapEnabled &&
                !Preference<bool>(pet, "HangingFromWindow"), "Landing does not pin the supporting window or change preferences");
            side.Hide();
            near.Location = new Point(near.Left + 24, near.Top - 7);
            hit.Offset(24, -7);
            Until(() => Preference<Point>(pet, "Feet") == hit && new InkFrame(pet).bounds.Bottom == hit.Y,
                "A moving window carries the impact pose along its top");
            Until(() => Read<string>("action") == "whiteIdle" && Feet == hit && new InkFrame(pet).bounds.Bottom == hit.Y,
                "After the splat the pet stands with its feet on the window");
            Pump(350);
            Check(Preference<bool>(pet, "StandingOnWindow") && Feet == hit && Read<object>("landingFlight") == null &&
                State.hasHome && new Point(State.homeX, State.homeY) == home,
                "A saved home is preserved without pulling a standing pet away");
            Check(WindowSnapOption().ShortcutKeyDisplayString == "站在窗沿", "The menu distinguishes a landing from hanging");
            menu.Close();
            near.Width -= 80;
            Until(() => Feet.Y == VisibleFrame(near).Top && Math.Abs(Feet.X - ScarfAnchor(near).X) <= 1,
                "Standing tracks the same horizontal fraction after a resize");
            ClickBody();
            Check(!Pose.StartsWith("windowHang"), "A standing pet does not show the stepped-on scarf pose");
            Until(() => Read<string>("action") == "wave" && Preference<bool>(pet, "StandingOnWindow"),
                "The ordinary standing interaction keeps the support");
            int nextX = Feet.X;
            near.WindowState = FormWindowState.Minimized;
            Until(() => pet.Visible && !OnWindow && Read<string>("action") == "window-fall",
                "Minimizing a supporting ledge releases the pet, even during a gesture");
            Until(() => Read<string>("action") == "window-splat" && Preference<bool>(pet, "StandingOnWindow") &&
                Preference<Point>(pet, "Feet") == new Point(nextX, VisibleFrame(far).Top),
                "The next visible ledge stops the second fall", 6000);
            Point second = Preference<Point>(pet, "Feet");
            far.Close();
            CheckHomeAfterLoss(second, home, "Closing the last ledge during impact");
        }
        using (var ledge = FallTarget())
        using (var source = FallTarget())
        {
            source.Top = work.Top;
            ledge.Top = work.Top + AssetBank.Ground * scale + 2;
            DropOnWindow(source);
            source.Close();
            Until(() => Preference<bool>(pet, "StandingOnWindow") && Pose.StartsWith("windowSplat:") &&
                new InkFrame(pet).bounds.Bottom == VisibleFrame(ledge).Top,
                "An edge only two pixels below the feet catches a fall near the monitor top");
            DragBy(25, 70 * scale);
            Point release = Feet;
            ledge.Close();
            Pump(350);
            Check(!OnWindow && Feet == release && Read<string>("action") == "whiteIdle",
                "Dragging out of a window impact removes its host subscription");
        }
        ClickRow(WindowPinOption());
        Command("调整大小", "&1");
        scale = Profile(pet).scale;
        DragFeetTo(home);
    }

    static void CheckSharedFall()
    {
        using (Form target = FallTarget())
        {
            PetWindow first = Member(0), second = Member(1);
            SelectPet(first);
            Command("调整大小", "&2");
            scale = Profile(pet).scale;
            DropOnWindow(target);
            int firstX = Feet.X;
            SelectPet(second);
            Command("调整大小", "&2");
            scale = Profile(pet).scale;
            Rectangle frame = VisibleFrame(target);
            Point anchor = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
            DragFeetTo(anchor);
            Until(() => HangingAt(anchor), "Both pets hang on the same window before it closes");
            int secondX = Feet.X;
            target.Close();
            Until(() => Field<string>(first, "action") == "window-fall" && Field<string>(second, "action") == "window-fall",
                "Both pets lose support together");
            Until(() => Field<string>(first, "action") == "window-splat" && Field<string>(second, "action") == "window-splat",
                "Both pets reach the ground", 12000);
            Check(firstX != secondX && Preference<Point>(first, "Feet") == new Point(firstX, work.Bottom) &&
                Preference<Point>(second, "Feet") == new Point(secondX, work.Bottom),
                "Pets sharing a window keep their separate horizontal anchors");
            // Exercise cue arbitration without playing audio on the user's speakers.
            var claim = typeof(PetWindow).GetMethod("ClaimWindowSplatSound", BindingFlags.NonPublic | BindingFlags.Instance);
            Check((bool)claim.Invoke(first, null) && !(bool)claim.Invoke(second, null),
                "Simultaneous splats share one impact sound");
        }
    }

    static void CheckLargeGhostFall(Point home)
    {
        Command("调整大小", "&8");
        scale = Profile(pet).scale;
        using (Form target = FallTarget())
        {
            Point edge = ScarfAnchor(target);
            target.Left += work.Left + AssetBank.Center * scale - edge.X;
            target.Top += work.Bottom - 40 * scale - edge.Y;
            DropOnWindow(target);
            NamedCommand("appearance", "ghostMode");
            PetConfig config = Read<PetConfig>("config");
            config.sceneSoundsEnabled = config.muteGhostSounds = true;
            Point start = Feet;
            target.Close();
            CheckWindowDrop(start, "Closing a low, left-edge window with a muted ghost");
            config.sceneSoundsEnabled = false;
            OpenSoloTrayMenu();
            NamedCommand("appearance", "ghostMode");
            Until(() => Read<string>("action") == "blackIdle" && !Read<bool>("clickThrough"),
                "Recovery restores the original black form", 10000);
            Check(State.homeX == home.X && State.homeY == home.Y && State.form == "black",
                "The black pet keeps its saved pin and form");
        }
        Command("调整大小", "&2");
        scale = Profile(pet).scale;
    }

    [DllImport("user32.dll")] static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
    static void SlideOnPinnedHost(Form host)
    {
        Point start = Feet;
        object original = Read<object>("windowSupport");
        Mouse(0x201, 1, 18, 28);
        Mouse(0x200, 1, 18 + 55, 28 + 4);
        Pump(70);
        Check(OnWindow && Read<object>("windowSupport") == original && HostPinned(host) &&
            Read<bool>("slidingOnWindow") && Feet == new Point(start.X + 55, start.Y) &&
            Read<Form>("snapPreview") == null, "Horizontal movement slides a pinned grip without detaching or previewing");
        Mouse(0x202, 0, 18, 28 + 4);
        Check(Read<object>("windowSupport") == original && !pet.Capture && !Read<ClickTracker>("clicks").Pending &&
            HostPinned(host) && !Read<bool>("slidingOnWindow"), "Slide ends without a click, rebind or unpin");
        host.Left += 19;
        Until(() => Feet.X == start.X + 55 + 19, "Window tracking uses the new relative anchor");
        host.Left -= 19;
        Until(() => Feet.X == start.X + 55, "Returning the host preserves the new grip");
        DragBy(-55, 0);
        Check(Feet == start && Read<object>("windowSupport") == original && HostPinned(host),
            "A second slide returns to the original position");
        Point knot = new Point(start.X, start.Y - 38 * scale);
        Point press = pet.PointToClient(knot);
        Mouse(0x201, 1, press.X, press.Y);
        Mouse(0x200, 1, press.X, press.Y + 80);
        Check(Feet == start && Read<bool>("slidingOnWindow") && Read<object>("windowSupport") == original,
            "A vertical left drag from the knot stays attached even after crossing the body");
        Rectangle edge = VisibleFrame(host);
        Point outside = pet.PointToClient(new Point(edge.Right + 90, knot.Y + 90));
        Mouse(0x200, 1, outside.X, outside.Y);
        Check(Feet.X == edge.Right - 22 * scale && Feet.Y == start.Y && HostPinned(host) &&
            Read<Form>("snapPreview") == null, "Dragging the knot beyond the host clamps to the same edge");
        Point back = pet.PointToClient(new Point(knot.X, knot.Y - 70));
        Mouse(0x202, 0, back.X, back.Y);
        Check(Feet == start && Read<object>("windowSupport") == original && !pet.Capture &&
            !Read<ClickTracker>("clicks").Pending, "Reversing a knot slide and releasing away from the edge does not lift or click");
    }

    static void RightDrop(Form host)
    {
        var clicks = Read<ClickTracker>("clicks");
        bool pin = State.windowPinEnabled;
        Point edge = ScarfAnchor(host);
        Point target = new Point(edge.X, edge.Y + 2);
        Mouse(0x204, 2, 18, 28);
        Mouse(0x205, 0, 18 + target.X - Feet.X, 28 + target.Y - Feet.Y);
        Check(Feet == target && !OnWindow && !menu.Visible && !clicks.Pressed && !clicks.Pending &&
            State.windowSnapEnabled && State.windowPinEnabled == pin,
            "Quick right drop directly on a ledge skips snapping, menu and pending click");

        Mouse(0x204, 2, 18, 28);
        Mouse(0x200, 2, 18, 64);
        Check(clicks.Dragged && Feet.Y == target.Y + 36 && Read<Form>("snapPreview") == null,
            "Right drag lifts and moves the pet without a snap preview");
        Mouse(0x205, 0, 18, 28 - 36);
        Check(Feet == target && !menu.Visible && !OnWindow && !clicks.Pending,
            "Returning to the start on release is still a right drag");

        Mouse(0x204, 2, 18, 28);
        Mouse(0x200, 2, 18, 64);
        pet.Capture = false;
        Mouse(0x205, 0, 18, 28);
        Check(Feet.Y == target.Y + 36 && !clicks.Pressed && !menu.Visible && !OnWindow,
            "Losing capture cannot turn a right drag into a menu click");
        Mouse(0x204, 2, 18, 28);
        Mouse(0x205, 0, 19, 28);
        Check(menu.Visible && !clicks.Pending && Feet.Y == target.Y + 36,
            "A slight tremor still opens the menu after a right drag");
        menu.Close();
    }

    static void ShiftDrop(Form host)
    {
        byte[] keys = new byte[256];
        if (!GetKeyboardState(keys)) throw new Exception("Cannot read modifier keys");
        Point edge = ScarfAnchor(host);
        Point target = new Point(edge.X, edge.Y + 2);
        bool pin = State.windowPinEnabled;
        Mouse(0x201, 1, 18, 28);
        Mouse(0x200, 1, 18 + target.X - Feet.X, 28 + target.Y - Feet.Y);
        Until(() => Read<Form>("snapPreview") != null, "A left drag previews a valid window edge");
        var preview = Read<Form>("snapPreview");
        Check(preview.Visible && preview.Left + 7 * scale == edge.X && preview.Top + 7 * scale == edge.Y &&
            !OnWindow && !HostPinned(host), "Preview aligns its knot with the future grip without pinning");
        try
        {
            byte[] shift = (byte[])keys.Clone();
            shift[(int)Keys.ShiftKey] = 128;
            if (!SetKeyboardState(shift)) throw new Exception("Cannot set modifier keys");
            FleetAction(pet, "TickSnapPreview");
            Check(preview.IsDisposed && Read<Form>("snapPreview") == null, "Shift hides the marker without pointer movement");
            SetKeyboardState(keys);
            FleetAction(pet, "TickSnapPreview");
            Check(Read<Form>("snapPreview") != null, "Letting go of Shift restores the current preview");
            SetKeyboardState(shift);
            Mouse(0x202, 0, 18, 28);
        }
        finally { SetKeyboardState(keys); }
        Check(!OnWindow && Feet == target && Read<Form>("snapPreview") == null && State.windowSnapEnabled && State.windowPinEnabled == pin,
            "Shift at release skips a single attachment and preserves both preferences");
        DragBy(0, 36);
        DropOnWindow(host);
    }

    sealed class WindowDice : Random
    {
        internal int result = 9, rolls;
        public override int Next(int maxValue)
        {
            if (maxValue != 10) return base.Next(maxValue);
            rolls++;
            return result;
        }
    }

    static void CheckScarfPoses(Form host, string form)
    {
        Point edge = ScarfAnchor(host);
        var field = typeof(PetWindow).GetField("random", BindingFlags.Instance | BindingFlags.NonPublic);
        Random original = (Random)field.GetValue(pet);
        var dice = new WindowDice();
        field.SetValue(pet, dice);
        Check(Profile(pet).form == form, "Testing the hanging poses in " + form);
        pointer = new Point(edge.X + 80 * scale, edge.Y + 40 * scale);
        Until(() => Pose == "windowHangRight:0" && HangingAt(edge), form + " looks right at the cursor", 350);
        pointer.Y = edge.Y;
        Until(() => Pose == "windowHangUp:0" && HangingAt(edge), form + " looks up to the upper right", 350);
        pointer.X = edge.X - 80 * scale;
        Pump(60);
        Check(Pose == "windowHangUp:0", form + " keeps the same upward head on the upper left");
        pointer.Y = Preference<Point>(pet, "LogicalLocation").Y + 32 * scale;
        Pump(60);
        Check(Pose == "windowHangUp:0", form + " holds the previous head at eye level");
        pointer.Y = edge.Y + 40 * scale;
        Until(() => Pose == "windowHangLeft:1" && HangingAt(edge), form + " looks left at the cursor", 350);
        ClickBody();
        Until(() => Pose == "windowHangPressed:2" && HangingAt(edge), form + " reacts immediately on release", 150);
        pointer = new Point(edge.X + 80 * scale, edge.Y + 40 * scale);
        Pump(250);
        Check(Pose == "windowHangPressed:2" && HangingAt(edge), form + " holds the pressed pose despite cursor motion");
        Until(() => Pose == "windowHangRight:0" && HangingAt(edge),
            form + " resumes looking at the cursor after the brief press", 350);
        Until(() => dice.rolls == 1 && Read<object>("windowLongAt") == null, "A normal single rolls once and misses");
        dice.result = 0;
        Point grip = Feet;
        ClickBody();
        Check(dice.rolls == 1, "A possible double click never rolls early");
        Until(() => Pose == "windowLong:32:32", "Roll zero starts the full horizontal pose", 3000);
        Check(new InkFrame(pet).bounds.Width == 99 * scale, "Both ends extend 32 art pixels in the held pose");
        Check(new InkFrame(pet).HasInk(edge) && Preference<Point>(pet, "Feet") == grip &&
            !Read<bool>("playingSound"), "A stretched pet stays anchored and honors muted sound");
        ClickBody();
        pointer = work.Location;
        Until(() => Pose == "windowHangUp:0" && HangingAt(edge), "The animation resumes the current gaze");
        Check(dice.rolls == 2 && Read<string>("longSurfaceKey") == null,
            "Clicks during the pose do not queue another draw and the transient frame is released");
        field.SetValue(pet, original);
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
        settings["desktopOnly"] = false;
        settings["gameFramesPerSecond"] = 30;
        settings["sceneSoundsEnabled"] = false;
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
            Check(State.windowSnapEnabled, "Scarf settings save the per-pet snapping preference");
            RightDrop(host);
            ShiftDrop(host);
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

            host.Hide();
            CheckUnpinnedFall();
            DragFeetTo(home);
            Move("把这里设为固定落点");
            CheckInterruptedFall(home);
            CheckWindowLandings(home);
            host.Show();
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
            DropOnWindow(host);
            ClickBody(); ClickBody();
            Check(!OnWindow && Read<object>("windowLongAt") == null, "A hanging double click detaches without the Easter egg");
            Until(() => Read<string>("action") == "blackIdle", "Switching to the black form finishes", 6000);
            DropOnWindow(host);
            CheckScarfPoses(host, "black");
            CheckLargeGhostFall(home);
            DropOnWindow(host);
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
                Point primaryFeet = Preference<Point>(primary, "Feet");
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
            Point lastGrip = Feet;
            host.Close();
            CheckHomeAfterLoss(lastGrip, home, "Closing an already hidden target");
            CheckWindowPinOrder();
            CheckSharedFall();
            CloseTestCompanions();
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
