using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        readonly PointerAttention attention = new PointerAttention();
        readonly Func<Point> pointerPosition;
        readonly CursorLockDetector cursorLockDetector;
        bool pointerLocked;
        MouseFollow follow;
        MouseFollow landingFlight;
        Point landingTarget;
        bool landingForActivity;
        bool gatheringIntoPathFormation, gatheringFleet;
        const double FleetFlightSpeed = 2;
        double landingSpeed;
        int lastFleetSize, lastFleetIndex, lastFollowColumns;
        int lastRingRevision;
        readonly RingHeading ringHeading = new RingHeading();
        readonly HoverRing hoverRing = new HoverRing();
        Point? menuFollowPointer;
        bool followAirborne;
        bool wasParkedForFavorites;
        AnimationClock followPoseClock;
        string followPose;
        double petReadyAt, clickReadyAt;
        int quickSingles;

        string HeldPose { get { return saved.form + (facing < 0 ? "HeldLeft" : "Held"); } }
        bool PointerLocked { get { return SyncMouse && companionRoster.PrimaryCompanion.pointerLocked; } }
        bool FollowingMouse { get { return saved.isFollowingMouse && !PointerLocked; } }

        bool ReadPointerLock()
        {
            if (cursorLockDetector == null) return pointerLocked;
            if (SyncMouse && CanToggleFollowGathering) return cursorLockDetector.Poll(Handle, Now);
            cursorLockDetector.Reset();
            return false;
        }

        // Only the primary polls the system. Injected test pointers supply their own lock events.
        void PollPointerLock()
        {
            if (cursorLockDetector != null && !closing) SetPointerLocked(ReadPointerLock());
        }

        void SetPointerLocked(bool locked)
        {
            if (pointerLocked == locked) return;
            pointerLocked = locked;
            if (!SyncMouse) return;
            companionRoster.ApplyPointerLock(locked);
            if (!locked) ReleaseGameClicks();
            RefreshOpenFollowMenus();
        }

        void ReleaseGameClicks()
        {
            foreach (PetWindow member in Companions)
                if (member.passingGameClicks) member.UpdateClickThrough();
        }

        void ShowPose(string key)
        {
            PresentIdleFrame(key, config.animations[key].frames[0], false);
        }
        string LookPose(Gaze gaze)
        {
            switch (gaze)
            {
                case Gaze.Left: return saved.form + "WalkLeft";
                case Gaze.Right: return saved.form + "WalkRight";
                case Gaze.Up: return saved.form + "LookUp";
                default: return saved.form + "Idle";
            }
        }
        void React(string reason, string clipOrAction, string settle = null)
        {
            attention.Reset();
            Log("interaction", new { reason, form = saved.form, clipOrAction });
            if (settle == null && config.actions.ContainsKey(clipOrAction) && saved.form == "white") PlayAction(clipOrAction);
            else
            {
                StopAction(reason);
                StartAnimation(reason, settle == null ? new[] { clipOrAction } : new[] { clipOrAction, settle });
            }
        }
        void RespondToClick()
        {
            if (Now < clickReadyAt)
            {
                if (++quickSingles != 2) return;
                React("puzzled", saved.form + "Held", saved.form == "white" ? "glasses" : "blackBlush");
                return;
            }
            quickSingles = 0; clickReadyAt = Now + 3;
            React("single-click", saved.form == "black" ? "blackBlush" :
                (config.actions.ContainsKey("wave") ? "wave" : "glasses"));
        }
        bool TickInteractions()
        {
            if (clicks.Pressed && clicks.Dragged) { ShowPose(HeldPose); return true; }
            if (landingFlight != null) { UpdateLandingFlight(); return true; }
            if (follow != null) { UpdateFollow(); return true; }
            if (clicks.TakeSingle(Now, SystemInformation.DoubleClickTime)) { RespondToClick(); return true; }
            if (leg != null || !action.EndsWith("Idle") || clicks.Pressed || clicks.Pending ||
                MenuVisible || MouseButtons != MouseButtons.None)
            { attention.Reset(); return false; }
            if (FollowingMouse) { StartFollow(); return true; }
            if (EffectiveGhostMode || passingGameClicks) return false;
            Point mouse = pointerPosition();
            Point local = new Point((int)Math.Floor((mouse.X - Left) / (double)saved.scale),
                                    (int)Math.Floor((mouse.Y - Top) / (double)saved.scale));
            bool stroked;
            Gaze gaze = attention.Observe(local, Now, config.interaction.hoverDelaySeconds, out stroked);
            if (config.desktopOnly && (stroked || gaze != Gaze.None) && !PetAboveHitWindow(mouse))
            { attention.Reset(); return false; }
            if (stroked && Now >= petReadyAt)
            {
                petReadyAt = Now + config.interaction.petCooldownSeconds;
                string response = saved.form == "black" ? "blackBlush" : (config.actions.ContainsKey("ears") ? "ears" : "glasses");
                React("head-stroke", response);
                return true;
            }
            if (gaze == Gaze.None) return false;
            string pose = LookPose(gaze);
            if (trace != null && shownKey != AssetBank.Key(pose, config.animations[pose].frames[0]))
                Log("look", new { gaze = gaze.ToString(), pose });
            ShowPose(pose);
            return true;
        }
        void StartFollow(bool gathering = false)
        {
            DetachFromWindow();
            if (!saved.hasCenter && saved.movementMode == Walking.Nearby) SetCenter(Feet);
            clicks.Clear(); attention.Reset(); PauseWalking(); StopAction("follow");
            StartIdle();
            lastFleetSize = lastFleetIndex = lastFollowColumns = 0;
            followAirborne = true;
            gatheringFleet = gathering && config.multiplayerEnabled;
            gatheringIntoPathFormation = gathering && FleetFollowStyle == FollowStyle.Path;
            wasParkedForFavorites = false;
            followPose = null;
            follow = new MouseFollow(Feet, facing, saved.scale, config, Now, true, FleetFollowStyle);
            UpdateFollow();
            Log("follow-start", new { x = Feet.X, y = Feet.Y, mode = saved.movementMode });
        }
        void EndFollow(bool keepAnimation = false, bool preserveCenter = false)
        {
            if (follow == null) return;
            follow = null;
            gatheringFleet = gatheringIntoPathFormation = false;
            if (!preserveCenter && !UsesSyncActivity && saved.movementMode == Walking.Nearby && (Walking.Clamp(Feet, TravelRange) != Feet ||
                !WorkArea.Contains(LastFootPixel(CenterPoint)))) SetCenter(Feet);
            if (!config.actions.ContainsKey(action) && !(keepAnimation && !Double.IsInfinity(animation.totalSeconds))) StartIdle();
            ScheduleWalk(); SaveState();
            Log("follow-end", new { x = Feet.X, y = Feet.Y });
        }
        void StartHalt()
        {
            followAirborne = false;
            string clip = saved.form + (facing < 0 ? "HaltLeft" : "HaltRight");
            StartAnimation("follow-halt", new[] { clip });
        }
        void FlyAfterDispersal(Point target, bool resumeActivity = false)
        {
            double speed = (resumeActivity ? 1 : FleetFlightSpeed) * config.interaction.dispersalSpeedMultiplier;
            FlyToLanding(target, speed, resumeActivity);
        }
        void FlyToLanding(Point target, double speed = 1, bool resumeActivity = false)
        {
            DetachFromWindow();
            landingForActivity = resumeActivity;
            landingSpeed = speed;
            landingTarget = target;
            if (target.X != Feet.X) facing = Math.Sign(target.X - Feet.X);
            landingFlight = new MouseFollow(Feet, facing, saved.scale, config, Now, true, FollowStyle.Direct);
            followAirborne = true;
            followPose = null;
            UpdateLandingFlight();
        }
        void UpdateLandingFlight()
        {
            bool arrived = landingFlight.FlyTo(Now, landingTarget, landingSpeed);
            PlaceFlightFeet(landingFlight.Position);
            if (!arrived)
            {
                if (landingFlight.Moving) facing = landingFlight.Facing;
                PresentFollowPose();
                return;
            }
            landingFlight = null;
            if (!landingForActivity) SetCenter(Feet);
            StartHalt();
            if (landingForActivity) nextWalkAt = Now;
            else ScheduleWalk();
            scheduler.DeferAmbient(Now);
            SaveState();
        }
        void PlaceFlightFeet(Point position)
        {
            Point visible = Walking.Fit(position, Screen.FromPoint(LastFootPixel(position)).WorkingArea, saved.scale);
            if (Feet != visible) PlaceFeet(visible);
        }
        void FaceFollowCursor(int cursorX)
        {
            Surface shown;
            if (shownKey == null || !surfaces.TryGetValue(shownKey, out shown) || shown.inkLeft >= shown.inkRight) return;
            follow.LookAtRest(cursorX, Left + shown.inkLeft, Left + shown.inkRight);
            facing = follow.Facing;
        }
        void AdvanceFollowPosition(Point cursor, bool pathHover, double now)
        {
            // Aim the body at the pointer; movement and saved locations still use the feet.
            PetWindow primary = companionRoster.PrimaryCompanion;
            Rectangle work = Screen.FromPoint(cursor).WorkingArea;
            Rectangle destination = Walking.Bounds(work, saved.scale);
            int verticalOffset = pathHover ? config.interaction.followPathVerticalOffset : 0;
            Point target = new Point(cursor.X, cursor.Y + (20 + verticalOffset) * saved.scale);
            bool grouped = config.multiplayerEnabled && ArrangeFleetMembers(cursor, work, now, ref target, ref destination);
            bool fleetPath = pathHover && grouped;
            if (pathHover && gatheringIntoPathFormation)
            {
                gatheringIntoPathFormation = !follow.GatherToPath(now, target, destination, grouped, cursor, gatheringFleet ? FleetFlightSpeed : 1);
                PlaceFlightFeet(follow.Position);
                if (gatheringIntoPathFormation)
                {
                    if (fleetPath) facing = primary.ringHeading.TravelFacing;
                    else if (Math.Abs(target.X - Feet.X) > saved.scale) facing = Math.Sign(target.X - Feet.X);
                    return;
                }
                gatheringFleet = false;
                follow.ChangePathSlot(Feet);
            }
            follow.Advance(now, target, destination, grouped, pathHover ? cursor : (Point?)null, gatheringFleet ? FleetFlightSpeed : 1);
            if (follow.HaltReady) gatheringFleet = false;
            // Keep the window visible while the flight path crosses gaps between monitor work areas.
            Point position = follow.Position;
            if (pathHover)
            {
                // Bob around the live slot without feeding the visual motion back into tracking.
                double phase = primary.Now * (2 * Math.PI / config.interaction.followPathBobPeriodSeconds);
                if (fleetPath)
                {
                    position.Y += (int)Math.Round(follow.PathArrival * primary.hoverRing.BobOffset(lastFleetIndex, phase));
                    position.Y = Math.Max(destination.Top, Math.Min(destination.Bottom, position.Y));
                }
                else
                {
                    double amplitude = follow.PathArrival * Math.Min(config.interaction.followPathBobAmplitude * saved.scale, destination.Height / 2.0);
                    double center = Math.Max(destination.Top + amplitude, Math.Min(destination.Bottom - amplitude, position.Y));
                    position.Y = (int)Math.Round(center + amplitude * Math.Sin(phase));
                }
            }
            PlaceFlightFeet(position);
            if (fleetPath)
            {
                facing = primary.ringHeading.TravelFacing;
                return;
            }
            if (pathHover)
            {
                // Use one gaze rule during motion and at rest. Looking straight up or
                // down holds the last pose, independent of the current animation frame.
                Rectangle ink = HoverInk();
                int originX = Feet.X - AssetBank.Center * saved.scale;
                follow.LookAtRest(cursor.X, originX + ink.Left * saved.scale, originX + ink.Right * saved.scale);
            }
            facing = follow.Facing;
        }

        bool ArrangeFleetMembers(Point cursor, Rectangle work, double now, ref Point target, ref Rectangle destination)
        {
            var fleet = FleetMembers;
            int count = fleet.Count, index = fleet.IndexOf(this);
            if (FleetFollowStyle == FollowStyle.Path && (count < 2 || index < 0))
            {
                if (lastFleetSize >= 2) gatheringIntoPathFormation = true;
                lastFleetSize = 1;
                lastFleetIndex = 0;
                return false;
            }
            int scale = saved.scale;
            bool springHead = index == 0 && FleetFollowStyle == FollowStyle.Spring;
            double sumFeetX = 0;
            PetWindow primaryCompanion = companionRoster.PrimaryCompanion;
            for (int i = 0; i < count; i++)
            {
                PetWindow pet = fleet[i];
                scale = Math.Max(scale, pet.saved.scale);
                if (springHead) sumFeetX += pet.Feet.X;
                if (FleetFollowStyle == FollowStyle.Path)
                    primaryCompanion.hoverRing.SetMember(i, pet.HoverInk(), pet.saved.scale);
            }
            if (FleetFollowStyle == FollowStyle.Path)
            {
                primaryCompanion.ringHeading.Track(cursor);
                target = primaryCompanion.hoverRing.Slot(primaryCompanion.ringHeading, work, index, count, config.interaction);
                if (lastRingRevision != primaryCompanion.hoverRing.Revision || lastFleetSize != count || lastFleetIndex != index)
                {
                    follow.ChangePathSlot(Feet);
                    lastRingRevision = primaryCompanion.hoverRing.Revision;
                    lastFleetSize = count; lastFleetIndex = index;
                }
                return true;
            }
            if (FleetFollowStyle == FollowStyle.Spring)
            {
                if (index <= 0)
                {
                    UpdateFollowGroup(0, 0, 0, now);
                    if (springHead) follow.SetSpringFleetGeometry(count, sumFeetX / count,
                        FollowFormation.SpringSpacing(scale, config.interaction.followGap), WorkArea.Width);
                    return false;
                }
                PetWindow head = fleet[0], previous = fleet[index - 1];
                int heading = head.follow == null ? head.facing : head.follow.SpringTravelDirection;
                Point delta = FollowFormation.SpringLinkOffset(head.Feet, head.WorkArea, scale, index, count,
                    -heading, config.interaction.followGap);
                destination = Walking.Bounds(previous.WorkArea, saved.scale);
                target = Walking.Clamp(new Point(previous.Feet.X + delta.X, previous.Feet.Y + delta.Y), destination);
                UpdateFollowGroup(count, index, 0, now);
                return true;
            }
            if (count < 2 || index < 0) { UpdateFollowGroup(0, 0, 0, now); return false; }

            int columns = FollowFormation.LooseSlot(cursor, work, count, index, scale, ref target, ref destination);
            UpdateFollowGroup(count, index, columns, now);
            return true;
        }

        Rectangle HoverInk()
        {
            return saved.form == "black"
                ? Rectangle.Union(assets.BoundsOf("blackFloatLeft"), assets.BoundsOf("blackFloatRight"))
                : Rectangle.Union(assets.BoundsOf("whiteFloatLeft"), assets.BoundsOf("whiteFloatRight"));
        }

        void UpdateFollowGroup(int count, int index, int columns, double now)
        {
            if (count == lastFleetSize && index == lastFleetIndex && columns == lastFollowColumns) return;
            lastFleetSize = count;
            lastFleetIndex = index;
            lastFollowColumns = columns;
            // A parked follower needs a fresh aim when its group position changes.
            follow = new MouseFollow(Feet, facing, saved.scale, config, now, true, FleetFollowStyle);
        }

        void UpdateFollow()
        {
            Point cursor = pointerPosition();
            foreach (PetWindow member in Companions)
            {
                Point? parkedPointer = member.menuFollowPointer;
                if (parkedPointer.HasValue) { cursor = parkedPointer.Value; break; }
            }
            bool pathHover = FleetFollowStyle == FollowStyle.Path;
            bool playingAction = config.actions.ContainsKey(action);
            if (playingAction && config.interaction.followFinishIdleAnimation && (!config.multiplayerEnabled || !playingAutomatic || IsFleetHead))
                follow.HoldAtRest(Now);
            else
                AdvanceFollowPosition(cursor, pathHover, Now);
            if (playingAction)
            {
                if (!follow.Moving)
                {
                    AnimationSample sample = animation.Sample(Now);
                    if (sample.complete) FinishAction(sample);
                    else Present(false);
                    return;
                }
                StopAction("follow-resume");
                StartIdle();
            }
            if (follow.Moving) followAirborne = true;
            bool playingHalt = !followAirborne && action == "follow-halt" && !animation.Sample(Now).complete;
            if (!pathHover && followAirborne && follow.HaltReady)
            {
                if (FleetFollowStyle == FollowStyle.Spring && !follow.SpringPass) FaceFollowCursor(cursor.X);
                StartHalt();
                return;
            }
            if (playingHalt) { Present(false); return; }
            bool parked = follow.HaltReady && !follow.Moving && (pathHover || !followAirborne);
            if (parked && !wasParkedForFavorites) scheduler.DeferAmbient(Now);
            wasParkedForFavorites = parked;
            if (FollowingMouse && parked && !MenuVisible &&
                !clicks.Pressed && !clicks.Pending && MouseButtons == MouseButtons.None)
            {
                string next = NextFavorite("parked");
                if (next != null) { PlayAction(next, true); return; }
            }
            if (parked && !pathHover) FaceFollowCursor(cursor.X);
            PresentFollowPose();
        }
        void PresentFollowPose()
        {
            string pose = saved.form + (followAirborne ? "Float" : "Rest") + (facing < 0 ? "Left" : "Right");
            if (pose != followPose)
            {
                followPose = pose;
                followPoseClock = new AnimationClock(config.animations[pose], config.gameFramesPerSecond, 0, Now);
            }
            PresentIdleFrame(pose, followPoseClock.Sample(Now).sourceFrame, false);
        }
        void Land(Point? release = null)
        {
            Dropped(release);
            if (windowSupport == null && saved.form == "black") React("land", "blackBlush");
            else
            {
                attention.Reset();
                StartIdle();
            }
        }
    }
}
