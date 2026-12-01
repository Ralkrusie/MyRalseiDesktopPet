using System;
using System.Drawing;

namespace RalseiPet
{
    public sealed class MovementConfig
    {
        public double pixelsPerSecond { get; set; }
        public double hoverSpeedMultiplier { get; set; }
        public int pixelsPerCycle { get; set; }
        public int nearbyRadius { get; set; }
        public double nearbyPauseMin { get; set; }
        public double nearbyPauseMax { get; set; }
        public double edgePause { get; set; }
        public MovementConfig()
        {
            pixelsPerSecond = 24; hoverSpeedMultiplier = 1.8; pixelsPerCycle = 16; nearbyRadius = 44;
            nearbyPauseMin = 8; nearbyPauseMax = 18; edgePause = 3;
        }
        public void Validate()
        {
            PetConfig.Require(pixelsPerSecond >= 1 && pixelsPerSecond <= 120 && hoverSpeedMultiplier >= 1 && hoverSpeedMultiplier <= 5 &&
                pixelsPerCycle >= 4 && pixelsPerCycle <= 128 && nearbyRadius >= 4 && nearbyRadius <= 512,
                "步速、步幅或活动半径超出范围。");
            PetConfig.Require(nearbyPauseMin >= 1 && nearbyPauseMax >= nearbyPauseMin &&
                nearbyPauseMax <= 3600 && edgePause >= 1 && edgePause <= 3600, "散步停留时间无效。");
        }
    }

    // Positions here are screen coordinates of the feet. Horizontal routes stay on
    // the work area captured at departure, even when adjacent monitors touch.
    internal static class Walking
    {
        public const string Still = "still", Nearby = "nearby", Edge = "edge";
        public static bool IsMode(string mode) { return mode == Still || mode == Nearby || mode == Edge; }
        public static Point Feet(Point window, int scale)
        { return new Point(window.X + AssetBank.Center * scale, window.Y + AssetBank.Ground * scale); }
        public static Point Window(Point feet, int scale)
        { return new Point(feet.X - AssetBank.Center * scale, feet.Y - AssetBank.Ground * scale); }
        // Right and Bottom are inclusive foot coordinates, not window corners.
        public static Rectangle Bounds(Rectangle work, int scale)
        {
            int left = work.Left + AssetBank.Center * scale;
            int top = work.Top + AssetBank.Ground * scale;
            // The widest current body is 33 pixels. Extra transparent canvas may extend outside.
            return Rectangle.FromLTRB(left, top, Math.Max(left, work.Right - (AssetBank.BodyWidth - AssetBank.Center) * scale),
                Math.Max(top, work.Bottom));
        }
        public static Rectangle Range(string mode, Point center, Rectangle work, int scale, MovementConfig options)
        {
            Rectangle bounds = Bounds(work, scale);
            if (mode != Nearby) return bounds;
            Point c = Clamp(center, bounds);
            int r = options.nearbyRadius * scale;
            return Rectangle.FromLTRB(Math.Max(bounds.Left, c.X - r), Math.Max(bounds.Top, c.Y - r),
                Math.Min(bounds.Right, c.X + r), Math.Min(bounds.Bottom, c.Y + r));
        }
        public static Point Clamp(Point p, Rectangle bounds)
        {
            return new Point(Math.Max(bounds.Left, Math.Min(bounds.Right, p.X)),
                Math.Max(bounds.Top, Math.Min(bounds.Bottom, p.Y)));
        }
        public static Point Fit(Point p, Rectangle work, int scale) { return Clamp(p, Bounds(work, scale)); }
        public static Point Dock(Point p, Rectangle bounds)
        {
            p = Clamp(p, bounds);
            int nearest = Math.Min(Math.Min(p.X - bounds.Left, bounds.Right - p.X), Math.Min(p.Y - bounds.Top, bounds.Bottom - p.Y));
            if (bounds.Bottom - p.Y == nearest) return new Point(p.X, bounds.Bottom);
            if (bounds.Right - p.X == nearest) return new Point(bounds.Right, p.Y);
            if (p.Y - bounds.Top == nearest) return new Point(p.X, bounds.Top);
            return new Point(bounds.Left, p.Y);
        }
        public static Point NextCorner(Point p, Rectangle bounds, bool clockwise = false)
        {
            Point dock = Dock(p, bounds);
            if (p != dock) return dock;
            if (clockwise)
            {
                if (p.Y == bounds.Bottom && p.X > bounds.Left) return new Point(bounds.Left, p.Y);
                if (p.X == bounds.Left && p.Y > bounds.Top) return new Point(p.X, bounds.Top);
                if (p.Y == bounds.Top && p.X < bounds.Right) return new Point(bounds.Right, p.Y);
                return new Point(p.X, bounds.Bottom);
            }
            if (p.Y == bounds.Bottom && p.X < bounds.Right) return new Point(bounds.Right, p.Y);
            if (p.X == bounds.Right && p.Y > bounds.Top) return new Point(p.X, bounds.Top);
            if (p.Y == bounds.Top && p.X > bounds.Left) return new Point(bounds.Left, p.Y);
            return new Point(p.X, bounds.Bottom);
        }
        static readonly Point[] directions = { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) };
        public static Point NearbyTarget(Point p, Rectangle bounds, int scale, MovementConfig options, Random random)
        {
            int first = random.Next(directions.Length);
            int distance = random.Next(Math.Max(1, options.nearbyRadius / 3), options.nearbyRadius + 1) * scale;
            for (int i = 0; i < directions.Length; i++)
            {
                Point d = directions[(first + i) % directions.Length];
                Point target = Clamp(new Point(p.X + d.X * distance, p.Y + d.Y * distance), bounds);
                if (target != p) return target;
            }
            return p;
        }
    }

    internal sealed class WalkLeg
    {
        readonly Point start;
        public readonly Point target;
        public readonly string clip;
        readonly double speed, length, maxStepSeconds;
        double lastUpdate, distance;
        readonly int cycle;
        public WalkLeg(Point start, Point target, string clip, double now, int scale, MovementConfig options, bool hover, bool edge)
        {
            this.start = start; this.target = target; this.clip = clip; lastUpdate = now;
            // Edge roaming resumes with at most one 30 Hz step after a delayed window update.
            maxStepSeconds = edge ? 1.0 / 30 : double.PositiveInfinity;
            double dx = target.X - start.X, dy = target.Y - start.Y;
            length = Math.Sqrt(dx * dx + dy * dy);
            speed = options.pixelsPerSecond * scale * (hover ? options.hoverSpeedMultiplier : 1);
            cycle = options.pixelsPerCycle * scale;
        }
        public Point Advance(double now, int frameCount, out int sequenceIndex)
        {
            double elapsed = Math.Min(Math.Max(0, now - lastUpdate), maxStepSeconds);
            lastUpdate = now;
            distance = Math.Min(length, distance + elapsed * speed);
            sequenceIndex = (int)(distance * frameCount / cycle) % frameCount;
            if (distance >= length) return target;
            double fraction = distance / length;
            return new Point(start.X + (int)((target.X - start.X) * fraction), start.Y + (int)((target.Y - start.Y) * fraction));
        }
    }
}
