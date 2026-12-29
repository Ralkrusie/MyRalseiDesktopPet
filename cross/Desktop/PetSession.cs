using System;
using System.Drawing;

namespace RalseiPet;

// Feet are always in desktop coordinates. A large scene can move the drawing
// origin, but never changes the location saved for the next launch.
internal readonly record struct Pose(string Clip, int Image, int Mix = 16, string Action = null, int Stage = 0, double StartedAt = 0);

internal sealed partial class PetSession
{
    readonly PetConfig config;
    readonly Random random;
    readonly IdleScheduler idle;
    internal DesktopWind Weather => idle.Weather;
    internal MouseFollow Tracker => follow;
    internal bool PlayFavorites = true, Leader = true;
    internal bool Airborne => flight != null;
    internal int Heading => follow?.SpringTravelDirection ?? facing;
    MouseFollow flight;
    Point landing;
    double landingSpeed;
    const double FleetFlightSpeed = 2;
    bool automatic, parked, landingForActivity, gatheringFleet, gatheringPath, wasGroupedPath;
    internal bool SyncActivity, MenuOpen;
    AnimationClock halt;
    string haltClip;
    double nextClick;
    int quickSingles;
    string standing;
    internal void RefreshFavorites(double now)
    {
        idle.SetFavorites(State.favoriteAnimations);
        idle.DeferAmbient(now);
    }
    readonly PointerAttention attention = new();
    readonly Func<Point, Rectangle> workAt;
    public PetState State { get; }
    public Point Feet { get; private set; }
    // A baseline on a monitor seam belongs to the screen with the last visible row.
    Rectangle FeetArea(Point feet) => workAt(new Point(feet.X, feet.Y - 1));
    Point Fit(Point feet) => Walking.Fit(feet, FeetArea(feet), State.scale);
    public Rectangle Work => FeetArea(Feet);
    public Point Origin => Walking.Window(Feet, State.scale);
    public bool Following => follow != null;
    public bool Dragging { get; private set; }
    public string CurrentAction { get; private set; }
    string Side => facing < 0 ? "Left" : "Right";
    string IdleClip => State.form == "black" ? "blackIdle" : "whiteIdle";
    string FloatClip => State.form == "black"
        ? (facing < 0 ? "blackFloatLeft" : "blackFloatRight")
        : (facing < 0 ? "whiteFloatLeft" : "whiteFloatRight");
    string RestClip => State.form == "black"
        ? (facing < 0 ? "blackRestLeft" : "blackRestRight")
        : (facing < 0 ? "whiteRestLeft" : "whiteRestRight");
    Point center;
    int facing = 1;
    WalkLeg walk;
    MouseFollow follow;
    (int Count, int Index, int Columns)? formation;
    ActionPlayback playback;
    double nextWalk, nextStroke;
    string poseName;
    AnimationClock poseClock;

    public PetSession(PetConfig config, PetState state, Rectangle primary, Func<Point, Rectangle> workAt, Random random, DesktopWind weather = null)
    {
        this.config = config;
        this.workAt = workAt;
        this.random = random;
        State = state;
        idle = new IdleScheduler(config, random, 0, weather ?? new DesktopWind(config, random, 0, state.windEnabled), state.favoriteAnimations);
        Feet = state.positioned ? Walking.Feet(new Point(state.x, state.y), state.scale)
            : new Point(primary.Right - primary.Width / 5, primary.Bottom - primary.Height / 6);
        if (state.isFollowingMouse) Feet = Fit(Feet);
        else SetMode(state.movementMode, 0);
        center = state.hasCenter ? Fit(new Point(state.centerX, state.centerY)) : Feet;
    }

    public void RecordPosition()
    {
        State.x = Origin.X;
        State.y = Origin.Y;
        State.positioned = true;
        State.hasCenter = true;
        State.centerX = center.X;
        State.centerY = center.Y;
    }

    public void SetWind(bool enabled, double now)
    {
        State.windEnabled = enabled;
        idle.SetWindEnabled(enabled, now);
    }

    public void ToggleFavorite(string id, double now)
    {
        if (config.MenuAnimationFor(id) == null) return;
        if (!State.favoriteAnimations.Remove(id)) State.favoriteAnimations.Add(id);
        idle.SetFavorites(State.favoriteAnimations);
        idle.DeferAmbient(now);
    }

