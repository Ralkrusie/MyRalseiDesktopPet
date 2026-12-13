using System;
using System.Collections.Generic;
using System.Drawing;

namespace RalseiPet;

internal static class ScatterChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    public static void Run()
    {
        var config = PetConfig.Load(AppContext.BaseDirectory);
        var area = new Rectangle(0, 0, 1600, 900);
        var upper = new Rectangle(0, -900, 1600, 900);
        Rectangle Work(Point p) => p.Y < 0 ? upper : area;
        var start = new Point(800, 450);
        PetSession Pet(int scale, Point? home = null)
        {
            var state = new PetState { form = "white", scale = scale, windEnabled = false,
                hasHome = home.HasValue, homeX = home?.X ?? 0, homeY = home?.Y ?? 0 };
            var pet = new PetSession(config, state, area, Work, new Random(1));
            pet.Place(start, 0);
            return pet;
        }

        var pets = new[] { Pet(2), Pet(2), Pet(2), Pet(2) };
        var targets = ScatterLayout.Plan(pets, [], Work, new Random(123));
        var expected = new Random(123);
        double angle = expected.NextDouble() * Math.Tau;
        for (int i = 0; i < pets.Length; i++)
        {
            int distance = 2 * expected.Next(60, 101);
            double heading = angle + i * Math.PI / 2 + (expected.NextDouble() - .5) * .35;
            var first = new Point(start.X + (int)Math.Round(distance * Math.Cos(heading)),
                start.Y + (int)Math.Round(distance * Math.Sin(heading)));
            Check(targets[i] == first, "Unobstructed scatter should follow the fleet's assigned sectors");
        }

        // A later fixed home must displace an earlier unpinned target. A pet
        // outside the fleet reserves the same body rectangle as a pinned one.
        var solo = Pet(2);
        var firstChoice = ScatterLayout.Plan([solo], [], Work, new Random(15))[0];
        var reserved = ScatterLayout.Body(firstChoice, 2);
        var occupied = new List<Rectangle> { reserved };
        var avoided = ScatterLayout.Plan([solo], occupied, Work, new Random(15))[0];
        Check(!ScatterLayout.Body(avoided, 2).IntersectsWith(reserved) && occupied.Count == 2,
            "Unpinned scatter landed on another pet");
        var mixed = ScatterLayout.Plan([solo, Pet(2, firstChoice), Pet(1, new Point(-100, 0))], [], Work, new Random(15));
        Check(mixed[0] == avoided && mixed[1] == firstChoice && mixed[2] == new Point(AssetBank.Center, 0),
            "Home reservation, monitor seam or roster order changed");

        var edge = Pet(3);
        edge.Place(Walking.Bounds(area, 3).Location, 0);
        for (int seed = 0; seed < 32; seed++)
        {
            var target = ScatterLayout.Plan([edge], [], Work, new Random(seed))[0];
            Check(Walking.Fit(target, area, 3) == target && target != edge.Feet,
                "Scatter at the screen corner should turn towards free space");
        }
        Console.WriteLine("Scatter passed · angular spacing, scaled distance, fixed homes, obstacles and edges");
    }
}
