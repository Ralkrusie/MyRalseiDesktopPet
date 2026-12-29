using System;
using System.Collections.Generic;
using System.Drawing;

namespace RalseiPet
{
    public sealed class InteractionConfig
    {
        public double hoverDelaySeconds { get; set; }
        public double petCooldownSeconds { get; set; }
        public double followPathFastCursorSpeed { get; set; }
        public double followPathSlowDelaySeconds { get; set; }
        public int followPathHorizontalDistance { get; set; }
        public int followPathVerticalOffset { get; set; }
        public double followPathBobAmplitude { get; set; }
        public double followPathBobPeriodSeconds { get; set; }
        public bool dimWhileSyncFollowing { get; set; }
        public int followHoverOpacityPercent { get; set; }
        public double followHoverFadeSeconds { get; set; }
        public double followHoverHoldSeconds { get; set; }
        public double followSeconds { get; set; }
        public int followGap { get; set; }
        public int followResumeMargin { get; set; }
        public double followHaltDelaySeconds { get; set; }
        public double dispersalSpeedMultiplier { get; set; }
        public bool followFinishIdleAnimation { get; set; }
        public double followMinSpeedMultiplier { get; set; }
        public double followMaxSpeedMultiplier { get; set; }
        public double followSpringHz { get; set; }
        public double followSpringDamping { get; set; }
        public double followSpringMaxSpeed { get; set; }
        public int followSpringWakePixels { get; set; }
        public double followSpringPassSpeed { get; set; }
        public int landingLiftPixels { get; set; }
        public InteractionConfig()
        {
            followPathHorizontalDistance = 35;
            hoverDelaySeconds = 0.45; petCooldownSeconds = 4; landingLiftPixels = 4;
            followHoverOpacityPercent = 50; followHoverFadeSeconds = .18;
            followHoverHoldSeconds = .5; followPathFastCursorSpeed = 650;
            followPathSlowDelaySeconds = .06;
            followPathVerticalOffset = -5; followPathBobAmplitude = 1.25; followPathBobPeriodSeconds = 2.8;
            followSeconds = 10; followHaltDelaySeconds = 0.2; followGap = 14; followResumeMargin = 14;
            followMinSpeedMultiplier = 0.65; followMaxSpeedMultiplier = 5;
            dispersalSpeedMultiplier = 1;
            followSpringHz = 1.5; followSpringDamping = .55; followSpringMaxSpeed = 900; followSpringWakePixels = 24;
            followSpringPassSpeed = 650;
        }
        public void Validate()
        {
            CheckRange("hoverDelaySeconds", hoverDelaySeconds, 0.1, 5);
            CheckRange("petCooldownSeconds", petCooldownSeconds, 1, 60);
            CheckRange("followPathFastCursorSpeed", followPathFastCursorSpeed, 0, double.MaxValue);
            CheckRange("followPathSlowDelaySeconds", followPathSlowDelaySeconds, 0, double.MaxValue);
            CheckRange("followPathHorizontalDistance", followPathHorizontalDistance, 1, 200);
            CheckRange("followPathVerticalOffset", followPathVerticalOffset, -200, 200);
            CheckRange("followPathBobAmplitude", followPathBobAmplitude, 0, 100);
            CheckRange("followPathBobPeriodSeconds", followPathBobPeriodSeconds, .1, 120);
            CheckRange("followHoverOpacityPercent", followHoverOpacityPercent, 0, 100);
            CheckRange("followHoverFadeSeconds", followHoverFadeSeconds, 0, 3);
            CheckRange("followHoverHoldSeconds", followHoverHoldSeconds, 0, double.MaxValue);
            CheckRange("followSeconds", followSeconds, 1, 60);
            CheckRange("followHaltDelaySeconds", followHaltDelaySeconds, 0, 3);
            CheckRange("dispersalSpeedMultiplier", dispersalSpeedMultiplier, .1, 10);
            CheckRange("followMaxSpeedMultiplier", followMaxSpeedMultiplier, 1, 50);
            CheckRange("followSpringHz", followSpringHz, 1, 20);
            CheckRange("followSpringDamping", followSpringDamping, .2, 2);
            CheckRange("followSpringMaxSpeed", followSpringMaxSpeed, 20, 3000);
            CheckRange("followSpringWakePixels", followSpringWakePixels, 2, 300);
            CheckRange("followSpringPassSpeed", followSpringPassSpeed, 0, double.MaxValue);
            PetConfig.Require(followMinSpeedMultiplier > 0 && followMinSpeedMultiplier <= followMaxSpeedMultiplier,
                "pet.config.json 中 interaction.followMinSpeedMultiplier 当前为 " + followMinSpeedMultiplier +
                "，必须大于 0，且不能超过 followMaxSpeedMultiplier（当前为 " + followMaxSpeedMultiplier + "）。");
            CheckRange("followResumeMargin", followResumeMargin, 2, 200);
            CheckRange("followGap", followGap, 4, 100);
            CheckRange("landingLiftPixels", landingLiftPixels, 0, 6);
        }
        static void CheckRange(string field, double value, double min, double max)
        {
            PetConfig.Require(value >= min && value <= max, "pet.config.json 中 interaction." + field +
                " 当前为 " + value + "，允许范围为 " + min + " 到 " + max + "（含两端）。");
        }
        internal static bool IsLegacyLanding(string clip) { return clip == "whiteLand" || clip == "whiteLandLeft"; }

