using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        WalkLeg leg;
        double nextWalkAt;
        int facing = 1, facingReferenceX;
        bool UsesSyncActivity { get { return SyncMouse && (!config.multiplayerEnabled || IsFleetMember); } }
        Rectangle TravelRange
        {
            get
            {
                Rectangle work = UsesSyncActivity && saved.hasCenter && saved.movementMode == Walking.Nearby ?
                    Screen.FromPoint(LastFootPixel(CenterPoint)).WorkingArea : WorkArea;
                return Walking.Range(saved.movementMode, CenterPoint, work, saved.scale, config.movement);
            }
        }
        Point Feet { get { return Walking.Feet(LogicalLocation, saved.scale); } }
        // If two monitors meet at the baseline, the last visible row belongs to the upper monitor.
        static Point LastFootPixel(Point feet) { return new Point(feet.X, feet.Y - 1); }
        Rectangle WorkArea { get { return Screen.FromPoint(LastFootPixel(Feet)).WorkingArea; } }
        Point CenterPoint { get { return new Point(saved.centerX, saved.centerY); } }

        void PlaceFeet(Point feet) { LogicalLocation = Walking.Window(feet, saved.scale); }
        void SetCenter(Point feet)
        {
            saved.hasCenter = true;
            saved.centerX = feet.X;
            saved.centerY = feet.Y;
        }
        void RestoreMovement()
        {
            if (windowSupport != null)
            {
                PrepareEventLayout(action);
                ScheduleWalk();
                return;
            }
            if (UsesSyncActivity)
            {
                if (!FollowingMouse) ReturnToActivityRange();
                PrepareEventLayout(action);
                ScheduleWalk();
                return;
            }
            Rectangle work = WorkArea;
            if (!saved.hasCenter || !work.Contains(LastFootPixel(CenterPoint))) SetCenter(Feet);
            if (saved.movementMode == Walking.Edge) PlaceFeet(Walking.Dock(Feet, Walking.Bounds(work, saved.scale)));
            if (saved.movementMode == Walking.Nearby)
            {
                Point center = Walking.Fit(CenterPoint, work, saved.scale);
                SetCenter(center);
                PlaceFeet(Walking.Clamp(Feet, TravelRange));
            }
            PrepareEventLayout(action);
            ScheduleWalk();
        }
        void ResumeSelectedActivity()
        {
            if (!loaded || closing) return;
            ClearFleetGesture();
            EndFollow(preserveCenter: true);
            leg = null;
            landingFlight = null;
            StopAction("resume-activity");
            StartIdle();
            RefreshGhostEffects();
            ScheduleWalk();
            ReturnToActivityRange();
            if (landingFlight == null && saved.movementMode != Walking.Still) BeginWalk();
            SaveState();
        }
        void ReturnToActivityRange()
        {
            if (windowSupport != null) return;
            Point feet = Feet;
            Point target = feet;
            if (saved.movementMode == Walking.Edge)
                target = Walking.Dock(feet, Walking.Bounds(WorkArea, saved.scale));
            else if (saved.movementMode == Walking.Nearby)
            {
                Point center = saved.hasCenter ? CenterPoint : feet;
                Rectangle work = Screen.FromPoint(LastFootPixel(center)).WorkingArea;
                // The cursor may have taken the pet to another monitor. Its walking range stays at its own center.
                SetCenter(Walking.Fit(center, work, saved.scale));
                target = Walking.Clamp(feet, Walking.Range(Walking.Nearby, CenterPoint, work, saved.scale, config.movement));
            }
            if (target != feet) FlyAfterDispersal(target, resumeActivity: true);
        }
        void ScheduleWalk()
        {
            MovementConfig m = config.movement;
            double pause = saved.movementMode == Walking.Edge ? m.edgePause :
                m.nearbyPauseMin + random.NextDouble() * (m.nearbyPauseMax - m.nearbyPauseMin);
            nextWalkAt = Now + pause;
        }
        ToolStripMenuItem BuildMovementMenu()
        {
            ToolStripMenuItem group = new ToolStripMenuItem("活动与落点(&M)");
            AddMode(group, Walking.Still);
            AddMode(group, Walking.Nearby);
            AddMode(group, Walking.Edge);
            group.DropDownItems.Add(new ToolStripSeparator());
            group.DropDownItems.Add("把这里设为固定落点(&P)", null, delegate
            {
                Point feet = Feet;
                saved.homeX = feet.X; saved.homeY = feet.Y; saved.hasHome = true;
                SaveState(); Log("pin", new { feet.X, feet.Y });
            });
            ToolStripItem recall = group.DropDownItems.Add("回到固定落点(&C)", null, delegate { Recall(); });
            group.DropDownItems.Add(new ToolStripSeparator());
            var snap = new ToolStripMenuItem("吸附应用窗口(&W)", null, delegate { ToggleWindowOption(pin: false); }) {
                Name = "windowSnap", ToolTipText = "停止跟随后，拖到窗口上沿附近松手。按住 Shift 松手可跳过本次吸附。"
            };
            var pin = new ToolStripMenuItem("悬挂时置顶窗口(&T)", null, delegate { ToggleWindowOption(pin: true); }) {
                Name = "windowPin", ToolTipText = "挂上窗沿时将窗口置顶，成功时桌宠亮起一圈浅绿边。最后一只开启此项的桌宠离开后恢复原状。"
            };
            group.DropDownItems.Add(BuildScarfMenu());
            group.DropDownItems.Add(snap);
            group.DropDownItems.Add(pin);
            group.DropDownOpening += delegate
            {
                string prefix = FollowingMouse ? (SyncMouse ? "鼠标锁定时：" : config.multiplayerEnabled ? "离开跟随后：" : "") : "";
                foreach (ToolStripItem item in group.DropDownItems)
                    if (item.Tag is string)
                    {
                        var mode = (string)item.Tag;
                        item.Text = prefix + ModeLabel(mode);
                        ((ToolStripMenuItem)item).Checked = saved.movementMode == mode;
                    }
                recall.Text = config.multiplayerEnabled && FollowingMouse ? "这只离队并回到固定落点(&C)" : "回到固定落点(&C)";
                recall.Enabled = saved.hasHome;
                snap.Checked = saved.windowSnapEnabled;
                snap.Enabled = pin.Enabled = !config.desktopOnly;
                snap.ShortcutKeyDisplayString = config.desktopOnly ? "仅在桌面显示" :
                    windowSuspended ? "等待窗口显示" : StandingOnWindow ? "站在窗沿" : HangingFromWindow ? "悬挂中" :
                    !saved.windowSnapEnabled ? "" : FollowingMouse ? "请先停止跟随" : "拖到窗口上沿";
                pin.Checked = saved.windowPinEnabled;
                pin.ShortcutKeyDisplayString = config.desktopOnly ? "仅在桌面显示" :
                    !saved.windowPinEnabled ? "" : !saved.windowSnapEnabled ? "需开启吸附" :
                    !HangingFromWindow ? "" : ScarfOutlined ? "已置顶" : "未能置顶";
                UpdateScarfMenu();
            };
            return group;
        }
        static string ModeLabel(string mode)
        {
            return ActivityName(mode) + (mode == Walking.Still ? "(&1)" : mode == Walking.Edge ? "(&3)" : "(&2)");
        }
        static string ActivityName(string mode)
        {
            return mode == Walking.Still ? "原地陪伴" : mode == Walking.Edge ? "桌边漫游" : "附近散步";
        }
        void AddMode(ToolStripMenuItem group, string mode)
        {
            ToolStripItem item = group.DropDownItems.Add(ModeLabel(mode), null, delegate { SelectMode(mode); });
            item.Tag = mode;
        }
        void SelectMode(string mode)
        {
            DetachFromWindow();
            if (UsesSyncActivity)
            {
                if (mode == Walking.Nearby && (!saved.isFollowingMouse || !saved.hasCenter)) SetCenter(Feet);
                if (mode == Walking.Edge && saved.movementMode != mode) saved.edgeClockwise = random.Next(2) == 0;
                saved.movementMode = mode;
                if (FollowingMouse) SaveState();
                else ResumeSelectedActivity();
                return;
            }
            if (config.multiplayerEnabled && FollowingMouse)
            {
                saved.movementMode = mode;
                SaveState();
                return;
            }
            if (!config.multiplayerEnabled) saved.isFollowingMouse = saved.soloFollowEnabled = false;
            EndFollow(true);
            RefreshGhostEffects();
            StopAction("mode-change");
            leg = null; landingFlight = null; saved.movementMode = mode;
            if (mode == Walking.Edge) saved.edgeClockwise = random.Next(2) == 0;
            SetCenter(Feet);
            RestoreMovement(); StartIdle(); SaveState();
            if (mode != Walking.Still) BeginWalk();
        }
        void Recall()
        {
            if (!saved.hasHome) return;
            if (FollowingMouse && config.multiplayerEnabled && !companionRoster.RemoveFromFleet(this)) return;
            if (!config.multiplayerEnabled) saved.isFollowingMouse = saved.soloFollowEnabled = false;
            EndFollow(true);
            RefreshGhostEffects();
            leg = null; landingFlight = null; StopAction("recall");
            saved.movementMode = Walking.Still;
            StartIdle();
            Point home = HomeLanding();
            FlyToLanding(home);
            SaveState();
            Log("recall", new { x = home.X, y = home.Y });
        }
        Point HomeLanding()
        {
            Point home = new Point(saved.homeX, saved.homeY);
            return Walking.Fit(home, Screen.FromPoint(LastFootPixel(home)).WorkingArea, saved.scale);
        }
        void Dropped(Point? release = null)
        {
            if (saved.movementMode == Walking.Edge) saved.movementMode = Walking.Still;
            // Only an intentional mouse-up can attach. Hit-test before the ordinary
            // standing pose is clamped away from the top of the screen.
            if (release.HasValue)
            {
                if (!ScarfShiftDown()) TryAttachToWindow(release.Value);
                else DetachFromWindow();
            }
            if (windowSupport == null) ClampToScreen();
            SetCenter(Feet);
            RestoreMovement(); SaveState();
        }
        void BeginWalk()
        {
            if (windowSupport != null) return;
            bool edge = saved.movementMode == Walking.Edge;
            Rectangle range = TravelRange;
            Point start = Feet;
            if (UsesSyncActivity)
            {
                // A manual animation may have interrupted the return flight away from the activity area.
                Point entry = edge ? Walking.Dock(start, range) : Walking.Clamp(start, range);
                if (entry != start) { FlyAfterDispersal(entry, resumeActivity: true); return; }
            }
            Point target = edge ? Walking.NextCorner(start, range, saved.edgeClockwise) :
                Walking.NearbyTarget(start, range, saved.scale, config.movement, random);
            bool hover = edge && start.Y == range.Top && target.Y == start.Y;
            ScheduleWalk();
            if (target == start) return;
            if (!action.EndsWith("Idle"))
            {
                StopAction("walk");
                StartIdle();
            }
            int dx = Math.Sign(target.X - start.X), dy = Math.Sign(target.Y - start.Y);
            if (dx != 0) facing = dx;
            string side = facing < 0 ? "Left" : "Right";
            string clip;
            if (hover) clip = saved.form + "Float" + side;
            else if (dy == 0) clip = saved.form + "Walk" + side;
            else if (edge && saved.form == "white" && (start.X == TravelRange.Left || start.X == TravelRange.Right))
            {
                clip = dy < 0 ? "whiteClimb" : "whiteSlide";
                if (dy < 0 && random.Next(2) == 0)
                    clip = start.X == TravelRange.Left ? "whiteClimbSideLeft" : "whiteClimbSideRight";
            }
            else clip = saved.form + (dy < 0 ? "WalkUp" : "WalkDown");
            leg = new WalkLeg(start, target, clip, Now, saved.scale, config.movement, hover, edge);
            Log("walk-start", new { form = saved.form, mode = saved.movementMode, start, target, clip });
            UpdateWalking();
        }
        void StartScatterFlight(double heading, List<Rectangle> occupied)
        {
            if (!loaded || closing) return;
            // Try the assigned sector first, then nearby headings if a pet or screen edge is in the way.
            Point start = Feet, target = start;
            Rectangle bounds = Walking.Bounds(WorkArea, saved.scale);
            double distance = random.Next(60, 101) * saved.scale;
            double angle = heading + (random.NextDouble() - .5) * .35;
            double longest = 0;
            int leastOverlap = Int32.MaxValue;
            for (int i = 0; i < 16; i++)
            {
                int turn = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                double direction = angle + turn * Math.PI / 8;
                Point candidate = Walking.Clamp(new Point(start.X + (int)Math.Round(distance * Math.Cos(direction)),
                    start.Y + (int)Math.Round(distance * Math.Sin(direction))), bounds);
                double dx = candidate.X - start.X, dy = candidate.Y - start.Y;
                double travel = dx * dx + dy * dy;
                int overlap = BodyOverlap(candidate, saved.scale, occupied);
                if (overlap < leastOverlap || (overlap == leastOverlap && travel > longest))
                {
                    target = candidate;
                    longest = travel;
                    leastOverlap = overlap;
                }
                if (overlap == 0 && travel >= distance * distance * .90) break;
            }
            occupied.Add(BodyAt(target, saved.scale));
            FlyAfterDispersal(target);
            Log("scatter", new { start, target, mode = saved.movementMode });
        }
        void UpdateWalking()
        {
            string clip = leg.clip;
            string standingPose = null;
            string suffix = scheduler.WindDirection < 0 ? "L" : "R";
            if (scheduler.WindDirection != 0 && clip.StartsWith("whiteWalk"))
            {
                standingPose = clip;
                clip += "Wind" + suffix;
                if (standingPose == "whiteWalkUp" && scheduler.StrongWind) clip += "Strong";
            }
            int[] frames = config.animations[clip].frames;
            int sequence;
            Point next = leg.Advance(Now, frames.Length, out sequence);
            if (next != Feet) PlaceFeet(next);
            if (next == leg.target)
            {
                Log("walk-end", new { x = next.X, y = next.Y });
                leg = null;
                StartIdle(standingPose); ScheduleWalk(); SaveState();
                return;
            }
            int frame = frames[sequence];
            // The two wind sheets correspond to the two extended grips (0 and 2).
            // The shorter tuck frames (1 and 3) remain part of the distance-driven climb.
            if (scheduler.WindDirection != 0 && clip == "whiteClimb" && (frame == 0 || frame == 2))
            {
                clip = (frame == 0 ? "climbLeftHandWind" : "climbRightHandWind") + suffix;
                int[] windFrames = config.animations[clip].frames;
                frame = windFrames[scheduler.WindFrame(Now, false) % windFrames.Length];
            }
            if (trace != null && shownKey != AssetBank.Key(clip, frame)) Log("walk-frame", new { clip, frame, x = next.X, y = next.Y });
            PresentFrame(clip, frame, false);
        }
        void PauseWalking()
        {
            if (leg != null || landingFlight != null)
            {
                leg = null;
                landingFlight = null;
                StartIdle(); SaveState();
            }
            ScheduleWalk();
        }
    }
}
