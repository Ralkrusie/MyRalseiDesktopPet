using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using RalseiPet;

internal static partial class MovementCheck
{
    static void FleetAction(PetWindow target, string name, params object[] arguments)
    {
        Type[] types = arguments.Select(value => value.GetType()).ToArray();
        MethodInfo command = typeof(PetWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, types, null);
        command.Invoke(target, arguments);
    }

    static void CheckParkedSpringChain(PetWindow[] fleet)
    {
        PetWindow head = fleet[0];
        int startX = CompanionFeet(head).X;
        pointer.Offset(160, 0);
        Until(() => CompanionFeet(head).X > startX + 60 && fleet.All(p => Stopped(p) &&
            Field<string>(p, "shownKey").Contains("Rest")), "The spring chain parks after travelling right", 8000);
        Point[] parked = fleet.Select(CompanionFeet).ToArray();
        foreach (int side in new[] { -1, 1 })
        {
            // Just outside the visible body, still inside the head's spring wake radius at 1x.
            pointer = new Point(parked[0].X + side * 20, parked[0].Y - 20);
            bool stayed = true;
            Pump(650, () => stayed &= fleet.All(Stopped) && fleet.Select(CompanionFeet).SequenceEqual(parked));
            Check(stayed && Field<int>(head, "facing") == side,
                "The parked head can look to side " + side + " while every link keeps its spot");
        }
        bool held = true;
        Action sample = () => held &= fleet.All(Stopped) && fleet.Select(CompanionFeet).SequenceEqual(parked);
        for (int dx = 18; dx >= -58; dx -= 2)
        {
            pointer.X = parked[0].X + dx;
            Pump(18, sample);
        }
        foreach (int dx in new[] { -54, -59, -58 })
        {
            pointer.X = parked[0].X + dx;
            Pump(200, sample);
        }
        Check(held, "Every parked window stays on the same pixel throughout a short reverse, jitter and hold");
        pointer.X = parked[0].X - 82;
        Until(() => CompanionFeet(head).X < parked[0].X - 10 && fleet.All(Stopped) &&
            CompanionFeet(fleet[1]).X > CompanionFeet(head).X && CompanionFeet(fleet[2]).X > CompanionFeet(fleet[1]).X,
            "Pulling the pointer past the fleet's reverse start distance releases and reverses the spring chain", 8000);
    }

