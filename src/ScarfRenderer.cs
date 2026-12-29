using System;
using System.Drawing;
#if NET
using Bitmap = RalseiPet.SpriteFrame;
using Surface = RalseiPet.SpriteFrame;
#else
using System.Drawing.Imaging;
#endif
using System.Globalization;
using System.Runtime.InteropServices;

namespace RalseiPet
{
    // Render from the assembled hanging pose so gaze, the pressed pose and
    // the five-part horizontal animation all keep their original registration.
    internal static class ScarfRenderer
    {
        const int Pink = 0xFF3EB7;
        const int Opaque = unchecked((int)0xff000000);
        const int RibbonHeight = 34;

        // Drawing and uploading are synchronous. Only the compact hit mask lives
        // as long as a surface. Reuse large scratch arrays across pulse frames.
        [ThreadStatic] static int[] artBuffer;
        [ThreadStatic] static int[] screenBuffer;
        static int[] Scratch(ref int[] buffer, int size)
        {
            if (buffer == null) buffer = new int[size];
            else if (buffer.Length < size) buffer = new int[Math.Max(size, buffer.Length + buffer.Length / 2)];
            else Array.Clear(buffer, 0, size);
            return buffer;
        }

#if NET
        static int[] Read(Bitmap image) { return image.Argb(); }
        internal static Bitmap Tint(Bitmap image, int rgb) { return image.TintScarf(rgb); }
#else
        static int[] Read(Bitmap image)
        {
            int w = image.Width, h = image.Height;
            var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var pixels = new int[w * h];
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), pixels, w * y, w);
                return pixels;
            }
            finally { image.UnlockBits(data); }
        }

        // A cropped knot preview uses the same coordinates as the folded scarf.
        internal static Bitmap Tint(Bitmap image, int rgb, int? knotLeft = null)
        {
            var copy = image.Clone(new Rectangle(0, 0, image.Width, image.Height), PixelFormat.Format32bppArgb);
            if (rgb == Pink) return copy;
            try
            {
                var data = copy.LockBits(new Rectangle(0, 0, copy.Width, copy.Height),
                    ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    int[] line = new int[data.Width];
                    for (int y = 0; y < data.Height; y++)
                    {
                        IntPtr address = IntPtr.Add(data.Scan0, y * data.Stride);
                        Marshal.Copy(address, line, 0, line.Length);
                        for (int x = 0; x < line.Length; x++)
                            if ((line[x] & 0xffffff) == Pink)
                            {
                                int ink = knotLeft.HasValue
                                    ? RainbowScarf.HangingPigment(rgb, x + knotLeft.Value, y, 1, 0)
                                    : RainbowScarf.Pigment(rgb, x, y);
                                line[x] = (line[x] & Opaque) | ink;
                            }
                        Marshal.Copy(line, 0, address, line.Length);
                    }
                }
                finally { copy.UnlockBits(data); }
                return copy;
            }
            catch { copy.Dispose(); throw; }
        }

