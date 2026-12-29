using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using RalseiPet;

// Always run on FleetCheck's private Windows desktop and throwaway user profile.
internal static partial class MovementCheck
{
    static Point BottomCenter(Rectangle area)
    {
        return new Point(area.Left + area.Width / 2, area.Bottom);
    }

    static void RecoveryLayoutChecks()
    {
        var layout = typeof(PetWindow).GetMethod("RecoveryPositions", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (int count in new[] { 1, 8, 64 })
        {
            Rectangle area = new Rectangle(-1366, -768, 1366, 724);
            int[] scales = Enumerable.Range(0, count).Select(i => count == 64 ? 8 : i + 1).ToArray();
            var points = (Point[])layout.Invoke(null, new object[] { area, scales });
            Check(points.Length == count && points[0] == BottomCenter(area) && points.Distinct().Count() == count,
                "Negative coordinates and a taskbar inset preserve " + count + " distinct landing positions");
            Check(points.Select((p,i) => new Rectangle(p.X - AssetBank.Center * scales[i], p.Y - AssetBank.Ground * scales[i],
                AssetBank.BodyWidth * scales[i], AssetBank.Ground * scales[i])).All(area.Contains),
                "Every body fits the work area at its original scale for a group of " + count);
            if (count > 1)
                Check(points[1].X > points[0].X && points[2].X < points[0].X,
                    "Slot order alternates out from the center");
            if (count == 64) Check(points.Any(p => p.Y < area.Bottom), "The crowded group wraps onto higher rows");
        }
    }

    static void RecoverViaTray(PetWindow primary)
    {
        var tray = TrayOf(primary).ContextMenuStrip;
        tray.Show(primary, new Point(5,5));
        var row = (ToolStripMenuItem)tray.Items["recoverAll"];
        Check(tray.Visible && row.Available && row.Enabled && row.Text.StartsWith("找回所有桌宠"), "The tray has a direct recovery action");
        row.PerformClick();
        tray.Close();
    }

    static void CheckSoloRecovery()
    {
        string roster = Path.Combine(root, "data", "companions.json");
        string dormant = File.ReadAllText(roster);
        OpenTestCompanions();
        Check(Pets().Length == 1 && Read<bool>("clickThrough") && Read<byte>("shownAlpha") == 0, "Start with a fully transparent solo ghost");
        Point opening = pointer;
        OpenSoloTrayMenu();
        pointer = new Point(work.Right - 5, work.Bottom - 5);
        Check(menu.Items["recoverAll"].Available && Read<Point>("recoveryMenuPoint") == opening,
            "The solo tray captures the pointer before navigation to the command");
        NamedCommand("recoverAll");
        Check(Feet == BottomCenter(work) && Read<byte>("shownAlpha") == 255 && !Read<bool>("clickThrough") &&
            !HostPinned(pet) && State.ghostMode && PetConfig.Load(root).opacityPercent == 0,
            "The ghost becomes clickable at bottom center without changing desktop layer or visibility preferences");
        Check(Pets().Length == 1 && File.ReadAllText(roster) == dormant, "Solo recovery does not open or rewrite stored companions");
        var command = MenuRow("companionManagement", "recoverAll");
        Check(command.Available && !menu.Items["recoverAll"].Available, "The pet menu exposes the action under companion management");
        ClickRow(command);
        Point target = new Point(work.Left + work.Width / 3, work.Top + work.Height / 2);
        Mouse(0x201, 1, 18, 28);
        Mouse(0x200, 1, 18 + target.X - Feet.X, 28 + target.Y - Feet.Y);
        Pump(3110);
        Check(pet.Capture && Read<byte>("shownAlpha") == 255 && !Read<bool>("clickThrough"),
            "An active drag stays visible and clickable across the reveal deadline");
        Mouse(0x202, 0, 18, 28);
        Until(() => !Preference<bool>(pet, "Recovering"), "A new drag interrupts the pause and the reveal expires");
        Check(Feet == target && Read<byte>("shownAlpha") == 0 && Read<bool>("clickThrough") && Profile(pet).ghostMode,
            "The original ghost state returns at the user's new drop position");

        FleetAction(pet, "PlayManualAnimation", "lullaby");
        Check(Read<string>("pendingScene") == "lullaby", "A temporary change of form is in flight");
        pointer = new Point(SystemInformation.VirtualScreen.Left - 8192, SystemInformation.VirtualScreen.Top - 8192);
        RecoverViaTray(pet);
        Check(Feet == BottomCenter(Screen.FromPoint(pointer).WorkingArea),
            "An opening point from a disconnected monitor falls back to the nearest live display");
        pointer = opening;
        Check(Read<string>("temporaryForm") == null && Read<string>("pendingScene") == null &&
            Read<object>("flyingHat") == null && Read<string>("action") == "whiteIdle" && State.form == "white",
            "The tray can recover mid-change without playing the pending scene or saving the borrowed form");
        CloseTestCompanions();
    }

    static void CheckFleetRecovery()
    {
        OpenTestCompanions();
        var members = Pets().OrderBy(Slot).ToArray();
        var order = new[] { 3, 2, 4 };
        Check(members.Length == 8 && FleetSlots().SequenceEqual(order), "Eight live pets include a fleet led by a guest");
        using (var host = new Form { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(work.Left + work.Width / 6,
            work.Top + work.Height / 4, work.Width * 2 / 3, work.Height / 2) })
        {
            host.Show();
            DropOnWindow(host);
            SelectPet(members[1]);
            var frame = VisibleFrame(host);
            var second = new Point(frame.Left + frame.Width * 3 / 4, frame.Top);
            DragFeetTo(second);
            Until(() => HostPinned(host) && HangingAt(second), "A pair shares the pinned host");
            host.Hide();
            Until(() => !members[0].Visible && !members[1].Visible, "Both pets are suspended on a hidden application");
            FleetAction(members[6], "Recall");
            FleetAction(members[7], "StartWindowFall");
            Check(Field<object>(members[6], "landingFlight") != null && Field<string>(members[7], "action") == "window-fall",
                "Recovery starts during a home flight and a window fall");
            RecoverViaTray(members[0]);
            Check(!HostPinned(host) && members.All(p => p.Visible && Field<object>(p, "windowSupport") == null &&
                Field<object>(p, "landingFlight") == null && Field<object>(p, "follow") == null &&
                Field<string>(p, "action") == Profile(p).form + "Idle"), "Both pins are released without a splat and active motion stops");
            var positions = members.Select(CompanionFeet).ToArray();
            Check(positions[0] == BottomCenter(work) && positions.Distinct().Count() == 8 &&
                members.All(p => Field<byte>(p, "shownAlpha") == 255 && !Field<bool>(p, "clickThrough")),
                "Fleet ghosts, personal ghosts and nonmembers all appear and accept input");
            Check(members.All(p => Profile(p).hasHome && Profile(p).homeX == work.Left + 80 + Slot(p) &&
                Profile(p).homeY == work.Top + 180 && Profile(p).scale == 2 && Profile(p).windowPinEnabled && Profile(p).windowSnapEnabled),
                "Recovery preserves all home coordinates, sizes and hanging preferences");
            host.Close();
            Pump(360);
            Check(members.Select(CompanionFeet).SequenceEqual(positions), "Closing the previously released host has no effect");
            FleetAction(members[5], "PlayManualAnimation", "wave");
            Pump(100);
            Check(Field<string>(members[5], "action") == "wave", "A manual command takes effect during recovery");
            Pump(1650);
            Check(members.All(p => Preference<bool>(p, "Recovering")) && members.Take(5).Select(CompanionFeet).SequenceEqual(positions.Take(5)),
                "The lineup remains stationary for the reveal");
            Until(() => members.All(p => !Preference<bool>(p, "Recovering")) && order.All(i => Field<object>(members[i], "follow") != null),
                "The previous fleet resumes following after three seconds", 1900);
            Check(FleetSlots().SequenceEqual(order) && order.All(i => Field<bool>(members[i], "clickThrough")) &&
                Field<bool>(members[5], "clickThrough") && !Field<bool>(members[0], "clickThrough"),
                "Ordered membership and individual and fleet ghost modes survive the pause");
            FleetAction(members[0], "DisperseFleet");
            RecoverViaTray(members[0]);
            Check(Profile(members[0]).fleetDispersed && FleetSlots().SequenceEqual(order),
                "Recovery never gathers a deliberately dispersed fleet");
        }
        using (var pinned = new Form { StartPosition = FormStartPosition.Manual, TopMost = true,
            Bounds = new Rectangle(work.Left + work.Width / 6, work.Top + work.Height / 4, work.Width * 2 / 3, work.Height / 2) })
        {
            pinned.Show();
            SelectPet(members[0]);
            DropOnWindow(pinned);
            FleetAction(members[6], "SendBackCompanion");
            SelectPet(members[7]);
            CompanionCommand("recoverAll");
            Check(!Field<bool>(members[0], "windowSuspended") && Field<object>(members[0], "windowSupport") == null &&
                HostPinned(pinned), "Recovering from a guest's menu preserves the application's original topmost state");
            var saved = Json.Read<PetState[]>(Path.Combine(root, "data", "companions.json"));
            Check(Pets().Length == 7 && saved[5] == null && saved[6].x == members[7].Left && saved[6].y == members[7].Top,
                "A removed slot stays empty and later slots save their new positions under the original IDs");
        }
        CloseTestCompanions();
    }

    internal static void TestRecovery(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = new Point(work.Left + 10, work.Top + 10);
        RecoveryLayoutChecks();
        string path = Path.Combine(root, "pet.config.json");
        var config = Json.Read<Dictionary<string,object>>(path);
        config["sceneSoundsEnabled"] = false;
        config["gameFramesPerSecond"] = 30;
        var profiles = Enumerable.Range(0, 64).Select(i => new PetState {
            scale = 2, form = "white", movementMode = "still", positioned = true,
            x = work.Left + 12, y = work.Top + 15, automaticIdle = false, windEnabled = false,
            windowSnapEnabled = true, windowPinEnabled = true, hasHome = true, autoGreetEnabled = false,
            homeX = work.Left + 80 + i, homeY = work.Top + 180
        }).ToArray();
        foreach (int count in new[] { 1, 8, 64 })
        {
            config["desktopOnly"] = count != 8;
            config["multiplayerEnabled"] = count > 1;
            config["opacityPercent"] = count == 1 ? 0 : 100;
            profiles[0].ghostMode = count == 1;
            profiles[0].fleetGhostMode = count == 8;
            profiles[0].fleetSlots = count == 8 ? new List<int> { 3, 2, 4 } : new List<int>();
            profiles[5].ghostMode = true;
            if (count == 64) foreach (var p in profiles) p.scale = 8;
            Json.WriteAtomic(path, config);
            Json.WriteAtomic(Path.Combine(root, "data", "state.json"), profiles[0]);
            Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), profiles.Skip(1).Take(Math.Max(1,count - 1)).ToArray());
            if (count == 1) CheckSoloRecovery();
            else if (count == 8) CheckFleetRecovery();
            else
            {
                Open(() => pointer, false);
                SelectPet(Member(0));
                RecoverViaTray(pet);
                var all = Pets();
                Check(all.Length == 64 && all.Select(CompanionFeet).Distinct().Count() == 64 &&
                    all.All(p => !HostPinned(p) && Profile(p).scale == 8 && p.Visible && work.Contains(new InkFrame(p).bounds)),
                    "64 large pets fit on their desktop without scaling or sharing a slot");
                FleetAction(Member(1), "ChangeScale", 1);
                RecoverViaTray(pet);
                Pump(180);
                Check(Profile(Member(1)).scale == 1 && Above(Member(1), pet),
                    "A tiny pet stays in front of a large neighbor even after the desktop ordering timer runs");
                CloseTestCompanions();
            }
        }
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