    void Interrupt(double now)
    {
        recoverUntil = 0;
        if (CurrentAction != null) idle.Finished(CurrentAction, now);
        playback = null;
        pendingScene = temporaryForm = null;
        flight = null;
        Switching = false;
        automatic = false;
        halt = null;
        standing = null;
        CurrentAction = null;
        walk = null;
        poseName = null;
        attention.Reset();
        idle.DeferAmbient(now);
    }

    public void SetMode(string mode, double now)
    {
        Interrupt(now);
        follow = null;
        Dragging = positionOnly = false;
        var bounds = Walking.Bounds(Work, State.scale);
        Feet = Walking.Clamp(Feet, bounds);
        if (mode == Walking.Edge)
        {
            if (State.movementMode != mode) State.edgeClockwise = random.Next(2) == 0;
            Feet = Walking.Dock(Feet, bounds);
        }
        center = Feet;
        State.movementMode = mode;
        nextWalk = now;
    }

    public void StartFollow(FollowStyle style, double now, bool gathering = false)
    {
        Interrupt(now);
        Dragging = positionOnly = parked = false;
        gatheringFleet = gathering && config.multiplayerEnabled;
        gatheringPath = gathering && style == FollowStyle.Path;
        wasGroupedPath = Following && wasGroupedPath && style == FollowStyle.Path;
        formation = null;
        State.fleetFollowStyle = style;
        follow = new MouseFollow(Feet, facing, State.scale, config, now, true, style);
    }

    void FlyToLanding(Point target, double now, double speed, bool resumeActivity = false)
    {
        landing = target;
        landingSpeed = speed;
        landingForActivity = resumeActivity;
        if (target.X != Feet.X) facing = Math.Sign(target.X - Feet.X);
        flight = new MouseFollow(Feet, facing, State.scale, config, now, true, FollowStyle.Direct);
    }

    public void FlyHome(double now)
    {
        if (!State.hasHome) return;
        SetMode(Walking.Still, now);
        FlyToLanding(Fit(new Point(State.homeX, State.homeY)), now, 1);
    }

    // Follow may have crossed monitors. Return to the saved walking area,
    // including when a manual animation interrupted an earlier return flight.
    Rectangle TravelRange(bool sync)
    {
        var area = sync && State.movementMode == Walking.Nearby ? FeetArea(center) : Work;
        return Walking.Range(State.movementMode, center, area, State.scale, config.movement);
    }

    bool ReturnToRange(Rectangle range, double now)
    {
        Point entry = State.movementMode == Walking.Edge ? Walking.Dock(Feet, range) : Walking.Clamp(Feet, range);
        if (entry == Feet) return false;
        FlyToLanding(entry, now, config.interaction.dispersalSpeedMultiplier, resumeActivity: true);
        return true;
    }

    public void Resume(double now, bool sync, Point? destination = null)
    {
        Interrupt(now);
        follow = null;
        Dragging = positionOnly = false;
        ScheduleWalk(now);
        if (sync)
        {
            if (State.movementMode == Walking.Still) return;
            if (State.movementMode == Walking.Nearby) center = Fit(center);
            if (!ReturnToRange(TravelRange(true), now)) nextWalk = now;
        }
        else
        {
            center = Feet;
            if (destination.HasValue)
                FlyToLanding(Fit(destination.Value), now, FleetFlightSpeed * config.interaction.dispersalSpeedMultiplier);
        }
    }

    public void SelectActivity(string mode, double now)
    {
        if (!SyncActivity)
        {
            if (Following) State.movementMode = mode;
            else SetMode(mode, now);
            return;
        }
        if (mode == Walking.Nearby && (!State.isFollowingMouse || !State.hasCenter)) center = Feet;
        if (mode == Walking.Edge && State.movementMode != mode) State.edgeClockwise = random.Next(2) == 0;
        State.movementMode = mode;
        if (!Following) Resume(now, true);
    }

    public void Resize(int scale, double now)
    {
        State.scale = Math.Clamp(scale, 1, 8);
        Feet = Fit(Feet);
        // A scale or display change invalidates movement bounds, but the
        // active scene (including a costume change) keeps its original clock.
        walk = null;
        flight = null;
        standing = null;
        ScheduleWalk(now);
        if (State.movementMode == Walking.Nearby) center = Fit(center);
        if (Following)
        {
            formation = null;
            follow = new MouseFollow(Feet, facing, State.scale, config, now, true, State.fleetFollowStyle);
            return;
        }
        if (SyncActivity)
        {
            if (playback == null && State.movementMode != Walking.Still)
                ReturnToRange(TravelRange(true), now);
            return;
        }
        if (FeetArea(center) != Work) center = Feet;
        if (State.movementMode == Walking.Nearby) Feet = Walking.Clamp(Feet, TravelRange(false));
        if (State.movementMode == Walking.Edge) Feet = Walking.Dock(Feet, Walking.Bounds(Work, State.scale));
    }