#endif
        static int Premultiply(int argb)
        {
            int a = (argb >> 24) & 255;
            if (a == 255) return argb;
            return (a << 24) | (((argb >> 16 & 255) * a / 255) << 16) |
                (((argb >> 8 & 255) * a / 255) << 8) | (argb & 255) * a / 255;
        }

        // In the work grid X is measured in art pixels and Y in screen pixels.
        // A long countdown can therefore rise one screen pixel at a time.
        static void Compose(Bitmap pose, int scale, int extra, int left, int rgb, int pad, int[] art, int stride)
        {
            int[] source = Read(pose);
            int w = pose.Width;
            // The first ear begins at row 20. The wider base of the knot
            // overlaps those rows but stays fixed, including when stepped on.
            int join = source[24 * w + left + 12] == Opaque ? 25 : 24;
            for (int y = 0; y < pose.Height; y++)
                for (int x = 0; x < w; x++)
                {
                    int pixel = source[y * w + x];
                    if ((pixel & Opaque) == 0) continue;
                    bool knot = y < 20 || (y < join && x >= left + 12 && x <= left + 19);
                    int top = (pad + y) * scale + (knot ? 0 : extra);
                    if ((pixel & 0xffffff) == Pink)
                        pixel = (pixel & Opaque) | RainbowScarf.HangingPigment(rgb, x - left, top - pad * scale, scale, extra);
                    pixel = Premultiply(pixel);
                    int index = top * stride + pad + x;
                    for (int r = 0; r < scale; r++, index += stride) art[index] = pixel;
                }
            // Repeat only the straight #+++++# cross-section of hanging_back_loop.
            for (int y = 0; y < extra; y++)
            {
                int i = ((pad + join) * scale + y) * stride + pad + left + 13;
                art[i] = art[i + 6] = Opaque;
                int row = (join + y / scale) * scale;
                for (int x = 1; x <= 5; x++)
                    art[i + x] = Opaque | RainbowScarf.HangingPigment(rgb, 13 + x, row, scale, extra);
            }
        }

        // Flood only the exterior. A value of 1 marks visited transparency
        // temporarily; no nonzero premultiplied pixel can have alpha zero.
        static void Visit(int[] art, int[] queue, ref int end, int i)
        {
            if (art[i] != 0) return;
            art[i] = 1;
            queue[end++] = i;
        }

        static void Outline(int[] art, int w, int h, int scale, int rgb, int[] queue, bool[] mask)
        {
            int end = 0, size = w * h, dy = scale * w;
            Visit(art, queue, ref end, 0);
            for (int j = 0; j < end; j++)
            {
                int i = queue[j], x = i % w;
                if (x > 0) Visit(art, queue, ref end, i - 1);
                if (x + 1 < w) Visit(art, queue, ref end, i + 1);
                if (i >= w) Visit(art, queue, ref end, i - w);
                if (i + w < size) Visit(art, queue, ref end, i + w);
            }
            for (int j = 0; j < end; j++)
            {
                int i = queue[j];
                bool edge = (i > 0 && mask[i - 1]) || (i + 1 < size && mask[i + 1]) ||
                    (i >= dy && mask[i - dy]) || (i + dy < size && mask[i + dy]);
                art[i] = edge ? Opaque | rgb : 0;
            }
        }

        // Relative to the original unextended 64x48 logical canvas. Spaces
        // refer to the grip's screen X, not to the edges of a long pose.
        internal static Surface Render(Bitmap pose, int scale, int extraPixels, int left, int scarfRgb,
            int outlineRgb, string label, int stepHundredths, int maxSteps, int leftSpace, int rightSpace, out Point offset)
        {
            int pad = outlineRgb < 0 ? 0 : 1;
            int w = pose.Width + 2 * pad, h = (pose.Height + 2 * pad) * scale + extraPixels;
            Rectangle sprite = new Rectangle(-(left + pad) * scale, -pad * scale, w * scale, h);
            Rectangle bounds = sprite;
            int minX = AssetBank.Center * scale - leftSpace, maxX = AssetBank.Center * scale + rightSpace;
            bool woven = label != null && label.Length == 5 && label != "00:00" && scale >= 4 && extraPixels >= 8 * scale;
            bool flip = false;
            Rectangle ribbon = Rectangle.Empty;
            if (label != null && !woven)
            {
                int width = RibbonWidth(label);
                // At small sizes set the tag beside the knot, clear of the eyes.
                int right = (scale == 1 ? 39 : scale == 2 ? 26 : 19) * scale;
                int leftEdge = (scale == 1 ? 0 : scale == 2 ? 9 : 13) * scale;
                flip = right + width > maxX && leftEdge - minX > maxX - right;
                int x = flip ? leftEdge - width : right;
                int y = Math.Max(0, Math.Min(16 * scale - 16, 20 * scale - RibbonHeight));
                ribbon = new Rectangle(x, y, width, RibbonHeight);
                bounds = Rectangle.Union(bounds, ribbon);
            }
            int steps = stepHundredths > 0 ? maxSteps / 5 * 5 : 0;
            int tickSize = scale >= 3 ? 2 : 1;
            // Keep the five-step marks, but don't label the same second repeatedly.
            int labelEvery = 5;
            while (labelEvery < steps && labelEvery * stepHundredths < 100) labelEvery += 5;
            while (steps / labelEvery > 16 || labelEvery * 2 * scale <= 10 * tickSize) labelEvery *= 2;
            int tickWidth = steps > 0 ? (TagWidth(Clock(steps * stepHundredths)) + 4) * tickSize : 0;
            int tickBottom = (AssetBank.Ground + 2 * maxSteps + 1) * scale;
            bool rulerLeft = minX <= -scale * 3 - tickWidth || leftSpace >= rightSpace;
            int tickX = rulerLeft ? -scale * 3 - tickWidth : 42 * scale;
            if (steps > 0)
                bounds = Rectangle.Union(bounds, new Rectangle(tickX, 0, tickWidth, tickBottom));

            int[] art = Scratch(ref artBuffer, w * h);
            int[] screen = Scratch(ref screenBuffer, bounds.Width * bounds.Height);
            Compose(pose, scale, extraPixels, left, scarfRgb, pad, art, w);
            bool[] mask = new bool[w * h];
            int first = w, last = 0;
            for (int i = 0; i < mask.Length; i++)
                if (art[i] != 0)
                {
                    mask[i] = true;
                    first = Math.Min(first, i % w);
                    last = Math.Max(last, i % w + 1);
                }
            if (pad != 0)
            {
                Outline(art, w, h, scale, outlineRgb, screen, mask);
                Array.Clear(screen, 0, w * h);
            }
            offset = bounds.Location;
            int dx = sprite.Left - bounds.Left, dy = sprite.Top - bounds.Top;
            for (int y = 0; y < h; y++)
            {
                int dest = (y + dy) * bounds.Width + dx;
                for (int x = 0; x < w; x++, dest += scale)
                {
                    int p = art[y * w + x];
                    if (p == 0) continue;
                    for (int j = 0; j < scale; j++) screen[dest + j] = p;
                }
            }
            var canvas = new Canvas(screen, bounds);
            if (woven) canvas.Stitch(label, scale, extraPixels, scarfRgb);
            else if (label != null) canvas.Ribbon(label, ribbon, flip, RainbowScarf.HangingPigment(scarfRgb, 16, 10 * scale, scale, extraPixels));
            for (int step = 5; step <= steps; step += 5)
            {
                string text = step % labelEvery == 0 ? Clock(step * stepHundredths) : null;
                canvas.Tick(text, tickX, (AssetBank.Ground + 2 * step) * scale, tickWidth, tickSize, rulerLeft, tickBottom);
            }

            // Labels and outline never enlarge the body's hit target.
            return new Surface(bounds.Width, bounds.Height, screen, dx + first * scale, dx + last * scale,
                delegate(int x, int y)
                {
                    x -= dx; y -= dy;
                    return x >= 0 && x < w * scale && y >= 0 && y < h && mask[y * w + x / scale];
                });
        }

        internal static string Clock(int hundredths)
        {
            if (hundredths <= 0) return "00:00";
            // Only round the readout. The final fraction still shows 00:01.
            int seconds = 1 + (hundredths - 1) / 100;
            // A full-height pull at small scales can exceed a day.
            string hours = seconds < 3600 ? "" : (seconds / 3600).ToString(CultureInfo.InvariantCulture) + ":";
            return hours + TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss", CultureInfo.InvariantCulture);
        }

        static int TagWidth(string label)
        {
            int width = 4;
            foreach (char c in label) width += c == ':' ? 2 : 6;
            return width;
        }
        static int RibbonWidth(string label) { return 2 * TagWidth(label) + 32; }

        sealed class Canvas
        {
            // Each row is one bit per pixel, leftmost bit first.
            static readonly byte[,] Tiny = {
                {7,5,5,5,7}, {2,6,2,2,7}, {7,1,7,4,7}, {7,1,7,1,7}, {5,5,7,1,1},
                {7,4,7,1,7}, {7,4,7,5,7}, {7,1,2,2,2}, {7,5,7,5,7}, {7,5,7,1,7}
            };
            static readonly byte[,] Wide = {
                {14,17,17,17,17,17,14}, {4,12,4,4,4,4,14}, {14,17,1,2,4,8,31}, {30,1,1,14,1,1,30}, {2,6,10,18,31,2,2},
                {31,16,16,30,1,1,30}, {14,16,16,30,17,17,14}, {31,1,2,4,8,8,8}, {14,17,17,14,17,17,14}, {14,17,17,15,1,1,14}
            };
            readonly int[] pixels;
            readonly Rectangle bounds;
            internal Canvas(int[] pixels, Rectangle bounds) { this.pixels = pixels; this.bounds = bounds; }

            void Fill(int x, int y, int width, int height, int rgb)
            {
                int right = Math.Min(bounds.Right, x + width), bottom = Math.Min(bounds.Bottom, y + height);
                for (int row = Math.Max(bounds.Top, y); row < bottom; row++)
                {
                    int origin = (row - bounds.Top) * bounds.Width - bounds.Left;
                    for (int col = Math.Max(bounds.Left, x); col < right; col++) pixels[origin + col] = Opaque | rgb;
                }
            }

            void Digits(string label, int x, int y, int size, int rgb, bool tiny)
            {
                int w = tiny ? 3 : 5, h = tiny ? 5 : 7;
                byte[,] font = tiny ? Tiny : Wide;
                foreach (char c in label)
                {
                    if (c == ':')
                    {
                        Fill(x, y + 2 * size, size, size, rgb);
                        Fill(x, y + 5 * size, size, size, rgb);
                        x += 2 * size;
                        continue;
                    }
                    for (int row = 0; row < h; row++)
                        for (int col = 0; col < w; col++)
                            if ((font[c - '0', row] & (1 << (w - col - 1))) != 0)
                                Fill(x + col * size, y + row * size, size, size, rgb);
                    x += (w + 1) * size;
                }
            }

            // Omega uses a bright palette throughout, including where the digits are woven.
            static bool DarkCloth(int rgb)
            {
                return rgb < RainbowScarf.Omega &&
                    299 * (rgb >> 16) + 587 * (rgb >> 8 & 255) + 114 * (rgb & 255) < 127000;
            }

            internal void Stitch(string label, int scale, int extra, int rgb)
            {
                bool dark = DarkCloth(rgb);
                int ink = dark ? 0xffffff : 0x241a30, colon = dark ? 0xe2e2ef : 0x555555;
                int unit = (5 * scale - 2) / 7;
                int x = (33 * scale - 7 * unit) / 2;
                int y = 19 * scale + (extra - 15 * unit) / 2;
                Digits(label.Substring(0, 2), x, y, unit, ink, true);
                Digits(label.Substring(3, 2), x, y + unit * 10, unit, ink, true);
                Fill(x + unit, y + 7 * unit, 2 * unit, unit, colon);
                Fill(x + 4 * unit, y + 7 * unit, 2 * unit, unit, colon);
            }

            static int Mix(int a, int b, int percent)
            {
                int result = 0;
                for (int shift = 0; shift < 24; shift += 8)
                    result |= (((a >> shift & 255) * (100 - percent) + (b >> shift & 255) * percent + 50) / 100) << shift;
                return result;
            }

            internal void Ribbon(string label, Rectangle r, bool flip, int rgb)
            {
                int bright = Mix(rgb, 0xffffff, 40), shade = Mix(rgb, 0x340d42, 38);
                for (int row = 0; row <= 16; row++)
                {
                    int width = r.Width - 2 * (Math.Min(row, 16 - row) * 3 / 4);
                    int y = r.Y + 2 * row;
                    Fill(flip ? r.Right - width : r.Left, y, width, 2, 0x080912);
                    if (row == 0 || row == 16) continue;
                    Fill(flip ? r.Right - width + 4 : r.Left, y, width - 4, 2,
                        row == 15 ? shade : row == 1 ? bright : rgb);
                    Fill(flip ? r.Right - 6 : r.Left, y, 6, 2, shade);
                }
                // Only the cloth is mirrored, never the digits.
                Digits(label, r.X + (flip ? 28 : 14), r.Y + 10, 2, DarkCloth(rgb) ? 0xffffff : 0x1e162a, false);
            }

            internal void Tick(string label, int x, int y, int width, int unit, bool onLeft, int bottom)
            {
                Fill(onLeft ? x + width - 4 * unit : x, y, 4 * unit, unit, 0x272430);
                if (label == null) return;
                int tag = TagWidth(label) * unit;
                int start = onLeft ? x + width - tag - 4 * unit : x + 4 * unit;
                int top = Math.Min(y - 5 * unit, bottom - 10 * unit);
                Fill(start, top, tag, 10 * unit, 0x272430);
                Digits(label, start + 2 * unit, top + 2 * unit, unit, 0xf5f3f9, false);
            }
        }

        internal static Rectangle DetachedRibbon(string label, Point feet, int scale, Rectangle work)
        {
            int width = RibbonWidth(label);
            int x = feet.X - width / 2, y = feet.Y - AssetBank.Ground * scale - RibbonHeight;
            // Stay planted above the head through changes of pose. At the top
            // of a screen, move beside the ears instead of covering the face.
            if (y < work.Top)
            {
                int side = (AssetBank.Center + 2) * scale;
                x = work.Right - feet.X >= feet.X - work.Left ? feet.X + side : feet.X - side - width;
            }
            return new Rectangle(Math.Max(work.Left, Math.Min(work.Right - width, x)),
                Math.Max(work.Top, Math.Min(work.Bottom - RibbonHeight, y)), width, RibbonHeight);
        }

        internal static Surface TimerRibbon(string label)
        {
            var bounds = new Rectangle(0, 0, RibbonWidth(label), RibbonHeight);
            int[] pixels = Scratch(ref screenBuffer, bounds.Width * bounds.Height);
            new Canvas(pixels, bounds).Ribbon(label, bounds, false, Pink);
            return new Surface(bounds.Width, bounds.Height, pixels, 0, 0, delegate { return false; });
        }
    }
}
