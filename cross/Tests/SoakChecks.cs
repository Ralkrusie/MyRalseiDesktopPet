using System;
using System.Drawing;
using System.Diagnostics;
using Avalonia.Threading;

namespace RalseiPet;

internal static class SoakChecks
{
    public static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = true;
        config.sceneSoundsEnabled = config.obsEnabled = false;
        config.defaultScale = 2;
        SimulateDay(root, config);
        ReuseSlots(root, config);
        Console.WriteLine("Soak passed · 24 simulated hours, 8 pets, 3 formations and repeated window removal");
    }

    static PetSession[] CreateFleet(PetConfig config, Rectangle area, int count, bool wind)
    {
        var fleet = new PetSession[count];
        for (int i = 0; i < fleet.Length; i++)
        {
            var state = new PetState
            {
                scale = 1 + i % 3, form = i % 2 == 0 ? "white" : "black",
                automaticIdle = false, windEnabled = wind, isFollowingMouse = true,
                hasHome = true, homeX = 300 + 150 * i, homeY = 800
            };
            fleet[i] = new PetSession(config, state, area, _ => area, new Random(300 + i), fleet[0]?.Weather);
        }

        return fleet;
    }

    // Isolate movement, including slot calculations, from the OS window manager.
    // Hash the visible trajectory so a faster but different simulation stands out.
    internal static void MeasureMotion(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = true;
        config.obsEnabled = config.sceneSoundsEnabled = false;
        using var sprites = new SpriteBank(root, config);
        var area = new Rectangle(0, 0, 1920, 1080);
        Console.WriteLine("style,microseconds_per_tick,allocated_bytes_per_tick,trajectory");
        foreach (var style in Enum.GetValues<FollowStyle>())
        {
            var fleet = CreateFleet(config, area, FollowFormation.MaxCompanions, false);
            var layout = new FleetLayout();
            layout.SetMembers(fleet);
            foreach (var pet in fleet) pet.StartFollow(style, 0, gathering: true);
            ulong hash = 5381;
            void Step(int frame)
            {
                double t = frame / 60d;
                var cursor = new Point(960 + (int)(650 * Math.Sin(Math.PI * t)), 540 + (int)(65 * Math.Sin(2 * Math.PI * t)));
                layout.Prepare(sprites, cursor, area, style, config.interaction, t);
                for (int i = 0; i < fleet.Length; i++)
                {
                    var pet = fleet[i];
                    var pose = pet.Tick(t, cursor, layout.Target(i));
                    hash = unchecked(hash * 33 + (ulong)(pet.Feet.X * 131071 + pet.Feet.Y * 31 + pose.Image));
                    foreach (char c in pose.Clip) hash = unchecked(hash * 33 + c);
                }
            }
            const int warmup = 600, frames = 3600;
            for (int i = 0; i < warmup; i++) Step(i);
            var clock = new Stopwatch();
            long start = GC.GetAllocatedBytesForCurrentThread();
            clock.Start();
            for (int i = warmup; i < frames + warmup; i++) Step(i);
            clock.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Console.WriteLine(FormattableString.Invariant(
                $"{style},{clock.Elapsed.TotalMicroseconds / frames:F2},{allocated / (double)frames:F2},{hash:X16}"));
        }
    }

    static void SimulateDay(string root, PetConfig config)
    {
        using var sprites = new SpriteBank(root, config);
        var area = new Rectangle(0, 0, 1920, 1080);
        var layout = new FleetLayout();
        var fleet = CreateFleet(config, area, 8, true);
        layout.SetMembers(fleet);
        var styles = Enum.GetValues<FollowStyle>();
        for (int hour = 0; hour < 24; hour++)
        {
            double start = hour * 3600;
            var style = styles[hour % styles.Length];
            foreach (var pet in fleet) pet.StartFollow(style, start, gathering: true);

            void Advance(double seconds, Point cursor)
            {
                double now = start + seconds;
                layout.Prepare(sprites, cursor, area, style, config.interaction, now);
                for (int i = 0; i < fleet.Length; i++)
                {
                    var pet = fleet[i];
                    var pose = pet.Tick(now, cursor, layout.Target(i));
                    if (!pet.Following || pet.Tracker.Finished || pet.Feet != Walking.Fit(pet.Feet, area, pet.State.scale) ||
                        !double.IsFinite(pet.Tracker.PathArrival) || !config.animations.ContainsKey(pose.Clip))
                        throw new InvalidOperationException($"Invalid {style} state for pet {i} at {now}s");
                    if (pet.Weather != fleet[0].Weather)
                        throw new InvalidOperationException("Lost the shared wind clock");
                    sprites.Get(pose.Clip, pose.Image, pose.Mix, pet.State.form);
                }
            }

            // Sparse samples stress catch-up logic. Leave a five-minute gap
            // before a short burst at 60 Hz to catch frozen or expired trackers.
            for (int second = 5; second <= 3295; second += 5)
                Advance(second, new Point(960 + (int)(650 * Math.Sin(second * .07)),
                    500 + (int)(230 * Math.Cos(second * .11))));
            var before = fleet[0].Feet;
            var target = new Point(before.X > 960 ? 200 : 1720, 520);
            for (int frame = 0; frame <= 240; frame++) Advance(3595 + frame / 60d, target);
            if (fleet[0].Feet == before)
                throw new InvalidOperationException($"{style} did not wake at hour {hour + 1}");
        }
        foreach (var pet in fleet)
        {
            pet.FlyHome(86400);
            pet.Tick(86520, null);
            pet.RecordPosition();
            var state = pet.State;
            var expected = new Point(state.homeX, state.homeY);
            if (pet.Airborne || pet.Following || pet.Feet != expected ||
                Walking.Feet(new Point(state.x, state.y), state.scale) != expected)
                throw new InvalidOperationException("Failed to land or record the final position");
        }
    }

    static void ReuseSlots(string root, PetConfig config)
    {
        bool locked = false;
        var main = new PetView(root, config, null, new DesktopPointer(() => new Point(500, 370), () => locked));
        var group = main.Party;
        var styles = Enum.GetValues<FollowStyle>();
        try
        {
            main.Show();
            // More invitations than the roster capacity expose missed slot cleanup.
            for (int i = 0; i < FollowFormation.MaxCompanions + 8; i++)
            {
                group.Start(main, styles[i % styles.Length], true);
                var child = group.Invite(main, true);
                group.Tick();
                if (child == null || group.Windows.Count != 2 || group.Fleet.Count != 2 ||
                    main.State.fleetSlots.Count != 2 || main.State.fleetSlots[1] != 1 ||
                    child.State.hasHome || !child.Session.Following)
                    throw new InvalidOperationException($"Slot reuse failed in round {i}");
                child.State.hasHome = true;
                if (i % 2 == 0)
                {
                    locked = true;
                    group.Tick();
                    if (child.Session.Following || !child.PassingGame)
                        throw new InvalidOperationException("Missing game input protection");
                }
                else
                {
                    child.Session.SwitchForm(0);
                    group.Tick();
                }
                child.Close();
                Dispatcher.UIThread.RunJobs();
                locked = false;
                group.Tick();
                if (child.IsVisible || group.Windows.Count != 1 || group.Fleet.Count != 1 || group.Fleet[0] != main ||
                    main.State.fleetSlots.Count != 1 || main.PassingGame || !main.Session.Following)
                    throw new InvalidOperationException($"Stale companion or lock in round {i}");
            }
        }
        finally { main.Close(); }
    }
}