        internal void SupplyPoses(Dictionary<string, Clip> clips, Dictionary<string,string[]> actions)
        {
            foreach (bool leftWind in new[] { true, false })
            {
                string suffix = leftWind ? "L" : "R", wind = leftWind ? "windl" : "windr";
                Travel(clips, "frontWind" + suffix, "spr_ralsei_idled_" + wind, 0, 0, 4, false);
                Travel(clips, "leftWind" + suffix, "spr_ralsei_idlel_" + wind, 0, 0, 4, false);
                Travel(clips, "rightWind" + suffix, "spr_ralsei_idler_" + wind, 0, 0, 4, false);
                SupplyUpWindPose(clips, "backWind" + suffix, "spr_ralsei_idleu_" + wind, 0);
                Travel(clips, "whiteWalkLeftWind" + suffix, "spr_ralsei_walkl_" + wind, 0, 0, 4, false);
                Travel(clips, "whiteWalkRightWind" + suffix, "spr_ralsei_walkr_" + wind, 0, 0, 4, false);
                Travel(clips, "whiteWalkDownWind" + suffix, "spr_ralsei_walkd_" + wind, 0, -1, 4, false);
                SupplyUpWindPose(clips, "whiteWalkUpWind" + suffix, "spr_ralsei_walku_" + wind, -1);
                Travel(clips, "climbLeftHandWind" + suffix, "spr_ralsei_climbl_" + wind, 10, 21, 4, false);
                Travel(clips, "climbRightHandWind" + suffix, "spr_ralsei_climbr_" + wind, 10, 21, 4, false);
                foreach (bool strong in new[] { false, true })
                {
                    string strength = strong ? "Strong" : "";
                    string sprite = "spr_plat_ralsei_idle_" + wind + (strong ? "_strong" : "");
                    Travel(clips, "restRightWind" + suffix + strength, sprite, 10, 19, 6, false);
                    // Mirroring the pose also reverses the source wind direction.
                    int offset = leftWind ? (strong ? 15 : 12) : (strong ? 6 : 7);
                    Travel(clips, "restLeftWind" + (leftWind ? "R" : "L") + strength, sprite, offset, 19, 6, true);
                }
            }
            Add(clips, "pullHat", "spr_ralsei_pullhat", -2, -2, 0, 10);
            if (!clips.ContainsKey("reveal"))
                clips.Add("reveal", new Clip { sprite = "spr_ralsei_reveal", offsetX = -3, offsetY = -2,
                    frames = new[] { 2, 3, 4, 5 }, frameTicks = new[] { 10d, 10, 10, 20 },
                    minLoops = 1, maxLoops = 1, speed = 1 });
            if (!clips.ContainsKey("watchHat"))
                clips.Add("watchHat", new Clip { sprite = "spr_ralsei_hatdrop", offsetX = -6,
                    frames = new[] { 0, 1 }, frameTicks = new[] { 9d, 27d }, minLoops = 1, maxLoops = 1, speed = 1 });
            if (!clips.ContainsKey("hatLands"))
                clips.Add("hatLands", new Clip { sprite = "spr_ralsei_hatdrop", offsetX = -6,
                    frames = new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10 }, frameTicks = new[] { 4d, 4, 4, 4, 4, 4, 4, 6, 5 },
                    minLoops = 1, maxLoops = 1, speed = 1 });
            Add(clips, "whiteLookUp", "spr_ralsei_look_up", 0, 0, 3, 24);
            Add(clips, "blackLookUp", "spr_ralseiu", -1, 0, 0, 24);
            // Fixed offsets keep the whole original pose and its supporting foot on the canvas.
            Add(clips, "whiteHeld", "spr_ralsei_shocked_right", 1, 3, 0, 18);
            Add(clips, "whiteHeldLeft", "spr_ralsei_shocked_left", 1, 3, 0, 18);
            // Older custom actions can still explicitly reference the retired landing poses.
            if (actions != null && System.Linq.Enumerable.Any(actions.Values, steps => steps != null && Array.Exists(steps, IsLegacyLanding)))
            {
                Add(clips, "whiteLand", "spr_ralsei_shocked_right_landed", 1, 3 - landingLiftPixels, 1, 12);
                Add(clips, "whiteLandLeft", "spr_ralsei_shocked_left_landed", 1, 3 - landingLiftPixels, 1, 12);
            }
            Add(clips, "blackHeld", "spr_ralsei_hat_surprised_downright", -1, 0, 0, 16);
            Travel(clips, "blackHeldLeft", "spr_ralsei_hat_surprised_downright", -1, 0, 1, true);
            Add(clips, "blackBlush", "spr_ralseid_blush", -1, 0, 0, 29);
            Travel(clips, "whiteWalkUp", "spr_ralsei_walk_up", 0, -1, 4, false);
            Travel(clips, "whiteWalkDown", "spr_ralsei_walk_down", 0, -1, 4, false);
            Travel(clips, "blackWalkUp", "spr_ralseiu", -1, -1, 4, false);
            Travel(clips, "blackWalkDown", "spr_ralseid", -1, -1, 4, false);
            Travel(clips, "whiteClimb", "spr_ralsei_climb", 0, -4, 4, false);
            Travel(clips, "whiteSlide", "spr_ralsei_slide", 0, 7, 3, false);
            foreach (bool left in new[] { false, true })
            {
                string side = left ? "Left" : "Right";
                Travel(clips, "whiteClimbSide" + side, "spr_ralsei_climb_90_degrees", 4, -1, 6, left);
                Halt(clips, "whiteHalt" + side, "spr_plat_ralsei_halt", left);
                Halt(clips, "blackHalt" + side, "spr_plat_ralsei_halt_hat", left);
                Travel(clips, "whiteFloat" + side, "spr_plat_ralsei_run", 10, 18, 4, left);
                Travel(clips, "blackFloat" + side, "spr_plat_ralsei_run_hat", 10, 18, 6, left);
                Travel(clips, "whiteRest" + side, "spr_plat_ralsei_idle", 10, 19, 6, left);
                Travel(clips, "blackRest" + side, "spr_ralseib_idle", left ? -18 : -4, -2, 5, left);
            }
            HangingPose(clips, "windowHangRight", 0, 0);
            HangingPose(clips, "windowHangLeft", 1, 0);
            HangingPose(clips, "windowHangUp", 0, 0);
            HangingPose(clips, "windowHangPressed", 2, 1);
            // Keep the falling scarf at the hanging torso's X origin. The splat
            // instead centers the spread-out body on the landing point.
            clips["windowFalling"] = new Clip {
                sprite = "spr_plat_ralsei_falling", sceneCanvas = true, offsetX = HangingOriginX - 6, offsetY = 25,
                frames = new[] { 0 }, frameTicks = new[] { 2d }, minLoops = 1, maxLoops = 1,
                speed = 1, holdFinalFrame = false
            };
            clips["windowSplat"] = new Clip {
                sprite = "spr_plat_ralsei_splat", sceneCanvas = true, offsetX = 10, offsetY = 15,
                frames = new[] { 0 }, frameTicks = new[] { 60d }, minLoops = 1, maxLoops = 1,
                speed = 1, holdFinalFrame = false, sound = "snd_splat"
            };
        }

