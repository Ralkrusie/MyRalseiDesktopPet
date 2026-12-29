using System;

namespace RalseiPet
{
    internal static class ScarfMotion
    {
        internal const int OriginalPink = 0xFF3EB7;
        const double BouncePeriod = .235 / .8;
        static readonly double Damping = -Math.Log(.30) / Math.PI;
        internal static readonly double SettleTime = BouncePeriod * (3.5 + Math.Atan(Damping) / Math.PI);

        internal static double SpringPullPixels(int start, int dy, int room, int pointerTravel)
        {
            // Normally the last 30% takes 45% of the travel. Shorten just
            // that soft end if the cursor would run out of screen first.
            int remaining = room - start;
            double extra = Math.Min(remaining * .15, pointerTravel - remaining);
            int target = start + dy;
            if (extra <= 0 || target <= room - 2 * extra)
                return Math.Max(0, Math.Min(room, target));
            double t = Math.Max(0, (room + extra - target) / (3 * extra));
            return room - 2 * extra * Math.Pow(t, 1.5);
        }

        internal static double Rebound(double rows, double elapsed)
        {
            if (elapsed >= SettleTime || rows <= 0) return 0;
            double a = Math.Max(0, elapsed) * Math.PI / BouncePeriod;
            double wave = Math.Exp(-Damping * a) * (Math.Cos(a) + Damping * Math.Sin(a));
            const double soft = .025;
            return rows * (Math.Sqrt(wave * wave + soft * soft) - soft) / (Math.Sqrt(1 + soft * soft) - soft);
        }

        static int BlendScarf(int a, int b, double t)
        {
            int result = 0;
            for (int shift = 0; shift <= 16; shift += 8)
                result |= (int)Math.Round(((a >> shift) & 255) * (1 - t) + ((b >> shift) & 255) * t) << shift;
            return result;
        }

        internal static int SpringTint(string color, double fraction)
        {
            return color == PetState.LengthGradient ? ScarfGradient(fraction) : Convert.ToInt32(color.Substring(1), 16);
        }

        internal static int ScarfGradient(double fraction)
        {
            // Keep the same length on the same side of a half-channel rounding boundary.
            fraction = Math.Round(fraction, 12);
            if (fraction <= .125) return BlendScarf(OriginalPink, 0xFF647D, fraction / .125);
            if (fraction <= .25) return BlendScarf(0xFF647D, 0xFF9959, (fraction - .125) / .125);
            if (fraction <= .5) return BlendScarf(0xFF9959, 0xFFE278, (fraction - .25) / .25);
            return BlendScarf(0xFFE278, 0x50E3C0, (fraction - .5) / .5);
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
    }
}
