using System;
using System.Drawing;

namespace RalseiPet;

internal static class MotionChecks
{
    static readonly Rectangle upper = new(0, -900, 1600, 900);
    static readonly Rectangle lower = new(0, 0, 1600, 900);

    static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }

    static PetSession Create(PetConfig config, Point start)
    {
        var state = new PetState { scale = 1, form = "white", automaticIdle = false, windEnabled = false };
        var pet = new PetSession(config, state, lower, p => p.Y < 0 ? upper : lower, new Random(37));
        pet.Place(start, 0);
        pet.RecordPosition();
        return pet;
    }

    public static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = false;
        config.interaction.dispersalSpeedMultiplier = 2.5;
        Landings(config);
        SyncActivity(config);
        ResizeDuringPlayback(config);
        Path(config);
        config.multiplayerEnabled = true;
        Path(config);
        Gather(config, FollowStyle.Direct);
        Gather(config, FollowStyle.Spring);
        Console.WriteLine("Motion passed · recall, scatter, sync activity, path entry and fleet gathering");
    }

    static void Landings(PetConfig config)
    {
        var start = new Point(170, 500);
        foreach (bool recall in new[] { true, false })
        {
            // The last visible row of a pet at y=0 belongs to the upper monitor.
            var home = new Point(1340, recall ? 0 : -250);
            var pet = Create(config, start);
            pet.State.hasHome = true;
            pet.State.homeX = home.X;
            pet.State.homeY = home.Y;
            pet.StartFollow(FollowStyle.Direct, 0);
            pet.State.movementMode = Walking.Edge;
            if (recall) pet.FlyHome(0);
            else pet.Resume(0, false, home);
            Check(!pet.Following && pet.Airborne && pet.Feet == start, "Begin flight from the current feet");
            var expected = new MouseFollow(start, 1, 1, config, 0, true, FollowStyle.Direct);
            expected.FlyTo(.1, home, recall ? 1 : 2 * config.interaction.dispersalSpeedMultiplier);
            pet.Tick(.1, null);
            Check(pet.Feet == expected.Position, "Manual recall and scatter have distinct speeds");
            var pose = pet.Tick(60, null);
            pet.RecordPosition();
            Check(pet.Feet == home && pet.Work == upper && !pet.Airborne && pose.Clip == "whiteHaltRight" &&
                pet.State.centerX == home.X && pet.State.centerY == home.Y &&
                pet.State.movementMode == (recall ? Walking.Still : Walking.Edge), "Land at the pin before any walk");
        }
    }

    static void SyncActivity(PetConfig config)
    {
        var origin = new Point(200, 0);
        var pet = Create(config, origin);
        pet.SyncActivity = pet.State.isFollowingMouse = true;
        pet.StartFollow(FollowStyle.Path, 0);
        pet.Tick(1, new Point(1300, 500));
        pet.SelectActivity(Walking.Nearby, 1);
        pet.RecordPosition();
        Check(pet.Following && pet.Work == lower && pet.State.centerX == origin.X && pet.State.centerY == origin.Y,
            "Selecting the lock activity while following preserves the original center");
        var range = Walking.Range(Walking.Nearby, origin, upper, 1, config.movement);
        var entry = Walking.Clamp(pet.Feet, range);
        var expected = new MouseFollow(pet.Feet, -1, 1, config, 1, true, FollowStyle.Direct);
        expected.FlyTo(1.1, entry, config.interaction.dispersalSpeedMultiplier);
        pet.Resume(1, true);
        pet.Tick(1.1, null);
        Check(pet.Airborne && pet.Feet == expected.Position, "Sync return uses the activity speed");
        pet.Play("wave", 1.2);
        Check(!pet.Airborne && pet.Tick(1.2, null).Action == "wave", "Interrupt return with a manual action");
        pet.Tick(60, null);
        pet.Tick(61 + config.movement.nearbyPauseMax, null);
        Check(pet.Airborne, "Resume the interrupted flight before walking");
        pet.Tick(150, null);
        Check(pet.Work == upper && pet.Feet == entry, "Re-enter the original monitor at the nearest point");
        var interior = new Point(430, -210);
        pet.Place(interior, 151);
        pet.SelectActivity(Walking.Edge, 151);
        Check(pet.Airborne, "A sync edge selection flies to the nearest border");
        pet.Tick(210, null);
        Check(pet.Feet == Walking.Dock(interior, Walking.Bounds(upper, 1)), "Dock on the original screen");
    }

    static void ResizeDuringPlayback(PetConfig config)
    {
        var start = new Point(510, 490);
        var pet = Create(config, start);
        pet.SetMode(Walking.Nearby, 0);
        pet.Tick(.1, null);
        pet.Tick(.8, null);
        pet.Play("wave", 1);
        pet.Resize(3, 1.1);
        var scene = pet.Tick(1.2, null);
        pet.RecordPosition();
        Check(scene.Action == "wave" && scene.StartedAt == 1 &&
            new Point(pet.State.centerX, pet.State.centerY) == start, "Scale reset action or walk center");
        pet.StartFollow(FollowStyle.Spring, 2);
        pet.SwitchForm(3);
        pet.Resize(4, 3.1);
        var hat = pet.Tick(3.12, new Point(1000, 300));
        Check(pet.Following && pet.Switching && hat.StartedAt == 3 && hat.Clip == "watchHat" &&
            pet.Tracker.Position == pet.Feet, "Display change interrupted an active costume change");
    }

    static void Path(PetConfig config)
    {
        var start = new Point(180, 460);
        var pet = Create(config, start);
        bool grouped = config.multiplayerEnabled;
        var bounds = Walking.Bounds(lower, 1);
        var cursor = new Point(1320, 420);
        var target = grouped ? new Point(1200, 450) :
            new Point(cursor.X, cursor.Y + 20 + config.interaction.followPathVerticalOffset);
        var slot = new FleetTarget(grouped, target, bounds, 1);
        var expected = new MouseFollow(start, 1, 1, config, 0, true, FollowStyle.Path);
        pet.StartFollow(FollowStyle.Path, 0, gathering: true);
        expected.GatherToPath(.1, target, bounds, grouped, cursor, grouped ? 2 : 1);
        var pose = pet.Tick(.1, cursor, slot);
        Check(pet.Feet == expected.Position && pose.Clip == "whiteFloatRight", "Fly to path before tracking");
        pet.Tick(60, cursor, slot);
        pet.Tick(61, cursor, slot);
        Check(pet.Tracker.PathArrival == 1, "Switch to path tracking on arrival");
    }

    static void Gather(PetConfig config, FollowStyle style)
    {
        var start = new Point(180, 460);
        var pet = Create(config, start);
        var slot = new FleetTarget(true, new Point(1280, 460), Walking.Bounds(lower, 1));
        var expected = new MouseFollow(start, 1, 1, config, 0, true, style);
        pet.StartFollow(style, 0, gathering: true);
        double now = 0;
        while (!expected.HaltReady && now < 30)
        {
            now += .04;
            expected.Advance(now, slot.Target, slot.Bounds, true, speed: 2);
            pet.Tick(now, slot.Target, slot);
            Check(pet.Feet == expected.Position, style + " fleet gathers at double speed");
        }
        Check(pet.Tracker.HaltReady, style + " fleet settles");
        slot = slot with { Target = start };
        expected.Advance(now + .04, slot.Target, slot.Bounds, true);
        pet.Tick(now + .04, slot.Target, slot);
        Check(pet.Feet == expected.Position, style + " follows at normal speed after first halt");
    }
}
