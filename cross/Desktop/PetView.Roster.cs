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
    bool Joined => group.Fleet.Contains(this);
    bool Ghost => pointer.SupportsClickThrough &&
        (config.multiplayerEnabled && pet.Following ? Main.State.fleetGhostMode == true : State.ghostMode);
    // Preserve pass-through after dispersal until the game releases the pointer.
    internal bool PassingGame { get; private set; }
    internal Roster Party => group;
    internal PetState State => pet.State;

    internal sealed class Roster
    {
        internal readonly PetView Main;
        internal readonly List<PetView> Windows = new();
        internal readonly List<PetView> Fleet = new();
        readonly FleetLayout layout = new();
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
            Locked = Main.pointer.IsLocked(Primary.syncMouse, Now);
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
            Fleet.Clear();
            if (Config.multiplayerEnabled)
                foreach (int id in Primary.fleetSlots)
                    if (Windows.Find(v => v.slot == id) is PetView member) Fleet.Add(member);
            if (!Primary.syncMouse || (Config.multiplayerEnabled && Fleet.Count == 0)) Locked = false;
            foreach (var v in Windows)
            {
                v.State.fleetFollowStyle = Primary.fleetFollowStyle;
                v.State.fleetClickThrough = Primary.fleetClickThrough;
                v.State.isFollowingMouse = Enabled && (!Config.multiplayerEnabled || v.Joined);
                v.PassingGame = Locked && (v.PassingGame || v.State.isFollowingMouse);
                v.pet.SyncActivity = Primary.syncMouse && (!Config.multiplayerEnabled || v.Joined);
                bool active = v.State.isFollowingMouse && !Locked && Main.pointer.SupportsTracking;
                if (active && (reset || !v.pet.Following))
                {
                    v.clicks.Clear();
                    v.pet.StartFollow(Primary.fleetFollowStyle, Now, gathering);
                }
                if (!active && (v.pet.Following || (gathering && Locked && v.State.isFollowingMouse)))
                    v.pet.Resume(Now, Primary.syncMouse);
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
            foreach (var child in Windows.Skip(1).ToArray()) child.Close();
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

        static Rectangle Body(Point feet, int zoom) =>
            new(Walking.Window(feet, zoom), new Size(AssetBank.BodyWidth * zoom, AssetBank.Height * zoom));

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
            var state = new PetState { scale = scale, form = "white", positioned = true, x = location.X, y = location.Y };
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

        public void Start(PetView owner, FollowStyle style, bool sync)
        {
            if (!Main.pointer.SupportsTracking) return;
            Primary.syncMouse = sync && (OperatingSystem.IsWindows() || Main.injected);
            Primary.fleetFollowStyle = style;
            if (Config.multiplayerEnabled)
            {
                if (!owner.Joined) Primary.fleetSlots.Add(owner.slot);
                Primary.fleetDispersed = false;
            }
            else Primary.soloFollowEnabled = true;
            Locked = Main.pointer.IsLocked(Primary.syncMouse, Now);
            Reconcile(true, gathering: true);
            Save();
        }

        public void Stop(bool scatter = true)
        {
            if (!Enabled) return;
            var moving = Windows.Where(v => v.State.isFollowingMouse).ToList();
            if (Config.multiplayerEnabled) Primary.fleetDispersed = true;
            else Primary.soloFollowEnabled = false;
            Reconcile();
            if (!Primary.syncMouse && scatter)
            {
                var occupied = Windows.Except(moving).Select(v => Body(v.pet.Feet, v.Zoom)).ToList();
                foreach (var v in moving.OrderByDescending(v => v.State.hasHome))
                {
                    Point p;
                    if (v.State.hasHome)
                    {
                        p = new Point(v.State.homeX, v.State.homeY);
                        occupied.Add(Body(p, v.Zoom));
                    }
                    else p = Space(v.pet.Work, v.Zoom, occupied, v.pet.Feet);
                    v.pet.Resume(Now, false, p);
                }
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
            foreach (var v in Windows) { v.State.ghostMode = false; v.SetThrough(false); }
            Main.UpdateKeys();
            Save();
        }

        public void Tick()
        {
            if (restoring || Closing) return;
            var mouse = Main.pointer;
            double now = Now;
            Point? cursor = mouse.TryGetPosition(out int x, out int y) ? new Point(x, y) : null;
            bool locked = mouse.IsLocked(Primary.syncMouse && (!Config.multiplayerEnabled || Fleet.Count > 0), now);
            if (locked != Locked) { Locked = locked; Reconcile(gathering: !locked); }

            // Keep tracking the point where the menu opened, without pausing
            // playback, walking, or the other pets' animation clocks.
            var menu = Windows.Find(v => v.pet.MenuOpen);
            var aim = menu?.menuPointer ?? cursor;
            if (!aim.HasValue && Enabled && mouse.SupportsTracking) Stop(false);
            if (menu == null && cursor.HasValue && !Locked && (Enabled || Windows.Exists(v => v.Ghost)))
                Main.CheckCorner(cursor.Value, now);
            else Main.cornerSince = double.NaN;

            bool grouped = Fleet.Count > 1 && Enabled && !Locked && aim.HasValue;
            if (grouped)
            {
                layout.Prepare(Fleet.Select(v => v.pet), Main.sprites, aim.Value, Main.WorkAt(aim.Value),
                    Primary.fleetFollowStyle, Config.interaction, now);
                for (int i = 0; i < Fleet.Count; i++) Fleet[i].Advance(now, aim, layout.Target(i));
            }
            bool hover = false, moving = Enabled && !Locked &&
                (aim != previousAim || Primary.fleetFollowStyle == FollowStyle.Path);
            previousAim = aim;
            foreach (var v in Windows)
            {
                if (!grouped || !v.Joined) v.Advance(now, v.pet.Following ? aim : cursor, default);
                moving |= v.pet.Airborne || v.pet.Dragging || v.pet.Tracker?.Moving == true;
                if (menu != null) continue;
                v.cursorOnInk = cursor.HasValue && !v.Ghost && !v.PassingGame && v.Hit(x, y);
                if (v.pet.Following && v.cursorOnInk) hover = true;
            }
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