        const int HangingOriginX = AssetBank.Center + 11;
        static void HangingPose(Dictionary<string, Clip> clips, string key, int head, int weight)
        {
            // Chapter 5 draws the head independently. Keep the knot fixed and shorten
            // the straight length of scarf by three pixels to fit the 48-row pet canvas.
            const string sprite = "spr_plat_ralsei_hanging_";
            const int x = HangingOriginX, y = 29;
            clips[key] = new Clip {
                sprite = sprite + "head", offsetX = x - 11 - 6, offsetY = y - 11 + 2 * weight - 2,
                frames = new[] { head }, frameTicks = new[] { 12.0 }, minLoops = 1, maxLoops = 1, speed = 1,
                props = new[] {
                    new Prop { sprite = sprite + "back_loop", x = x, y = 22, repeatRows = 14, behind = true },
                    new Prop { sprite = sprite + "back", frame = weight, x = x, y = 32, behind = true },
                    new Prop { sprite = sprite + "torso", frame = weight, x = x, y = y, behind = true }
                }
            };
        }
        static bool IsBlockingPose(Clip clip)
        {
            return clip != null && (String.Equals(clip.sprite, "spr_ralsei_block_up_wind", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(clip.sprite, "spr_ralsei_walk_up_windy_simple", StringComparison.OrdinalIgnoreCase));
        }

        static void SupplyUpWindPose(Dictionary<string, Clip> clips, string key, string sprite, int offsetY)
        {
            // Keep legacy action IDs usable when an expanded profile contains the old artwork.
            Clip existing;
            if (clips.TryGetValue(key, out existing) && IsBlockingPose(existing)) clips.Remove(key);
            Travel(clips, key, sprite, 0, offsetY, 4, false);
            string strong = key + "Strong";
            if (!clips.TryGetValue(strong, out existing) || IsBlockingPose(existing)) clips[strong] = clips[key];
        }

        static void Halt(Dictionary<string, Clip> clips, string key, string sprite, bool mirror)
        {
            if (clips.ContainsKey(key)) return;
            Travel(clips, key, sprite, 10, 19, 3, mirror);
            // The platform follower starts spr_halt at index zero with image_speed = 0.3.
            clips[key].frameTicks = new[] { 1 / 0.3, 1 / 0.3, 1 / 0.3 };
        }
        static void Travel(Dictionary<string, Clip> clips, string key, string sprite, int dx, int dy, int count, bool mirror, double ticksPerFrame = 4)
        {
            if (clips.ContainsKey(key)) return;
            int[] frames = new int[count]; double[] ticks = new double[count];
            for (int i = 0; i < count; i++) { frames[i] = i; ticks[i] = ticksPerFrame; }
            clips.Add(key, new Clip { sprite = sprite, frames = frames, frameTicks = ticks, speed = 1,
                offsetX = dx, offsetY = dy, minLoops = 1, maxLoops = 1, mirrorX = mirror });
        }
        static void Add(Dictionary<string, Clip> clips, string key, string sprite, int dx, int dy, int frame, double ticks)
        {
            if (!clips.ContainsKey(key)) clips.Add(key, new Clip { sprite = sprite, offsetX = dx, offsetY = dy,
                frames = new[] { frame }, frameTicks = new[] { ticks }, minLoops = 1, maxLoops = 1, speed = 1 });
        }
    }

