using System;
using System.Drawing;

namespace RalseiPet
{
    internal static class RecoveryLayout
    {
        internal static Point[] Positions(Rectangle work, int[] scales)
        {
            var points = new Point[scales.Length];
            // Try natural spacing first, then reduce the spacing, not the sprites.
            // Each row starts at the center and alternates right and left.
            for (int spacing = 100; spacing >= 0; spacing -= 5)
            {
                int bottom = work.Bottom, rowHeight = 0, rowStart = 0, i = 0;
                int center = work.Left + work.Width / 2, left = center, right = center;
                int leftWidth = 0, rightWidth = 0;
                while (i < scales.Length)
                {
                    int scale = scales[i], height = AssetBank.Ground * scale;
                    if (spacing > 0 && bottom - height < work.Top) break;
                    int x = center;
                    int before = AssetBank.Center * scale, after = (AssetBank.BodyWidth - AssetBank.Center) * scale;
                    if (i != rowStart)
                    {
                        int nextLeft = left - Math.Max(1, (leftWidth + after + 6) * spacing / 100);
                        int nextRight = right + Math.Max(1, (rightWidth + before + 6) * spacing / 100);
                        bool fitsLeft = nextLeft - before >= work.Left;
                        bool fitsRight = nextRight + after <= work.Right;
                        if (!fitsLeft && !fitsRight)
                        {
                            bottom -= Math.Max(1, (rowHeight + 6) * spacing / 100);
                            rowStart = i;
                            rowHeight = 0;
                            continue;
                        }
                        x = fitsRight && (!fitsLeft || (i - rowStart) % 2 == 1) ? nextRight : nextLeft;
                    }
                    if (x <= center) { left = x; leftWidth = before; }
                    if (x >= center) { right = x; rightWidth = after; }
                    rowHeight = Math.Max(rowHeight, height);
                    points[i++] = Walking.Fit(new Point(x, bottom), work, scale);
                }
                if (i == scales.Length) break;
            }
            return points;
        }
    }
}
