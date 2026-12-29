using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace RalseiPet;

internal sealed partial class PetView
{
    readonly Roster group;
    readonly int slot;
    PetView Main => group.Main;
    string Label => "伙伴" + slot;
    bool Joined { get; set; }
    bool Ghost => !Revealed && pointer.SupportsClickThrough &&
        (config.multiplayerEnabled && pet.Following ? Main.State.fleetGhostMode == true : State.ghostMode);
    // Preserve pass-through after dispersal until the game releases the pointer.
    internal bool PassingGame { get; private set; }
    internal Roster Party => group;
    internal PetState State => pet.State;

    internal sealed partial class Roster
    {
        internal readonly PetView Main;
        internal readonly List<PetView> Windows = new();
        internal readonly List<PetView> Fleet = new();
        readonly FleetLayout layout = new();
        readonly WindowMoves moves = OperatingSystem.IsWindows() ? new() : null;
        readonly PetState[] profiles = new PetState[FollowFormation.MaxCompanions - 1];
        readonly string rosterPath;
        PetState Primary => Main.State;
        PetConfig Config => Main.config;
        double Now => Main.Now;
        public bool Locked { get; private set; }
        public bool Enabled => Config.multiplayerEnabled ? Fleet.Count > 0 && !Primary.fleetDispersed : Primary.soloFollowEnabled;
        public bool Closing { get; private set; }
        public string Warning;
        double lastHover = double.NegativeInfinity;
        bool restoring;
        Point? previousAim;
        double fastUntil;

