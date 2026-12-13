using System;
using System.Drawing;

namespace RalseiPet
{
    internal sealed class RingHeading
    {
        bool initialized;
        int facingOriginX;
        Point focusCenter;
        internal int TravelFacing { get; private set; }
        internal Point Pointer { get; private set; }

        internal Point FocusCenter(Size focus, Rectangle bounds)
        {
            // The pointer can cross the ellipse between its foci without moving any slot.
            focusCenter.X = Math.Max(Pointer.X - focus.Width, Math.Min(Pointer.X + focus.Width, focusCenter.X));
            focusCenter.Y = Math.Max(Pointer.Y - focus.Height, Math.Min(Pointer.Y + focus.Height, focusCenter.Y));
            focusCenter = Walking.Clamp(focusCenter, bounds);
            return focusCenter;
        }

        internal void Track(Point cursor)
        {
            if (!initialized)
            {
                focusCenter = cursor; Pointer = cursor; facingOriginX = cursor.X; TravelFacing = 1;
                initialized = true;
                return;
            }
            double horizontal = (double)cursor.X - facingOriginX;
            if (Math.Abs(horizontal) >= 8) TravelFacing = Math.Sign(horizontal);
            if (horizontal * TravelFacing > 0) facingOriginX = cursor.X;
            Pointer = cursor;
        }
    }

    internal sealed class HoverRing
    {
        const int SeatsPerLayer = 8;
        readonly Rectangle[] ink = new Rectangle[FollowFormation.MaxCompanions];
        readonly int[] zoom = new int[FollowFormation.MaxCompanions];
        readonly double[] diameter = new double[FollowFormation.MaxCompanions];
        readonly double[] arcWeight = new double[FollowFormation.MaxCompanions];
        readonly double[] unitX = new double[FollowFormation.MaxCompanions], unitY = new double[FollowFormation.MaxCompanions];
        readonly double[] centerX = new double[FollowFormation.MaxCompanions], centerY = new double[FollowFormation.MaxCompanions];
        readonly double[] bobY = new double[FollowFormation.MaxCompanions];
        readonly Point[] feet = new Point[FollowFormation.MaxCompanions];
        bool changed = true;
        int arrangedCount, distanceSetting;
        Size workSize;
        double amplitudeSetting, averageZoom;
        Rectangle anchorBounds;
        Size focus;
        double innerRadius;
        internal int Revision { get; private set; }

        internal void SetMember(int index, Rectangle sourceInk, int scale)
        {
            if (ink[index] == sourceInk && zoom[index] == scale) return;
            ink[index] = sourceInk; zoom[index] = scale;
            diameter[index] = Math.Sqrt(sourceInk.Width * sourceInk.Width + sourceInk.Height * sourceInk.Height) * scale + 2;
            changed = true;
        }

        // Intersect a ray with one axis of a previous pet's padded silhouette.
        static bool IntersectAxis(double unit, double center, double clearance, ref double enter, ref double exit)
        {
            if (Math.Abs(unit) < 1e-8) return Math.Abs(center) < clearance;
            double middle = center / unit, half = clearance / Math.Abs(unit);
            enter = Math.Max(enter, middle - half);
            exit = Math.Min(exit, middle + half);
            return enter < exit;
        }

        int CompactInnerSeats(int count)
        {
            int innerSeats = 2;
            // Two equal partners fill the inner ring. A much larger partner leaves
            // unused arc length where smaller companions can fit beside it.
            double freeArc = Math.Abs(diameter[0] - diameter[1]);
            while (innerSeats < Math.Min(8, count) && freeArc >= diameter[innerSeats] / 2)
            {
                freeArc -= diameter[innerSeats];
                innerSeats++;
            }
            return innerSeats;
        }