    internal enum Gaze { None, Front, Left, Right, Up }
    internal sealed class PointerAttention
    {
        Gaze candidate;
        Point dwellAnchor;
        double since, gazeEnds, lastHeadMotion;
        bool looked, inHead;
        int extremeX, strokeDirection, reversals;

        public void Reset()
        {
            candidate = Gaze.None; looked = inHead = false; gazeEnds = 0; strokeDirection = reversals = 0;
        }
        public Gaze Observe(Point local, double now, double dwell, out bool stroked)
        {
            stroked = Stroke(local, now);
            int dx = local.X - AssetBank.Center;
            if (Math.Abs(dx) > 46 || local.Y < -24 || local.Y > AssetBank.Ground + 8)
            { Reset(); return Gaze.None; }
            Gaze next = (local.Y <= 9 && Math.Abs(dx) <= 15) || (local.Y <= 18 && Math.Abs(dx) <= 5) ? Gaze.Up :
                dx < -5 ? Gaze.Left : dx > 5 ? Gaze.Right : Gaze.Front;
            if (next != candidate || Math.Abs(local.X - dwellAnchor.X) > 4 || Math.Abs(local.Y - dwellAnchor.Y) > 4)
            {
                candidate = next; dwellAnchor = local; since = now; looked = false;
            }
            if (now - since < dwell) return Gaze.None;
            if (!looked) { looked = true; gazeEnds = now + 2.4; }
            return now < gazeEnds ? candidate : Gaze.None;
        }
        bool Stroke(Point p, double now)
        {
            if (p.X < 4 || p.X > 29 || p.Y < 2 || p.Y > 21)
            { inHead = false; return false; }
            if (!inHead || now - lastHeadMotion > 0.75)
            {
                inHead = true; extremeX = p.X; lastHeadMotion = now;
                strokeDirection = reversals = 0; return false;
            }
            int delta = p.X - extremeX, direction = Math.Sign(delta);
            if (direction == 0) return false;
            if (direction == strokeDirection) { extremeX = p.X; lastHeadMotion = now; return false; }
            if (Math.Abs(delta) < 5) return false;
            extremeX = p.X; lastHeadMotion = now;
            if (strokeDirection != 0) reversals++;
            strokeDirection = direction;
            if (reversals < 2) return false;
            reversals = 0; return true;
        }
    }

    // Time and distance are continuous even when individual timer ticks do not move a full pixel.
    internal sealed class MouseFollow
    {
        readonly int scale;
        readonly double walkSpeed, minMultiplier, maxMultiplier, haltDelay;
        double closeSince = double.NaN;
        readonly int gap, restDistance, restartDistance;
        readonly int soloPathDistance;
        int soloPathHeading;
        readonly double deadline;
        readonly FollowStyle style;
        readonly double fastCursorSpeed, slowDelay;
        double fastUntil = double.NegativeInfinity;
        public bool FastPathCursor { get; private set; }
        bool newPathSlot;
        double pathOffsetX, pathOffsetY, pathChangeAt, pathChangeDuration;
        Rectangle lastPathBounds;
        public double PathArrival { get; private set; }
        readonly double omega, damping, springSpeed, wakePixels, springPassSpeed;
        Point restingCursor;
        Point? previousTarget;
        bool tetherPulled;
        double cursorVx, cursorVy, lastCursorMove;
        Point? landing;
        Point landingCursor;
        public bool SpringPass { get; private set; }
        internal int SpringTravelDirection { get; private set; }
        int springFleetCount;
        double springTurnOriginX, springTurnDistance;
        readonly int bodyClearance;
        double vx, vy;
        double x, y, previousTime;
        public Point Position { get { return new Point((int)Math.Round(x), (int)Math.Round(y)); } }
        public int Facing { get; private set; }
        public bool Moving { get; private set; }
        public bool Finished { get; private set; }
        public bool HaltReady { get; private set; }
        public void LookAtRest(int cursorX, int left, int right)
        {
            int margin = style == FollowStyle.Path ? Math.Max(3, scale) : 0;
            if (cursorX < left - margin) Facing = -1;
            else if (cursorX >= right + margin) Facing = 1;
        }