    // Exercise actual walk legs, animations, HWNDs and saves on the harness's private desktop.
    static void TestFleetStates()
    {
        work = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        pointer = new Point(work.Left + work.Width / 2, work.Top + work.Height / 2);
        string profile = Path.Combine(root, "data", "state.json");
        string roster = Path.Combine(root, "data", "companions.json");
        var inputs = new[] { profile, roster, profile + ".bak", roster + ".bak" };
        var originals = inputs.ToDictionary(file => file, file => File.Exists(file) ? File.ReadAllBytes(file) : null);
        try
        {
            Func<int, string, PetState> initial = (slot, mode) => new PetState {
                form = "white", scale = 1, x = pointer.X + (slot - 2) * 60, y = pointer.Y, positioned = true,
                movementMode = mode, automaticIdle = false, windEnabled = false, ghostMode = slot == 2 };
            Json.WriteAtomic(profile, initial(0, "edge"));
            Json.WriteAtomic(roster, new[] {initial(1, "nearby"), initial(2, "still"), initial(3, "still")});
            OpenTestCompanions();
            PetWindow head = Member(1), edge = Member(0), still = Member(2), free = Member(3);
            var movement = Field<PetConfig>(head, "config").movement;
            movement.pixelsPerSecond = 100;
            movement.nearbyPauseMin = movement.nearbyPauseMax = movement.edgePause = 1;
            FleetAction(head, "JoinFleet"); FleetAction(edge, "JoinFleet"); FleetAction(still, "JoinFleet");
            CheckFleet(1, 0, 2);
            PetWindow[] fleet = { head, edge, still };
            FleetAction(edge, "SetPointerLocked", true);
            Check(!Preference<bool>(edge, "SyncMouse") && !Preference<bool>(edge, "FleetDispersed") &&
                fleet.All(p => Field<object>(p, "follow") != null), "A continuous fleet stays gathered when a game captures the pointer");
            FleetAction(edge, "SetPointerLocked", false);
            CheckParkedSpringChain(fleet);
            FleetAction(head, "ToggleFleetGhost");
            Check(ActivePets().All(p => Preference<bool>(p, "EffectiveGhostMode")) &&
                !Profile(head).ghostMode && Profile(still).ghostMode, "Fleet ghosting preserves individual ghost preferences");
            Point home = new Point(pointer.X + 30, pointer.Y - 80);
            Profile(head).hasHome = true;
            Profile(head).homeX = home.X;
            Profile(head).homeY = home.Y;
            Point outsiderStart = CompanionFeet(free);
            Point[] start = fleet.Select(CompanionFeet).ToArray();
            Field<PetConfig>(edge, "config").interaction.dispersalSpeedMultiplier = .75;
            FleetAction(edge, "DisperseFleet");
            Check(fleet.All(p => Field<double>(p, "landingSpeed") == 1.5),
                "Pinned and unpinned fleet members use the selected dispersal speed multiplier");
            Check(FleetSlots().SequenceEqual(new[] { 1, 0, 2 }) && ActivePets().Length == 0 &&
                Preference<bool>(head, "FleetDispersed"), "Dispersing suspends all fleet members and preserves the ordered roster");
            Check(!Preference<bool>(head, "EffectiveGhostMode") && Preference<bool>(still, "EffectiveGhostMode"),
                "Dispersed members immediately recover their personal display state");
            var destinations = fleet.Select(member => Field<Point>(member, "landingTarget")).ToArray();
            Check(destinations[0] == home && destinations.Distinct().Count() == fleet.Length &&
                Enumerable.Range(1, 2).All(i => Math.Pow(destinations[i].X-start[i].X, 2) + Math.Pow(destinations[i].Y-start[i].Y, 2) >= 55*55),
                "The pinned pet aims for home and the others aim for widely separated destinations");
            Check(fleet.All(p => Field<object>(p, "landingFlight") != null && Field<object>(p, "leg") == null &&
                Field<string>(p, "shownKey").Contains("Float")) && Field<object>(free, "landingFlight") == null && CompanionFeet(free) == outsiderStart,
                "Dispersing starts immediate follow flight poses for fleet members only");
            bool[] moved = new bool[fleet.Length], halted = new bool[fleet.Length];
            Until(delegate {
                for (int i = 0; i < fleet.Length; i++)
                {
                    Point feet = CompanionFeet(fleet[i]);
                    moved[i] |= feet != start[i] && feet != destinations[i] && Field<string>(fleet[i], "shownKey").Contains("Float");
                    halted[i] |= feet == destinations[i] && Field<string>(fleet[i], "shownKey").Contains("Halt");
                }
                return moved.All(value => value) && halted.All(value => value);
            }, "Pinned and unpinned members fly through intermediate positions and play the halt at their exact targets");
            Check(Profile(head).movementMode == "nearby" && new Point(Profile(head).centerX, Profile(head).centerY) == home,
                "Landing preserves the pinned pet's nearby walking mode and sets its activity center");
            bool wandered = false, roamed = false;
            Until(delegate {
                wandered |= Field<object>(head, "leg") != null;
                roamed |= Field<object>(edge, "leg") != null;
                return wandered && roamed && Field<object>(still, "leg") == null;
            }, "Scattered pets resume nearby walking, edge roaming or standing independently");
            FleetAction(edge, "SetPointerLocked", true);
            FleetAction(edge, "SetPointerLocked", false);
            Pump(150);
            Check(State.fleetDispersed && fleet.All(p => Field<object>(p, "follow") == null),
                "Unlock leaves an explicitly dispersed fleet in its independent activities");
            FleetAction(edge, "RemoveFleetTail"); FleetAction(free, "JoinFleet");
            Check(FleetSlots().SequenceEqual(new[] { 1, 0, 3 }) && ActivePets().Length == 0 &&
                Field<object>(free,"follow") == null, "Editing the dispersed roster leaves every pet in its independent activity");
            Profile(free).hasHome = true;
            Profile(free).homeX = pointer.X;
            Profile(free).homeY = pointer.Y;
            FleetAction(free, "Recall");
            Until(() => CompanionFeet(free) == pointer && Preference<bool>(free, "IsFleetMember"),
                "Recalling a dispersed member to its fixed landing spot preserves its place at the next gathering");
            CloseTestCompanions();
            // Stale per-member active flags must not override the dispersed roster on restart.
            var stale = Json.Read<PetState[]>(roster);
            foreach (var p in stale.Where(p => p != null)) p.isFollowingMouse = true;
            Json.WriteAtomic(roster, stale);
            OpenTestCompanions();
            head = Member(1); edge = Member(0); still = Member(2); free = Member(3);
            Check(FleetSlots().SequenceEqual(new[] { 1, 0, 3 }) && ActivePets().Length == 0 && Preference<bool>(head,"FleetDispersed"),
                "Restart restores a dispersed roster with its head, order and inactive members");
            var config = Field<PetConfig>(head, "config");
            string action = config.actions.Keys.First(id => config.CanPlay(id, "white"));
            FleetAction(head, "PlayAction", action);
            FleetAction(edge, "PlayAction", action, true);
            FleetAction(free, "SwitchForm", "black");
            FleetAction(still, "PlayAction", action);
            FleetAction(head, "ToggleFollowGathering");
            CheckFleet(1, 0, 3);
            Check(ActivePets().All(p => Field<object>(p,"follow") != null && Field<object>(p,"leg") == null &&
                Field<string>(p,"action") != action && !Preference<bool>(p,"SwitchingForm")) &&
                Field<string>(still,"action") == action, "Gather interrupts members' manual, automatic and form animations but leaves an outsider playing");
            FleetAction(head, "DisperseFleet"); FleetAction(edge, "GatherFleet");
            Check(ActivePets().All(p => Field<object>(p,"landingFlight") == null && Field<object>(p,"follow") != null),
                "Gathering mid-flight redirects every member into active follow");
            PetWindow[] gathered = { head, edge, free };
            FleetAction(head, "DisperseFleet");
            OpenMemberThroughTray(head);
            NamedCommand("fleetManagement", "fleetFollowStyle", "syncMouse");
            Check(!State.fleetDispersed && gathered.All(p => Preference<bool>(p, "SyncMouse") && Field<object>(p, "follow") != null),
                "Selecting mouse sync from fleet management gathers the roster immediately");
            config.movement.nearbyPauseMin = config.movement.nearbyPauseMax = config.movement.edgePause = 1;
            Point center = new Point(work.Left + work.Width / 3, pointer.Y);
            FleetAction(head, "SetCenter", center);
            int radius = config.movement.nearbyRadius * Profile(head).scale;
            FleetAction(head, "PlaceFeet", new Point(center.X + radius + 60, center.Y));
            int leftEdge = work.Left + AssetBank.Center * Profile(edge).scale;
            FleetAction(edge, "PlaceFeet", new Point(leftEdge + 50, center.Y));
            Point stillFeet = CompanionFeet(free);
            FleetAction(edge, "SetPointerLocked", true);
            Check(FleetSlots().SequenceEqual(new[] {1, 0, 3}) && Preference<bool>(edge, "FleetDispersed") &&
                !State.fleetDispersed && gathered.All(p => Field<object>(p, "follow") == null) &&
                Field<object>(still, "landingFlight") == null, "Capture releases synced members without changing the saved fleet order");
            Until(() => CompanionFeet(edge).X == leftEdge && Field<object>(edge, "leg") != null,
                "The edge-roaming member returns to the nearest edge and patrols", 8000);
            Until(() => Math.Abs(CompanionFeet(head).X - center.X) <= radius && Math.Abs(CompanionFeet(head).Y - center.Y) <= radius &&
                Field<object>(head, "leg") != null, "The nearby-walking member resumes walking inside its original range", 8000);
            Check(Profile(head).centerX == center.X && Profile(head).centerY == center.Y && Profile(head).homeX == home.X &&
                Profile(head).homeY == home.Y && CompanionFeet(free) == stillFeet && Field<object>(free, "landingFlight") == null,
                "Nearby sync preserves the walking center and fixed home while the still member stays where it stopped");
            FleetAction(edge, "SetPointerLocked", false);
            Until(() => FleetSlots().SequenceEqual(new[] {1, 0, 3}) && gathered.All(p => Field<object>(p, "follow") != null),
                "Unlock gathers the same members with their original head");
            SelectPet(edge);
            FleetAction(edge, "SetPointerLocked", true);
            FleetAction(edge, "ToggleFollowGathering");
            FleetAction(edge, "SetPointerLocked", false);
            Check(State.fleetDispersed && Preference<bool>(edge, "SyncMouse") && gathered.All(p => Field<object>(p, "follow") == null),
                "Manually stopping the synced fleet keeps its activities and policy after the game releases the cursor");
            OpenMemberThroughTray(edge);
            NamedCommand("fleetFollowStyle", "continuousFollow");
            FleetAction(head, "DisperseFleet");
            FleetAction(head, "SetFleetFollowStyle", FollowStyle.Path);
            Point gatherStart = CompanionFeet(head);
            pointer = new Point(gatherStart.X + 160, gatherStart.Y - 50);
            FleetAction(head, "GatherFleet");
            Until(() => CompanionFeet(head) != gatherStart && Field<bool>(head, "gatheringIntoPathFormation") &&
                Field<string>(head, "shownKey").Contains("Float"), "A path member flies toward its live slot from its current position");
            FleetAction(head, "DisperseFleet");
            Check(Field<object>(head, "follow") == null && Field<object>(head, "landingFlight") != null &&
                Field<Point>(head, "landingTarget") == home, "Dispersing during path assembly redirects flight back home");
            FleetAction(head, "GatherFleet");
            Until(() => !Field<bool>(head, "gatheringIntoPathFormation") && Field<string>(head, "shownKey").Contains("Float"),
                "A gathered path member reaches its slot and continues hovering", 10000);
            FleetAction(free, "SelectMode", "nearby");
            Check(Profile(free).isFollowingMouse && Profile(free).movementMode == "nearby" &&
                Field<object>(free, "follow") != null, "Preselecting a follower's later activity keeps it in the active fleet");
            FleetAction(free, "Recall");
            Until(() => !Preference<bool>(free, "IsFleetMember") && CompanionFeet(free) == new Point(Profile(free).homeX, Profile(free).homeY),
                "Recalling an actively following member explicitly leaves the fleet and returns home");
            FleetAction(head, "LeaveFleet");
            Check(Preference<bool>(edge, "IsFleetHead") && Profile(head).movementMode == "nearby",
                "The second member takes the lead while the former head retrieves its nearby walk");
            FleetAction(edge, "RemoveFleetTail");
            CheckFleet(0);
            FleetAction(edge, "EndFleet");
            Check(FleetSlots().Length == 0 && !Preference<bool>(edge,"FleetDispersed") &&
                Profile(edge).movementMode == "edge" && Pets().Length == 4, "Ending even a single-member fleet frees its roster and retains every desktop pet");
            CheckSendBackAndRecovery(profile, roster);
        }
        finally
        {
            if (Pets().Length != 0) { Member(0).Close(); Pump(40); }
            foreach (var file in originals)
                if (file.Value != null) File.WriteAllBytes(file.Key, file.Value);
                else if (File.Exists(file.Key)) File.Delete(file.Key);
        }
    }