        public Roster(PetView main)
        {
            Main = main;
            Windows.Add(main);
            Edges = new DesktopEdges(Main.WorkAt, IgnoreWindow, !Main.injected);
            if (main.stateFile == null) return;
            rosterPath = Path.Combine(Path.GetDirectoryName(main.stateFile), "companions.json");
            foreach (string path in new[] { rosterPath, rosterPath + ".bak" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var saved = Json.Read<PetState[]>(path);
                    if (saved == null) continue;
                    Array.Copy(saved, profiles, Math.Min(profiles.Length, saved.Length));
                    foreach (var state in profiles) state?.Normalize(Config.defaultScale);
                    break;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
                {
                    Warning = "伙伴存档无法读取，尝试从备份恢复。";
                }
            }
        }

        public void Restore()
        {
            restoring = true;
            Primary.fleetSlots = (Primary.fleetSlots ?? []).Where(id => id == 0 ||
                id > 0 && id <= profiles.Length && profiles[id - 1] != null).Distinct().ToList();
            if (Config.multiplayerEnabled)
            {
                for (int i = 0; i < profiles.Length; i++)
                    if (profiles[i] != null && !Windows.Any(v => v.slot == i + 1)) Open(i + 1, profiles[i]);
            }
            else
            {
                foreach (var child in Windows.Skip(1).ToArray()) child.Close();
            }
            restoring = false;
            CheckForCapture();
            Reconcile();
            foreach (var v in Windows)
                if (v.pet.SyncActivity && !v.pet.Following) v.pet.Resume(Now, true);
        }

        PetView Open(int slot, PetState state)
        {
            state.favoriteAnimations = Primary.favoriteAnimations;
            state.automaticIdle = Primary.automaticIdle;
            state.windEnabled = Primary.windEnabled;
            var child = new PetView(Main.root, Config, Main.stateFile,
                Main.injected ? new DesktopPointer() : null, Main, slot, state);
            Windows.Add(child);
            try { child.Show(); }
            catch { Windows.Remove(child); throw; }
            return child;
        }

        public void Reconcile(bool reset = false, bool gathering = false)
        {
            foreach (var previous in Fleet) previous.Joined = false;
            Fleet.Clear();
            if (Config.multiplayerEnabled)
                foreach (int id in Primary.fleetSlots)
                    if (Windows.Find(v => v.slot == id) is PetView member)
                    {
                        member.Joined = true;
                        Fleet.Add(member);
                    }
            layout.SetMembers(Fleet.Select(v => v.pet));
            if (!Primary.syncMouse) Locked = false;
            foreach (var v in Windows)
            {
                v.State.fleetFollowStyle = Primary.fleetFollowStyle;
                v.State.fleetClickThrough = Primary.fleetClickThrough;
                v.State.isFollowingMouse = Enabled && (!Config.multiplayerEnabled || v.Joined);
                bool protectInput = Locked && !v.PassingGame && v.State.isFollowingMouse;
                v.PassingGame = Locked && (v.PassingGame || v.State.isFollowingMouse);
                v.pet.SyncActivity = Primary.syncMouse && (!Config.multiplayerEnabled || v.Joined);
                bool active = v.State.isFollowingMouse && !Locked && Main.pointer.SupportsTracking;
                bool start = active && (reset || !v.pet.Following);
                bool resume = !active && (v.pet.Following || (gathering && Locked && v.State.isFollowingMouse));
                if (protectInput || start || resume) v.CancelGesture();
                if (protectInput) v.SetThrough(true); // Even while an open menu suspends ApplyMouse.
                if (start) v.ResetWindowPose();
                if (start) v.pet.StartFollow(Primary.fleetFollowStyle, Now, gathering);
                if (resume) v.pet.Resume(Now, Primary.syncMouse);
                var ambient = Config.ambient;
                v.pet.Leader = !Config.multiplayerEnabled || Fleet.FirstOrDefault() == v;
                v.pet.PlayFavorites = (!Config.multiplayerEnabled ? ambient.playSolo :
                    !v.Joined ? ambient.playOutsideFleet :
                    !active ? ambient.playForDispersedFleet :
                    v.pet.Leader ? ambient.playForFleetHead : ambient.playForFleetMembers) ?? true;
            }
            Main.UpdateKeys();
            Main.RequestTrayRefresh();
        }

        public void Save(bool removed = false)
        {
            if (Main.stateFile == null || restoring || Closing) return;
            Main.RequestTrayRefresh();
            foreach (var v in Windows) v.pet.RecordPosition();
            try
            {
                if (Config.multiplayerEnabled)
                    Json.WriteAtomic(rosterPath, profiles);
                Json.WriteAtomic(Main.stateFile, Primary);
                if (removed)
                {
                    // Old recovery files must not assign a reused slot to the old fleet.
                    Json.WriteAtomic(rosterPath + ".bak", profiles, false);
                    Json.WriteAtomic(Main.stateFile + ".bak", Primary, false);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Warning = "无法保存桌宠存档，请检查用户目录权限。";
                Console.Error.WriteLine(e);
            }
        }

        public void Close()
        {
            Save();
            Closing = true;
            layout.SetMembers([]);
            Fleet.Clear();
            foreach (var child in Windows.Skip(1).ToArray()) child.Close();
            Edges.Dispose();
        }

        public void Remove(PetView v)
        {
            Windows.Remove(v);
            if (restoring || Closing || v == Main) return;
            profiles[v.slot - 1] = null;
            Primary.fleetSlots.Remove(v.slot);
            Reconcile();
            Save(true);
        }

        static Rectangle Body(Point feet, int zoom) => ScatterLayout.Body(feet, zoom);

        static Point Space(Rectangle work, int zoom, List<Rectangle> occupied, Point? near = null)
        {
            var bounds = Walking.Bounds(work, zoom);
            var best = bounds.Location;
            double cost = double.PositiveInfinity;
            for (int i = 0; i < 128; i++)
            {
                var p = new Point(Random.Shared.Next(bounds.Left, bounds.Right + 1),
                    Random.Shared.Next(bounds.Top, bounds.Bottom + 1));
                var box = Body(p, zoom);
                double score = 0;
                foreach (var other in occupied)
                {
                    var overlap = Rectangle.Intersect(box, other);
                    score += overlap.Width * overlap.Height;
                }
                if (near.HasValue) score += (Math.Abs(near.Value.X - p.X) + Math.Abs(near.Value.Y - p.Y)) / 100000d;
                if (score >= cost) continue;
                best = p;
                cost = score;
                if (cost == 0) break;
            }
            occupied.Add(Body(best, zoom));
            return best;
        }

        public PetView Invite(PetView owner, bool join)
        {
            int index = Array.IndexOf(profiles, null);
            if (!Config.multiplayerEnabled || index < 0) return null;
            int scale = Config.defaultScale;
            var location = Walking.Window(Space(owner.pet.Work, scale, Windows.ConvertAll(v => Body(v.pet.Feet, v.Zoom)),
                owner.pet.Feet), scale);
            var state = new PetState(Config) { scale = scale, positioned = true, x = location.X, y = location.Y };
            var child = Open(index + 1, state);
            profiles[index] = state;
            if (join) Join(child);
            else { Reconcile(); Save(); }
            return child;
        }

        public void Join(PetView v)
        {
            if (!Config.multiplayerEnabled || v.Joined) return;
            if (Fleet.Count == 0) { Primary.fleetDispersed = false; Primary.fleetGhostMode = false; }
            Primary.fleetSlots.Add(v.slot);
            Reconcile();
            Save();
        }

        public void Leave(PetView v)
        {
            if (!v.Joined) return;
            Primary.fleetSlots.Remove(v.slot);
            Reconcile();
            Save();
        }

        public void End()
        {
            Primary.fleetSlots.Clear();
            Primary.fleetDispersed = false;
            Primary.fleetGhostMode = null;
            Reconcile();
            Save();
        }

        public void RandomHomes(Rectangle area)
        {
            var occupied = Windows.Where(v => !v.Joined).Select(v => Body(v.pet.Feet, v.Zoom)).ToList();
            foreach (var v in Fleet)
            {
                Point p = Space(area, v.Zoom, occupied);
                v.State.homeX = p.X;
                v.State.homeY = p.Y;
                v.State.hasHome = true;
            }
            Save();
        }

        // Settings reloads and shortcuts can arrive mid desktop switch.
        // In sync mode, only Tick can release a lock once the cursor returns.
        void CheckForCapture()
        {
            if (Primary.syncMouse && Locked) return;
            Locked = Main.pointer.IsLocked(Primary.syncMouse, Now);
        }

        public void Start(PetView owner, FollowStyle style, bool sync)
        {
            if (!Main.pointer.SupportsTracking) return;
            bool alreadySynchronized = Primary.syncMouse && Locked;
            Primary.syncMouse = sync && (OperatingSystem.IsWindows() || Main.injected);
            Primary.fleetFollowStyle = style;
            if (Config.multiplayerEnabled)
            {
                if (!owner.Joined) Primary.fleetSlots.Add(owner.slot);
                Primary.fleetDispersed = false;
            }
            else Primary.soloFollowEnabled = true;
            CheckForCapture();
            // When already locked, toggling only changes what happens on unlock.
            Reconcile(true, gathering: !alreadySynchronized || !Locked);
            Save();
        }

        public void Stop(bool scatter = true)
        {
            if (!Enabled) return;
            var moving = Config.multiplayerEnabled ? Fleet.ToList() : [Main];
            if (Config.multiplayerEnabled) Primary.fleetDispersed = true;
            else Primary.soloFollowEnabled = false;
            Reconcile();
            if (!Primary.syncMouse && scatter)
            {
                var occupied = Windows.Except(moving).Select(v => Body(v.pet.Feet, v.Zoom)).ToList();
                var targets = ScatterLayout.Plan(moving.ConvertAll(v => v.pet), occupied, Main.WorkAt, Random.Shared);
                for (int i = 0; i < moving.Count; i++) moving[i].pet.Resume(Now, false, targets[i]);
            }
            Save();
        }

        public void Toggle()
        {
            foreach (var v in Windows) if (v.ContextMenu.IsOpen) v.ContextMenu.Close();
            if (Enabled) Stop();
            else if (!Config.multiplayerEnabled || Fleet.Count != 0)
                Start(Fleet.FirstOrDefault() ?? Main, Primary.fleetFollowStyle, Primary.syncMouse);
        }

        public void Recover()
        {
            Stop(false);
            Primary.fleetGhostMode = false;
            foreach (var v in Windows) { v.State.ghostMode = false; v.SetThrough(v.PassingGame); }
            Main.UpdateKeys();
            Save();
        }

        public void Tick()
        {
            if (restoring || Closing) return;
            var mouse = Main.pointer;
            double now = Now;
            Point? cursor = mouse.TryGetPosition(out int x, out int y) ? new Point(x, y) : null;
            // Continue polling through the last member's departure. Losing
            // the coordinate for a tick must not end a game's capture.
            bool locked = mouse.IsLocked(Primary.syncMouse && (!Config.multiplayerEnabled || Fleet.Count > 0 || Locked), now);
            if (!cursor.HasValue && mouse.SupportsTracking && Locked && Primary.syncMouse) locked = true;
            if (locked != Locked) { Locked = locked; Reconcile(gathering: !locked); }

            // Keep tracking the point where the menu opened, without pausing
            // playback, walking, or the other pets' animation clocks.
            var menu = Windows.Find(v => v.pet.MenuOpen);
            // Desktop switches can make the global cursor temporarily unreadable.
            // Keep the last target without writing a change of user preference.
            var aim = menu?.menuPointer ?? cursor ?? (mouse.SupportsTracking ? previousAim : null);
            if (!mouse.SupportsTracking && Windows.Exists(v => v.pet.Following)) Reconcile();
            if (menu == null && cursor.HasValue && !Locked && (Enabled || Windows.Exists(v => v.Ghost)))
                Main.CheckCorner(cursor.Value, now);
            else Main.cornerSince = double.NaN;

            if (menu == null && Windows.Count > 1 && !locked && now >= nextGreeting) AutomaticGreeting(now);
            bool grouped = Fleet.Count > 1 && Enabled && !Locked && aim.HasValue;
            if (grouped)
            {
                layout.Prepare(Main.sprites, aim.Value, Main.WorkAt(aim.Value),
                    Primary.fleetFollowStyle, Config.interaction, now);
                for (int i = 0; i < Fleet.Count; i++) Fleet[i].Advance(now, aim, layout.Target(i), moves);
                moves?.Flush();
            }
            bool hover = false, moving = Enabled && !Locked &&
                (aim != previousAim || Primary.fleetFollowStyle == FollowStyle.Path);
            previousAim = aim;
            foreach (var v in Windows)
            {
                if ((!grouped || !v.Joined) && (!v.pet.Following || aim.HasValue))
                    v.Advance(now, v.pet.Following ? aim : cursor, default);
                moving |= v.WindowMoving(now) || v.pet.Airborne || v.pet.Dragging || v.pet.Tracker?.Moving == true;
                if (menu != null) continue;
                v.cursorOnInk = cursor.HasValue && !v.Ghost && !v.PassingGame && v.Hit(x, y);
                if (v.pet.Following && v.cursorOnInk) hover = true;
            }
            UpdateLayers(now);
            if (moving) fastUntil = now + .35;
            Main.timer.SetMoving(now < fastUntil);
            if (menu != null) return;
            if (!Enabled || Locked || !Primary.fleetClickThrough) lastHover = double.NegativeInfinity;
            else if (hover) lastHover = now;
            bool dim = hover && Primary.fleetClickThrough || now - lastHover < Config.interaction.followHoverHoldSeconds;
            foreach (var v in Windows) v.ApplyMouse(now, cursor, dim);
        }
    }
}
