using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using RalseiPet;

// Keep every test HWND, menu and simulated gesture on an inactive Windows desktop.
// No SwitchDesktop call is needed to render a layered window or pump its messages.
internal static class FleetCheck
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr attributes);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int size;
        public string reserved, desktop, title;
        public int x, y, width, height, columns, rows, fill, flags;
        public short show, reservedSize;
        public IntPtr reservedData, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr process, thread; public int id, threadId; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes,
        bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfo startup, out ProcessInfo info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr process, out int code);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);

    [STAThread]
    static int Main(string[] args)
    {
        IntPtr desktop = IntPtr.Zero;
        try
        {
            if (args.Length >= 3 && args[2] == "--private-desktop")
            {
                // These suites initialize WinForms themselves. Keep the complete action list.
                if (args[1] == "movement" || args[1] == "chapters")
                    return MovementCheck.Main(args.Take(2).Concat(args.Skip(3)).ToArray());
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                if (args[1] == "interaction") MovementCheck.TestInteractions(args[0]);
                else if (args[1] == "solo") MovementCheck.TestModeSwitch(args[0]);
                else if (args[1] == "through") MovementCheck.TestClickThrough(args[0]);
                else if (args[1] == "ghost") MovementCheck.TestGhost(args[0]);
#if FAVORITES_CHECK
                else if (args[1] == "favorites") MovementCheck.TestFavorites(args[0]);
#endif
#if GALLERY_CHECK
                else if (args[1] == "gallery") MovementCheck.TestGallery(args[0]);
#endif
#if RECOVERY_CHECK
                else if (args[1] == "recovery") MovementCheck.TestRecovery(args[0]);
#endif
#if PERFORMANCE_CHECK
                else if (args[1] == "performance") MovementCheck.TestPerformance(args[0]);
#endif
#if SCARF_CHECK
                else if (args[1] == "scarf") MovementCheck.TestScarf(args[0]);
#endif
#if WINDOW_CHECK
                else if (args[1] == "window") MovementCheck.TestWindowSupport(args[0]);
#endif
#if DESKTOP_CHECK
                else if (args[1] == "desktop") MovementCheck.TestDesktopLayer(args[0]);
#endif
#if STARTUP_CHECK
                else if (args[1] == "startup") MovementCheck.TestStartupSettings(args[0]);
#endif
#if VOLUME_CHECK
                else if (args[1] == "volume") MovementCheck.TestVolume(args[0]);
#endif
#if SOCIAL_CHECK
                else if (args[1] == "social") MovementCheck.TestSocial(args[0]);
#endif
                else MovementCheck.TestFleet(args[0], args.Length == 4 ? args[3] : "");
                return 0;
            }
            string desktopName = "RalseiFleet-" + Guid.NewGuid().ToString("N");
            desktop = CreateDesktop(desktopName, IntPtr.Zero, IntPtr.Zero, 0, 0x1ff, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
            var startup = new StartupInfo { size = Marshal.SizeOf(typeof(StartupInfo)), desktop = desktopName };
            ProcessInfo info;
            string runner = typeof(FleetCheck).Assembly.Location;
            var command = new StringBuilder("\"" + runner + "\" \"" + args[0] + "\" " + args[1] + " --private-desktop");
            // verify_movement.ps1 restricts each action to letters, digits or underscores.
            foreach (string action in args.Skip(2)) command.Append(' ').Append(action);
            if (!CreateProcess(runner, command, IntPtr.Zero, IntPtr.Zero, false, 0, IntPtr.Zero,
                AppDomain.CurrentDomain.BaseDirectory, ref startup, out info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                // Each chapter scene plays twice in full and three times to an interruption.
                uint minutes = args[1] == "chapters" ? 40U :
                    (args[1] == "interaction" || args[1] == "movement" || args[1] == "window") ? 4U : 2U;
                uint status = WaitForSingleObject(info.process, minutes * 60000U);
                if (status == 258)
                {
                    TerminateProcess(info.process, 1);
                    WaitForSingleObject(info.process, 5000);
                    throw new TimeoutException("The isolated " + args[1] + " test did not finish.");
                }
                int code;
                if (status != 0 || !GetExitCodeProcess(info.process, out code)) throw new Win32Exception(Marshal.GetLastWin32Error());
                return code;
            }
            finally { CloseHandle(info.thread); CloseHandle(info.process); }
        }
        catch (Exception ex) { MovementCheck.ReportFleetFailure(args[0], ex); return 1; }
        finally { if (desktop != IntPtr.Zero) CloseDesktop(desktop); }
    }
}

internal static partial class MovementCheck
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    static T Field<T>(PetWindow target, string name)
    {
        return (T)typeof(PetWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    static void SelectPet(PetWindow target)
    {
        pet = target;
        menu = PetMenuFor(target);
        scale = Field<PetState>(target, "saved").scale;
    }

    static PetWindow[] Pets()
    {
        return Application.OpenForms.OfType<PetWindow>().ToArray();
    }

    static ToolStripMenuItem CompanionManagementMenu()
    {
        if (!menu.Visible) { Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28); }
        if (!menu.Visible) throw new Exception("Companion menu did not open on " + pet.Text);
        var group = menu.Items["companionManagement"] as ToolStripMenuItem;
        if (group == null) throw new Exception("Missing companion management menu");
        group.ShowDropDown();
        return group;
    }

    static void CompanionCommand(string name)
    {
        var row = CompanionManagementMenu().DropDownItems[name] as ToolStripMenuItem;
        if (row == null || !row.Enabled) throw new Exception("Unavailable companion command: " + name);
        var source = menu;
        row.PerformClick();
        if (!source.IsDisposed) source.Close();
        Application.DoEvents();
    }

    static PetState Profile(PetWindow member) { return Field<PetState>(member, "saved"); }
    static T Preference<T>(PetWindow member, string name)
    {
        return (T)typeof(PetWindow).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(member, null);
    }
    static int Slot(PetWindow member) { return Field<int>(member, "companionSlot"); }
    static PetWindow Member(int slot) { return Pets().Single(p => Slot(p) == slot); }

    static Point CompanionFeet(PetWindow member)
    {
        int zoom = Profile(member).scale;
        return new Point(member.Left + AssetBank.Center * zoom, member.Top + AssetBank.Ground * zoom);
    }

    static Rectangle Body(PetWindow member)
    {
        int zoom = Profile(member).scale;
        return new Rectangle(member.Left, member.Top, AssetBank.BodyWidth * zoom, AssetBank.Ground * zoom);
    }

    static ToolStripMenuItem FleetMenu()
    {
        if (!menu.Visible) { Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28); }
        var fleet = (ToolStripMenuItem)menu.Items["fleetManagement"];
        if (!menu.Visible || fleet == null) throw new Exception("The fleet menu is unavailable");
        fleet.ShowDropDown();
        return fleet;
    }

    static void ClickRow(ToolStripMenuItem row)
    {
        if (row == null || !row.Enabled) throw new Exception("Fleet command unavailable: " + (row == null ? "(missing)" : row.Name));
        row.PerformClick();
        if (!menu.IsDisposed) menu.Close();
        Application.DoEvents();
    }

    static void FleetCommand(string name) { ClickRow((ToolStripMenuItem)FleetMenu().DropDownItems[name]); }

    static void SetFleetStyle(string style)
    {
        var choices = MenuRow("fleetFollowStyle");
        choices.ShowDropDown();
        ClickRow((ToolStripMenuItem)choices.DropDownItems["fleetFollowStyle" + style]);
    }

    static void ConfirmEndFleet(PetWindow owner, bool accept)
    {
        SelectPet(owner);
        var end = MenuRow("fleetManagement", "endFleet");
        ConfirmDialog(end, "清空编队", accept);
    }

    static void ToggleMember(PetWindow member)
    {
        SelectPet(member);
        int index = Array.IndexOf(FleetSlots(), Slot(member));
        if (index == 0 && FleetSlots().Length == 1) { ConfirmEndFleet(member, true); return; }
        if (!menu.Visible) MenuRow("identity");
        if (index == 0 || (index > 0 && Slot(member) == 0))
        {
            var members = MenuRow("fleetManagement", "fleetRoster");
            members.ShowDropDown();
            var row = members.DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Tag == member);
            row.ShowDropDown();
            ClickRow((ToolStripMenuItem)row.DropDownItems["leaveFleet"]);
        }
        else NamedCommand(index < 0 ? "joinFleet" : "leaveFleet");
    }


    static PetWindow[] ActivePets() { return Pets().Where(p => Profile(p).isFollowingMouse).ToArray(); }

    internal static void ReportFleetFailure(string report, Exception ex)
    {
        Json.WriteAtomic(report, new { passed = false, checks, error = ex.ToString() });
    }
    static int[] FleetSlots()
    {
        var property = typeof(PetWindow).GetProperty("FleetMembers", BindingFlags.NonPublic | BindingFlags.Instance);
        return ((IEnumerable<PetWindow>)property.GetValue(pet, null)).Select(Slot).ToArray();
    }

    static void CheckFleet(params int[] expected)
    {
        Check(FleetSlots().SequenceEqual(expected) && expected.OrderBy(n => n).SequenceEqual(ActivePets().Select(Slot).OrderBy(n => n)),
            "Fleet and active follow flags agree for ordered slots [" + String.Join(", ", expected) + "]");
    }

    static void OpenTestCompanions()
    {
        Open(() => pointer);
        SelectPet(Member(0));
    }

    static void CloseTestCompanions()
    {
        SelectPet(Member(0));
        Command("退出");
        Pump(40);
        Check(Pets().Length == 0, "Exit closes every pet window");
    }

    static void CheckSoloPath(PetWindow member)
    {
        SelectPet(member);
        SetFleetStyle("Path");
        var settings = Field<PetConfig>(member, "config").interaction;
        int zoom = Profile(member).scale;
        int radius = settings.followPathHorizontalDistance * zoom;
        Point center = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        var directions = new[] { new Point(1, 0), new Point(0, 1), new Point(-1, -1) };
        foreach (Point direction in directions)
        {
            pointer = new Point(center.X - 110 * direction.X, center.Y - 110 * direction.Y);
            Pump(180);
            pointer = center;
            int side = direction.X < 0 ? 1 : -1;
            Until(delegate
            {
                Point feet = CompanionFeet(member);
                return feet.X == center.X + side * radius &&
                    Math.Abs(feet.Y - center.Y - (20 + settings.followPathVerticalOffset) * zoom) <=
                        Math.Ceiling(settings.followPathBobAmplitude * zoom);
            }, "A lone path follower keeps a horizontal slot after pointer travel " + direction);
        }
    }

    static int NearestGap(Rectangle a, Rectangle b)
    {
        int dx = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
        int dy = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return Math.Max(dx, dy);
    }

    static bool Separated(PetWindow[] group, int gap)
    {
        for (int i = 0; i < group.Length; i++)
            for (int j = 0; j < i; j++)
                if (Body(group[i]).IntersectsWith(Body(group[j])) || NearestGap(Body(group[i]), Body(group[j])) < gap) return false;
        return true;
    }

    static void CheckChain(PetWindow first, PetWindow middle, PetWindow tail)
    {
        var three = new[] { first, middle, tail };
        SetFleetStyle("Direct");
        pointer = new Point(work.Left + work.Width / 2 - 260, work.Top + work.Height / 2);
        Pump(750);
        pointer = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Until(() => ClearInk(three), "Normal fleet members hold loose, separate spaces near the cursor", 12000);
        SetFleetStyle("Spring");
        Pump(1600);
        SelectPet(middle);
        Point anchor = CompanionFeet(middle);
        Point headBefore = CompanionFeet(first), tailBefore = CompanionFeet(tail);
        int shift = anchor.X < work.Left + work.Width / 2 ? 170 : -170;
        Mouse(0x201, 1, 18, 28);
        try
        {
            Mouse(0x200, 1, 18 + shift, 28);
            Check(CompanionFeet(middle).X == anchor.X + shift, "The middle link can be held away from the stationary cursor");
            Until(() => (CompanionFeet(tail).X - tailBefore.X) * Math.Sign(shift) > 45 &&
                Math.Abs(CompanionFeet(first).X - headBefore.X) < 20,
                "Moving the middle link draws its successor along while the head stays with the cursor", 7000);
        }
        finally { Mouse(0x202, 0, 18, 28); }
        SelectPet(first);
    }


    sealed class InkFrame
    {
        readonly bool[] pixels;
        readonly int columns, zoom;
        readonly Point origin;
        internal readonly Rectangle bounds;

        internal InkFrame(PetWindow pet)
        {
            var surfaces = Field<System.Collections.IDictionary>(pet, "surfaces");
            object surface = surfaces[Field<string>(pet, "shownKey")];
            var t = surface.GetType();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            // Static frames use a sprite mask. Dynamic frames use a screen-pixel
            // hit test so that decorations can be drawn without receiving clicks.
            pixels = (bool[])t.GetField("ink", flags).GetValue(surface);
            zoom = pixels == null ? 1 : (int)t.GetField("scale", flags).GetValue(surface);
            origin = pet.Location;
            columns = (int)t.GetField("width", flags).GetValue(surface) / zoom;
            if (pixels == null)
            {
                int height = (int)t.GetField("height", flags).GetValue(surface);
                var hasInk = (Func<int, int, bool>)Delegate.CreateDelegate(typeof(Func<int, int, bool>),
                    surface, t.GetMethod("ContainsInk", flags | BindingFlags.Public));
                pixels = new bool[columns * height];
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < columns; x++) pixels[y * columns + x] = hasInk(x, y);
            }
            int left = columns, right = 0, top = pixels.Length / columns, bottom = 0;
            for (int n = 0; n < pixels.Length; n++)
                if (pixels[n])
                {
                    left = Math.Min(left, n % columns); right = Math.Max(right, n % columns + 1);
                    top = Math.Min(top, n / columns); bottom = Math.Max(bottom, n / columns + 1);
                }
            bounds = Rectangle.FromLTRB(origin.X + left * zoom, origin.Y + top * zoom, origin.X + right * zoom, origin.Y + bottom * zoom);
        }
        internal bool HasInk(Point p)
        {
            if (!bounds.Contains(p)) return false;
            return pixels[(p.Y - origin.Y) / zoom * columns + (p.X - origin.X) / zoom];
        }
        internal bool Overlaps(InkFrame other)
        {
            Rectangle overlap = Rectangle.Intersect(bounds, other.bounds);
            for (int y = overlap.Top; y < overlap.Bottom; y++)
                for (int x = overlap.Left; x < overlap.Right; x++)
                {
                    Point p = new Point(x, y);
                    if (HasInk(p) && other.HasInk(p)) return true;
                }
            return false;
        }
    }

    static bool ClearInk(PetWindow[] group)
    {
        if (group.Any(p => String.IsNullOrEmpty(Field<string>(p, "shownKey")))) return false;
        var ink = group.Select(p => new InkFrame(p)).ToArray();
        for (int i = 0; i < ink.Length; i++)
        {
            if (!work.Contains(ink[i].bounds)) return false;
            for (int j = 0; j < i; j++)
                if (ink[i].Overlaps(ink[j])) return false;
        }
        return true;
    }

    static Point MouseMenuRow(ToolStripMenuItem row, Point? screenPoint = null)
    {
        var list = (ToolStripDropDown)row.Owner;
        Point p = screenPoint.HasValue ? list.PointToClient(screenPoint.Value) :
            new Point(row.Bounds.Left + row.Width / 2, row.Bounds.Top + row.Height / 2);
        if (!row.Enabled || !list.Visible || list.GetItemAt(p) != row)
            throw new Exception("Cannot click " + row.Name + " at " + p + ", row " + row.Bounds +
                ", menu " + list.Bounds + ", work area " + Screen.FromControl(list).WorkingArea);
        Point hit = list.PointToScreen(p);
        var coords = (IntPtr)((p.Y << 16) | (p.X & 65535));
        PostMessage(list.Handle, 0x200, IntPtr.Zero, coords);
        PostMessage(list.Handle, 0x201, (IntPtr)1, coords);
        PostMessage(list.Handle, 0x202, IntPtr.Zero, coords);
        Pump(100);
        return hit;
    }

    static void CheckRepeatInvitations(ToolStripMenuItem group)
    {
        int initial = Pets().Length;
        var fleet = FleetSlots();
        var invite = (ToolStripMenuItem)group.DropDownItems["inviteCompanion"];
        Point? hit = null;
        for (int count = initial + 1; count <= initial + 2; count++)
        {
            // Even near the screen edge the next click must hit the same command.
            hit = MouseMenuRow(invite, hit);
            Check(group.Owner.Visible && group.DropDown.Visible && invite.Available && invite.Enabled &&
                invite.ShortcutKeyDisplayString == count + " / 64" && Pets().Length == count &&
                FleetSlots().SequenceEqual(fleet), "Invitation keeps both menus open at " + count + " pets without changing the fleet" +
                " (menus=" + group.Owner.Visible + "/" + group.DropDown.Visible + ", pets=" + Pets().Length +
                ", counter=" + invite.ShortcutKeyDisplayString + ")");
        }
        if (initial == 1)
        {
            Check(!group.DropDownItems["switchToSolo"].Available, "The compact invitation popup keeps its original layout");
            group.HideDropDown();
            group.ShowDropDown();
        }
        var members = (ToolStripMenuItem)group.DropDownItems["companionMenus"];
        Check(members.Available && group.DropDownItems["switchToSolo"].Available &&
            group.DropDownItems["autoGreet"].Available && !group.DropDownItems["restoreCompanions"].Available,
            "The partner menu offers multiplayer controls after inviting");
        members.ShowDropDown();
        Check(members.DropDownItems.OfType<ToolStripMenuItem>().Select(row => row.Tag as PetWindow)
            .SequenceEqual(Pets().OrderBy(Slot)), "The open partner list includes both new companions in slot order");
        members.HideDropDown();
    }

    static void SendBackIndependent(int slot)
    {
        var guest = Member(slot);
        SelectPet(guest);
        var fleet = FleetSlots();
        var remaining = Pets().Where(p => p != guest).ToArray();
        var send = MenuRow("sendBackCompanion");
        Check(!fleet.Contains(slot) && send.Available && send.Enabled && send.Text == "送回这只（清除记录）(&D)" &&
            !menu.Items["leaveFleet"].Available, "Independent guest " + slot + " has a direct send-back command with a clear warning");
        MouseMenuRow(send);
        SelectPet(Member(0));
        Check(guest.IsDisposed && Pets().SequenceEqual(remaining) && FleetSlots().SequenceEqual(fleet),
            "Sending back guest " + slot + " removes only that window and leaves the fleet intact");
    }

    static void ExpectRole(PetWindow member, string identity, params string[] commands)
    {
        SelectPet(member);
        var header = MenuRow("identity");
        var rows = menu.Items.Cast<ToolStripItem>().Where(x => x.Available).ToArray();
        var visible = rows.Select(x => x is ToolStripSeparator ? "|" : x.Name);
        var expected = new[] { "identity", "dismissMenu", "|" }.Concat(commands).Concat(new[] {
            "|", "events", "favorites", "", "hangingScarf", "appearance", "|", "companionManagement" })
            .Concat(Field<PetConfig>(member, "config").showObsMenu ? new[] { "obsDisplay" } : new string[0])
            .Concat(new[] { "settings", "exitApplication" });
        Check(rows[0] == header && rows[1].Name == "dismissMenu" && rows[1].Text == "什么也不做" && rows[1].Enabled && !header.Enabled &&
            header.Text.StartsWith("伙伴" + Slot(member)) && header.Text.Contains(identity) && visible.SequenceEqual(expected),
            member.Text + " shows " + identity + " with " + String.Join(", ", visible));
        menu.Close();
    }

    static void CheckSendBackFleetTail()
    {
        ToggleMember(Member(3));
        ToggleMember(Member(0));
        SelectPet(Member(3));
        NamedCommand("addMembers", "inviteFleetMember");
        NamedCommand("addMembers", "inviteFleetMember");
        var guests = FleetSlots().Skip(2).Select(Member).ToArray();
        SelectPet(Member(0));
        var send = MenuRow("sendBackFleetTail");
        int y = send.Bounds.Top;
        foreach (var guest in guests.Reverse())
        {
            Check(send.Text.Contains("伙伴" + Slot(guest)), "Send-back identifies the current fleet tail");
            MouseMenuRow(send);
            Check(guest.IsDisposed && menu.Visible && send.Bounds.Top == y, "Send-back deletes the tail and keeps the command in place");
        }
        Check(!send.Enabled && send.Text.Contains("伙伴0") && MenuRow("removeFleetTail").Enabled,
            "At companion zero, send-back stops while removal remains available");
        menu.Close();
        SelectPet(Member(3));
        var remove = MenuRow("fleetManagement", "removeFleetTail");
        MouseMenuRow(remove);
        var submenuSend = (ToolStripMenuItem)remove.Owner.Items["sendBackFleetTail"];
        Check(!submenuSend.Enabled && submenuSend.Text.Contains("只剩队首"), "Send-back stops at the fleet head");
        menu.Close();
        TrayClick();
        NamedCommand("addMembers", "inviteFleetMember");
        var self = Member(FleetSlots().Last());
        SelectPet(self);
        TrayClick();
        MouseMenuRow(MenuRow("fleetManagement", "sendBackFleetTail"));
        Check(self.IsDisposed && FleetSlots().SequenceEqual(new[] {3}), "The tail can send itself back from its own management menu");
        ConfirmEndFleet(Member(3), true);
    }

    static void CheckRepeatTail(int[] expected)
    {
        SelectPet(Member(0));
        var tail = MenuRow("removeFleetTail");
        Check(tail.Available && tail.Enabled, "Companion zero can remove successive fleet tails");
        int y = tail.Bounds.Top;
        for (int n=expected.Length; n>1; --n)
        {
            Check(tail.Text.Contains("伙伴" + expected[n-1]),
                "The next removal names the current tail");
            MouseMenuRow(tail);
            if (!menu.Visible || tail.Bounds.Top != y || !FleetSlots().SequenceEqual(expected.Take(n-1)))
                throw new Exception("Removing successive tails moved the command, closed the menu, or removed the wrong member");
        }
        Check(!tail.Enabled && tail.Text.Contains("只剩队首") && Pets().Length >= expected.Length,
            "Repeated clicks stop before the head and reuse the same menu after its owner has left");
        PostMessage(menu.Handle, 0x100, (IntPtr)Keys.Escape, IntPtr.Zero);
        Until(() => !menu.Visible, "Escape closes the menu after repeat editing");

        SelectPet(Member(expected[0]));
        // Direct WM_RBUTTON messages omit Windows' normal activation before the
        // button reaches a different top-level pet. Complete that mouse step first.
        TrayClick();
        Pump(70);
        Check(menu.Visible, "The head's root menu remains visible before opening its add list");
        var group = (ToolStripMenuItem)menu.Items["addMembers"];
        group.ShowDropDown();
        Pump(70);
        string closeReason = "";
        group.DropDown.Closed += delegate(object sender, ToolStripDropDownClosedEventArgs e) {
            closeReason += " close " + e.CloseReason + " active " + GetActiveWindow() + " " + (Control.FromHandle(GetActiveWindow()) == null ? "" : Control.FromHandle(GetActiveWindow()).Text);
        };
        foreach (int slot in expected.Skip(1))
        {
            var row = group.DropDownItems.OfType<ToolStripMenuItem>().Single(x => x.Tag == Member(slot));
            int oldY = row.Bounds.Top;
            MouseMenuRow(row);
            if (!group.DropDown.Visible || !row.Checked || row.Enabled || row.Bounds.Top != oldY ||
                !row.ShortcutKeyDisplayString.Contains("第 " + FleetSlots().Length + " 位"))
                throw new Exception("Named addition " + slot + ": visible " + group.DropDown.Visible + ", checked " +
                    row.Checked + ", enabled " + row.Enabled + ", Y " + oldY + " -> " + row.Bounds.Top +
                    ", status '" + row.ShortcutKeyDisplayString + "', order " + String.Join(",", FleetSlots()) + ", " + closeReason);
        }
        Check(FleetSlots().SequenceEqual(expected), "Named additions restore the expected order without spawning pets");
        PostMessage(group.DropDown.Handle, 0x100, (IntPtr)Keys.Left, IntPtr.Zero);
        Pump(110);
        bool isPartnerZero = expected[0] == 0;
        Check(menu.Visible && menu.Items["removeFleetTail"].Available == isPartnerZero,
            "After the head adds companions, the direct tail command remains exclusive to companion zero");
        menu.Close();
    }


    static void CheckCircle(PetWindow[] group)
    {
        SetFleetStyle("Path");
        var middle = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        pointer = middle;
        Until(delegate
        {
            var bodies = group.Select(Body).ToArray();
            return ClearInk(group) && bodies.Min(p => p.Right) < middle.X && bodies.Max(p => p.Left) > middle.X &&
                bodies.Min(p => p.Bottom) < middle.Y && bodies.Max(p => p.Top) > middle.Y;
        }, "Twelve path fleet members visibly surround the pointer on all four sides", 9000);
        Pump(600);
        var ordered = FleetSlots().Select(Member).ToArray();
        Point[] left = null;
        foreach (int shift in new[] { -120, 120 })
        {
            pointer = new Point(middle.X + shift, middle.Y + shift / 2);
            Pump(240);
            Point[] after = ordered.Select(CompanionFeet).ToArray();
            Check(ordered.All(p => Field<string>(p, "shownKey").Contains(shift < 0 ? "FloatLeft" : "FloatRight")),
                "Every displayed hover sprite faces in the direction of horizontal travel");
            Point[] centers = ordered.Select(HoverCenter).ToArray();
            for (int i = 8; i < 10; i++)
            {
                Point right = centers[i], leftSeat = centers[19 - i];
                Check(Math.Sign(pointer.X - (right.X + leftSeat.X) / 2.0) == Math.Sign(shift),
                    "The cursor leads the center of the ring in either direction");
            }
            if (shift < 0) left = after;
            else
            {
                Check(after.Select((p, i) => Math.Abs(p.X - after[0].X - (left[i].X - left[0].X))).All(dx => dx <= 1),
                    "All twelve path seats keep the same horizontal spacing on leftward and rightward travel");
            }
        }
        pointer.Offset(0, -60);
        Pump(500);
        Check(ordered.All(p => Field<string>(p, "shownKey").Contains("FloatRight")),
            "Vertical travel and stopping keep all twelve pets facing the last horizontal direction");
        pointer = new Point(work.Right - 1, work.Bottom - 1);
        Until(() => ClearInk(group) &&
            group.Max(p => CompanionFeet(p).X) > middle.X + work.Width / 5 &&
            group.Max(p => CompanionFeet(p).Y) > middle.Y + work.Height / 5,
            "At the lower-right corner all twelve path fleet members remain visible and individually spaced", 9000);
        pointer = middle;
    }

    static void CheckDirectWake(PetWindow[] group)
    {
        var center = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        pointer = center;
        Until(() => group.All(Stopped), "Ordinary fleet members settle before the same movement thresholds are exercised", 12000);
        var resting = group.Select(CompanionFeet).ToArray();
        pointer = new Point(center.X+3, center.Y-2); Pump(250);
        Check(group.Select(CompanionFeet).SequenceEqual(resting), group.Length + " ordinary fleet members rest through a three-pixel correction");
        pointer = new Point(center.X + 210, center.Y);
        Until(() => group.Select((p,i) => CompanionFeet(p).X > resting[i].X + 10).All(moved => moved),
            group.Length + " ordinary fleet members restart for a deliberate pointer move", 8000);
        pointer = center;
    }


    static void CheckLooseRows(PetWindow[] ordered, int columns)
    {
        SetFleetStyle("Direct");
        pointer = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Until(delegate
        {
            if (!Separated(ordered, 5)) return false;
            for (int i = 0; i < ordered.Length; i++)
            {
                Point p = CompanionFeet(ordered[i]);
                if (i % columns > 0)
                {
                    Point left = CompanionFeet(ordered[i - 1]);
                    if (p.X - left.X < AssetBank.BodyWidth || Math.Abs(p.Y - left.Y) > AssetBank.Ground / 2) return false;
                }
                if (i >= columns && p.Y - CompanionFeet(ordered[i - columns]).Y < AssetBank.Ground) return false;
            }
            return true;
        }, ordered.Length + " ordinary fleet members settle into " + columns + " columns with room between rows", 12000);
    }

    static void CheckLongChain(PetWindow[] ordered)
    {
        SetFleetStyle("Spring");
        pointer = new Point(work.Right - 2, work.Top + work.Height / 2);
        Until(delegate
        {
            if (Math.Abs(pointer.X - CompanionFeet(ordered[0]).X) > 80 || !Separated(ordered, 0)) return false;
            for (int i = 1; i < ordered.Length; i++)
            {
                Point a = CompanionFeet(ordered[i-1]), b = CompanionFeet(ordered[i]);
                int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
                if (Math.Min(dx, dy) > 6 || Math.Max(dx, dy) > 72 || !work.Contains(Body(ordered[i]))) return false;
            }
            return true;
        }, "All twelve spring links form a continuous visible chain beside the screen edge", 16000);
    }

    static Point SamplePixel(PetWindow target, PetWindow[] fleetMembers, bool visible)
    {
        InkFrame ink = new InkFrame(target);
        InkFrame[] frames = fleetMembers.Select(p => new InkFrame(p)).ToArray();
        Rectangle bounds = visible ? ink.bounds : target.Bounds;
        var middle = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        for (int d = 0; d < Math.Max(bounds.Width, bounds.Height); d += 3)
            for (int y = Math.Max(bounds.Top, middle.Y-d); y <= Math.Min(bounds.Bottom-1, middle.Y+d); y += 3)
                for (int x = Math.Max(bounds.Left, middle.X-d); x <= Math.Min(bounds.Right-1, middle.X+d); x += 3)
                {
                    Point p = new Point(x, y);
                    if (visible ? ink.HasInk(p) && frames.Count(f => f.HasInk(p)) == 1 : frames.All(f => !f.HasInk(p))) return p;
                }
        throw new Exception("Could not sample the displayed pet surface");
    }

    static bool Stopped(PetWindow member)
    {
        object follow = Field<object>(member, "follow");
        return follow != null && (bool)follow.GetType().GetProperty("HaltReady").GetValue(follow, null);
    }

    static void OpenMemberThroughTray(PetWindow target)
    {
        SelectPet(target);
        TrayClick();
    }


    static void ExitGhostViaTray(PetWindow individual)
    {
        var primaryCompanion = Member(0);
        var tray = TrayOf(primaryCompanion).ContextMenuStrip;
        tray.Show(primaryCompanion, new Point(5, 5));
        var exit = (ToolStripMenuItem)tray.Items["exitGhost"];
        Check(exit.Available && exit.Enabled && exit.HasDropDownItems, "A ghost can be restored directly from the tray");
        exit.ShowDropDown();
        var target = individual == null ? (ToolStripMenuItem)exit.DropDownItems["exitFleetGhost"] :
            exit.DropDownItems.OfType<ToolStripMenuItem>().Single(row => row.Tag == individual);
        Check(target.Available && target.Enabled, "The tray distinguishes the fleet from individual companions");
        target.PerformClick(); tray.Close();
    }
    static void CheckSharedGhost(PetWindow[] fleetMembers, PetWindow independent)
    {
        OpenMemberThroughTray(independent);
        NamedCommand("appearance", "ghostMode");
        Until(() => Field<byte>(independent, "shownAlpha") == 61 && fleetMembers.All(p => Field<byte>(p, "shownAlpha") == 204),
            "The personal ghost outside the fleet is dim while both following pets stay bright");
        OpenMemberThroughTray(independent);
        NamedCommand("joinFleet");
        pointer = new Point(work.Left+2, work.Top+2);
        Until(() => !Preference<bool>(independent, "EffectiveGhostMode") && Field<byte>(independent, "shownAlpha") == 204,
            "Joining the ordinary fleet makes a personal ghost use the same opacity and left-button policy");
        OpenMemberThroughTray(fleetMembers[0]);
        FleetCommand("removeFleetTail");
        Until(() => !Profile(independent).isFollowingMouse && Preference<bool>(independent, "EffectiveGhostMode") &&
            Field<byte>(independent, "shownAlpha") == 61 && fleetMembers.All(p => Field<byte>(p, "shownAlpha") == 204),
            "Leaving without a shared ghost edit restores the member's personal ghost and leaves its former teammates bright");
        OpenMemberThroughTray(independent);
        NamedCommand("joinFleet");
        OpenMemberThroughTray(fleetMembers[0]);
        ToggleMember(fleetMembers[0]);
        Check(!Profile(Member(0)).isFollowingMouse && ActivePets().Length == 2, "The tray owner can stay outside the fleet");
        OpenMemberThroughTray(fleetMembers[1]);
        var fleetOption = MenuRow("directFleetGhost");
        Check(fleetOption.Available && fleetOption.Text.StartsWith("舰队幽魂形态") &&
            !MenuRow("fleetManagement", "fleetGhost").Checked,
            "Fleet ghosting has its own top-level and management entries");
        menu.Close(); OpenMemberThroughTray(fleetMembers[1]);
        NamedCommand("directFleetGhost");
        Until(() => ActivePets().All(p => Field<byte>(p, "shownAlpha") == 61 && Preference<bool>(p, "EffectiveGhostMode")) &&
            Field<IntPtr>(Member(0), "hookHandle") == IntPtr.Zero && Field<byte>(Member(0), "shownAlpha") == 204,
            "Enabling ghost from one follower dims all fleet members and passes both buttons through, while the idle tray owner stays bright");
        OpenMemberThroughTray(fleetMembers[1]);
        var personal = MenuRow("appearance", "ghostMode");
        Check(!personal.Checked && personal.ShortcutKeyDisplayString.Contains("离队"),
            "A ghost fleet does not check an active member's personal ghost preference");
        personal.PerformClick(); menu.Close();
        Check(Profile(fleetMembers[1]).ghostMode && Preference<bool>(fleetMembers[1], "FleetGhostEnabled"),
            "Editing a personal ghost preference while following leaves fleet ghosting enabled");
        OpenMemberThroughTray(fleetMembers[1]);
        NamedCommand("appearance", "ghostMode");
        ExitGhostViaTray(null);
        Until(() => ActivePets().All(p => Field<byte>(p, "shownAlpha") == 204 && !Preference<bool>(p, "EffectiveGhostMode")) &&
            Field<IntPtr>(Member(0), "hookHandle") != IntPtr.Zero,
            "A non-following primary companion's tray can turn off ghost mode for the entire ghost fleet and recover left-button pass-through");
        // Companion zero is outside this fleet. Its top-level command still controls the tail.
        OpenMemberThroughTray(fleetMembers[0]);
        NamedCommand("removeFleetTail");
        Check(Profile(independent).ghostMode && Preference<bool>(independent, "EffectiveGhostMode"),
            "Fleet ghost edits preserve a nonzero member's personal ghost when leaving");
        ExitGhostViaTray(independent);
        Until(() => !Profile(independent).ghostMode && !Field<bool>(independent, "clickThrough") &&
            Field<byte>(independent, "shownAlpha") == 204, "The tray restores full opacity and mouse input to the chosen nonzero companion");
        ToggleMember(fleetMembers[0]);
    }

    static void CheckMenuAfterFleetJoin(bool passThrough)
    {
        SelectPet(Member(1));
        SetFleetStyle("Path");
        if (Preference<bool>(pet, "FleetClickThrough") != passThrough) FleetCommand("followThrough");
        var group = MenuRow("fleetManagement", "addMembers");
        group.ShowDropDown();
        var invite = (ToolStripMenuItem)group.DropDownItems["inviteFleetMember"];
        int before = Pets().Length;
        MouseMenuRow(invite);
        Pump(200);
        Point where = invite.Owner.PointToScreen(new Point(invite.Bounds.Left + invite.Width / 2, invite.Bounds.Top + invite.Height / 2));
        Check(Pets().Length == before + 1 && group.DropDown.Visible && IsWindowVisible(group.DropDown.Handle) &&
            WindowFromPoint(where) == group.DropDown.Handle,
            "Windows still targets the 5x invite command after a new pet appears, pass-through " + passThrough);
        menu.Close();
        FleetCommand("removeFleetTail");
    }


    static double Travel(Point a, Point b)
    {
        double dx = a.X-b.X, dy = a.Y-b.Y;
        return Math.Sqrt(dx*dx + dy*dy);
    }

    static void CheckRingTransition(PetWindow[] two, PetWindow guest)
    {
        var all = new[] { two[0], two[1], guest };
        SelectPet(guest);
        var join = MenuRow("joinFleet");
        Point[] before = all.Select(CompanionFeet).ToArray();
        join.PerformClick(); menu.Close();
        Point[] first = all.Select(CompanionFeet).ToArray();
        Pump(140);
        Point[] midway = all.Select(CompanionFeet).ToArray();
        Pump(680);
        Point[] settled = all.Select(CompanionFeet).ToArray();
        bool originalMoved = false;
        for (int i=0; i<all.Length; i++)
        {
            double distance = Travel(before[i], settled[i]);
            if (distance < 18) continue;
            double moved = Travel(before[i], midway[i]);
            Check(Travel(before[i], first[i]) < Math.Max(5, .05*distance) && moved > .03*distance &&
                moved < .95*distance && Travel(midway[i], settled[i]) < distance,
                "Slot " + Slot(all[i]) + " starts its new ring slot at the old feet, flies partway, then settles");
            if (i<2) originalMoved = true;
        }
        Check(originalMoved && Travel(before[2], settled[2]) > 40, "Joining moves an existing circle member and the distant guest smoothly");
        SelectPet(two[0]);
        var remove = MenuRow("fleetManagement", "removeFleetTail");
        Point beforeRemoval = CompanionFeet(two[1]);
        remove.PerformClick(); menu.Close();
        Point firstRemoval = CompanionFeet(two[1]);
        Pump(120); Point midRemoval = CompanionFeet(two[1]);
        Pump(680); Point endRemoval = CompanionFeet(two[1]);
        double back = Travel(beforeRemoval, endRemoval);
        Check(back > 14 && Travel(firstRemoval, beforeRemoval) <= Math.Max(5, .06*back) &&
            Travel(midRemoval, beforeRemoval) > .03*back && Travel(midRemoval, endRemoval) > .03*back,
            "Removing a guest also eases the remaining follower back into the two-pet circle");
    }


    static void CheckLargePets(bool exerciseMotion)
    {
        var config = PetConfig.Load(root);
        config.opacityPercent = 80;
        config.interaction.dimWhileSyncFollowing = true;
        config.interaction.followHoverOpacityPercent = 30;
        config.interaction.followHoverFadeSeconds = .16;
        config.interaction.followHoverHoldSeconds = .27;
        config.interaction.followPathHorizontalDistance = 40;
        config.interaction.followPathVerticalOffset = 0;
        config.interaction.followPathBobAmplitude = 0;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
        Point center = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new { form = "white", scale = 4, positioned = true,
            x = center.X - 130, y = center.Y - 160, windEnabled = false, automaticIdle = false });
        Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), new object[] {
            new { form = "black", scale = 5, positioned = true, x = center.X+75, y = center.Y-160, windEnabled = false },
            new { form = "white", scale = 1, positioned = true, x = work.Left+10, y = work.Top+10, windEnabled = false } });
        using (var below = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual, Bounds = work })
        {
            int received = 0;
            below.MouseUp += delegate { received++; };
            below.Show();
            pointer = center;
            OpenTestCompanions();
            var two = new[] { Member(0), Member(1) };
            if (exerciseMotion) foreach (var member in two)
            {
                ToggleMember(member);
                SetFleetStyle("Path");
                int zoom = Profile(member).scale;
                pointer = new Point(center.X-180, center.Y);
                Pump(420);
                pointer = center; Pump(1050);
                Point before = CompanionFeet(member);
                int radius = config.interaction.followPathHorizontalDistance * zoom;
                Check(before.X == center.X-radius && before.Y == center.Y+20*zoom,
                    "A lone fleet member at " + zoom + "x uses the configured left slot");
                int facing = Field<int>(member, "facing");
                bool stable = true;
                Point changedFeet = before;
                int changedFacing = facing;
                for (int i = 0; i < 60; i++)
                {
                    pointer = new Point(center.X + (i%2==0 ? 3 : -2), center.Y + (i%3==0 ? 2 : -2));
                    Pump(32, delegate {
                        Point feet = CompanionFeet(member);
                        int direction = Field<int>(member, "facing");
                        if (Travel(feet, before) > 10 || direction != facing) { stable = false; changedFeet = feet; changedFacing = direction; }
                    });
                }
                Check(stable, "At " + zoom + "x, tiny pointer corrections keep the same side and facing (" + before +
                    "/" + facing + " to " + changedFeet + "/" + changedFacing + ")");
                Point previous = pointer;
                for (int i=1; i<=radius; i++) { pointer = new Point(previous.X-i*2, previous.Y); Pump(16); }
                Until(() => CompanionFeet(member).X == pointer.X + radius,
                    "A deliberate slow reversal changes the rear slot at " + zoom + "x");
                ToggleMember(member);
            }
            foreach (PetWindow member in two) ToggleMember(member);
            SelectPet(two[0]);
            SetFleetStyle("Path");
            pointer = center; Pump(800);
            Check(ClearInk(two), "Different-sized 4x and 5x sprites have separate visible pixels on the same circle");
            if (exerciseMotion) CheckRingTransition(two, Member(2));
            SetFleetStyle("Direct");
            pointer = new Point(center.X + 300, center.Y);
            Pump(500); pointer = center;
            Until(() => two.All(Stopped), "Both large ordinary fleet members park before pointer hit testing", 9000);
            SelectPet(two[0]);
            FleetCommand("followThrough");
            Check(two.All(p => Field<bool>(p, "clickThrough")) && !Field<bool>(Member(2), "clickThrough"),
                "Pass-through in the management menu enables the full active fleet");
            Point blank = SamplePixel(two[0], two, false);
            pointer = blank;
            Pump(650);
            Check(two.All(p => Field<byte>(p, "shownAlpha") == 204), "Transparent pixels inside the large pet window leave the entire fleet at normal opacity");
            IntPtr hit = WindowFromPoint(blank);
            Check(hit == below.Handle, "Windows routes a click on transparent pet padding to the window below");
            Point local = below.PointToClient(blank);
            IntPtr coords = (IntPtr)((local.Y << 16) | (local.X & 65535));
            SendMessage(hit, 0x201, (IntPtr)1, coords); SendMessage(hit, 0x202, IntPtr.Zero, coords);
            Check(received == 1 && two.All(p => Field<byte>(p, "shownAlpha") == 204),
                "Clicking a transparent margin delivers the click without dimming any member");
            pointer = SamplePixel(two[0], two, true);
            Until(() => two.All(p => Field<byte>(p, "shownAlpha") == 61), "Hovering the visible pixels of only one pet dims the whole 4x/5x fleet together");
            Check(Field<byte>(Member(2), "shownAlpha") == 204, "A desktop pet outside the fleet keeps its normal opacity");
            pointer = blank;
            Pump(80);
            Check(two.All(p => Field<byte>(p, "shownAlpha") == 61), "The whole fleet holds the low opacity briefly after the pointer leaves");
            Until(() => two.All(p => Field<byte>(p, "shownAlpha") == 204), "All fleet members fade back together after leaving the sprite");
            FleetCommand("followThrough");
            FleetAction(two[0], "SetSyncMouse", true);
            Func<bool> fadingTogether = () => {
                byte alpha = Field<byte>(two[0], "shownAlpha");
                return alpha > 61 && alpha < 204 && Field<byte>(two[1], "shownAlpha") == alpha;
            };
            Until(fadingTogether, "Sync follow fades both pets through intermediate opacity without click-through");
            Until(() => two.All(p => Field<byte>(p, "shownAlpha") == 61), "Sync follow reaches the configured low opacity");
            FleetAction(two[0], "SetPointerLocked", true);
            Until(fadingTogether, "Mouse capture smoothly restores both pets");
            Until(() => two.All(p => Field<byte>(p, "shownAlpha") == 204), "Captured pets recover their normal opacity");
            FleetAction(two[0], "SetPointerLocked", false);
            Until(fadingTogether, "Releasing the mouse fades the followers again");
            Check(Field<byte>(Member(2), "shownAlpha") == 204, "The idle companion stays bright during sync transitions");
            FleetAction(two[0], "SetSyncMouse", false);
            FleetCommand("followThrough");
            pointer = new Point(work.Left + 2, work.Top + 2);
            Until(() => two.All(p => Field<byte>(p, "shownAlpha") == 204), "Leaving sync during a fade restores normal opacity");
            CheckSharedGhost(two, Member(2));
            CloseTestCompanions();
            OpenTestCompanions();
            Check(ActivePets().Length == 2 && ActivePets().All(p => Field<bool>(p,"clickThrough") && Profile(p).fleetFollowStyle == FollowStyle.Direct),
                "Restart restores shared pass-through and style for both large fleet members");
            CheckMenuAfterFleetJoin(true);
            CheckMenuAfterFleetJoin(false);
            CloseTestCompanions();
        }
    }

    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int flags);

    static void TestCapacity(string report, bool restore)
    {
        pointer = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        var clock = Stopwatch.StartNew();
        Open(() => pointer, false);
        long openMs = clock.ElapsedMilliseconds;
        SelectPet(Member(0));
        long inviteMs = 0;
        if (!restore)
        {
            ToggleMember(pet);
            SetFleetStyle("Path");
            var group = MenuRow("addMembers");
            group.ShowDropDown();
            var invite = (ToolStripMenuItem)group.DropDownItems["inviteFleetMember"];
            for (int size = 1; size < 64; size++)
            {
                clock.Restart();
                invite.PerformClick();
                inviteMs = clock.ElapsedMilliseconds;
                Application.DoEvents();
                Check(Pets().Length == size + 1, "Invited companion " + size);
            }
            Check(!invite.Enabled, "Capacity disables invitation at 64");
            menu.Close();
        }
        var members = Pets();
        Check(members.Length == 64 && Profile(pet).fleetFollowStyle == FollowStyle.Path, "64 windows in path mode");
        Check(members.Count(member => Field<ContextMenuStrip>(member, "menu") != null) == 1,
            "Only the inspected primary companion has created a personal menu");
        var companionRoster = Field<object>(pet, "companionRoster");
        var sharedFrames = (System.Collections.IDictionary)companionRoster.GetType()
            .GetField("Frames", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(companionRoster);
        Check(sharedFrames.Count > 0 && sharedFrames.Count < members.Sum(member =>
            Field<System.Collections.IDictionary>(member, "surfaces").Count), "Companions reuse scaled frames");
        CheckFleet(Enumerable.Range(0, 64).ToArray());
        var positions = members.Select(p => p.Location).ToArray();
        var moves = new int[members.Length];
        var sampleGaps = new List<long>();
        using (var process = Process.GetCurrentProcess())
        {
            TimeSpan cpu = process.TotalProcessorTime;
            clock.Restart();
            long previous = 0;
            using (var probe = new System.Windows.Forms.Timer { Interval = 16 })
            {
                probe.Tick += delegate {
                    long now = clock.ElapsedMilliseconds;
                    sampleGaps.Add(now - previous);
                    previous = now;
                    double t = now / 1000.0;
                    pointer = new Point(work.Left + (int)(work.Width * (.5 + .35 * Math.Sin(t))),
                        work.Top + (int)(work.Height * (.5 + .3 * Math.Cos(t))));
                    for (int i = 0; i < members.Length; i++)
                        if (members[i].Location != positions[i]) { moves[i]++; positions[i] = members[i].Location; }
                };
                probe.Start();
                Pump(10000);
            }
            long elapsed = clock.ElapsedMilliseconds;
            double cores = (process.TotalProcessorTime - cpu).TotalMilliseconds / elapsed;
            process.Refresh();
            var result = new { work.Width, work.Height, scale, openMs, lastInviteMs = inviteMs, elapsed,
                cpuCores = cores, workingSetMiB = process.WorkingSet64 >> 20,
                gdi = GetGuiResources(process.Handle, 0), userHandles = GetGuiResources(process.Handle, 1),
                p95SampleGapMs = sampleGaps.OrderBy(n => n).ElementAt((int)((sampleGaps.Count - 1) * .95)),
                maxSampleGapMs = sampleGaps.Max(), leastPositionChanges = moves.Min() };
            Check(moves.Min() > 1, "Every member moved repeatedly");
            var partnerMenu = CompanionManagementMenu();
            Check(!partnerMenu.DropDownItems["inviteCompanion"].Enabled, "Ordinary invitations are disabled at capacity");
            var companionList = (ToolStripMenuItem)partnerMenu.DropDownItems["companionMenus"];
            companionList.ShowDropDown();
            Check(companionList.DropDownItems.Count == 64 && companionList.DropDownItems[63].Tag == Member(63),
                "Companion management opens with all 64 entries");
            menu.Close();
            var roster = MenuRow("fleetManagement", "fleetRoster");
            roster.ShowDropDown();
            Check(roster.DropDownItems.Count == 64 && roster.DropDownItems[63].Tag == Member(63),
                "The full fleet roster opens through its last entry");
            menu.Close();
            if (restore)
            {
                ConfirmEndFleet(pet, true);
                SendBackIndependent(63);
                var invite = MenuRow("companionManagement", "inviteCompanion");
                MouseMenuRow(invite);
                Check(invite.Owner.Visible && !invite.Enabled && Pets().Length == 64 && FleetSlots().Length == 0,
                    "The final ordinary invitation disables its own row without closing the menu");
                menu.Close();
                ToggleMember(pet);
                var add = MenuRow("addMembers");
                add.ShowDropDown();
                Check(add.DropDownItems.OfType<ToolStripMenuItem>().Count(row => row.Tag is PetWindow) == 63 &&
                    add.DropDownItems.OfType<ToolStripMenuItem>().Any(row => row.Tag == Member(63)),
                    "Add members lists all 63 available companions");
                menu.Close();
            }
            pet.Close();
            Check(Pets().Length == 0, "Closed all 64 windows");
            Check(sharedFrames.Count == 0, "Closing the last owner releases every shared frame");
            Json.WriteAtomic(report, new { passed = true, checks, result });
        }
    }

    static void SetMultiplayer(bool enabled)
    {
        UseGlobalSettings(delegate(Form dialog) {
            var option = (CheckBox)dialog.Controls.Find("multiplayerEnabled", true).Single();
            option.Checked = enabled;
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
        });
    }

    static void CheckSoloSyncActivity()
    {
        NamedCommand("soloFollowSettings", "syncMouse");
        FleetAction(pet, "SelectMode", "edge");
        Check(State.soloFollowEnabled && Read<object>("follow") != null && State.movementMode == "edge",
            "Choosing mouse sync starts follow and lets the pet preselect edge roaming");
        int top = work.Top + AssetBank.Ground * scale;
        FleetAction(pet, "PlaceFeet", new Point(pointer.X, top + 60));
        FleetAction(pet, "SetPointerLocked", true);
        Until(() => CompanionFeet(pet).Y == top && Read<object>("leg") != null,
            "A synced pet goes to the nearest work-area edge and starts patrolling", 8000);
        Check(Read<object>("follow") == null && Read<bool>("clickThrough") && Read<IntPtr>("hookHandle") == IntPtr.Zero &&
            State.soloFollowEnabled, "Sync keeps the follow preference and passes both game buttons through");
        FleetAction(pet, "SetPointerLocked", false);
        Until(() => Read<object>("follow") != null && Read<object>("leg") == null && Read<IntPtr>("hookHandle") != IntPtr.Zero,
            "Unlock leaves the patrol, resumes cursor pursuit and restores right-click menu access");
        FleetAction(pet, "SetPointerLocked", true);
        FleetAction(pet, "SelectMode", "still");
        Point parked = CompanionFeet(pet);
        SendFollowHotkey(Keys.F7);
        Pump(120);
        Check(Preference<bool>(pet, "SyncMouse") && State.movementMode == "still" && CompanionFeet(pet) == parked &&
            Read<object>("landingFlight") == null && Read<object>("leg") == null,
            "Selecting still during capture and switching follow off keeps the pet in place even with a saved home");
        FleetAction(pet, "SetPointerLocked", false);
        Pump(120);
        Check(!State.soloFollowEnabled && Read<object>("follow") == null && !Read<bool>("clickThrough"),
            "Unlock preserves the manual stop and restores personal input");
        FleetAction(pet, "SetPointerLocked", true);
        SendFollowHotkey(Keys.F7);
        Check(State.soloFollowEnabled && Read<object>("follow") == null && State.movementMode == "still",
            "Enabling sync during capture keeps the current activity until release");
        FleetAction(pet, "SetPointerLocked", false);
        Until(() => Read<object>("follow") != null, "Unlock honors the queued solo follow request");
        FleetAction(pet, "EndFollow", true, false);
        FleetAction(pet, "PlayAction", "wave");
        NamedCommand("soloFollowSettings", "syncMouse");
        Check(Read<object>("follow") != null && Read<string>("action") != "wave",
            "Explicitly selecting sync resumes pursuit during a manual animation");
    }

    static void CheckQuickCompanions(string path)
    {
        var management = CompanionManagementMenu();
        var rows = management.DropDownItems;
        Check(rows["inviteCompanion"].Available && !rows["restoreCompanions"].Available &&
            !rows["switchToSolo"].Available && !rows["companionMenus"].Available,
            "The first solo partner menu offers a direct invitation");
        CheckRepeatInvitations(management);
        management.HideDropDown();
        Until(() => menu.Visible && menu.Items["identity"].Available && menu.Items["joinFleet"].Available &&
            !menu.Items["soloFollow"].Available && !menu.Items["soloFollowSettings"].Available &&
            menu.Items["identity"].Text.Contains("常驻") && !menu.Items["sendBackCompanion"].Available,
            "Returning to the root shows multiplayer controls for permanent companion zero");
        menu.Close();
        Check(PetConfig.Load(root).multiplayerEnabled, "The first invitation persists multi-pet mode");
        SendBackIndependent(2);
        SelectPet(Member(1));
        Command("调整大小", "&3");
        CompanionCommand("switchToSolo");
        SelectPet(Member(0));
        Check(Pets().Length == 1 && !PetConfig.Load(root).multiplayerEnabled &&
            Json.Read<Dictionary<string,object>>(path)["extension"] as string == "keep",
            "Switching back from a guest preserves unrelated settings and closes only the guest");
        rows = CompanionManagementMenu().DropDownItems;
        Check(rows["restoreCompanions"].Available && !rows["inviteCompanion"].Available &&
            ((ToolStripMenuItem)rows["restoreCompanions"]).ShortcutKeyDisplayString == "1 只",
            "The solo menu shows the saved partner count and offers restore instead of creating duplicates");
        MouseMenuRow((ToolStripMenuItem)rows["restoreCompanions"]);
        Check(!menu.Visible && Pets().Length == 2 && Profile(Member(1)).scale == 3,
            "Restore closes the menu and keeps individual settings without adding a third pet");
        SendBackIndependent(1);
        CompanionCommand("switchToSolo");
        rows = CompanionManagementMenu().DropDownItems;
        Check(rows["inviteCompanion"].Available && !rows["restoreCompanions"].Available,
            "An empty saved roster offers an invitation again");
        menu.Close();
    }

    internal static void TestModeSwitch(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        string path = Path.Combine(root, "pet.config.json");
        var settings = Json.Read<Dictionary<string,object>>(path);
        const string shortcut = "Ctrl+Alt+F7";
        settings["fleetHotkey"] = shortcut;
        settings["extension"] = "keep";
        Json.WriteAtomic(path, settings);
        OpenTestCompanions();
        Check(Pets().Length == 1 && MenuRow("soloFollow").Available && !menu.Items["fleetManagement"].Available &&
            menu.Items["companionManagement"].Available, "Solo mode presents follow controls and partner management without fleet commands");
        CheckQuickCompanions(path);
        foreach (FollowStyle style in Enum.GetValues(typeof(FollowStyle)))
        {
            NamedCommand("soloFollowSettings", "fleetFollowStyle" + style);
            Check(State.fleetFollowStyle == style, "Solo menu selects " + style);
        }
        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav快捷键", true).Single()).PerformClick();
            var editor = dialog.Controls.Find("fleetHotkey", true).Single();
            Check(editor.Controls.OfType<ComboBox>().Select(key => key.Text).SequenceEqual(new[] {"Ctrl+Alt", "F7"}),
                "Solo settings show the existing custom fleetHotkey");
            ((Button)dialog.Controls.Find("nav收藏播放", true).Single()).PerformClick();
            Check(dialog.Controls.Find("playSolo", true).Length == 1 && dialog.Controls.Find("playForFleetHead", true).Length == 0,
                "Solo settings provide one favorite playback switch");
        });
        Check(Read<string>("fleetShortcut") == shortcut, "The existing custom key is registered while solo follow is off");
        SendFollowHotkey(Keys.F7);
        Check(State.isFollowingMouse && State.soloFollowEnabled && FleetSlots().Length == 0, "The hotkey starts solo follow without creating a fleet");
        FleetAction(pet, "SetPointerLocked", true);
        Pump(120);
        Check(!Preference<bool>(pet, "SyncMouse") && Read<object>("follow") != null,
            "Continuous follow is the default and keeps pursuing the cursor during capture");
        FleetAction(pet, "SetPointerLocked", false);
        var beforeScatter = CompanionFeet(pet);
        SendFollowHotkey(Keys.F7);
        Check(!State.soloFollowEnabled && Read<object>("landingFlight") != null && Read<Point>("landingTarget") != beforeScatter,
            "The same hotkey sends a solo pet without a home to a new landing spot");
        SendFollowHotkey(Keys.F7);
        Check(Read<object>("follow") != null && Read<object>("landingFlight") == null, "The hotkey can gather a solo pet during its scatter flight");
        if (State.fleetClickThrough) NamedCommand("soloFollowSettings", "followThrough");
        NamedCommand("soloFollowSettings", "followThrough");
        Check(Read<bool>("clickThrough") && Read<IntPtr>("hookHandle") != IntPtr.Zero, "Solo follow enables pass-through and the right-click hook");
        Point home = new Point(work.Left + work.Width / 4, pointer.Y);
        Profile(pet).hasHome = true; Profile(pet).homeX = home.X; Profile(pet).homeY = home.Y;
        SendFollowHotkey(Keys.F7);
        Check(Read<object>("landingFlight") != null && Read<Point>("landingTarget") == home && !State.soloFollowEnabled,
            "Manually stopping solo follow flies to its fixed home");
        CheckSoloSyncActivity();
        NamedCommand("soloFollowSettings", "followThrough");
        NamedCommand("appearance", "ghostMode");
        Check(Preference<bool>(pet, "EffectiveGhostMode"), "Personal ghost mode applies while solo following");
        var tray = TrayOf(pet);
        typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(tray, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
        Until(() => menu.Visible, "The tray opens the single pet menu while ghosted");
        NamedCommand("appearance", "ghostMode");
        Check(!Read<bool>("clickThrough") && Read<IntPtr>("hookHandle") == IntPtr.Zero, "Leaving personal ghost restores input");
        SetMultiplayer(true);
        Check(!State.isFollowingMouse && MenuRow("joinFleet").Available && !menu.Items["soloFollow"].Available,
            "Enabling multiplayer opens the independent fleet controls");
        Check(Read<string>("fleetShortcut") == null && RegisterHotKey(pet.Handle, 77, 3, (uint)Keys.F7),
            "Switching to an empty fleet releases the shared hotkey");
        UnregisterHotKey(pet.Handle, 77);
        NamedCommand("joinFleet");
        NamedCommand("addMembers", "inviteFleetMember");
        CheckFleet(0, 1);
        SelectPet(Member(1));
        Until(() => Read<bool>("loaded"), "The invited window is ready for input");
        SetMultiplayer(false);
        SelectPet(Member(0));
        Check(Pets().Length == 1 && State.isFollowingMouse && FleetSlots().Length == 0 &&
            State.fleetSlots.SequenceEqual(new[] {0, 1}) && Read<string>("fleetShortcut") == shortcut,
            "Disabling from an invited companion restores solo follow and its hotkey and preserves the fleet roster");
        CloseTestCompanions();
        OpenTestCompanions();
        Check(Pets().Length == 1 && State.isFollowingMouse && !MenuRow("fleetManagement").Available && Read<string>("fleetShortcut") == shortcut &&
            MenuRow("soloFollowSettings", "syncMouse").Checked, "Restart restores the chosen sync policy, follow toggle and shortcut");
        NamedCommand("soloFollow");
        Check(!State.isFollowingMouse && !State.soloFollowEnabled && MenuRow("soloFollowSettings", "syncMouse").Checked &&
            Read<object>("landingFlight") == null, "Switching off sync preserves the chosen policy and the still activity");
        NamedCommand("soloFollowSettings", "continuousFollow");
        Check(State.soloFollowEnabled && !Preference<bool>(pet, "SyncMouse"), "Selecting continuous follow from the menu enables it directly");
        Move("原地陪伴");
        Check(!State.isFollowingMouse && !State.soloFollowEnabled && State.movementMode == "still",
            "Choosing a solo activity immediately stops following");
        Check(MenuRow("companionManagement", "restoreCompanions").Available, "A solo restart finds the saved roster");
        CompanionCommand("restoreCompanions");
        Check(Pets().Length == 2, "Restoring a fleet after restart does not invite an additional pet");
        CheckFleet(0, 1);
        CompanionCommand("inviteCompanion");
        NamedCommand("fleetManagement", "allSizes", "scale2");
        Check(Pets().All(p => Profile(p).scale == 2), "Bulk size includes partners outside the fleet");
        SelectPet(Member(1));
        Command("调整大小", "&3");
        Check(Profile(Member(0)).scale == 2 && Profile(Member(2)).scale == 2 && Profile(Member(1)).scale == 3,
            "An individual size change affects only that partner");
        NamedCommand("fleetManagement", "randomFleetHomes");
        var homes = FleetSlots().Select(s => new Point(Profile(Member(s)).homeX, Profile(Member(s)).homeY)).ToArray();
        Check(homes.All(p => work.Contains(p.X, p.Y - 1)) && !Profile(Member(2)).hasHome,
            "Random homes lie on screen and leave the outsider alone");
        CloseTestCompanions();
        OpenTestCompanions();
        FleetAction(Member(0), "DisperseFleet");
        Check(FleetSlots().Select(s => Field<Point>(Member(s), "landingTarget")).SequenceEqual(homes),
            "After restart, dispersal flies each member to its assigned home");
        FleetAction(Member(0), "GatherFleet");
        ConfirmEndFleet(Member(0), false);
        CheckFleet(0, 1);
        CloseTestCompanions();
        Json.WriteAtomic(report, new { passed = true, checks });
    }

    internal static void TestFleet(string report, string section)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        if (section == "capacity" || section == "restore") { TestCapacity(report, section == "restore"); return; }
        if (section == "state") { TestFleetStates(); Json.WriteAtomic(report, new { passed = true, checks }); return; }
        if (section == "") TestFleetStates();
        string configPath = Path.Combine(root, "pet.config.json");
        string originalConfig = File.ReadAllText(configPath);
        if (section == "" || section == "large" || section == "opacity")
        {
            CheckLargePets(section != "opacity");
            File.WriteAllText(configPath, originalConfig);
            if (section != "") { Json.WriteAtomic(report, new { passed = true, checks }); return; }
        }
        Point start = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        string profile = Path.Combine(root, "data", "state.json");
        string companions = Path.Combine(root, "data", "companions.json");
        // The 12-member spacing fixture runs at 1x; newly invited companions now use the configured default.
        var formationConfig = PetConfig.Load(root);
        formationConfig.defaultScale = 1;
        Json.WriteAtomic(configPath, formationConfig);
        var original = new PetState { form = "white", scale = 1, positioned = true, x = start.X, y = start.Y,
            windEnabled = false, automaticIdle = false };
        Json.WriteAtomic(profile, original);
        Json.WriteAtomic(companions, new object[] {
            new { form = "black", scale = 1, positioned = true, x = start.X + 60, y = start.Y },
            null, new { form = "white", scale = 1, positioned = true, x = start.X - 60, y = start.Y } });
        pointer = start;
        OpenTestCompanions();
        ExpectRole(Member(3), "自由活动", "joinFleet", "|", "sendBackCompanion");
        SelectPet(Member(1));
        TrayClick();
        var management = CompanionManagementMenu();
        Check(management.Text.StartsWith("伙伴管理") && management.DropDownItems["inviteCompanion"].Text.StartsWith("邀请伙伴") &&
            management.DropDownItems["companionMenus"].Text.StartsWith("伙伴菜单") &&
            management.DropDownItems["sendBackCompanion"] == null, "Partner management does not duplicate the direct send-back command");
        CheckRepeatInvitations(management);
        bool automatic = Profile(pet).autoGreetEnabled;
        MouseMenuRow((ToolStripMenuItem)management.DropDownItems["autoGreet"]);
        Check(!menu.Visible && Profile(pet).autoGreetEnabled != automatic, "A normal setting still applies once and dismisses the menu");
        SendBackIndependent(4);
        PetWindow firstGuest = Member(2);
        Check(Profile(firstGuest).form == "white" && Profile(firstGuest).scale == formationConfig.defaultScale,
            "A black companion invites a new companion with the default white form and configured size");
        ToggleMember(Member(0));
        ExpectRole(Member(0), "队首 1/1", "toggleFleetGatheringFirst", "addMembers", "fleetFollowStyle", "fleetManagement", "directFleetGhost");
        ToggleMember(firstGuest);
        ExpectRole(Member(0), "队首 1/2", "toggleFleetGatheringFirst", "addMembers", "removeFleetTail", "sendBackFleetTail", "fleetFollowStyle", "fleetManagement", "directFleetGhost");
        SelectPet(firstGuest);
        ClickRow(MenuRow("sendBackCompanion"));
        SelectPet(Member(0));
        Check(firstGuest.IsDisposed && !Pets().Contains(firstGuest) && FleetSlots().SequenceEqual(new[] {0}),
            "Direct send-back closes the window and removes its fleet entry");
        var tray = TrayOf(pet).ContextMenuStrip;
        typeof(NotifyIcon).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(TrayOf(pet), new object[] { new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) });
        var partners = (ToolStripMenuItem)tray.Items["companionManagement"];
        partners.ShowDropDown();
        CheckRepeatInvitations(partners);
        PostMessage(partners.DropDown.Handle, 0x100, (IntPtr)Keys.Escape, IntPtr.Zero);
        Until(() => !tray.Visible && !partners.DropDown.Visible, "Escape closes both tray menus after repeated invitations");
        Check(Member(2) != firstGuest && !Profile(Member(2)).isFollowingMouse, "Reinviting the same number creates a fresh non-follower");
        SendBackIndependent(4);
        ExpectRole(Member(2), "队外", "joinFleet", "|", "sendBackCompanion");
        SendBackIndependent(2);
        ConfirmEndFleet(Member(0), true);
        CheckSendBackFleetTail();
        SelectPet(Member(0));
        ToggleMember(Member(3));
        CheckFleet(3);
        ExpectRole(Member(3), "队首 1/1 · 跟随中", "toggleFleetGatheringFirst", "addMembers", "fleetFollowStyle", "fleetManagement", "directFleetGhost", "|", "sendBackCompanion");
        ExpectRole(Member(0), "队外", "joinFleet");
        CheckSoloPath(Member(3));
        SetFleetStyle("Direct");
        CheckDirectWake(new[] { Member(3) });
        ToggleMember(Member(0));
        ToggleMember(Member(1));
        CheckFleet(3, 0, 1);
        ExpectRole(Member(3), "队首 1/3", "toggleFleetGatheringFirst", "addMembers", "fleetFollowStyle", "fleetManagement", "directFleetGhost", "|", "leaveFleet", "sendBackCompanion");
        ExpectRole(Member(0), "队员 2/3", "removeFleetTail", "sendBackFleetTail", "toggleFleetGatheringLast", "fleetFollowStyle", "fleetManagement", "directFleetGhost");
        ExpectRole(Member(1), "队员 3/3", "toggleFleetGatheringLast", "fleetFollowStyle", "fleetManagement", "directFleetGhost", "|", "leaveFleet", "sendBackCompanion");
        CheckRepeatTail(new[] { 3, 0, 1 });
        SelectPet(Member(0));
        NamedCommand("toggleFleetGatheringLast");
        ExpectRole(Member(3), "队首 1/3 · 舰队已散开", "toggleFleetGatheringFirst", "addMembers", "fleetFollowStyle", "fleetManagement", "directFleetGhost", "|", "leaveFleet", "sendBackCompanion");
        ExpectRole(Member(0), "队员 2/3 · 舰队已散开", "toggleFleetGatheringFirst", "removeFleetTail", "sendBackFleetTail", "fleetFollowStyle", "fleetManagement", "directFleetGhost");
        ExpectRole(Member(1), "队员 3/3 · 舰队已散开", "toggleFleetGatheringFirst", "fleetFollowStyle", "fleetManagement", "directFleetGhost", "|", "leaveFleet", "sendBackCompanion");
        ToggleMember(Member(0));
        ExpectRole(Member(0), "队外", "joinFleet", "removeFleetTail", "sendBackFleetTail");
        var outsideTail = MenuRow("removeFleetTail");
        MouseMenuRow(outsideTail); menu.Close();
        Check(FleetSlots().SequenceEqual(new[] {3}), "Companion zero outside the dispersed fleet removes its tail");
        SelectPet(Member(1)); NamedCommand("joinFleet");
        SelectPet(Member(0));
        Check(MenuRow("joinFleet").Text.StartsWith("加入队尾"), "The dispersed outsider has the same join-tail command");
        NamedCommand("joinFleet");
        Check(FleetSlots().SequenceEqual(new[] {3, 1, 0}) && ActivePets().Length == 0,
            "Joining during dispersal only records a member's position");
        CloseTestCompanions();
        OpenTestCompanions();
        Check(Preference<bool>(pet, "FleetDispersed") && FleetSlots().SequenceEqual(new[] {3, 1, 0}),
            "Restart preserves the dispersed roster and its order");
        SelectPet(Member(1)); NamedCommand("toggleFleetGatheringFirst");
        CheckFleet(3, 1, 0);
        CheckChain(Member(3), Member(1), Member(0));
        ToggleMember(Member(3));
        CheckFleet(1, 0);
        ToggleMember(Member(3));
        CheckFleet(1, 0, 3);
        SelectPet(Member(1));
        var group = MenuRow("addMembers");
        group.ShowDropDown();
        var invite = (ToolStripMenuItem)group.DropDownItems["inviteFleetMember"];
        for (int size = 3; size < 12; size++)
        {
            MouseMenuRow(invite);
            Check(group.DropDown.Visible && Pets().Length == size + 1 && FleetSlots().Length == size+1,
                "Explicit invitation appends pet " + (size+1) + " without dismissing the list");
            if (size == 5 && section != "hotkeys")
            {
                menu.Close(); CheckLooseRows(FleetSlots().Select(Member).ToArray(), 3);
                group = MenuRow("addMembers"); group.ShowDropDown();
                invite = (ToolStripMenuItem)group.DropDownItems["inviteFleetMember"];
            }
        }
        Check(invite.Enabled, "Invitation remains available with twelve pets");
        menu.Close();
        int[] full = FleetSlots();
        CheckRepeatTail(full);
        if (section != "hotkeys")
        {
            SelectPet(Member(full[0]));
            CheckLooseRows(full.Select(Member).ToArray(), 4);
            CheckDirectWake(full.Select(Member).ToArray());
            CheckLongChain(full.Select(Member).ToArray());
            CheckCircle(Pets());
            SelectPet(Member(0));
            Command("调整大小", "&5 ");
            pointer = start;
            Until(() => ClearInk(Pets()) && Pets().All(p => Math.Abs(HoverCenter(p).X - start.X) < 270 &&
                Math.Abs(HoverCenter(p).Y - start.Y) < 270),
                "Mixed zoom levels fit twelve visible pets in the ring", 8000);
        }
        ConfirmEndFleet(Member(full[0]), false);
        CheckFleet(full);
        ConfirmEndFleet(Member(full[0]), true);
        CheckFleet();
        Check(Pets().Length == 12, "Ending the fleet retains all twelve windows");
        CloseTestCompanions();
        Json.WriteAtomic(report, new { passed = true, checks });


    }
}
