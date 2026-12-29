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

    static ToolStripMenuItem ScarfRow(string name)
    {
        MenuRow("soloFollow");
        var movement = Find(menu.Items, "活动与落点");
        movement.ShowDropDown();
        var group = (ToolStripMenuItem)movement.DropDownItems["hangingScarf"];
        group.ShowDropDown();
        var row = group.DropDownItems[name] as ToolStripMenuItem;
        if (row == null || !row.Available || !row.Enabled) throw new Exception("Unavailable scarf command " + name);
        return row;
    }

    static void ScarfSettings(decimal seconds, string gradient)
    {
        UseGlobalSettings(delegate(Form dialog) {
            ((Button)dialog.Controls.Find("nav外观与声音", true).Single()).PerformClick();
            var unit = (ComboBox)dialog.Controls.Find("scarfSecondsPerStep", true).Single();
            var basis = (ComboBox)dialog.Controls.Find("scarfGradient", true).Single();
            Check(unit.Visible && unit.Enabled && basis.Visible && basis.Enabled &&
                unit.Items.Contains("0.01") && unit.Items.Contains("0.1") && unit.Items.Contains("0.5") && unit.Items.Contains("60") &&
                basis.Items.Count == 2, "The global scarf controls expose an editable time step and both color rules");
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
        });
        var disk = PetConfig.Load(root);
        Check(disk.scarfSecondsPerStep == seconds && disk.scarfGradient == gradient &&
            Read<PetConfig>("config").scarfSecondsPerStep == seconds && Read<PetConfig>("config").scarfGradient == gradient,
            "Global settings persist and apply " + seconds + " seconds per step, " + gradient);
    }

    // Inspect the actual layered surface instead of reconstructing the sprite.
    static Bitmap ScarfImage()
    {
        var surface = Read<IDictionary>("surfaces")[Pose];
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

    static void CheckScarfPinAndSpring(Form host)
    {
        Check(!Outlined && !HostPinned(host), "Ordinary hanging starts with no highlight");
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
        Check(State.scarfMode == "spring" && State.scarfElasticColor == "#64B5FF", "Spring mode starts sky blue");
        Point origin = ScarfFeet;
        cursor = BeginPull(1, 40 * scale);
        Pump(70);
        Check(Pulling && OnWindow && Outlined && pet.Capture && Extension == 40 * scale &&
            ScarfFeet.Y == origin.Y + Extension && new InkFrame(pet).HasInk(ScarfAnchor(host)),
            "Vertical drag stretches the scarf below the fixed knot after Shift is released");
        CheckScarfInk(0x64b5ff, "Spring stretch keeps the selected blue");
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
        var palette = ScarfRow("scarfElasticColor");
        palette.ShowDropDown();
        ClickRow(palette.DropDownItems.OfType<ToolStripMenuItem>().Single(opt => (string)opt.Tag == "#BC91FF"));
        Pump(60);
        CheckScarfInk(0xbc91ff, "Changing the spring color refreshes the hanging sprite");
        ClickRow(WindowPinOption());
        Until(() => !HostPinned(host) && !Outlined && OnWindow, "Removing a pin clears only the highlight");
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
            int gray = 0, dark = 0, ribbon = 0;
            for (int y = 0; y < frame.Height; ++y)
            for (int x = 0; x < frame.Width; ++x)
            {
                int rgb = frame.GetPixel(x, y).ToArgb() & 0xffffff;
                if (rgb == 0x555555) ++gray;
                if (rgb == 0x241a30) ++dark;
                if (rgb == 0x1e162a) ++ribbon;
            }
            int unit = (5 * scale - 2) / 7;
            Check(gray == 4 * unit * unit && dark > 0 && ribbon == 0, reason);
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

    static void CheckScarfCountdown(Form host)
    {
        ClickRow(ScarfRow("scarfTimer"));
        Check(State.scarfMode == "timer" && !Counting, "Selecting a timer scarf does not start a timer");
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
            double deadline = Deadline;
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
            DragBy(-work.Width / 3, 0);
            Check(!OnWindow && Extension == 0 && Deadline == deadline, "Detaching clears the stretch but keeps the reminder");
            Point edge = ScarfAnchor(host);
            DragFeetTo(new Point(edge.X, edge.Y + 2));
            Until(() => OnWindow && Extension == 80 && Deadline == deadline, "Reattaching restores the reminder at its original length");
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
        FleetAction(pet, "StartScarfTimer", 1);
        DragBy(-work.Width / 3, 0);
        Until(() => !OnWindow && Finished && Read<object>("scarfNotice") != null,
            "An off-window expiry shows a standalone notification");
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
        ClickRow(ScarfRow("scarfTimer"));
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
            Check(State.scarfMode == "plain" && State.scarfElasticColor == "#64B5FF" &&
                Read<PetConfig>("config").scarfSecondsPerStep == 60 && Read<PetConfig>("config").scarfGradient == "length",
                "Old settings and profiles receive compatible scarf defaults");
            DropOnWindow(host);
            CheckScarfPinAndSpring(host);
            CheckScarfCountdown(host);
            BeginPull(0, 18 * scale);
            int releaseY = ScarfFeet.Y;
            Check(Pulling && Extension > 0, "The scarf is stretched at host destruction");
            host.Close();
            Until(() => !OnWindow && !Pulling && Pose.StartsWith("windowFalling:"), "Closing a host interrupts the held stretch");
            Check(Read<int>("windowFallStartY") == releaseY && !Counting, "The fall begins at the extended body and never starts a pending timer");
            FleetAction(pet, "StartScarfTimer", 300);
            CloseTestCompanions();
            OpenTestCompanions();
            Check(Profile(pet).scarfMode == "timer" && Profile(pet).scarfElasticColor == "#BC91FF" && !Counting &&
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