        void LayoutRings(int count, double aspect, bool compact)
        {
            int innerSeats = compact ? CompactInnerSeats(count) : SeatsPerLayer;
            double radius = 0;
            for (int layer = 1, first = 0; first < count; layer++)
            {
                int capacity = layer == 1 ? innerSeats : compact ? 2 + (layer - 1) * 10 : SeatsPerLayer * layer;
                int seats = Math.Min(capacity, count - first), end = first + seats;
                bool staggered = seats > 2 && layer % 2 == 0;
                double circumferenceWeight = 0, layerZoom = 0;
                for (int seat = 0; seat < seats; seat++)
                {
                    // Mirrored slots share angular space even when their sprites differ in size.
                    int mirror = staggered || seats <= 2 ? seats - 1 - seat : (seats - seat) % seats;
                    int i = first + seat;
                    arcWeight[i] = (diameter[i] + diameter[first + mirror]) / 2;
                    circumferenceWeight += arcWeight[i];
                    layerZoom += zoom[i];
                }
                layerZoom /= seats;
                double angle = seats <= 2 ? Math.PI : -Math.PI / 2;
                if (staggered) angle += Math.PI * arcWeight[first] / circumferenceWeight;
                double spacing = compact && layer == 1 ? .22 : .55;
                radius += Math.Max(4, distanceSetting * spacing / aspect) * layerZoom;
                for (int i = first; i < end; i++)
                {
                    double cos = Math.Cos(angle);
                    unitX[i] = aspect * cos;
                    unitY[i] = Math.Sin(angle);
                    // Mirrored seats bob in opposition around their level resting positions.
                    bobY[i] = amplitudeSetting * averageZoom * cos;
                    int next = i + 1 == end ? first : i + 1;
                    angle += Math.PI * (arcWeight[i] + arcWeight[next]) / circumferenceWeight;
                    double width = ink[i].Width * zoom[i], height = ink[i].Height * zoom[i];
                    if (layer == 1)
                        radius = Math.Max(radius, ClearanceRadius(unitX[i], unitY[i],
                            width / 2 + 2, height / 2 + 2 + Math.Abs(bobY[i])));
                    for (int j = 0; j < i; j++)
                    {
                        double w = (width + ink[j].Width * zoom[j]) / 2 + 2;
                        double h = (height + ink[j].Height * zoom[j]) / 2 + 2 + Math.Abs(bobY[i] - bobY[j]);
                        if (j >= first)
                            radius = Math.Max(radius, ClearanceRadius(unitX[i] - unitX[j], unitY[i] - unitY[j], w, h));
                        else
                        {
                            double enter = 0, exit = Double.PositiveInfinity;
                            if (IntersectAxis(unitX[i], centerX[j], w, ref enter, ref exit) &&
                                IntersectAxis(unitY[i], centerY[j], h, ref enter, ref exit))
                                radius = Math.Max(radius, exit);
                        }
                    }
                }
                if (layer == 1) innerRadius = radius;
                for (int i = first; i < end; i++) { centerX[i] = unitX[i] * radius; centerY[i] = unitY[i] * radius; }
                first = end;
            }
        }

        static double ClearanceRadius(double dx, double dy, double w, double h)
        {
            return Math.Min(w / Math.Max(1e-8, Math.Abs(dx)), h / Math.Max(1e-8, Math.Abs(dy)));
        }

        void Arrange(int count, InteractionConfig config, Size work)
        {
            if (!changed && count == arrangedCount && distanceSetting == config.followPathHorizontalDistance &&
                amplitudeSetting == config.followPathBobAmplitude && work == workSize) return;
            changed = false;
            Revision++;
            arrangedCount = count;
            distanceSetting = config.followPathHorizontalDistance;
            amplitudeSetting = config.followPathBobAmplitude;
            workSize = work;

            Rectangle localWork = new Rectangle(Point.Empty, work);
            double sumZoom = 0, left = 0, right = 0, top = 0, bottom = 0;
            for (int i = 0; i < count; i++)
            {
                sumZoom += zoom[i];
                double cx = (ink[i].Left + ink[i].Width / 2.0) * zoom[i];
                double cy = (ink[i].Top + ink[i].Height / 2.0) * zoom[i];
                left = Math.Max(left, cx); right = Math.Max(right, AssetBank.BodyWidth * zoom[i] - cx);
                top = Math.Max(top, cy); bottom = Math.Max(bottom, AssetBank.Ground * zoom[i] - cy);
            }
            averageZoom = sumZoom / count;
            double roomX = Math.Max(0, work.Width - left - right - 2), roomY = Math.Max(0, work.Height - top - bottom - 2);
            // Preserve the compact layout's fitted foci, including on crowded screens.
            // The second pass supplies the wider seat positions used by every pet.
            double sx, sy;
            double aspect = FitRings(count, roomX, roomY, true, out sx, out sy);
            double rx = innerRadius * aspect * sx, ry = innerRadius * sy;
            int c = (int)Math.Round(Math.Sqrt(Math.Abs((rx - ry) * (rx + ry))));
            focus = rx >= ry ? new Size(c, 0) : new Size(0, c);
            FitRings(count, roomX, roomY, false, out sx, out sy);
            int lowX = Int32.MinValue, lowY = Int32.MinValue, highX = Int32.MaxValue, highY = Int32.MaxValue;
            for (int i = 0; i < count; i++)
            {
                feet[i] = FootOffset(i, centerX[i] * sx, centerY[i] * sy);
                bobY[i] *= sy;
                Rectangle limits = Walking.Bounds(localWork, zoom[i]);
                int my = (int)Math.Ceiling(Math.Abs(bobY[i]));
                lowX = Math.Max(lowX, limits.Left - feet[i].X); highX = Math.Min(highX, limits.Right - feet[i].X);
                lowY = Math.Max(lowY, limits.Top - feet[i].Y + my); highY = Math.Min(highY, limits.Bottom - feet[i].Y - my);
            }
            anchorBounds = Rectangle.FromLTRB(lowX, lowY, highX, highY);
        }