    static void CheckSendBackAndRecovery(string profile, string roster)
    {
        PetWindow zero = Member(0), departing = Member(1), remaining = Member(2);
        FleetAction(departing, "TogglePersonalGhost");
        FleetAction(departing, "JoinFleet");
        Check(Profile(departing).ghostMode && !Preference<bool>(departing, "EffectiveGhostMode"),
            "A personal ghost can found an ordinary fleet without changing its personal preference");
        FleetAction(departing, "ToggleFleetGhost");
        FleetAction(remaining, "JoinFleet");
        FleetAction(departing, "DisperseFleet");
        Profile(departing).hasHome = true;
        Profile(departing).homeX = 897;
        Profile(departing).automaticIdle = false;
        FleetAction(departing, "WriteState");
        string trace = Path.Combine(root, "verification", "companion-1-trace.jsonl");
        Check(File.Exists(trace), "The diagnostic trace is present before dismissal");
        using (var locked = new FileStream(roster, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var answer = new System.Windows.Forms.Timer { Interval = 45 })
        {
            answer.Tick += delegate {
                IntPtr popup = GetActiveWindow();
                var name = new System.Text.StringBuilder(64);
                GetClassName(popup, name, name.Capacity);
                if (name.ToString() == "#32770") PostMessage(popup, 0x10, IntPtr.Zero, IntPtr.Zero);
            };
            answer.Start();
            FleetAction(departing, "SendBackCompanion");
        }
        Check(!departing.IsDisposed && File.Exists(trace) && FleetSlots().SequenceEqual(new[] {1, 2}) &&
            Json.Read<PetState[]>(roster + ".bak")[0] != null &&
            Json.Read<PetState>(profile + ".bak").fleetSlots.SequenceEqual(new[] {1, 2}),
            "A blocked send-back preserves the live pet, original fleet order, trace and recoverable profile");
        FleetAction(departing, "SendBackCompanion");
        Check(departing.IsDisposed && !File.Exists(trace) && Pets().Length == 3,
            "Sending back a companion closes the window and deletes its diagnostic trace");
        foreach (string suffix in new[] { "", ".bak" })
        {
            var stored = Json.Read<PetState[]>(roster + suffix);
            var desktop = Json.Read<PetState>(profile + suffix);
            Check(stored[0] == null && stored[1] != null && stored[2] != null &&
                desktop.fleetSlots.SequenceEqual(new[] {2}) && desktop.fleetDispersed,
                "Sending the companion back removes it from its profile and the dispersed fleet in " +
                (suffix == "" ? "the primary save" : "both recovery snapshots"));
        }
        CloseTestCompanions();
        Check(File.Exists(Path.Combine(root, "verification", "companion-2-trace.jsonl")),
            "Normal program exit retains other companions' diagnostic records");
        File.WriteAllText(profile, "{");
        File.WriteAllText(roster, "{");
        OpenTestCompanions();
        zero = Member(0);
        Check(Pets().Length == 3 && FleetSlots().SequenceEqual(new[] {2}) &&
            Preference<bool>(Member(2), "FleetDispersed"), "Recovering both saves cannot resurrect a companion that was sent back");
        var settings = Field<PetConfig>(zero, "config");
        FleetAction(zero, "ChangeScale", settings.defaultScale == 2 ? 3 : 2);
        FleetAction(zero, "InviteCompanion");
        PetWindow fresh = Member(1);
        var record = Profile(fresh);
        Check(Preference<string>(zero, "CompanionName") == "伙伴0" && Preference<string>(fresh, "CompanionName") == "伙伴1" &&
            record.form == "white" && record.scale == settings.defaultScale && !record.ghostMode &&
            !record.hasHome && record.automaticIdle && record.movementMode == "still" && !record.isFollowingMouse &&
            !Preference<bool>(fresh, "IsFleetMember"), "Reinviting the same number creates a white companion with fresh defaults");
    }
}