    internal bool OnLedge;
    internal void MoveToGrip(Point feet) => center = Feet = feet;

    public void Place(Point feet, double now)
    {
        Feet = feet;
        SetMode(Walking.Still, now);
    }

    public void Click(double now)
    {
        if (now < nextClick)
        {
            if (++quickSingles == 2)
                PlayClips([State.form + "Held", State.form == "white" ? "glasses" : "blackBlush"], now);
            return;
        }
        nextClick = now + 3;
        quickSingles = 0;
        React("wave", now);
    }

    // End this performance without changing the selected activity, follow mode or favorites.
    public void Rest(double now)
    {
        bool restore = DisplayForm != State.form;
        Interrupt(now);
        follow?.HoldAtRest(now);
        ScheduleWalk(now);
        if (restore) ChangeForScene(State.form, now);
    }

    void React(string id, double now)
    {
        if (State.form == "black") PlayClips(["blackBlush"], now);
        else Play(config.actions.ContainsKey(id) ? id : "glasses", now);
    }

    public void Play(string id, double now)
    {
        var entry = config.MenuAnimationFor(id);
        if (entry == null) return;
        if (entry.form == State.form) PlayClips(config.actions[id], now, id);
        else RequestScene(id, now);
    }

    void PlayClips(string[] clips, double now, string id = null)
    {
        Interrupt(now);
        if (id != null) idle.Started(id);
        CurrentAction = id;
        playback = new ActionPlayback(config, clips, random, now, actionId: id);
    }

    public Pose Tick(double now, Point? pointer, FleetTarget slot = default)
    {
        idle.AdvanceWind(now);
        if (now < recoverUntil) { follow?.HoldAtRest(now); return Still(IdleClip, now); }
        if (positionOnly && playback == null) return Still(IdleClip, now);
        if (Dragging) return First(State.form + (facing < 0 ? "HeldLeft" : "Held"));
        if (flight != null)
        {
            bool arrived = flight.FlyTo(now, landing, landingSpeed);
            Feet = Fit(flight.Position);
            if (flight.Moving) facing = flight.Facing;
            if (!arrived) return Loop(FloatClip, now);
            flight = null;
            if (landingForActivity) nextWalk = now;
            else { center = Feet; ScheduleWalk(now); }
            idle.DeferAmbient(now);
            StartHalt(now);
        }
        if (!Following && halt != null)
        {
            var step = halt.Sample(now);
            if (!step.complete) return new Pose(haltClip, step.sourceFrame);
            halt = null;
        }
        Pose? advanced = null;
        if (playback != null && Following && pointer.HasValue && automatic &&
            (!Leader || !config.interaction.followFinishIdleAnimation))
        {
            advanced = Follow(now, pointer.Value, slot);
            if (follow.Moving) Interrupt(now);
        }
        if (playback != null)
        {
            if (now < playback.startedAt) return Still(IdleClip, now);
            if (!advanced.HasValue) follow?.HoldAtRest(now);
            var sample = playback.Sample(now);
            if (!sample.complete)
                return new Pose(sample.clip, config.animations[sample.clip].ImageIndex(sample.sequenceIndex),
                    playback.SceneMix(config, sample, now), CurrentAction, sample.stage, playback.startedAt);
            if (AdvanceScene(playback.startedAt + playback.totalSeconds))
                return Tick(now, pointer, slot);
            Interrupt(now);
            ScheduleWalk(now);
            if (positionOnly) return Still(IdleClip, now);
        }
        if (Following && !pointer.HasValue) SetMode(Walking.Still, now);
        if (Following)
        {
            var result = advanced ?? Follow(now, pointer.Value, slot);
            bool atRest = !follow.Moving && follow.HaltReady && halt == null;
            if (atRest && !parked) idle.DeferAmbient(now);
            parked = atRest;
            if (atRest && TryFavorite(now)) return Tick(now, pointer, slot);
            return result;
        }
        if (walk != null) return Walk(now);
        if (MenuOpen) { attention.Reset(); return Still(IdleClip, now); }

        if (pointer is Point cursor)
        {
            var local = new Point((int)Math.Floor((cursor.X - Origin.X) / (double)State.scale),
                                  (int)Math.Floor((cursor.Y - Origin.Y) / (double)State.scale));
            var gaze = attention.Observe(local, now, config.interaction.hoverDelaySeconds, out bool stroked);
            if (stroked && now >= nextStroke)
            {
                nextStroke = now + config.interaction.petCooldownSeconds;
                React("ears", now);
                return Tick(now, pointer);
            }
            if (gaze is Gaze.Left or Gaze.Right or Gaze.Up)
                return Still(State.form + (gaze == Gaze.Up ? "LookUp" : "Walk" + gaze), now);
        }
        else attention.Reset();

        if (TryFavorite(now)) return Tick(now, pointer);
        if (!OnLedge && State.movementMode != Walking.Still && now >= nextWalk)
        {
            BeginWalk(now);
            if (flight != null) return Loop(FloatClip, now);
            if (walk != null) return Walk(now);
        }
        if (idle.WindDirection == 0) standing = null;
        return Still(standing ?? IdleClip, now);
    }

