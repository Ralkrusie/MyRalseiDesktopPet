using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using static RalseiPet.WindowSupport;

namespace RalseiPet;

internal sealed partial class PetView
{
    DesktopEdges.Binding edge;
    readonly ScarfTimeline scarf = new();
    readonly SceneAudio windowSound;
    Point grip;
    bool hostHidden, lookingUp, skipSingle, falling, splat;
    int fallStartY, fallColor;
    double nextExposure, confirmHidden, pressedUntil, fallAt, splatUntil, arrivalUntil;
    double longStarted = double.NegativeInfinity;
    internal bool Hanging => edge is { Standing: false };
    internal bool OnEdge => edge is { Standing: true };
    internal bool WindowBound => edge != null || falling || splat;
    internal bool HiddenGrip => hostHidden;
    internal bool ShowingLong(double now) => LongAt(now);
    internal bool Outlined => edge?.Lit == true;
    internal SpriteFrame DisplayedFrame => image.Frame;
    internal ScarfTimeline Scarf => scarf;
    bool LongAt(double now) => now >= longStarted && now - longStarted < 65d / 30;
    bool WindowMoving(double now) => falling || (Hanging && (LongAt(now) || scarf.Moving(now)));
    Rectangle GripArea => WorkAt(new Point(grip.X, grip.Y - 1));
    int Room => Math.Max(0, GripArea.Bottom - grip.Y - (edge?.Lit == true ? 2 : 1) * Zoom);

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    void Pin(bool on)
    {
        if (!Hanging || (on && !group.Edges.CanPin)) return;
        var other = group.Windows.FirstOrDefault(v => v != this && v.edge?.Pinned == true && edge.Matches(v.edge));
        group.Edges.Pin(edge, on, other?.edge);
    }

    internal void ResetWindowPose()
    {
        Pin(false);
        edge = null;
        pet.OnLedge = false;
        hostHidden = falling = splat = lookingUp = skipSingle = false;
        longStarted = double.NegativeInfinity;
        confirmHidden = pressedUntil = 0;
        scarf.ResetGrip();
        windowSound.Stop();
        ReleaseWindowFrame();
    }

    bool CanHang => !OnDesktop && State.windowSnapEnabled && group.Edges.Available &&
        !pet.Following && !pet.Switching && !Ghost && !PassingGame;

    DesktopEdges.Binding FindGrip(Point feet, Point cursor, double now, out Point position)
    {
        position = default;
        var hit = group.Edges.Find(feet, cursor, Zoom, now);
        return hit != null && group.Edges.Track(hit, Zoom, now, false, out position) == AnchorState.Visible ? hit : null;
    }

    internal bool TryHang(Point release, double now)
    {
        if (!CanHang) return false;
        var hit = FindGrip(pet.Feet, release, now, out var position);
        if (hit == null) return false;
        ResetWindowPose();
        pet.Rest(now);
        edge = hit;
        grip = position;
        pet.MoveToGrip(position);
        nextExposure = now + .2;
        Pin(State.windowPinEnabled);
        DrawHanging(now, release);
        Save();
        return true;
    }

    void Sound(string cue)
    {
        if (!config.sceneSoundsEnabled || (Ghost && config.muteGhostSounds)) return;
        windowSound.PlayCue(cue, config.sceneVolumePercent);
    }

    void StartLong(double now)
    {
        longStarted = now;
        pressedUntil = 0;
        Sound("snd_your_long");
    }

    void TickTimer(double now)
    {
        if (scarf.Pulling && OperatingSystem.IsWindows() && (GetAsyncKeyState(27) & 0x8000) != 0) CancelGesture();
        if (scarf.Expired(now))
        {
            arrivalUntil = now + 65d / 30;
            if (Hanging && !hostHidden && !scarf.Pulling)
            {
                if (!LongAt(now)) StartLong(now);
            }
            else Sound("snd_your_long");
        }
        UpdateTimerStatus(now);
        if (!config.sceneSoundsEnabled || config.sceneVolumePercent == 0 || (Ghost && config.muteGhostSounds)) windowSound.Stop();
    }

    internal bool AdvanceWindow(double now, Point? pointer)
    {
        TickTimer(now);
        if (!WindowBound) return false;
        if (pet.Following || pet.Airborne || pet.Dragging || OnDesktop || !State.windowSnapEnabled)
        {
            ResetWindowPose();
            return false;
        }

        if (edge != null)
        {
            if (hostHidden && now < nextExposure) return true;
            bool check = hostHidden || confirmHidden != 0 || (now >= nextExposure && !pet.MenuOpen);
            if (check) nextExposure = now + .15;
            var state = group.Edges.Track(edge, Zoom, now, check, out Point target);
            if (state == AnchorState.Unavailable && !hostHidden)
            {
                if (confirmHidden == 0) confirmHidden = now + .09;
                if (now < confirmHidden) return true;
            }
            confirmHidden = 0;
            if (state == AnchorState.Closed || (OnEdge && state != AnchorState.Visible))
            {
                // Capture a length/timer tint before ResetGrip clears the stretch.
                int color = Hanging ? scarf.ModeColor : splat ? fallColor : ScarfMotion.OriginalPink;
                CancelGesture();
                ResetWindowPose();
                pet.Rest(now);
                falling = true;
                fallColor = color;
                fallAt = now;
                fallStartY = pet.Feet.Y;
            }
            else if (state != AnchorState.Visible)
            {
                if (!hostHidden)
                {
                    CancelGesture();
                    hostHidden = true;
                    scarf.ResetGrip();
                    longStarted = double.NegativeInfinity;
                    windowSound.Stop();
                    ReleaseWindowFrame();
                    image.Show(null, default);
                    SetThrough(true);
                }
                return true;
            }
            else
            {
                hostHidden = false;
                if (Hanging)
                {
                    grip = target;
                    if (clicks.TakeSingle(now, DoubleClickMs) && !skipSingle && !LongAt(now) && !Ghost &&
                        Random.Shared.Next(10) == 0) StartLong(now);
                    DrawHanging(now, pointer);
                    return true;
                }
                pet.OnLedge = true;
                pet.MoveToGrip(target);
            }
        }
        if (falling)
        {
            double ticks = Math.Max(0, Math.Floor((now - fallAt) * config.gameFramesPerSecond + 1e-8) - 2);
            double ramp = Math.Min(30, ticks);
            double distance = ramp * (ramp + 1) / 4 + (ticks - ramp) * 15;
            var feet = pet.Feet;
            var work = pet.Work;
            int y = (int)Math.Min(work.Bottom, fallStartY + Math.Round(distance * Zoom, MidpointRounding.AwayFromZero));
            if (y > feet.Y) edge = group.Edges.Land(feet, y, Zoom, now, out y);
            pet.MoveToGrip(new Point(feet.X, y));
            if (edge != null || y >= work.Bottom)
            {
                falling = false;
                splat = true;
                pet.OnLedge = edge != null;
                nextExposure = now + .15;
                splatUntil = now + config.animations["windowSplat"].CycleSeconds(config.gameFramesPerSecond);
                Sound("snd_splat");
            }
        }
        if (splat && now >= splatUntil)
        {
            splat = false;
            ReleaseWindowFrame();
            pet.Rest(now);
            if (!OnEdge && State.hasHome) pet.FlyHome(now);
            Save();
            return false;
        }
        if (!falling && !splat) return false;
        int paint = RainbowScarf.Paint(State, now);
        DrawFall(falling ? "windowFalling" : "windowSplat", paint < 0 ? fallColor : paint);
        return true;
    }
}
