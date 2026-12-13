using System;
using System.Collections.Generic;
using System.Drawing;

namespace RalseiPet;

internal static class ScatterLayout
{
    public static Rectangle Body(Point feet, int scale) =>
        new(Walking.Window(feet, scale), new Size(AssetBank.BodyWidth * scale, AssetBank.Height * scale));

    // Reserve every fixed home before assigning the remaining pets evenly spaced headings.
    // Keep the output in roster order even when pinned and unpinned pets are interleaved.
    public static Point[] Plan(IReadOnlyList<PetSession> members, List<Rectangle> occupied,
        Func<Point, Rectangle> workAt, Random random)
    {
        var targets = new Point[members.Count];
        int count = 0;
        for (int i = 0; i < members.Count; i++)
        {
            var state = members[i].State;
            if (!state.hasHome) { count++; continue; }
            var home = new Point(state.homeX, state.homeY);
            var work = workAt(new Point(home.X, home.Y - 1));
            targets[i] = Walking.Fit(home, work, state.scale);
            occupied.Add(Body(targets[i], state.scale));
        }
        if (count == 0) return targets;

        double angle = random.NextDouble() * Math.Tau;
        int sector = 0;
        for (int i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.State.hasHome) continue;
            int scale = member.State.scale;
            double heading = angle + Math.Tau * sector++ / count;
            targets[i] = Landing(member.Feet, member.Work, scale, heading, occupied, random);
            occupied.Add(Body(targets[i], scale));
        }
        return targets;
    }

    // Match PetMovement.StartScatterFlight. Probe the assigned heading, then
    // alternate sides in 22.5 degree steps if a screen edge or another pet interferes.
    static Point Landing(Point start, Rectangle work, int scale, double heading, List<Rectangle> occupied, Random random)
    {
        var bounds = Walking.Bounds(work, scale);
        double distance = random.Next(60, 101) * scale;
        double angle = heading + (random.NextDouble() - .5) * .35;
        Point best = start;
        int leastOverlap = int.MaxValue;
        double longest = 0;
        for (int i = 0; i < 16; i++)
        {
            int turn = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
            double direction = angle + turn * Math.PI / 8;
            var candidate = Walking.Clamp(new Point(start.X + (int)Math.Round(distance * Math.Cos(direction)),
                start.Y + (int)Math.Round(distance * Math.Sin(direction))), bounds);
            double dx = candidate.X - start.X, dy = candidate.Y - start.Y;
            double travel = dx * dx + dy * dy;
            int overlap = 0;
            var body = Body(candidate, scale);
            foreach (var other in occupied)
            {
                var intersection = Rectangle.Intersect(body, other);
                overlap += intersection.Width * intersection.Height;
            }
            if (overlap < leastOverlap || (overlap == leastOverlap && travel > longest))
            {
                best = candidate;
                longest = travel;
                leastOverlap = overlap;
            }
            if (overlap == 0 && travel >= distance * distance * .9) break;
        }
        return best;
    }
}