    bool TryFavorite(double now)
    {
        if (MenuOpen) return false;
        if (!State.automaticIdle || !PlayFavorites || idle.Next(now, State.form) is not string next) return false;
        Play(next, now);
        automatic = true;
        return true;
    }

    Pose Still(string clip, double now)
    {
        bool side = clip is "whiteRestLeft" or "whiteRestRight";
        string prefix = clip switch {
            "whiteIdle" or "whiteWalkDown" => "frontWind",
            "whiteWalkUp" => "backWind",
            "whiteWalkLeft" => "leftWind",
            "whiteWalkRight" => "rightWind",
            "whiteRestLeft" => "restLeftWind",
            "whiteRestRight" => "restRightWind",
            _ => null
        };
        if (prefix != null && idle.WindDirection != 0)
        {
            string name = prefix + (idle.WindDirection < 0 ? "L" : "R") +
                ((side || prefix == "backWind") && idle.StrongWind ? "Strong" : "");
            int[] frames = config.animations[name].frames;
            return new Pose(name, frames[idle.WindFrame(now, side) % frames.Length]);
        }
        return side || clip.EndsWith("Idle") || clip.Contains("Rest") ? Loop(clip, now) : First(clip);
    }

    Pose First(string clip) => new(clip, config.animations[clip].ImageIndex(0));

    Pose Loop(string clip, double now)
    {
        if (poseName != clip)
        {
            poseName = clip;
            poseClock = new AnimationClock(config.animations[clip], config.gameFramesPerSecond, 0, now);
        }
        return new Pose(clip, config.animations[clip].ImageIndex(poseClock.Sample(now).sequenceIndex));
    }

    void StartHalt(double now)
    {
        haltClip = State.form + "Halt" + Side;
        halt = new AnimationClock(config.animations[haltClip], config.gameFramesPerSecond, 1, now);
        poseName = null;
    }

