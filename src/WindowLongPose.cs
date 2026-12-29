using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RalseiPet
{
    public sealed partial class AssetBank
    {
        readonly Bitmap[] longParts = new Bitmap[5];
        Bitmap longKnot;

        void LoadLongPose(string root, Clip hanging)
        {
            Sounds.Load("snd_your_long");
            string dir = Path.Combine(root, "assets", "sprites", "spr_plat_ralsei_hanging_long_1");
            for (int i = 0; i < longParts.Length; i++)
            {
                using (var part = new Bitmap(Path.Combine(dir, i.ToString("00") + ".png")))
                {
                    PetConfig.Require(part.Width == 36 && part.Height == 26, "悬挂彩蛋素材尺寸不符。");
                    longParts[i] = new Bitmap(part);
                }
            }
            longKnot = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            Clip knot = new Clip { props = Array.FindAll(hanging.props, p => !p.sprite.EndsWith("_torso")) };
            DrawProps(longKnot, root, "windowLong", knot, 0, true, 0, 0);
        }

        // Chapter 5 obj_plat_follower, hanging with nobody standing on it.
        // Positions are in original pixels (PLAT draws at 2x). Keep the full
        // transparent margins of both connectors when scaling around the grip.
        internal Bitmap LongPose(int left, int right)
        {
            Bitmap canvas = new Bitmap(Width + left + right, Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas)) g.DrawImageUnscaled(longKnot, left, 0);
            double rear = .85 * (1 + left / 16.0);
            double front = .85 * (1 + right / 16.0);
            // Painter's order matters: the chest covers part of the scarf.
            DrawLongPart(canvas, longParts[0], 3, 19, 1);
            // At the monitor's right edge all extra width can go to the left.
            // Cap the rear panel at its normal overlap behind the scarf so
            // that its far end cannot poke through the face on the short side.
            int rearLimit = left + Math.Min(33, 26 + right);
            DrawLongPart(canvas, longParts[1], 7 - .1 * longParts[1].Width * rear, 19, rear, rearLimit);
            DrawLongPart(canvas, longParts[2], 2 + left, 19, 1);
            DrawLongPart(canvas, longParts[3], 7 + left - right + .2 * longParts[3].Width * front, 19, front);
            DrawLongPart(canvas, longParts[4], 2 + left + right, 20, 1);
            return canvas;
        }

        static void DrawLongPart(Bitmap canvas, Bitmap part, double x, int y, double stretch, int clipRight = Int32.MaxValue)
        {
            // Sample at pixel centers. Stretching only the opaque bounding box
            // would shift the body relative to both the face and the scarf.
            int start = Math.Max(0, (int)Math.Ceiling(x - .5));
            int end = Math.Min(Math.Min(canvas.Width, clipRight), (int)Math.Ceiling(x + part.Width * stretch - .5));
            for (int col = start; col < end; col++)
            {
                int source = (int)((col + .5 - x) / stretch);
                for (int row = 0; row < part.Height; row++)
                {
                    Color pixel = part.GetPixel(source, row);
                    if (pixel.A != 0) CompositePixel(canvas, col, y + row, pixel);
                }
            }
        }
    }

    public sealed partial class PetWindow
    {
        double? windowLongAt;
        bool PlayingWindowLong { get { return windowLongAt.HasValue; } }
        string longSurfaceKey;

        void StartWindowLong()
        {
            windowLongAt = Now;
            windowPressedUntil = 0;
            PlayLongCue();
        }

        void EndWindowLong()
        {
            if (!windowLongAt.HasValue) return;
            windowLongAt = null;
            windowPressedUntil = 0;
            if (longSurfaceKey != null) ReleaseScarfFrame();
            StopSceneSound();
            PrepareEventLayout(null);
        }

        internal static int LongReach(int tick)
        {
            if (tick <= 20 || tick >= 65) return 0;
            // Pumpkin's English voice branch drives "long" from 0 to 2 in
            // 12 steps, using ease_out_back. Each unit adds 16 pixels per end.
            if (tick < 32)
            {
                double u = (tick - 32) / 12.0;
                const double overshoot = 1.70158;
                return (int)Math.Round(32 * (1 + u * u * (overshoot + (overshoot + 1) * u)));
            }
            // Desktop-only ending: hold for 24 ticks and return to the grip.
            return tick <= 56 ? 32 : (int)Math.Round(32 * (65 - tick) / 9.0);
        }

        bool PresentWindowLong(bool force, string label)
        {
            // Keep the start aligned with the recorded voice at any game FPS.
            int tick = (int)((Now - windowLongAt.Value) * 30);
            if (tick >= 65) { EndWindowLong(); return false; }
            if (!CanHearScene && playingSound) StopSceneSound();
            int reach = LongReach(tick);
            if (reach == 0)
            {
                PresentScarfFrame(Now < scarfArrivalUntil ? "windowHangUp" : "windowHangRight", 0, 0, label, force);
                return true;
            }
            int span = 2 * reach;
            Rectangle work = WorkArea;
            int leftSpace = Math.Max(0, (Feet.X - work.Left) / saved.scale - 13);
            int rightSpace = Math.Max(0, (work.Right - Feet.X) / saved.scale - 22);
            int left = Math.Min(leftSpace, Math.Max(span / 2, span - rightSpace));
            int right = Math.Min(rightSpace, span - left);
            PresentScarfFrame(null, left, right, label, force);
            return true;
        }
    }
}