        public MouseFollow(Point start, int facing, int scale, PetConfig config, double now, bool continuous, FollowStyle style)
        {
            x = start.X; y = start.Y; Facing = facing; previousTime = now;
            SpringTravelDirection = facing;
            springTurnOriginX = start.X;
            springTurnDistance = 8 * scale;
            deadline = continuous ? double.PositiveInfinity : now + config.interaction.followSeconds;
            gap = config.interaction.followGap * scale;
            restDistance = gap + (config.multiplayerEnabled ? 14 * scale : 0);
            restartDistance = gap + (config.interaction.followResumeMargin + (config.multiplayerEnabled ? 30 : 0)) * scale;
            this.scale = scale;
            // Enclose the standing body around the pointer aim, 20 source pixels above the feet.
            bodyClearance = 32 * scale;
            haltDelay = config.interaction.followHaltDelaySeconds;
            walkSpeed = config.movement.pixelsPerSecond * scale;
            minMultiplier = config.interaction.followMinSpeedMultiplier;
            maxMultiplier = config.interaction.followMaxSpeedMultiplier;
            this.style = style;
            if (style == FollowStyle.Path)
            {
                soloPathDistance = config.interaction.followPathHorizontalDistance * scale;
                newPathSlot = true;
                fastCursorSpeed = config.interaction.followPathFastCursorSpeed;
                slowDelay = config.interaction.followPathSlowDelaySeconds;
            }
            omega = 2 * Math.PI * config.interaction.followSpringHz;
            damping = config.interaction.followSpringDamping;
            springSpeed = config.interaction.followSpringMaxSpeed * scale;
            wakePixels = config.interaction.followSpringWakePixels;
            springPassSpeed = config.interaction.followSpringPassSpeed;
        }
        public void HoldAtRest(double now)
        {
            // Resume with one movement tick and a fresh cursor velocity sample.
            previousTime = now;
            previousTarget = null;
            Moving = false;
        }
        public void ChangePathSlot(Point visibleFeet)
        {
            x = visibleFeet.X; y = visibleFeet.Y;
            newPathSlot = true;
            PathArrival = 0;
            closeSince = double.NaN;
            HaltReady = false;
        }
        public void Advance(double now, Point target, Rectangle destinationBounds, bool formationSlot = false, Point? pathPointer = null, double speed = 1)
        {
            Moving = false;
            Finished = now >= deadline;
            double dt = Math.Min(now, deadline) - previousTime;
            previousTime = now;
            if (style == FollowStyle.Path)
            {
                AdvancePath(Math.Min(now, deadline), dt, target, destinationBounds, pathPointer ?? target, formationSlot);
                return;
            }
            if (style == FollowStyle.Spring)
            {
                AdvanceSpring(now, dt, target, destinationBounds, formationSlot, speed);
                return;
            }
            double dx = target.X - x, dy = target.Y - y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            double tx = x, ty = y;
            if (distance > (HaltReady ? restartDistance : restDistance))
            {
                tx = Math.Max(destinationBounds.Left, Math.Min(destinationBounds.Right, target.X - restDistance * dx / distance));
                ty = Math.Max(destinationBounds.Top, Math.Min(destinationBounds.Bottom, target.Y - restDistance * dy / distance));
            }
            else if (formationSlot && !HaltReady)
            {
                tx = Math.Max(destinationBounds.Left, Math.Min(destinationBounds.Right, x));
                ty = Math.Max(destinationBounds.Top, Math.Min(destinationBounds.Bottom, y));
            }
            double tolerance = double.IsNaN(closeSince) ? 1e-6 : 2 * scale;
            double stopDistance = Math.Sqrt((tx - x) * (tx - x) + (ty - y) * (ty - y));
            if (stopDistance > tolerance)
            {
                closeSince = double.NaN;
                if (dt > 0) StepToward(tx, ty, dt * speed * CruiseSpeed(stopDistance / scale));
            }
            if (Math.Abs(tx - x) < 1e-6 && Math.Abs(ty - y) < 1e-6)
            {
                if (double.IsNaN(closeSince)) closeSince = now;
            }
            HaltReady = now - closeSince >= haltDelay;
        }
        public bool FlyTo(double now, Point target, double speed = 1)
        {
            double dx = target.X - x, dy = target.Y - y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            double elapsed = Math.Max(0, now - previousTime);
            previousTime = now;
            Moving = false;
            if (elapsed > 0) StepToward(target.X, target.Y, elapsed * speed * CruiseSpeed(distance / scale));
            return x == target.X && y == target.Y;
        }

