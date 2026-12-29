using System;

namespace RalseiPet
{
    internal static class RainbowScarf
    {
        // Keep a single cache key for each solid RGB or animated pattern phase.
        internal const int Omega = 1 << 24;
        static readonly int[] spectrum = new int[256], wave = new int[256];
        static readonly System.Collections.Generic.Dictionary<string, int> solids =
            new System.Collections.Generic.Dictionary<string, int>();

        static RainbowScarf()
        {
            foreach (string key in PetState.ScarfColors)
                if (key[0] == '#') solids.Add(key, Convert.ToInt32(key.Substring(1), 16));
            int[] stops = { 0xff58ae, 0xff875d, 0xffe86d, 0x80f69d, 0x40edff, 0x739fff, 0xb68bff, 0xfa6af6 };
            for (int i = 0; i < 256; i++)
            {
                wave[i] = (int)Math.Round(15 * Math.Sin(i * Math.PI / 128));
                spectrum[i] = Blend(stops[i / 32], stops[(i / 32 + 1) % 8], i % 32);
            }
        }

        static int Blend(int a, int b, int amount)
        {
            int result = 0;
            for (int shift = 0; shift < 24; shift += 8)
                result |= (((a >> shift & 255) * (32 - amount) + (b >> shift & 255) * amount) >> 5) << shift;
            return result;
        }

        // -1 delegates to the pose's original color or its length/timer gradient.
        internal static int Paint(PetState state, double now)
        {
            string key = state.scarfColor;
            if (key == PetState.RainbowColor) return Color(now);
            if (key == PetState.OmegaColor) return Omega | ((int)Math.Floor((now % 16) * 16) & 255);
            int rgb;
            return solids.TryGetValue(key, out rgb) ? rgb : -1;
        }

        // Use logical pixels so the weave and the counter-moving glint scale with the sprite.
        internal static int Pigment(int paint, int x, int y)
        {
            if (paint < Omega) return paint;
            int p = paint & 255, bend = wave[(7 * y + p) & 255];
            int hue = 9 * x + 5 * y - 2 * p + bend + wave[(5 * x - 2 * p) & 255];
            int rgb = spectrum[hue & 255];
            int glint = 20 - Math.Abs(((14 * x - 9 * y + 3 * p + bend) & 255) - 128);
            return glint > 0 ? Blend(rgb, 0xffffff, glint) : rgb;
        }

        // The 42-row folded scarf uses 168 steps. Even on a full-height pull,
        // vertical travel stays below 400. The diagonal adds at most 84 more
        // across the whole sprite, keeping the total below two 256-step turns.
        internal static int HangingPigment(int paint, int x, int screenY, int scale, int extra)
        {
            if (paint < Omega) return paint;
            int across = Math.Max(-6, Math.Min(6, x - AssetBank.Center));
            int position = 400 * screenY / (100 * scale + extra) + 7 * across;
            int phase = paint & 255;
            int rgb = spectrum[(144 + position - 2 * phase) & 255];
            // A soft glint travels against the slanted bands.
            int light = position + 3 * phase + wave[(5 * x + phase) & 255];
            int glint = 18 - Math.Abs((light & 255) - 128);
            return glint > 0 ? Blend(rgb, 0xffffff, (glint + 1) / 2) : rgb;
        }

        // Quantize the monotonic clock, not the animation frames. Both forms
        // share one 12-second hue cycle even while standing or changing hats.
        internal static int Color(double now)
        {
            int step = (int)Math.Floor((now % 12) * 12);
            int sector = step / 24;
            int change = (step % 24 * 192) / 24;
            int rising = 63 + change, falling = 255 - change;
            switch (sector)
            {
                case 0: return 0xff3f00 | falling;
                case 1: return 0xff003f | (rising << 8);
                case 2: return (falling << 16) | 0xff3f;
                case 3: return 0x3fff00 | rising;
                case 4: return 0x3f00ff | (falling << 8);
                default: return (rising << 16) | 0x3fff;
            }
        }

        // Coordinates are on the unscaled composited canvas, before event mirroring.
        // Preserve isolated scarf pixels in the hat-change and walking poses.
        internal static bool IsScarf(string clip, int frame, int x, int y, int rgb)
        {
            if (rgb == 0xff3eb7) return true;
            if (rgb != 0xf60e97) return false;
            // The two cheeks in the blush pose share the dark form's scarf ink.
            return !(clip == "blackBlush" && frame == 0 && y == 21 &&
                (x == 10 || x == 11 || x == 21 || x == 22));
        }
    }
}