    Pose Follow(double now, Point cursor, FleetTarget slot)
    {
        int scale = State.scale;
        var options = config.interaction;
        bool path = State.fleetFollowStyle == FollowStyle.Path;
        var target = slot.Grouped ? slot.Target :
            new Point(cursor.X, cursor.Y + (20 + (path ? options.followPathVerticalOffset : 0)) * scale);
        var bounds = slot.Grouped ? slot.Bounds : Walking.Bounds(workAt(cursor), scale);
        // A parked follower needs a fresh aim when its slot changes. A roster
        // edit must not interrupt another pet's gesture, form change or scene.
        var next = (slot.Count, slot.Index, slot.Columns);
        if (!path && formation.HasValue && formation.Value != next)
            follow = new MouseFollow(Feet, facing, scale, config, now, true, State.fleetFollowStyle);
        formation = next;
        if (path && wasGroupedPath && !slot.Grouped) gatheringPath = true;
        wasGroupedPath = path && slot.Grouped;
        // Fly to the live path slot before starting path tracking and bobbing.
        if (path && gatheringPath)
        {
            gatheringPath = !follow.GatherToPath(now, target, bounds, slot.Grouped, cursor,
                gatheringFleet ? FleetFlightSpeed : 1);
            Feet = Fit(follow.Position);
            if (gatheringPath)
            {
                if (slot.Grouped) facing = slot.Facing;
                else if (Math.Abs(target.X - Feet.X) > scale) facing = Math.Sign(target.X - Feet.X);
                return Loop(FloatClip, now);
            }
            gatheringFleet = false;
            follow.ChangePathSlot(Feet);
        }
        follow.Advance(now, target, bounds, slot.Grouped, path ? cursor : null, gatheringFleet ? FleetFlightSpeed : 1);
        if (follow.HaltReady) gatheringFleet = false;
        var pos = follow.Position;
        if (path && slot.Grouped)
            pos.Y = Math.Clamp(pos.Y + (int)Math.Round(follow.PathArrival * slot.Bob), bounds.Top, bounds.Bottom);
        else if (path)
        {
            double amplitude = follow.PathArrival * Math.Min(options.followPathBobAmplitude * scale, bounds.Height / 2d);
            double middle = Math.Clamp(pos.Y, bounds.Top + amplitude, bounds.Bottom - amplitude);
            pos.Y = (int)Math.Round(middle + amplitude * Math.Sin(Math.Tau * now / options.followPathBobPeriodSeconds));
        }
        Feet = Fit(pos);
        if (path || follow.HaltReady) follow.LookAtRest(cursor.X, Feet.X - 10 * scale, Feet.X + 10 * scale);
        facing = path && slot.Grouped ? slot.Facing : follow.Facing;
        if (path || !follow.HaltReady || follow.Moving)
        {
            halt = null;
            return Loop(FloatClip, now);
        }
        if (halt == null && poseName?.Contains("Float") == true) StartHalt(now);
        if (halt != null)
        {
            var step = halt.Sample(now);
            if (!step.complete) return new Pose(haltClip, step.sourceFrame);
            halt = null;
        }
        return Still(RestClip, now);
    }

    void ScheduleWalk(double now)
    {
        var options = config.movement;
        nextWalk = now + (State.movementMode == Walking.Edge ? options.edgePause :
            options.nearbyPauseMin + random.NextDouble() * (options.nearbyPauseMax - options.nearbyPauseMin));
    }

    void BeginWalk(double now)
    {
        bool edge = State.movementMode == Walking.Edge;
        int scale = State.scale;
        var range = TravelRange(SyncActivity);
        if (SyncActivity && ReturnToRange(range, now)) return;
        Point target = edge ? Walking.NextCorner(Feet, range, State.edgeClockwise) :
            Walking.NearbyTarget(Feet, range, scale, config.movement, random);
        if (target == Feet) { ScheduleWalk(now); return; }
        attention.Reset();
        bool hover = edge && Feet.Y == range.Top && target.Y == Feet.Y;
        if (Feet.X != target.X) facing = Math.Sign(target.X - Feet.X);
        string clip;
        if (Feet.Y == target.Y) clip = State.form + (hover ? "Float" : "Walk") + Side;
        else if (edge && State.form == "white" && (Feet.X == range.Left || Feet.X == range.Right))
        {
            clip = target.Y < Feet.Y ? "whiteClimb" : "whiteSlide";
            if (target.Y < Feet.Y && random.Next(2) == 0)
                clip = Feet.X == range.Left ? "whiteClimbSideLeft" : "whiteClimbSideRight";
        }
        else clip = State.form + (target.Y < Feet.Y ? "WalkUp" : "WalkDown");
        walk = new WalkLeg(Feet, target, clip, now, scale, config.movement, hover, edge);
    }

    Pose Walk(double now)
    {
        string clip = walk.clip;
        if (idle.WindDirection != 0 && clip.StartsWith("whiteWalk", StringComparison.Ordinal))
        {
            bool strong = clip == "whiteWalkUp" && idle.StrongWind;
            clip += "Wind" + (idle.WindDirection < 0 ? "L" : "R") + (strong ? "Strong" : "");
        }
        var data = config.animations[clip];
        Feet = walk.Advance(now, data.frames.Length, out int sequence);
        if (Feet == walk.target)
        {
            standing = idle.WindDirection != 0 && walk.clip.StartsWith("whiteWalk") ? walk.clip : null;
            walk = null;
            ScheduleWalk(now);
        }
        if (idle.WindDirection != 0 && clip == "whiteClimb" && data.frames[sequence] is 0 or 2)
        {
            string grip = (data.frames[sequence] == 0 ? "climbLeftHandWind" : "climbRightHandWind") +
                (idle.WindDirection < 0 ? "L" : "R");
            int[] frames = config.animations[grip].frames;
            return new Pose(grip, frames[idle.WindFrame(now, false) % frames.Length]);
        }
        return new Pose(clip, data.ImageIndex(sequence));
    }
}
