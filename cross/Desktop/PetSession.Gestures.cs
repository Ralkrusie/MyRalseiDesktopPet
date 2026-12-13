using System;
using System.Drawing;

namespace RalseiPet;

internal sealed partial class PetSession
{
    internal bool Switching { get; private set; }
    bool positionOnly;
    internal bool PositionOnly => positionOnly;
    int facingReferenceX;

    internal void ResetAttention() => attention.Reset();

    internal void BeginPress(double now)
    {
        // A press that starts during a costume change stays position-only
        // even if the last frame finishes before the button comes up.
        positionOnly = Switching;
        attention.Reset();
        if (walk != null || flight != null) Interrupt(now);
        ScheduleWalk(now);
    }

    public void Drag(Point feet, double now)
    {
        if (!positionOnly)
        {
            if (!Dragging)
            {
                Interrupt(now);
                facingReferenceX = Feet.X;
                Dragging = true;
            }
            if (Math.Abs(feet.X - facingReferenceX) >= Math.Max(2, State.scale))
            {
                facing = Math.Sign(feet.X - facingReferenceX);
                facingReferenceX = feet.X;
            }
        }
        // Keep the grab point under the pointer across monitor boundaries.
        // Clamp once on release, when we know the destination screen.
        Feet = feet;
    }

    internal void EndPress(bool dragged, double now)
    {
        bool movedDuringSwitch = positionOnly;
        positionOnly = Dragging = false;
        if (!dragged)
        {
            follow?.HoldAtRest(now);
            return;
        }

        if (State.movementMode == Walking.Edge) State.movementMode = Walking.Still;
        center = Feet = Fit(Feet);
        ScheduleWalk(now);
        if (Following)
        {
            // Rebase motion without changing the follow preference, home or roster.
            parked = gatheringFleet = gatheringPath = false;
            follow = new MouseFollow(Feet, facing, State.scale, config, now, true, State.fleetFollowStyle);
        }
        if (!movedDuringSwitch && State.form == "black") React("land", now);
    }

    public void SwitchForm(double now)
    {
        bool remove = State.form == "black";
        Interrupt(now);
        nextClick = nextStroke = 0;
        quickSingles = 0;
        State.form = remove ? "white" : "black";
        playback = new ActionPlayback(config, remove ? ["pullHat", "reveal"] : ["watchHat", "hatLands"],
            random, now, singleCycle: true);
        Switching = true;
    }
}
