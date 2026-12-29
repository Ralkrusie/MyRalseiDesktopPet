using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        internal const int MaxCompanions = FollowFormation.MaxCompanions;
        readonly CompanionRoster companionRoster;
        readonly int companionSlot;
        internal bool IsInvitedCompanion { get { return companionSlot != 0; } }
        internal string CompanionName { get { return "伙伴" + companionSlot; } }
        internal IList<PetWindow> Companions { get { return companionRoster.Companions; } }
        internal IList<PetWindow> FleetMembers { get { return companionRoster.FleetMembers; } }
        IList<PetWindow> FollowMembers { get { return config.multiplayerEnabled ? FleetMembers : Companions; } }
        bool CanToggleFollowGathering { get { return !config.multiplayerEnabled || FleetMembers.Count > 0; } }
        bool FleetManuallyDispersed { get { return companionRoster.PrimaryCompanion.saved.fleetDispersed; } }
        internal bool SyncMouse { get { return companionRoster.PrimaryCompanion.saved.syncMouse; } }
        bool FollowEnabled { get { return config.multiplayerEnabled ? FleetMembers.Count > 0 && !FleetManuallyDispersed : saved.soloFollowEnabled; } }
        internal bool FleetDispersed { get { return config.multiplayerEnabled && (FleetManuallyDispersed || (PointerLocked && FleetMembers.Count > 0)); } }
        internal bool IsFleetMember { get { return FleetMembers.Contains(this); } }
        internal bool IsFleetHead { get { return FleetMembers.Count != 0 && FleetMembers[0] == this; } }
        internal FollowStyle FleetFollowStyle { get { return companionRoster.PrimaryCompanion.saved.fleetFollowStyle; } }
        internal bool FleetClickThrough { get { return companionRoster.PrimaryCompanion.saved.fleetClickThrough; } }
        internal bool EffectiveGhostMode
        {
            get { return config.multiplayerEnabled && FollowingMouse ? FleetGhostEnabled : saved.ghostMode; }
        }
        internal void InviteCompanion()
        {
            if (config.multiplayerEnabled) { companionRoster.Invite(this); return; }
            SetCompanionMode(true);
            // Enabling the mode may already have restored a saved roster.
            if (!config.multiplayerEnabled || companionRoster.SavedCompanionCount > 0) return;
            if (companionRoster.Invite(this) == null) SetCompanionMode(false);
        }
        internal void SendBackCompanion() { if (IsInvitedCompanion && !closing) Close(); }
        internal void ExitApplication()
        {
            companionRoster.PrimaryCompanion.Close();
        }
        internal void JoinFleet() { companionRoster.JoinFleet(this); }
        internal void LeaveFleet()
        {
            bool active = FollowingMouse;
            if (companionRoster.RemoveFromFleet(this) && active) ReturnToActivity();
        }
        internal void InviteFleetMember()
        {
            PetWindow member = companionRoster.Invite(this);
            if (member != null && !companionRoster.JoinFleet(member)) member.SendBackCompanion();
        }
        PetWindow RemovableFleetTail { get { return FleetMembers.Count > 1 ? FleetMembers[FleetMembers.Count - 1] : null; } }
        internal void RemoveFleetTail()
        {
            PetWindow tail = RemovableFleetTail;
            if (tail != null) tail.LeaveFleet();
        }
        void RandomizeFleetHomes()
        {
            Rectangle work = WorkArea;
            var occupied = new List<Rectangle>();
            foreach (PetWindow pet in Companions)
                if (!pet.IsFleetMember) occupied.Add(BodyAt(pet.Feet, pet.saved.scale));
            foreach (PetWindow member in FleetMembers)
            {
                int scale = member.saved.scale;
                Rectangle bounds = Walking.Bounds(work, scale);
                Point best = bounds.Location;
                int leastOverlap = Int32.MaxValue;
                for (int i = 0; i < 64; i++)
                {
                    Point candidate = new Point(random.Next(bounds.Left, bounds.Right + 1), random.Next(bounds.Top, bounds.Bottom + 1));
                    int overlap = BodyOverlap(candidate, scale, occupied);
                    if (overlap >= leastOverlap) continue;
                    best = candidate;
                    leastOverlap = overlap;
                    if (overlap == 0) break;
                }
                occupied.Add(BodyAt(best, scale));
                member.saved.homeX = best.X;
                member.saved.homeY = best.Y;
                member.saved.hasHome = true;
            }
            if (FleetMembers.Count == 0) return;
            companionRoster.PrimaryCompanion.SaveState();
            foreach (PetWindow member in FleetMembers)
                if (member.IsInvitedCompanion) { member.SaveState(); break; } // All invited partners share one roster file.
        }

        internal void DisperseFleet() { if (FleetMembers.Count > 0) companionRoster.SetFollowChoice(this, false, SyncMouse); }
        internal void GatherFleet() { if (FleetMembers.Count > 0) companionRoster.SetFollowChoice(this, true, SyncMouse); }
        internal void EndFleet() { companionRoster.EndFleet(this); }
        internal void ToggleFollowGathering() { companionRoster.SetFollowChoice(this, !FollowEnabled, SyncMouse); }
        internal void SetSyncMouse(bool sync) { companionRoster.SetFollowChoice(this, true, sync); }
        internal void SetFleetFollowStyle(FollowStyle style) { companionRoster.SetFleetPreferences(this, style, FleetClickThrough); }
        internal void SetFleetClickThrough(bool enabled) { companionRoster.SetFleetPreferences(this, FleetFollowStyle, enabled); }
        void ReturnToActivity()
        {
            if (!loaded || closing) return;
            if (SyncMouse) { ResumeSelectedActivity(); return; }
            ClearFleetGesture();
            EndFollow();
            leg = null;
            landingFlight = null;
            StopAction("leave-fleet");
            StartIdle();
            SetCenter(Feet);
            ScheduleWalk();
            RefreshGhostEffects();
            SaveState();
        }

        static Rectangle BodyAt(Point feet, int scale)
        {
            return new Rectangle(Walking.Window(feet, scale), new Size(AssetBank.BodyWidth * scale, AssetBank.Height * scale));
        }

        static int BodyOverlap(Point feet, int scale, List<Rectangle> occupied)
        {
            Rectangle body = BodyAt(feet, scale);
            int overlap = 0;
            foreach (Rectangle other in occupied)
            {
                Rectangle intersection = Rectangle.Intersect(body, other);
                overlap += intersection.Width * intersection.Height;
            }
            return overlap;
        }

        void ClearFleetGesture()
        {
            clicks.Clear();
            positionOnlyPress = false;
            if (Capture) Capture = false;
        }

        sealed class CompanionRoster
        {
            internal readonly PetWindow PrimaryCompanion;
            internal readonly IList<PetWindow> Companions;
            internal readonly IList<PetWindow> FleetMembers;
            internal PetWindow SoundOwner;
            internal readonly Dictionary<string, Surface> Frames = new Dictionary<string, Surface>();
            readonly List<PetWindow> windows = new List<PetWindow>();
            readonly List<PetWindow> fleetMembers = new List<PetWindow>();
            readonly PetState[] profiles = new PetState[MaxCompanions - 1];
            readonly string rosterPath;
            bool restored;
            internal bool UpdatingPointerLock { get; private set; }

            internal CompanionRoster(PetWindow primaryCompanion, string root)
            {
                PrimaryCompanion = primaryCompanion;
                windows.Add(primaryCompanion);
                Companions = windows.AsReadOnly();
                FleetMembers = fleetMembers.AsReadOnly();
                rosterPath = Path.Combine(root, "data", "companions.json");
            }

            internal int SavedCompanionCount { get { return Array.FindAll(profiles, state => state != null).Length; } }
            internal bool RosterUnreadable { get; private set; }

            internal void LoadProfiles()
            {
                // Solo mode needs the saved count for its restore command, but must
                // leave the dormant fleet order and personal settings untouched.
                RosterUnreadable = false;
                foreach (string path in new[] { rosterPath, rosterPath + ".bak" })
                {
                    try
                    {
                        if (!File.Exists(path)) continue;
                        RosterUnreadable = true;
                        PetState[] states = Json.Read<PetState[]>(path);
                        if (states == null) continue;
                        Array.Clear(profiles, 0, profiles.Length);
                        Array.Copy(states, profiles, Math.Min(states.Length, profiles.Length));
                        RosterUnreadable = false;
                        break;
                    }
                    catch (Exception) { /* Try the last successfully replaced roster. */ }
                }
                if (!PrimaryCompanion.config.multiplayerEnabled)
                {
                    fleetMembers.Clear();
                    PrimaryCompanion.saved.isFollowingMouse = PrimaryCompanion.saved.soloFollowEnabled;
                    return;
                }
                foreach (PetState profile in profiles)
                    if (profile != null) profile.Normalize(PrimaryCompanion.config.defaultScale);

                var order = new List<int>();
                if (PrimaryCompanion.saved.fleetSlots != null)
                    foreach (int slot in PrimaryCompanion.saved.fleetSlots)
                        if (slot >= 0 && slot <= profiles.Length && (slot == 0 || HasProfile(slot)) && !order.Contains(slot))
                            order.Add(slot);
                PrimaryCompanion.saved.fleetSlots = order;
                if (order.Count == 0) PrimaryCompanion.saved.fleetDispersed = false;
                PrimaryCompanion.saved.fleetGhostMode = order.Count == 0 ? (bool?)null : PrimaryCompanion.saved.fleetGhostMode ?? false;
                SyncFleetPreferences();
                SyncMembership();
            }

            internal void Restore()
            {
                if (restored || !PrimaryCompanion.config.multiplayerEnabled) return;
                restored = true;
                var failures = new List<string>();
                for (int i = 0; i < profiles.Length; i++)
                {
                    if (profiles[i] == null) continue;
                    try { Open(i); }
                    catch (Exception ex) { failures.Add("伙伴" + (i + 1) + "：" + ex.Message); }
                }
                if (failures.Count > 0)
                    MessageBox.Show(PrimaryCompanion, "部分伙伴未能打开，已保留其存档。重启后会重试。\n" + String.Join("\n", failures),
                        WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            internal void WriteRoster() { Json.WriteAtomic(rosterPath, profiles); }
            internal bool HasProfile(int slot) { return profiles[slot - 1] != null; }

            PetWindow Open(int index)
            {
                var member = new PetWindow(PrimaryCompanion.root, PrimaryCompanion.trace != null, PrimaryCompanion.inspectable,
                    PrimaryCompanion.pointerPosition, this, index + 1, profiles[index]);
                int later = windows.FindIndex(window => window.companionSlot > member.companionSlot);
                windows.Insert(later < 0 ? windows.Count : later, member);
                SyncMembership();
                try
                {
                    member.Show();
                    // A new topmost HWND must also sit below the active menu if the
                    // follower's opaque pixels subsequently cross its command rows.
                    PetWindow menuOwner = windows.Find(window => window.MenuVisible);
                    if (menuOwner == null && PrimaryCompanion.trayMenu != null && PrimaryCompanion.trayMenu.Visible) menuOwner = PrimaryCompanion;
                    if (menuOwner != null && !member.config.desktopOnly)
                    {
                        const uint keepBoundsAndFocus = 0x0001 | 0x0002 | 0x0010 | 0x0200;
                        Native.SetWindowPos(member.Handle, menuOwner.Handle, 0, 0, 0, 0, keepBoundsAndFocus);
                    }
                }
                catch { member.Dispose(); throw; }
                return member;
            }

            internal PetWindow Invite(PetWindow inviter)
            {
                if (!PrimaryCompanion.config.multiplayerEnabled || PrimaryCompanion.closing || RosterUnreadable) return null;
                int index = -1;
                for (int i = 0; i < profiles.Length; i++)
                {
                    if (profiles[i] == null && !windows.Exists(member => member.companionSlot == i + 1))
                    { index = i; break; }
                }
                if (index < 0)
                {
                    if (windows.Count < MaxCompanions)
                        MessageBox.Show(inviter, "伙伴编号均已使用。重启后可重新打开已保存的伙伴。", WindowTitle);
                    return null;
                }
                bool recorded = false;
                try
                {
                    int scale = PrimaryCompanion.config.defaultScale;
                    Point location = Walking.Window(FindSpace(inviter, scale), scale);
                    profiles[index] = new PetState(PrimaryCompanion.config) {
                        x = location.X, y = location.Y, positioned = true,
                        fleetFollowStyle = PrimaryCompanion.saved.fleetFollowStyle, fleetClickThrough = PrimaryCompanion.saved.fleetClickThrough };
                    WriteRoster();
                    recorded = true;
                    return Open(index);
                }
                catch (Exception ex)
                {
                    profiles[index] = null;
                    string message = "无法邀请伙伴。\n" + ex.Message;
                    if (recorded)
                    {
                        try { WriteRoster(); }
                        catch (Exception undo) { message += "\n无法更新伙伴存档：" + undo.Message; }
                    }
                    MessageBox.Show(inviter, message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
            }

            void SyncMembership()
            {
                List<int> order = PrimaryCompanion.saved.fleetSlots;
                bool active = !PrimaryCompanion.saved.fleetDispersed;
                PrimaryCompanion.saved.isFollowingMouse = active && order.Contains(0);
                for (int i = 0; i < profiles.Length; i++)
                    if (profiles[i] != null) profiles[i].isFollowingMouse = active && order.Contains(i + 1);
                fleetMembers.Clear();
                foreach (int slot in order)
                {
                    PetWindow member = windows.Find(window => window.companionSlot == slot);
                    if (member != null) fleetMembers.Add(member);
                }
            }

            void SyncFleetPreferences()
            {
                foreach (PetState profile in profiles)
                {
                    if (profile == null) continue;
                    profile.fleetFollowStyle = PrimaryCompanion.saved.fleetFollowStyle;
                    profile.fleetClickThrough = PrimaryCompanion.saved.fleetClickThrough;
                }
            }

            internal void SetFleetPreferences(PetWindow caller, FollowStyle style, bool through)
            {
                var main = PrimaryCompanion.saved;
                FollowStyle oldStyle = main.fleetFollowStyle;
                bool oldThrough = main.fleetClickThrough;
                if (oldStyle == style && oldThrough == through) return;
                main.fleetFollowStyle = style;
                main.fleetClickThrough = through;
                try { PrimaryCompanion.WriteState(); }
                catch (Exception ex)
                {
                    main.fleetFollowStyle = oldStyle;
                    main.fleetClickThrough = oldThrough;
                    MessageBox.Show(caller, "无法保存跟随设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SyncFleetPreferences();
                foreach (PetWindow member in windows)
                {
                    if (oldStyle != style && member.follow != null)
                    {
                        member.lastFleetSize = member.lastFleetIndex = member.lastFollowColumns = 0;
                        member.followAirborne = true;
                        member.followPose = null;
                        member.gatheringFleet = member.gatheringIntoPathFormation = false;
                        member.follow = new MouseFollow(member.Feet, member.facing, member.saved.scale, member.config, member.Now, true, style);
                    }
                    if (oldThrough != through && member.loaded) member.UpdateClickThrough();
                }
                PrimaryCompanion.TickFollowOpacity();
            }

            internal void DisableFailedClickThrough(PetWindow caller)
            {
                PrimaryCompanion.saved.fleetClickThrough = false;
                SyncFleetPreferences();
                foreach (PetWindow member in windows)
                    if (member.loaded) member.UpdateClickThrough();
                PrimaryCompanion.TickFollowOpacity();
                PrimaryCompanion.SaveState();
                MessageBox.Show(caller, "无法启用跟随时左键穿透，已恢复鼠标输入。", WindowTitle);
            }

            internal bool SetFleetGhost(PetWindow caller, bool enabled)
            {
                var main = PrimaryCompanion.saved;
                bool? previous = main.fleetGhostMode;
                main.fleetGhostMode = enabled;
                try { PrimaryCompanion.WriteState(); }
                catch (Exception ex)
                {
                    main.fleetGhostMode = previous;
                    MessageBox.Show(caller, "无法保存舰队的幽魂设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                foreach (PetWindow member in fleetMembers) member.RefreshGhostEffects();
                PrimaryCompanion.UpdateMenuShortcut();
                return true;
            }

            // The main save commits the whole order in one replacement. A restart
            // derives each follow flag from it even after an interrupted roster write.
            bool WriteFleetOrder(PetWindow caller, List<int> order, bool? dispersed = null, bool? restoreGhost = null)
            {
                List<int> previous = PrimaryCompanion.saved.fleetSlots;
                bool previouslyDispersed = PrimaryCompanion.saved.fleetDispersed;
                bool? previousGhost = PrimaryCompanion.saved.fleetGhostMode;
                if (order.Count == 0) PrimaryCompanion.saved.fleetGhostMode = null;
                else if (restoreGhost.HasValue) PrimaryCompanion.saved.fleetGhostMode = restoreGhost;
                else if (previous.Count == 0) PrimaryCompanion.saved.fleetGhostMode = false;
                PrimaryCompanion.saved.fleetSlots = order;
                PrimaryCompanion.saved.fleetDispersed = order.Count > 0 && (dispersed ?? previouslyDispersed);
                PrimaryCompanion.saved.isFollowingMouse = !PrimaryCompanion.saved.fleetDispersed && order.Contains(0);
                try { PrimaryCompanion.WriteState(); }
                catch (Exception ex)
                {
                    PrimaryCompanion.saved.fleetSlots = previous;
                    PrimaryCompanion.saved.fleetDispersed = previouslyDispersed;
                    PrimaryCompanion.saved.isFollowingMouse = !previouslyDispersed && previous.Contains(0);
                    PrimaryCompanion.saved.fleetGhostMode = previousGhost;
                    MessageBox.Show(caller, "无法保存舰队。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                SyncMembership();
                // A roster edit can change which paused windows pass clicks to the game.
                if (caller.PointerLocked)
                    foreach (PetWindow member in windows)
                        if (member.loaded) member.UpdateClickThrough();
                if (PrimaryCompanion.loaded) PrimaryCompanion.UpdateMenuShortcut();
                return true;
            }

            internal bool JoinFleet(PetWindow member)
            {
                if (!PrimaryCompanion.config.multiplayerEnabled || member.closing || PrimaryCompanion.closing) return false;
                if (PrimaryCompanion.saved.fleetSlots.Contains(member.companionSlot)) return true;
                var order = new List<int>(PrimaryCompanion.saved.fleetSlots) { member.companionSlot };
                if (!WriteFleetOrder(member, order)) return false;
                if (member.FollowingMouse) StartMemberFollowing(member);
                return true;
            }

            static void StartMemberFollowing(PetWindow member, bool gathering = false)
            {
                if (!member.loaded || member.closing) return;
                // Gathering has priority over a running scene, form change, held pointer or scatter flight.
                member.ClearFleetGesture();
                member.StartFollow(gathering);
                member.RefreshGhostEffects();
                member.SaveState();
            }

            internal bool RemoveFromFleet(PetWindow member)
            {
                var order = new List<int>(PrimaryCompanion.saved.fleetSlots);
                if (!order.Remove(member.companionSlot)) return false;
                return WriteFleetOrder(member, order);
            }

            internal void SetFollowChoice(PetWindow caller, bool enabled, bool sync)
            {
                if (!caller.CanToggleFollowGathering) return;
                bool wasEnabled = caller.FollowEnabled, wasSync = caller.SyncMouse, wasLocked = caller.PointerLocked;
                if (wasEnabled == enabled && wasSync == sync)
                {
                    // An explicit mode selection also resumes a pet interrupted by a menu action.
                    if (enabled && !wasLocked) GatherMembers();
                    return;
                }
                PetState main = PrimaryCompanion.saved;
                main.syncMouse = sync;
                if (caller.config.multiplayerEnabled)
                {
                    if (!WriteFleetOrder(caller, main.fleetSlots, !enabled))
                    {
                        main.syncMouse = wasSync;
                        return;
                    }
                }
                else
                {
                    main.isFollowingMouse = main.soloFollowEnabled = enabled;
                    try { PrimaryCompanion.WriteState(); }
                    catch (Exception ex)
                    {
                        main.syncMouse = wasSync;
                        main.isFollowingMouse = main.soloFollowEnabled = wasEnabled;
                        MessageBox.Show(caller, "无法保存跟随设置。\n" + ex.Message, WindowTitle);
                        return;
                    }
                }

                if (wasSync != sync) PrimaryCompanion.pointerLocked = PrimaryCompanion.ReadPointerLock();
                bool wasFollowing = wasEnabled && !wasLocked;
                if (enabled && !caller.PointerLocked) GatherMembers();
                else if (wasFollowing || (wasSync != sync && enabled))
                {
                    if (sync) ResumeActivities();
                    else ScatterMembers();
                }
                foreach (PetWindow member in PrimaryCompanion.FollowMembers) member.RefreshGhostEffects();
                if (wasLocked && !caller.PointerLocked) PrimaryCompanion.ReleaseGameClicks();
                PrimaryCompanion.RefreshOpenFollowMenus();
            }

            void ScatterMembers()
            {
                IList<PetWindow> members = PrimaryCompanion.FollowMembers;
                var occupied = new List<Rectangle>();
                foreach (var member in windows)
                    if (!members.Contains(member)) occupied.Add(BodyAt(member.Feet, member.saved.scale));
                var scatter = new List<PetWindow>();
                foreach (var member in members)
                {
                    member.ReturnToActivity();
                    if (member.saved.hasHome)
                    {
                        Point home = member.HomeLanding();
                        occupied.Add(BodyAt(home, member.saved.scale));
                        member.FlyAfterDispersal(home);
                    }
                    else scatter.Add(member);
                }
                double angle = PrimaryCompanion.random.NextDouble() * Math.PI * 2;
                for (int i = 0; i < scatter.Count; ++i)
                    scatter[i].StartScatterFlight(angle + 2 * Math.PI * i / scatter.Count, occupied);
            }

            void ResumeActivities()
            {
                foreach (PetWindow member in PrimaryCompanion.FollowMembers) member.ResumeSelectedActivity();
            }

            void GatherMembers()
            {
                foreach (PetWindow member in PrimaryCompanion.FollowMembers)
                    if (member.follow == null) StartMemberFollowing(member, true);
            }

            internal void ApplyPointerLock(bool locked)
            {
                if (!PrimaryCompanion.SyncMouse || !PrimaryCompanion.FollowEnabled) return;
                // Leave the user's follow preference intact and avoid rewriting profiles for every pet in flight.
                UpdatingPointerLock = true;
                try
                {
                    if (locked) ResumeActivities();
                    else GatherMembers();
                }
                finally { UpdatingPointerLock = false; }
                PrimaryCompanion.UpdateMenuShortcut();
            }

            internal void EndFleet(PetWindow caller)
            {
                if (fleetMembers.Count == 0) return;
                PetWindow[] active = caller.FleetDispersed ? new PetWindow[0] : fleetMembers.ToArray();
                if (WriteFleetOrder(caller, new List<int>()))
                    foreach (PetWindow member in active) member.ReturnToActivity();
            }

            // Enumerate the inviter's grid inside the screen, including each clamped edge once.
            static List<int> SpawnCoordinates(int origin, int step, int low, int high)
            {
                var coordinates = new List<int> { low };
                long offset = ((long)origin - low) % step;
                if (offset <= 0) offset += step;
                for (long p = low + offset; p < high; p += step) coordinates.Add((int)p);
                if (high > low) coordinates.Add(high);
                return coordinates;
            }

            Point FindSpace(PetWindow inviter, int scale)
            {
                Point origin = inviter.Feet;
                Rectangle work = inviter.WorkArea;
                int stepX = (AssetBank.BodyWidth + 6) * scale, stepY = (AssetBank.Height + 3) * scale;
                Point best = origin;
                int leastOverlap = Int32.MaxValue;
                long shortest = Int64.MaxValue;
                var occupied = windows.ConvertAll(member => BodyAt(member.Feet, member.saved.scale));
                Rectangle bounds = Walking.Bounds(work, scale);
                var xs = SpawnCoordinates(origin.X, stepX, bounds.Left, bounds.Right);
                var ys = SpawnCoordinates(origin.Y, stepY, bounds.Top, bounds.Bottom);
                foreach (int y in ys)
                    foreach (int x in xs)
                    {
                        Point feet = new Point(x, y);
                        int overlap = BodyOverlap(feet, scale, occupied);
                        long dx = feet.X - origin.X, dy = feet.Y - origin.Y;
                        long distance = dx * dx + dy * dy;
                        if (overlap < leastOverlap || (overlap == leastOverlap && distance < shortest))
                        {
                            best = feet; leastOverlap = overlap; shortest = distance;
                        }
                    }
                return best;
            }

            internal bool RemoveProfile(PetWindow member)
            {
                int index = member.companionSlot - 1;
                List<int> previous = PrimaryCompanion.saved.fleetSlots;
                bool? previousGhost = PrimaryCompanion.saved.fleetGhostMode;
                bool previouslyDispersed = member.FleetManuallyDispersed;
                bool wasMember = previous.Contains(member.companionSlot);
                if (wasMember && !RemoveFromFleet(member)) return false;
                profiles[index] = null;
                try
                {
                    // Commit removal only after both recovery files exclude the old
                    // slot. A later repair must never attach its data to a new pet.
                    Json.WriteAtomic(PrimaryCompanion.statePath + ".bak", PrimaryCompanion.saved, false);
                    Json.WriteAtomic(rosterPath + ".bak", profiles, false);
                    Json.WriteAtomic(rosterPath, profiles, false);
                }
                catch (Exception ex)
                {
                    profiles[index] = member.saved;
                    if (wasMember && !WriteFleetOrder(member, previous, previouslyDispersed, previousGhost) && !previouslyDispersed)
                        member.ReturnToActivity();
                    string message = "无法送回" + member.CompanionName + "。\n" + ex.Message;
                    try
                    {
                        Json.WriteAtomic(rosterPath + ".bak", profiles, false);
                        Json.WriteAtomic(PrimaryCompanion.statePath + ".bak", PrimaryCompanion.saved, false);
                    }
                    catch (Exception error) { message += "\n无法更新恢复存档：" + error.Message; }
                    MessageBox.Show(member, message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
                member.DeleteCompanionTrace();
                return true;
            }

            internal void ForgetWindow(PetWindow member)
            {
                fleetMembers.Remove(member);
                if (windows.Remove(member) && PrimaryCompanion.loaded && !PrimaryCompanion.closing)
                {
                    PrimaryCompanion.RefreshCompanionMouseHook();
                    PrimaryCompanion.UpdateMenuShortcut();
                }
            }

            internal void CloseCompanions()
            {
                restored = false;
                foreach (PetWindow member in windows.ToArray())
                    if (member.IsInvitedCompanion && !member.closing && !member.IsDisposed) member.Close();
            }
        }
    }
}