        void AdvancePath(double time, double dt, Point target, Rectangle bounds, Point pointer, bool formationSlot)
        {
            bool first = !previousTarget.HasValue;
            if (dt < 0 || (dt == 0 && !first && !newPathSlot)) return;
            Point previous = previousTarget ?? pointer;
            previousTarget = pointer;
            double mx = (double)pointer.X - previous.X, my = (double)pointer.Y - previous.Y;
            if (!formationSlot)
                AdvanceSoloPath(target, bounds, first, mx);
            else
                AdvanceFleetPath(time, target, bounds, first);

            bool fastSample = dt > 0 && fastCursorSpeed > 0 && Math.Sqrt(mx * mx + my * my) / dt >= fastCursorSpeed;
            if (fastSample) fastUntil = time + slowDelay;
            FastPathCursor = fastSample || time < fastUntil;
            if (!FastPathCursor && !Moving) WaitForHalt(time, target);
            else { HaltReady = false; closeSince = double.NaN; }
        }

        public bool GatherToPath(double now, Point target, Rectangle bounds, bool formationSlot, Point pointer, double speed)
        {
            if (formationSlot) return FlyTo(now, Walking.Clamp(target, bounds), speed);
            Point previous = previousTarget ?? pointer;
            Point slot = SoloPathSlot(target, bounds, !previousTarget.HasValue, (double)pointer.X - previous.X);
            previousTarget = pointer;
            return FlyTo(now, slot, speed);
        }

        Point SoloPathSlot(Point target, Rectangle bounds, bool first, double horizontalTravel)
        {
            if (first || soloPathHeading == 0) soloPathHeading = target.X == x ? Facing : Math.Sign(target.X - x);
            else if (horizontalTravel != 0) soloPathHeading = Math.Sign(horizontalTravel);
            Point spot = Walking.Clamp(new Point(target.X - soloPathHeading * soloPathDistance, target.Y), bounds);
            if ((target.X - spot.X) * soloPathHeading < 20 * scale)
            {
                Point other = Walking.Clamp(new Point(target.X + soloPathHeading * soloPathDistance, target.Y), bounds);
                if (Math.Abs(other.X - target.X) > Math.Abs(spot.X - target.X)) spot = other;
            }
            return spot;
        }

        void AdvanceSoloPath(Point target, Rectangle bounds, bool first, double horizontalTravel)
        {
            Point spot = SoloPathSlot(target, bounds, first, horizontalTravel);
            // On reversal, cross to the other side only as far as the pointer itself travelled.
            double travel = Math.Abs(horizontalTravel);
            double nextX = first ? spot.X : x + Math.Max(-travel, Math.Min(travel, spot.X - x));
            StepToward(Math.Max(bounds.Left, Math.Min(bounds.Right, nextX)), spot.Y, double.PositiveInfinity);
            PathArrival = 1;
            newPathSlot = false;
        }