        double FitRings(int count, double roomX, double roomY, bool compact, out double sx, out double sy)
        {
            double aspect = 1.35;
            LayoutRings(count, aspect, compact);
            double fitX = FitAxis(centerX, null, count, roomX), fitY = FitAxis(centerY, bobY, count, roomY);
            // Use spare width (or height) before compressing a crowded fleet.
            if (Math.Min(fitX, fitY) < 1 && roomX > 0 && roomY > 0)
            {
                double adapted = Math.Max(.35, Math.Min(4, aspect * fitX / fitY));
                LayoutRings(count, adapted, compact);
                double newX = FitAxis(centerX, null, count, roomX), newY = FitAxis(centerY, bobY, count, roomY);
                if (Math.Min(newX, newY) >= Math.Min(fitX, fitY)) { aspect = adapted; fitX = newX; fitY = newY; }
                else LayoutRings(count, aspect, compact);
            }
            sx = Math.Min(1, fitX);
            sy = Math.Min(1, fitY);
            return aspect;
        }

        static double FitAxis(double[] centers, double[] offsets, int count, double space)
        {
            double low = Double.PositiveInfinity, high = Double.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                double margin = offsets == null ? 0 : Math.Abs(offsets[i]);
                low = Math.Min(low, centers[i] - margin);
                high = Math.Max(high, centers[i] + margin);
            }
            return space / Math.Max(1, high - low);
        }

        internal double BobOffset(int index, double phase) { return bobY[index] * Math.Sin(phase); }

        Point FootOffset(int i, double x, double y)
        {
            return new Point((int)Math.Round(x + (AssetBank.Center - ink[i].Left - ink[i].Width / 2.0) * zoom[i]),
                (int)Math.Round(y + (AssetBank.Ground - ink[i].Top - ink[i].Height / 2.0) * zoom[i]));
        }

