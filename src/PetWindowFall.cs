using System;
using System.Drawing;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        static readonly string[] WindowFallClips = { "windowFalling", "windowSplat" };
        int windowFallStartY;
        int fallScarfRgb = OriginalPink;
        double lastWindowSplatSound = Double.NegativeInfinity;

        void StartWindowFall()
        {
            // A hidden host can be destroyed. Swap the hanging pixels before
            // showing the pet at its last valid grip.
            bool reveal = windowSuspended;
            // Carry the underlying timer/length color if an override is turned off mid-fall.
            if (HangingFromWindow) fallScarfRgb = baseScarfRgb;
            else if (action != "window-splat") fallScarfRgb = OriginalPink;
            windowSuspended = false;
            DetachFromWindow();
            clicks.Clear();
            Capture = false;
            StopAction("window-lost");
            windowFallStartY = Feet.Y;
            StartAnimation("window-fall", new[] { "windowFalling" });
            if (reveal && !closing) Show();
        }

        void UpdateWindowFall()
        {
            // The pose clock accounts for the two-tick pause. Sum the discrete
            // velocity steps from rest so late UI messages cannot slow the fall.
            double elapsed = Now - animation.startedAt - animation.totalSeconds;
            double ticks = Math.Max(0, Math.Floor(elapsed * config.gameFramesPerSecond + 1e-8));
            double ramp = Math.Min(ticks, 30);
            double distance = ramp * (ramp + 1) / 4 + (ticks - ramp) * 15;
            Point feet = Feet;
            Rectangle work = WorkArea;
            int y = (int)Math.Min(work.Bottom, windowFallStartY + Math.Round(distance * saved.scale, MidpointRounding.AwayFromZero));
            if (y > feet.Y && !config.desktopOnly && saved.windowSnapEnabled)
            {
                int edge;
                var support = WindowSupport.FindLanding(feet, y, saved.scale, IgnorePetWindow, out edge);
                if (support != null)
                {
                    y = edge;
                    BindWindow(support);
                }
            }
            if (StandingOnWindow || y >= work.Bottom)
            {
                pendingLogicalOrigin = Walking.Window(new Point(feet.X, y), saved.scale);
                StartAnimation("window-splat", new[] { "windowSplat" });
                return;
            }
            if (y != feet.Y)
            {
                PlaceFeet(new Point(feet.X, y));
                // Release any vertical correction for a grip at the screen top.
                if (eventOffset.Y != -AssetBank.SceneTop * saved.scale) PrepareEventLayout(action);
            }
            PresentFrame("windowFalling", 0, pendingLogicalOrigin.HasValue);
        }

        bool ClaimWindowSplatSound()
        {
            // Companions share a clock. Coalesce impacts within one game tick.
            PetWindow primary = companionRoster.PrimaryCompanion;
            double now = Now;
            if (now - primary.lastWindowSplatSound < 1.0 / config.gameFramesPerSecond) return false;
            primary.lastWindowSplatSound = now;
            return true;
        }

        void RecoverFromWindowFall()
        {
            StartIdle();
            if (!StandingOnWindow && saved.hasHome)
            {
                FlyToLanding(HomeLanding());
                return;
            }
            SetCenter(Feet);
            ScheduleWalk();
            scheduler.DeferAmbient(Now);
            SaveState();
        }
    }
}
