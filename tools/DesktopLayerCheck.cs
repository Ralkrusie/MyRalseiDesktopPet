using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

// Runs on FleetCheck's private desktop. No input is sent to a real application.
internal static partial class MovementCheck
{
    // There is no Explorer on a private desktop. Supply only the window classes
    // used for shell discovery, then destroy/recreate the icon layer under the app.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ShellClass
    {
        public uint style;
        public IntPtr procedure;
        public int classExtra, windowExtra;
        public IntPtr instance, icon, cursor, background;
        public string menu, name;
    }
    delegate IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr DefWindowProc(IntPtr hwnd, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern ushort RegisterClass(ref ShellClass definition);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(uint exStyle, string name, string title, uint style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);

    static void CheckIconLayer(Form ordinary)
    {
        WindowProcedure proc = DefWindowProc;
        IntPtr instance = Marshal.GetHINSTANCE(typeof(MovementCheck).Module);
        foreach (string name in new[] { "Progman", "WorkerW", "SHELLDLL_DefView" })
        {
            var definition = new ShellClass { name = name, procedure = Marshal.GetFunctionPointerForDelegate(proc), instance = instance };
            Check(RegisterClass(ref definition) != 0, "Test desktop provides its own " + name);
        }
        foreach (string name in new[] { "Progman", "WorkerW" })
        {
            IntPtr background = CreateWindowEx(0x08000000, name, null, 0x90000000, work.Left, work.Top, work.Width, work.Height,
                IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
            try
            {
                IntPtr icons = CreateWindowEx(0, "SHELLDLL_DefView", null, 0x50000000, 0, 0, work.Width, work.Height,
                    background, IntPtr.Zero, instance, IntPtr.Zero);
                Check(background != IntPtr.Zero && icons != IntPtr.Zero &&
                    SetWindowPos(background, ordinary.Handle, 0, 0, 0, 0, 0x213), "Recreate the " + name + " icon host above the pets");
                Until(() => GetWindow(Member(0).Handle, 2) == background && Pets().All(p => Above(ordinary, p)),
                    "All desktop pets return immediately above " + name + " without crossing the application");
            }
            finally { DestroyWindow(background); }
        }
        GC.KeepAlive(proc);
        Pump(160);
        Check(Pets().All(p => p.Visible && Above(ordinary, p)), "Removing the icon host leaves both pets on the desktop");
    }

    static void ChooseLayer(bool desktop, Form ordinary)
    {
        UseGlobalSettings(delegate(Form dialog) {
            var choice = (ComboBox)dialog.Controls.Find("desktopOnly", true).Single();
            Check(choice.Visible && choice.Enabled && choice.SelectedIndex == (desktop ? 0 : 1),
                "The display layer selector reflects the previously saved value");
            if (!desktop)
                Check(Above(dialog, ordinary) && Above(ordinary, pet), "Settings are usable while the pet stays behind the application");
            dialog.Activate();
            Check(GetActiveWindow() == dialog.Handle, "Settings accept keyboard input before switching layers");
            choice.SelectedIndex = desktop ? 1 : 0;
            dialog.GetType().GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
            Check(GetActiveWindow() == dialog.Handle && Above(dialog, ordinary),
                "Changing layers keeps the settings dialog in front with keyboard focus");
        });
        Check(PetConfig.Load(root).desktopOnly == desktop, "Save and apply persists desktopOnly=" + desktop);
        Check(Pets().All(p => HostPinned(p) != desktop && (desktop ? Above(ordinary, p) : Above(p, ordinary))),
            "The layer switches immediately for every pet");
    }

    static void CheckPartialCover(Form ordinary)
    {
        Point middle = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        DragFeetTo(middle);
        Until(() => Read<string>("action") == "whiteIdle", "The pet has landed on the desktop");
        var ink = new InkFrame(pet);
        Point left = Point.Empty, right = Point.Empty;
        for (int x = ink.bounds.Left; x < ink.bounds.Right; x++)
            for (int y = ink.bounds.Top; y < ink.bounds.Bottom; y++)
                if (ink.HasInk(new Point(x,y)))
                {
                    if (left.IsEmpty) left = new Point(x,y);
                    right = new Point(x,y);
                }
        ordinary.Bounds = new Rectangle((left.X + right.X) / 2, ink.bounds.Top - 10, 180, ink.bounds.Height + 40);
        ordinary.Activate();
        Pump(80);
        Check(WindowFromPoint(left) == pet.Handle && WindowFromPoint(right) == ordinary.Handle,
            "Only exposed sprite pixels intercept clicks beside the overlapping application");
        Check(SendMessage(pet.Handle, 0x21, ordinary.Handle, (IntPtr)1) == (IntPtr)3,
            "Clicking desktop ink delivers the click without activating the pet");
        ordinary.Bounds = work;
        Check(WindowFromPoint(left) == ordinary.Handle, "A maximized application covers the pet");
        foreach (int x in new[] { 8, 26, 8, 26 })
        {
            pointer = pet.PointToScreen(new Point(x * scale, 10 * scale));
            Pump(50);
        }
        Check(Read<string>("action") == "whiteIdle", "Mouse gestures on the application do not pet the hidden character");
        pointer = work.Location;
        OpenSoloTrayMenu();
        Check(Above(ordinary, pet), "Opening the tray menu does not lift the pet above the application");
        var scarf = MenuRow("hangingScarf");
        scarf.ShowDropDown();
        Check(!scarf.DropDownItems["windowSnap"].Enabled && !scarf.DropDownItems["windowPin"].Enabled &&
            scarf.DropDownItems["scarfSpring"].Enabled && scarf.DropDownItems["globalScarfSettings"].Enabled,
            "Desktop mode disables both window switches while keeping scarf preferences editable");
        menu.Close();
        DragFeetTo(ScarfAnchor(ordinary));
        Check(!OnWindow && !HostPinned(ordinary) && Above(ordinary, pet), "Dragging onto an application does not attach or raise it");
        NamedCommand("soloFollow");
        pointer = middle;
        Pump(240);
        Check(Read<object>("follow") != null && Above(ordinary, pet), "The moving follower stays under the application");
        NamedCommand("soloFollow");
        FleetAction(pet, "SwitchForm", "black");
        Form hat = Read<Form>("flyingHat");
        Check(hat != null && hat.Visible && !HostPinned(hat) && Above(ordinary, hat) && Above(hat, pet),
            "The hat opens above its pet and below applications");
        Pump(210);
        Check(Above(ordinary, hat) && Above(hat, pet), "The flying hat stays on the desktop");
        Until(() => Read<string>("action") == "blackIdle", "The desktop pet can finish its form change");
    }

    internal static void TestDesktopLayer(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        string path = Path.Combine(root, "pet.config.json");
        var config = Json.Read<Dictionary<string,object>>(path);
        config.Remove("desktopOnly");
        config["defaultWindowSnapEnabled"] = true;
        config["defaultWindowPinEnabled"] = true;
        config["defaultScale"] = 2;
        config["sceneSoundsEnabled"] = false;
        config["gameFramesPerSecond"] = 30;
        Json.WriteAtomic(path, config);
        using (var ordinary = new Form { Text = "Cover", StartPosition = FormStartPosition.Manual,
            FormBorderStyle = FormBorderStyle.None, Bounds = new Rectangle(work.Left + work.Width / 4,
                work.Top + work.Height / 4, work.Width / 2, work.Height / 2) })
        {
            ordinary.Show();
            OpenTestCompanions();
            Check(!PetConfig.Load(root).desktopOnly && HostPinned(pet), "Older configurations still open above applications");
            DropOnWindow(ordinary);
            Check(HostPinned(ordinary), "Hanging pins an ordinary application in the original mode");
            ChooseLayer(true, ordinary);
            Check(!OnWindow && !HostPinned(ordinary) && State.windowSnapEnabled && State.windowPinEnabled &&
                Read<string>("action") == "whiteIdle", "Changing layer detaches without falling and retains both preferences");
            CheckPartialCover(ordinary);
            const uint reorder = 0x1 | 0x2 | 0x10 | 0x200;
            SetWindowPos(ordinary.Handle, new IntPtr(1), 0, 0, 0, 0, reorder);
            Until(() => Above(ordinary, pet), "A newly lowered application is put back in front without activation");
            pet.WindowState = FormWindowState.Minimized;
            Until(() => pet.Visible && pet.WindowState == FormWindowState.Normal && Above(ordinary, pet),
                "Show Desktop style minimization recovers without floating over applications");
            CompanionCommand("inviteCompanion");
            Check(Pets().Length == 2 && Pets().All(p => !HostPinned(p) && Above(ordinary, p)),
                "Newly invited companions start on the desktop");
            CloseTestCompanions();
            var primary = (PetWindow)Activator.CreateInstance(typeof(PetWindow), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { root, false, false, (Func<Point>)(() => pointer) }, null);
            bool coveredAtShow = false;
            primary.Shown += delegate { coveredAtShow = !HostPinned(primary) && Above(ordinary, primary); };
            primary.Show();
            SelectPet(primary);
            Pump(90);
            Check(coveredAtShow, "The first show already respects the layer before the first animation tick");
            Check(Pets().Length == 2 && Pets().All(p => !HostPinned(p) && Above(ordinary, p)),
                "On restart both companions appear below existing applications");
            CheckIconLayer(ordinary);
            ChooseLayer(false, ordinary);
            Check(Pets().All(p => Profile(p).windowSnapEnabled && Profile(p).windowPinEnabled &&
                Field<object>(p, "windowSupport") == null), "Restoring always-on-top preserves preferences without reattaching");
            DropOnWindow(ordinary);
            Check(HostPinned(ordinary), "A fresh drag restores hanging and pinning");
            ordinary.Hide();
            Until(() => !pet.Visible && OnWindow, "The pet waits for its hidden host");
            OpenMemberThroughTray(pet);
            ChooseLayer(true, ordinary);
            Check(pet.Visible && !OnWindow && !HostPinned(ordinary) && Read<string>("action") == "blackIdle",
                "Switching via the tray safely releases a suspended host without a fall");
            CloseTestCompanions();
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