        internal Point Slot(RingHeading motion, Rectangle work, int index, int count, InteractionConfig config)
        {
            Arrange(count, config, work.Size);
            Rectangle bounds = anchorBounds;
            bounds.Offset(work.Location);
            Point spot = motion.FocusCenter(focus, bounds);
            spot.Offset(feet[index]);
            return spot;
        }
    }

    internal static class FollowFormation
    {
        internal const int MaxCompanions = 64;

        // Fleet members in loose formation occupy a compact, staggered cluster. They can park anywhere
        // in their own region and keep that spot until the pointer leaves their wake radius.
        internal static int LooseColumns(Rectangle work, int count, int scale)
        {
            int preferred = (int)Math.Ceiling(Math.Sqrt(count));
            int columns = preferred;
            double bestFit = -1;
            for (int n = 1; n <= count; n++)
            {
                int rows = (count + n - 1) / n;
                double fit = Math.Min(1, Math.Min(work.Width / (double)(n * (AssetBank.BodyWidth + 20) * scale),
                    work.Height / (double)(rows * (AssetBank.Height + 20) * scale)));
                if (fit > bestFit || (fit == bestFit && Math.Abs(n - preferred) < Math.Abs(columns - preferred)))
                {
                    columns = n;
                    bestFit = fit;
                }
            }
            return columns;
        }

        internal static int LooseSlot(Point cursor, Rectangle work, int count, int index, int scale,
            ref Point target, ref Rectangle destination, int columns = 0)
        {
            if (columns == 0) columns = LooseColumns(work, count, scale);
            int row = index / columns, column = index % columns;
            int rowCount = (count + columns - 1) / columns;
            int membersOnRow = Math.Min(columns, count - row * columns);
            int staggerX = rowCount > 1 && membersOnRow > 1 ? (row % 2 == 0 ? -6 : 6) * scale : 0;
            int staggerY = columns > 1 ? (column % 2 == 0 ? -4 : 4) * scale : 0;
            int aimX = target.X + staggerX, aimY = target.Y + staggerY;
            Rectangle common = Walking.Bounds(work, scale);
            int left = destination.Left, right = destination.Right, top = destination.Top, bottom = destination.Bottom;
            ArrangeFollowAxis(membersOnRow, column, cursor.X + staggerX, common.Left, common.Right, (AssetBank.BodyWidth + 12) * scale,
                scale, ref aimX, ref left, ref right);
            ArrangeFollowAxis(rowCount, row, cursor.Y + 20 * scale + staggerY, common.Top, common.Bottom, (AssetBank.Height + 12) * scale,
                scale, ref aimY, ref top, ref bottom);
            target = new Point(aimX, aimY);
            destination = Rectangle.FromLTRB(left, top, right, bottom);
            return columns;
        }

        static void ArrangeFollowAxis(int slots, int index, int anchor, int start, int end, int body, int scale,
            ref int target, ref int lower, ref int upper)
        {
            if (slots == 1) return;
            int room = end - start;
            int slack = Math.Min(4 * scale, Math.Max(0, room - (slots - 1) * body) / (2 * slots));
            int stride = Math.Min(body + 2 * slack, (room - 2 * slack) / (slots - 1));
            int span = stride * (slots - 1);
            int first = Math.Max(start + slack, Math.Min(end - slack - span, anchor - span / 2));
            int center = first + index * stride;
            lower = center - slack;
            upper = center + slack;
            target = center + Math.Max(-slack, Math.Min(slack, target - anchor));
        }


        internal static int SpringSpacing(int scale, int gap)
        {
            return Math.Max(AssetBank.BodyWidth + 8, gap) * scale;
        }

        // Continue the line on the next row when the head runs out of horizontal room.
        // Each link pulls toward an offset from its actual predecessor, so turns travel down the chain.
        internal static Point SpringLinkOffset(Point head, Rectangle work, int scale, int index, int count, int direction, int gap)
        {
            Rectangle bounds = Walking.Bounds(work, scale);
            head = Walking.Clamp(head, bounds);
            int stepX = SpringSpacing(scale, gap);
            int stepY = Math.Max(AssetBank.Height + 5, gap) * scale;
            int first, columns, vertical;
            while (true)
            {
                int left = (head.X - bounds.Left) / stepX, right = (bounds.Right - head.X) / stepX;
                int up = (head.Y - bounds.Top) / stepY, down = (bounds.Bottom - head.Y) / stepY;
                first = direction < 0 ? left : right;
                columns = left + right + 1;
                vertical = up > down ? -1 : 1;
                int laterSlots = Math.Max(up, down) * columns;
                if (1 + first + laterSlots >= count || (stepX == 1 && stepY == 1)) break;
                // Fold onto another row before mirroring the whole chain at a screen edge.
                int other = direction < 0 ? right : left;
                if (1 + other + laterSlots >= count)
                {
                    direction = -direction;
                    first = other;
                    break;
                }
                stepX = Math.Max(1, stepX * 4 / 5);
                stepY = Math.Max(1, stepY * 4 / 5);
            }
            if (index <= first) return new Point(direction * stepX, 0);
            int nextRow = index - first - 1;
            if (nextRow % columns == 0) return new Point(0, vertical * stepY);
            return new Point((nextRow / columns % 2 == 0 ? -direction : direction) * stepX, 0);
        }
    }
}