        void AdvanceFleetPath(double time, Point target, Rectangle bounds, bool first)
        {
            soloPathHeading = 0;
            Point slot = Walking.Clamp(target, bounds);
            if (newPathSlot)
            {
                pathOffsetX = x - slot.X; pathOffsetY = y - slot.Y;
                double distance = Math.Sqrt(pathOffsetX * pathOffsetX + pathOffsetY * pathOffsetY);
                pathChangeAt = time;
                pathChangeDuration = Math.Max(.30, Math.Min(.5, distance / (600 * scale)));
                newPathSlot = false;
            }
            // The pointer can cross monitors immediately. Within a screen only the
            // offset due to changing seats eases away; mouse motion carries the ring with it.
            if ((!lastPathBounds.IsEmpty && bounds != lastPathBounds) ||
                (first && (x < bounds.Left || x > bounds.Right || y < bounds.Top || y > bounds.Bottom)))
                pathChangeDuration = 0;
            lastPathBounds = bounds;
            PathArrival = pathChangeDuration <= 0 ? 1 : SmoothStep((time - pathChangeAt) / pathChangeDuration);
            double nextX = Math.Max(bounds.Left, Math.Min(bounds.Right, slot.X + (1 - PathArrival) * pathOffsetX));
            double nextY = Math.Max(bounds.Top, Math.Min(bounds.Bottom, slot.Y + (1 - PathArrival) * pathOffsetY));
            Moving = Math.Abs(nextX - x) + Math.Abs(nextY - y) > .001;
            x = nextX; y = nextY;
        }
        void SampleSpringCursor(double now, double elapsed, Point target)
        {
            Point previous = previousTarget ?? target;
            previousTarget = target;
            if (previous == target) return;
            double sampleTime = Math.Max(elapsed, now - lastCursorMove);
            // Smooth moving samples only, so a flick still counts after the pointer stops.
            double blend = 1 - Math.Exp(-Math.Min(elapsed, .1) / .045);
            double history = sampleTime > .15 ? 0 : Math.Exp(-sampleTime / .045);
            cursorVx = cursorVx * history + ((double)target.X - previous.X) / elapsed * blend;
            cursorVy = cursorVy * history + ((double)target.Y - previous.Y) / elapsed * blend;
            lastCursorMove = now;
            if (landing.HasValue && (Math.Abs(target.X - landingCursor.X) > 2 * scale ||
                Math.Abs(target.Y - landingCursor.Y) > 2 * scale))
            {
                landing = null;
                SpringPass = false;
            }
        }
        void AdvanceSpring(double now, double elapsed, Point target, Rectangle bounds, bool linked, double speedMultiplier)
        {
            if (elapsed <= 0) return;
            if (!linked) SampleSpringCursor(now, elapsed, target);
            double dx = target.X - x, dy = target.Y - y;
            if (HaltReady)
            {
                if (linked ? target == restingCursor : !TryWakeSpringHead(target, dx, dy)) return;
                HaltReady = false;
                SpringPass = false;
                closeSince = double.NaN;
            }

            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (!linked) tetherPulled |= distance > gap;
            if (!linked && tetherPulled && !landing.HasValue && now - lastCursorMove >= .06 &&
                distance <= 1.75 * Math.Max(gap, bodyClearance))
            {
                double speed = Math.Sqrt(cursorVx * cursorVx + cursorVy * cursorVy);
                bool pass = springPassSpeed > 0 && speed >= springPassSpeed;
                double ux = pass ? cursorVx / speed : -dx / Math.Max(distance, .001);
                double uy = pass ? cursorVy / speed : -dy / Math.Max(distance, .001);
                if (Math.Abs(ux) + Math.Abs(uy) < .001) ux = Facing;
                landing = ChooseLanding(target, bounds, ux, uy);
                landingCursor = target;
                // A flick back towards the pet or a landing forced sideways by an edge is a retreat.
                double exitDistance = (landing.Value.X - target.X) * ux + (landing.Value.Y - target.Y) * uy;
                SpringPass = pass && exitDistance > .5 * bodyClearance && vx * ux + vy * uy >= 0;
                double exitX = landing.Value.X - target.X;
                if (SpringPass && Math.Abs(exitX) > 2 * scale) Facing = Math.Sign(exitX);
                else if (!SpringPass && vx == 0 && vy == 0 && Math.Abs(dx) > scale) Facing = Math.Sign(dx);
            }
            double startX = x, startY = y;
            // Bound catch-up after a suspended timer and integrate tension with small steps.
            double dt = Math.Min(elapsed, .1) * speedMultiplier;
            int count = (int)Math.Ceiling(dt * 240);
            double h = dt / count;
            double drag = 1 / (1 + 2 * (landing.HasValue ? Math.Max(1, damping) : damping) * omega * h);
            double pullX = 0, pullY = 0;
            for (int i = 0; i < count; ++i)
            {
                dx = target.X - x;
                dy = target.Y - y;
                double length = Math.Sqrt(dx * dx + dy * dy);
                double stretch = length > gap ? (length - gap) / length : 0;
                double goalX = linked ? target.X : landing.HasValue ? landing.Value.X : x + stretch * dx;
                double goalY = linked ? target.Y : landing.HasValue ? landing.Value.Y : y + stretch * dy;
                // Project the pull onto reachable space, including when changing monitors.
                pullX = Math.Max(bounds.Left, Math.Min(bounds.Right, goalX)) - x;
                pullY = Math.Max(bounds.Top, Math.Min(bounds.Bottom, goalY)) - y;

                vx = (vx + omega * omega * pullX * h) * drag;
                vy = (vy + omega * omega * pullY * h) * drag;
                double factor = Math.Min(1, springSpeed / Math.Max(1e-9, Math.Sqrt(vx * vx + vy * vy)));
                vx *= factor; vy *= factor;
                StepWithinBounds(h, bounds);
            }
            RecordSpringMotion(startX, startY);
            if (!linked) TrackSpringDirection(startX, target.X);
            if (Math.Abs(pullX) + Math.Abs(pullY) <= .35 * scale && Math.Abs(vx) + Math.Abs(vy) <= 2 * scale)
            {
                if (tetherPulled && !landing.HasValue && distance < bodyClearance) closeSince = double.NaN;
                else WaitForHalt(now, target);
                if (HaltReady) { landing = null; tetherPulled = false; cursorVx = cursorVy = 0; }
            }
            else
                closeSince = double.NaN;
        }
        Point ChooseLanding(Point target, Rectangle bounds, double ux, double uy)
        {
            // Prefer the approach or exit side. At a screen edge try the opposite side, then sideways.
            double radius = Math.Max(gap * .85, bodyClearance + 2 * scale);
            Point best = target;
            double bestDistance = -1;
            PointF[] directions = { new PointF((float)ux, (float)uy), new PointF((float)-ux, (float)-uy),
                new PointF((float)-uy, (float)ux), new PointF((float)uy, (float)-ux) };
            foreach (PointF direction in directions)
            {
                Point candidate = Walking.Clamp(new Point(target.X + (int)Math.Round(direction.X * radius),
                    target.Y + (int)Math.Round(direction.Y * radius)), bounds);
                double dx = (double)candidate.X - target.X, dy = (double)candidate.Y - target.Y;
                double squared = dx * dx + dy * dy;
                if (squared >= bodyClearance * bodyClearance) return candidate;
                if (squared > bestDistance) { bestDistance = squared; best = candidate; }
            }
            return best;
        }
        void StepWithinBounds(double step, Rectangle bounds)
        {
            // A remote monitor can be outside the current bounds. Allow continuous travel into it.
            double nextX = x + step * vx, nextY = y + step * vy;
            x = Math.Max(Math.Min(x, bounds.Left), Math.Min(Math.Max(x, bounds.Right), nextX));
            y = Math.Max(Math.Min(y, bounds.Top), Math.Min(Math.Max(y, bounds.Bottom), nextY));
            if (x != nextX) vx = 0;
            if (y != nextY) vy = 0;
        }
        void RecordSpringMotion(double fromX, double fromY)
        {
            // Hold the chosen approach or exit pose through the small recoil at the end.
            if (!landing.HasValue && Math.Abs(x - fromX) > .01 * scale) Facing = Math.Sign(x - fromX);
            Moving = Math.Abs(x - fromX) + Math.Abs(y - fromY) > .001;
        }
        bool TryWakeSpringHead(Point target, double dx, double dy)
        {
            double movedX = (double)target.X - restingCursor.X, movedY = (double)target.Y - restingCursor.Y;
            double wakeRadius = Math.Max(gap, bodyClearance + 2 * scale);
            if (dx * dx + dy * dy <= wakeRadius * wakeRadius ||
                movedX * movedX + movedY * movedY <= wakePixels * wakePixels) return false;

            double behind = -dx * SpringTravelDirection;
            double retreat = -movedX * SpringTravelDirection;
            bool pullingBack = behind > 0 && retreat > 0 && (behind >= Math.Abs(dy) || retreat >= Math.Abs(movedY));
            if (springFleetCount > 1 && pullingBack)
            {
                // Measure the extra pull beyond the back of the parked tether. The
                // cursor alone releases the chain, before the head takes a step.
                if (behind < wakeRadius + springTurnDistance || retreat < springTurnDistance) return false;
                SpringTravelDirection = -SpringTravelDirection;
                springTurnOriginX = x;
            }
            return true;
        }
        internal void SetSpringFleetGeometry(int count, double centerX, int spacing, int workWidth)
        {
            if (springFleetCount != count)
            {
                springFleetCount = count;
                springTurnOriginX = x;
            }
            else if (HaltReady)
            {
                // Let the tail settle into place, then keep its geometry fixed
                // throughout the pointer's pull, even while the head stays still.
                if (previousTarget.HasValue && (previousTarget.Value.X - (double)restingCursor.X) * SpringTravelDirection < 0) return;
                springTurnOriginX = x;
            }
            else if ((x - springTurnOriginX) * SpringTravelDirection < 0) return;
            double links = count - 1;
            double behind = (x - centerX) * SpringTravelDirection;
            double halfSpan = spacing * .5 * links;
            double foldedMinimum = spacing * .5 * Math.Sqrt(links);
            double distance = Math.Min(halfSpan, Math.Max(foldedMinimum, behind));
            springTurnDistance = Math.Min(workWidth * .25, Math.Max(8 * scale, distance));
        }
        void TrackSpringDirection(double fromX, int cursorX)
        {
            double reverse = (springTurnOriginX - x) * SpringTravelDirection;
            double pointerReverse = (springTurnOriginX - cursorX) * SpringTravelDirection;
            double travel = x - fromX;
            bool recoil = landing.HasValue && travel * Facing < 0;
            if (reverse <= 0 || (recoil && Facing == SpringTravelDirection)) springTurnOriginX = x;
            else if (reverse >= springTurnDistance && pointerReverse >= springTurnDistance &&
                travel * SpringTravelDirection < 0 && !recoil)
            {
                SpringTravelDirection = -SpringTravelDirection;
                springTurnOriginX = x;
            }
        }
        void WaitForHalt(double now, Point target)
        {
            if (HaltReady) return;
            if (double.IsNaN(closeSince)) closeSince = now;
            if (now - closeSince < haltDelay) return;
            restingCursor = target;
            vx = vy = 0;
            HaltReady = true;
        }
        static double SmoothStep(double value)
        {
            double t = Math.Max(0, Math.Min(1, value));
            return t * t * (3 - 2 * t);
        }
        double CruiseSpeed(double remaining)
        {
            double cruiseMultiplier = Math.Max(1, minMultiplier);
            return walkSpeed * (minMultiplier + (cruiseMultiplier - minMultiplier) * SmoothStep(remaining / 24)
                + (maxMultiplier - cruiseMultiplier) * SmoothStep((remaining - 48) / 172));
        }
        double StepToward(double tx, double ty, double budget)
        {
            double dx = tx - x, dy = ty - y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            if (length == 0) return 0;
            double step = Math.Min(length, budget);
            if (style != FollowStyle.Path && Math.Abs(dx * step / length) > .01 * scale) Facing = Math.Sign(dx);
            Moving = true;
            x = step == length ? tx : x + dx * step / length;
            y = step == length ? ty : y + dy * step / length;
            return step;
        }
    }
}
