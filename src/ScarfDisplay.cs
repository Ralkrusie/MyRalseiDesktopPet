using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // Only keep the current dynamic frame. In particular, the colour,
        // time and spring displacement must not grow the shared scene cache.
        string scarfSurfaceKey, shownScarfLabel;
        int shownScarfRgb, shownExtension, shownOutline, shownTicks, shownSteps;
        Point shownMargins, scarfOffset;
        double pinLitAt = -1;
        bool animateOutline;

        [DllImport("user32.dll")]
        static extern bool SystemParametersInfo(uint action, uint param, out int enabled, uint flags);

        int OutlineColor()
        {
            if (!ScarfOutlined)
            {
                pinLitAt = -1;
                return -1;
            }
            if (pinLitAt < 0)
            {
                pinLitAt = Now;
                int enabled;
                animateOutline = !SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out enabled, 0) || enabled != 0;
            }
            if (!animateOutline) return 0xC0FFC0;
            double elapsed = Now - pinLitAt;
            // The pulse is deliberately slower than the gaze and drag updates.
            double phase = Math.Floor(Math.Max(0, elapsed - .2) * 15) * Math.PI / 18;
            int tint = elapsed < .2 ? 192 + (int)(elapsed * 315) : 224 + (int)Math.Round(31 * Math.Cos(phase));
            return (tint << 16) | 0xFF00 | tint;
        }

        void ResetScarfBinding()
        {
            if (PullingScarf)
            {
                PullingScarf = false;
                clicks.Clear();
                Capture = false;
            }
            scarfCandidate = false;
            springRows = 0;
            ScarfExtension = 0;
            pinLitAt = -1;
            ReleaseScarfFrame();
            PrepareEventLayout(null);
        }

        void ReleaseScarfFrame()
        {
            if (scarfSurfaceKey == null) return;
            Surface surface;
            if (surfaces.TryGetValue(scarfSurfaceKey, out surface))
            {
                surfaces.Remove(scarfSurfaceKey);
                ReleaseFrame(surface);
            }
            if (shownKey == scarfSurfaceKey) shownKey = null;
            scarfSurfaceKey = longSurfaceKey = null;
        }

        void PresentScarfFrame(string clip, int left, int right, string label, bool force)
        {
            int scale = saved.scale;
            int index = clip == null ? 0 : config.animations[clip].frames[0];
            string key = clip == null ? "windowLong:" + left + ":" + right : AssetBank.Key(clip, index);
            int outline = OutlineColor();
            int ticks = PullingScarf && TimerScarf ? scarfStepHundredths : 0;
            int steps = ticks > 0 ? ScarfRoom / ScarfStepPixels : 0;
            Point margins = Point.Empty;
            if (label != null)
            {
                Rectangle work = WorkArea;
                margins = new Point(Feet.X - work.Left, work.Right - Feet.X);
            }
            bool changed = key != scarfSurfaceKey || shownScarfRgb != scarfRgb || shownOutline != outline ||
                shownExtension != ScarfExtension || shownScarfLabel != label || shownTicks != ticks ||
                shownSteps != steps || shownMargins != margins;
            byte alpha = CurrentOpacity;
            if (!changed && !force && alpha == shownAlpha && !pendingLogicalOrigin.HasValue &&
                eventOffset == scarfOffset && shownKey == key) return;
            if (changed)
            {
                Point offset;
                Surface surface;
                using (Bitmap longPose = clip == null ? assets.LongPose(left, right) : null)
                    surface = ScarfRenderer.Render(longPose ?? assets.Get(clip, index), scale, ScarfExtension,
                        left, scarfRgb, outline, label, ticks, steps, margins.X, margins.Y, out offset);
                ReleaseScarfFrame();
                surfaces.Add(key, surface);
                scarfSurfaceKey = key;
                if (clip == null) longSurfaceKey = key;
                shownScarfRgb = scarfRgb;
                shownOutline = outline;
                shownExtension = ScarfExtension;
                shownScarfLabel = label;
                shownTicks = ticks;
                shownSteps = steps;
                shownMargins = margins;
                scarfOffset = new Point(offset.X, offset.Y - ScarfExtension);
            }
            pendingLogicalOrigin = LogicalLocation;
            eventOffset = scarfOffset;
            PresentSurface(surfaces[key], alpha);
            ReleaseRainbowLayer();
            shownKey = key;
            shownAlpha = alpha;
        }
    }
}
