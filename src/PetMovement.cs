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
        Rectangle TravelRange { get { return Walking.Range(saved.movementMode, CenterPoint, WorkArea, saved.scale, config.movement); } }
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
            group.DropDownOpening += delegate
            {
                foreach (ToolStripItem item in group.DropDownItems)
                    if (item.Tag is string)
                    {
                        var mode = (string)item.Tag;
                        item.Text = (config.multiplayerEnabled && saved.isFollowingMouse ? "离开跟随后：" : "") + ModeLabel(mode);
                        ((ToolStripMenuItem)item).Checked = saved.movementMode == mode;
                    }
                recall.Text = config.multiplayerEnabled && saved.isFollowingMouse ? "这只离队并回到固定落点(&C)" : "回到固定落点(&C)";
                recall.Enabled = saved.hasHome;
            };
            return group;
        }
        static string ModeLabel(string mode)
        {
            if (mode == Walking.Still) return "原地陪伴(&1)";
            return mode == Walking.Edge ? "桌边漫游(&3)" : "附近散步(&2)";
        }
        void AddMode(ToolStripMenuItem group, string mode)
        {
            ToolStripItem item = group.DropDownItems.Add(ModeLabel(mode), null, delegate { SelectMode(mode); });
            item.Tag = mode;
        }
        void SelectMode(string mode)
        {
            if (config.multiplayerEnabled && saved.isFollowingMouse)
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
            if (saved.isFollowingMouse && config.multiplayerEnabled && !companionRoster.RemoveFromFleet(this)) return;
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
        void Dropped()
        {
            if (saved.movementMode == Walking.Edge) saved.movementMode = Walking.Still;
            ClampToScreen();
            SetCenter(Feet);
            RestoreMovement(); SaveState();
        }
        void BeginWalk()
        {
            bool edge = saved.movementMode == Walking.Edge;
            Rectangle range = TravelRange;
            Point target = edge ? Walking.NextCorner(Feet, range, saved.edgeClockwise) :
                Walking.NearbyTarget(Feet, range, saved.scale, config.movement, random);
            bool hover = edge && Feet.Y == range.Top && target.Y == Feet.Y;
            ScheduleWalk();
            Point start = Feet;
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
            FlyToLanding(target, FleetFlightSpeed);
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
