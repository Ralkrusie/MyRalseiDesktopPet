using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace RalseiPet;

internal static class GestureChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.obsEnabled = config.sceneSoundsEnabled = false;
        var work = new Rectangle(0, 0, 1600, 900);
        var state = new PetState { scale = 3, form = "black", windEnabled = false, automaticIdle = false,
            movementMode = Walking.Nearby };
        var pet = new PetSession(config, state, work, _ => work, new Random(42));
        pet.BeginPress(0);
        pet.Drag(new Point(650, 440), .1);
        pet.Drag(new Point(651, 440), .2);
        Check(pet.Tick(.2, null).Clip == "blackHeldLeft", "Small drag jitter reversed the held pose");
        pet.EndPress(true, .3);
        pet.RecordPosition();
        Check(pet.Tick(.3, null).Clip == "blackBlush" && !pet.Dragging, "Black pet did not blush on landing");
        Check(state.movementMode == Walking.Nearby && state.centerX == 651 && state.centerY == 440,
            "Dropping must recenter nearby walks");

        pet.SetMode(Walking.Edge, 1);
        pet.BeginPress(1);
        pet.Drag(new Point(-60, 600), 1.1);
        pet.EndPress(true, 1.2);
        Check(state.movementMode == Walking.Still && pet.Feet == Walking.Fit(new Point(-60, 600), work, 3),
            "Drop from edge walk should clamp once and stay put");

        pet.SwitchForm(2);
        pet.Rest(2.1);
        pet.Click(2.2);
        pet.Click(2.3);
        Check(pet.Tick(2.3, null).Action == "wave", "Second single click bypassed cooldown");
        pet.Click(2.4);
        Check(pet.Tick(2.4, null).Clip == "whiteHeld", "Missing puzzled response to repeated singles");
        pet.SwitchForm(2.5);
        pet.BeginPress(2.51);
        pet.Drag(new Point(460, 540), 2.55);
        var pose = pet.Tick(2.56, null);
        Check(!pet.Dragging && pet.Switching && pose.Clip == "watchHat" && pose.StartedAt == 2.5,
            "Moving interrupted or restarted the hat animation");
        pet.EndPress(true, 2.57);
        Check(pet.Tick(2.58, null).Clip == "watchHat" && pet.Feet == new Point(460, 540),
            "Drop during costume change triggered a landing animation");
        pet.SwitchForm(2.6);
        pet.Rest(2.7);
        pet.Click(2.8);
        Check(pet.CurrentAction == "wave", "Changing form did not reset click cooldown");

        pet.StartFollow(FollowStyle.Spring, 3);
        pet.SwitchForm(3.1);
        pet.BeginPress(3.2);
        pet.Drag(new Point(560, 410), 3.3);
        Check(pet.Tick(30, null).Clip == "blackIdle" && !pet.Switching && pet.PositionOnly && pet.Following,
            "Holding past the last costume frame lost gesture protection or following");
        pet.EndPress(true, 30.1);
        Check(!pet.PositionOnly && pet.Tracker?.Position == pet.Feet && pet.Feet == new Point(560, 410),
            "Follow should restart at the release point");

        CheckFollowDrag(root, config, false);
        CheckFollowDrag(root, config, true);
        Console.WriteLine("Gestures passed · landing, walking, cooldown, costume changes and follow membership");
    }

    static Avalonia.Point Ink(PetView view)
    {
        using var frame = view.CaptureRenderedFrame();
        using var buffer = frame.Lock();
        // Start well inside the opaque body. A move from the first pixel on
        // the top row would immediately leave the headless window.
        int cx = buffer.Size.Width * 2 / 3, cy = buffer.Size.Height / 2;
        Avalonia.Point? result = null;
        int best = int.MaxValue;
        for (int y = 40; y < buffer.Size.Height; y++)
            for (int x = 80; x < buffer.Size.Width; x++)
            {
                int distance = Math.Abs(x - cx) + Math.Abs(y - cy);
                if (distance >= best || Marshal.ReadByte(buffer.Address, y * buffer.RowBytes + 4 * x + 3) == 0) continue;
                best = distance;
                result = new Avalonia.Point(x + .5, y + .5);
            }
        return result ?? throw new InvalidOperationException("Missing sprite for drag test");
    }

    static void CheckFollowDrag(string root, PetConfig config, bool multiplayer)
    {
        config.multiplayerEnabled = multiplayer;
        const int zoom = 8;
        var origin = Walking.Window(new Point(520, 370 + 20 * zoom), zoom);
        var profile = new PetState { form = "white", scale = zoom, windEnabled = false, automaticIdle = false,
            positioned = true, x = origin.X, y = origin.Y, fleetFollowStyle = FollowStyle.Direct,
            soloFollowEnabled = true, fleetSlots = [0], hasHome = true, homeX = 333, homeY = 224 };
        var view = new PetView(root, config, null, new DesktopPointer(() => new Point(520, 370)), profile: profile);
        try
        {
            view.Show();
            Dispatcher.UIThread.RunJobs();
            Check(view.Party.Enabled && view.Session.Following, "Follow drag did not start in follow mode");
            if (multiplayer) Check(view.Party.Fleet.Contains(view), "Missing fleet member before drag");
            var p = Ink(view);
            view.MouseMove(p);
            Dispatcher.UIThread.RunJobs();
            view.MouseDown(p, MouseButton.Left);
            view.MouseUp(p, MouseButton.Left);
            Check(view.PendingClick, "Missing pending left click before a right press");
            view.MouseDown(p, MouseButton.Right);
            Check(!view.PendingClick, "Holding the right button did not cancel a pending single click");
            view.MouseUp(p, MouseButton.Right);
            view.ContextMenu.Close();
            Dispatcher.UIThread.RunJobs();
            p = Ink(view);
            var before = view.Session.Feet;
            view.MouseDown(p, MouseButton.Left);
            var moved = new Avalonia.Point(p.X - 80, p.Y - 40);
            if (multiplayer)
            {
                view.MouseMove(moved, RawInputModifiers.LeftMouseButton);
                Dispatcher.UIThread.RunJobs();
                Check(view.Session.Dragging, "Pointer move did not enter the held pose");
                Check(view.Party.Fleet.Contains(view), "Dragging removed a fleet member");
                view.MouseUp(p, MouseButton.Left);
            }
            else view.MouseUp(moved, MouseButton.Left); // no intermediate pointer move
            Check(view.Session.Feet.X < before.X - 40 && !view.Session.Dragging, "Drag did not move the pet");
            Check(view.Party.Enabled && view.Session.Following && profile.soloFollowEnabled &&
                profile.fleetSlots.Count == 1 && profile.fleetSlots[0] == 0 &&
                profile.hasHome && profile.homeX == 333 && profile.homeY == 224,
                "Drag changed follow preferences, fleet order or home");
        }
        finally { view.Close(); }
    }
}
