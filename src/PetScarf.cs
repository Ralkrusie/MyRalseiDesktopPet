using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // A binding keeps the original grip. Feet and LogicalLocation follow the
        // body so picking it up or losing the host never teleports it upwards.
        Point scarfAnchor;
        int ScarfExtension { get; set; }
        bool ScarfOutlined { get { return HangingFromWindow && windowSupport.PinsWindow && windowSupport.IsTopmost; } }
        bool ElasticScarf { get { return saved.scarfMode == "spring"; } }
        bool TimerScarf { get { return saved.scarfMode == "timer"; } }
        bool scarfCandidate;
        bool PullingScarf { get; set; }
        Func<bool> scarfShiftDown = delegate { return (ModifierKeys & Keys.Shift) != 0; };
        bool ScarfShiftDown() { return scarfShiftDown(); }
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        // All durations use the roster's monotonic clock. The unit is captured
        // when a timer starts, independently of later global preference edits.
        // Integer hundredths keep adding and removing steps exact. Only the
        // monotonic deadline and the smooth drawing position use real seconds.
        int scarfStepHundredths, scarfDurationHundredths, draftHundredths;
        double scarfDeadline, scarfArrivalUntil, nextScarfMenuUpdate;
        double timerRows, draftRows;
        bool ScarfTimerRunning { get { return scarfDeadline > 0; } }
        bool ScarfTimerFinished { get; set; }
        double ScarfRemaining { get { return Math.Max(0, scarfDeadline - Now); } }
        int HundredthsLeft
        {
            get
            {
                // Suppress floating-point residue when subtracting the start
                // time from a deadline such as 12.34 + 0.1.
                return (int)Math.Ceiling(Math.Max(0, ScarfRemaining * 100 - 1e-6));
            }
        }
        string ScarfTimerStatus
        {
            get
            {
                if (!ScarfTimerRunning) return ScarfTimerFinished ? "时间到" : "";
                return ScarfRenderer.Clock(HundredthsLeft);
            }
        }

        const int OriginalPink = 0xFF3EB7;
        const double BouncePeriod = .235 / .8;
        static readonly double Damping = -Math.Log(.30) / Math.PI;
        static readonly double SettleTime = BouncePeriod * (3.5 + Math.Atan(Damping) / Math.PI);
        double springStarted, springRows;
        int pullHundredths, pullStartPixels;
        int scarfRgb = OriginalPink, baseScarfRgb = OriginalPink;
        double lastLongCue = Double.NegativeInfinity;
        ClickThroughSprite scarfNotice;
        string noticeLabel;
        int noticeSeconds;

        void ScarfSettingsChanged()
        {
            CancelScarfPull();
            springRows = 0;
            if (HangingFromWindow) PresentHangingPet(true);
        }

        void StartScarfTimer(int seconds)
        {
            if (seconds <= 0) { CancelScarfTimer(); return; }
            SetScarfDeadline(seconds * 100, config.ScarfStepHundredths, 0);
        }

        void SetScarfDeadline(int hundredths, int stepHundredths, double rows)
        {
            scarfStepHundredths = stepHundredths;
            scarfDurationHundredths = hundredths;
            // With no room at all the tag can still be edited. Restore a
            // physical span once the host moves away from the work-area edge.
            timerRows = rows > 0 ? rows : hundredths * 2.0 / stepHundredths;
            scarfDeadline = Now + hundredths / 100.0;
            ScarfTimerFinished = false;
            scarfArrivalUntil = 0;
            CloseScarfNotice();
            if (HangingFromWindow) PresentHangingPet(true);
        }

        void CancelScarfTimer()
        {
            scarfDeadline = scarfArrivalUntil = 0;
            ScarfTimerFinished = false;
            CloseScarfNotice();
            if (HangingFromWindow) PresentHangingPet(true);
        }

        void TickScarfClock()
        {
            double now = Now;
            if (PullingScarf && (GetAsyncKeyState((int)Keys.Escape) & 0x8000) != 0) CancelScarfPull();
            if (ScarfTimerRunning && now >= scarfDeadline && !(PullingScarf && TimerScarf))
            {
                scarfDeadline = 0;
                ScarfTimerFinished = true;
                scarfArrivalUntil = now + 65.0 / 30;
                if (HangingFromWindow && Visible && !windowSuspended && !PullingScarf)
                {
                    if (!PlayingWindowLong) StartWindowLong();
                }
                else PlayLongCue();
                Log("scarf-finished", new { seconds = scarfDurationHundredths / 100.0 });
            }
            if (now >= nextScarfMenuUpdate && (MenuVisible || (trayMenu != null && trayMenu.Visible)))
            {
                nextScarfMenuUpdate = now + .2;
                RefreshScarfMenu();
            }
        }

        // Follow the final position for this tick. Moving the pet only moves
        // the click-through window. Replace its pixels once per displayed second.
        void UpdateScarfNotice()
        {
            if ((!ScarfTimerRunning && Now >= scarfArrivalUntil) || HangingFromWindow ||
                closing || !Visible || windowSuspended || WindowState == FormWindowState.Minimized)
            {
                CloseScarfNotice();
                return;
            }
            int remaining = HundredthsLeft;
            int seconds = remaining <= 0 ? 0 : 1 + (remaining - 1) / 100;
            if (scarfNotice == null || noticeSeconds != seconds)
            {
                noticeSeconds = seconds;
                noticeLabel = ScarfRenderer.Clock(remaining);
                var surface = ScarfRenderer.TimerRibbon(noticeLabel);
                if (scarfNotice == null) scarfNotice = new ClickThroughSprite(surface, config.desktopOnly);
                else scarfNotice.ReplaceSurface(surface);
            }
            Rectangle tag = ScarfRenderer.DetachedRibbon(noticeLabel, Feet, saved.scale, WorkArea);
            scarfNotice.Draw(this, tag.Location, CurrentOpacity);
        }

        void CloseScarfNotice()
        {
            if (scarfNotice == null) return;
            scarfNotice.Dispose();
            scarfNotice = null;
            noticeLabel = null;
        }

        void PlayLongCue()
        {
            PetWindow owner = companionRoster.SoundOwner;
            if (!CanHearScene || (owner != null && Now - owner.lastLongCue < 1.565)) return;
            lastLongCue = Now;
            PlaySceneCue("snd_your_long", "window-long", 0);
        }

        void BeginScarfPress()
        {
            scarfCandidate = HangingFromWindow && !PlayingWindowLong && (ElasticScarf || TimerScarf) &&
                (pressButton == MouseButtons.Right || ScarfShiftDown());
            if (!scarfCandidate) return;
            // Catch a rebounding scarf at its current screen position.
            pullStartPixels = ScarfExtension;
            pullHundredths = HundredthsLeft;
        }

        bool UpdateScarfPull(Point cursor)
        {
            if (!HangingFromWindow || (!PullingScarf && !scarfCandidate)) return false;
            int dy = cursor.Y - dragStartCursor.Y;
            if (!PullingScarf)
            {
                scarfCandidate = false;
                if (PlayingWindowLong || Math.Abs(dy) <= Math.Abs(cursor.X - dragStartCursor.X) ||
                    (dy < 0 && !(TimerScarf && ScarfTimerRunning))) return false;
                PullingScarf = true;
                windowPressedUntil = 0;
                if (!ScarfTimerRunning) scarfStepHundredths = config.ScarfStepHundredths;
            }
            int room = ScarfRoom;
            if (ElasticScarf)
            {
                int travel = ScarfWorkBottom - 1 - dragStartCursor.Y;
                springRows = SpringPullPixels(pullStartPixels, dy, room, travel) / saved.scale;
            }
            else
            {
                int stepPixels = ScarfStepPixels;
                int steps = (int)Math.Round(dy / (double)stepPixels, MidpointRounding.AwayFromZero);
                // A long preset can be compressed into a short gap. Edit from
                // the visible length, not from its theoretical uncompressed end.
                int available = Math.Max(0, room - pullStartPixels) / stepPixels;
                steps = Math.Min(steps, available);
                draftHundredths = Math.Max(0, pullHundredths + steps * scarfStepHundredths);
                int length = pullStartPixels + steps * stepPixels;
                if (pullStartPixels > 0 && (-dy >= pullStartPixels || length <= 0))
                    draftHundredths = 0;
                draftRows = draftHundredths == 0 ? 0 : Math.Max(0, length) / (double)saved.scale;
            }
            PresentHangingPet(false);
            return true;
        }

        void CancelScarfPull()
        {
            if (PullingScarf) FinishScarfPull(false);
        }

        void FinishScarfPull(bool commit)
        {
            PullingScarf = scarfCandidate = false;
            clicks.Clear();
            Capture = false;
            if (ElasticScarf)
            {
                springRows = ScarfExtension / (double)saved.scale;
                springStarted = Now;
            }
            if (commit && TimerScarf)
            {
                if (draftHundredths > 0) SetScarfDeadline(draftHundredths, scarfStepHundredths, draftRows);
                else CancelScarfTimer();
            }
            else if (!closing && HangingFromWindow) PresentHangingPet(false);
        }

        int ScarfWorkBottom { get { return Screen.FromPoint(LastFootPixel(scarfAnchor)).WorkingArea.Bottom; } }
        // The pressed pose extends one art row below the normal feet.
        // An active outline adds one more. Ignore transparent padding.
        int ScarfPressLimit { get { return ScarfWorkBottom - (ScarfOutlined ? 2 : 1) * saved.scale; } }
        int ScarfRoom { get { return Math.Max(0, ScarfPressLimit - scarfAnchor.Y); } }
        int ScarfStepPixels { get { return 2 * saved.scale; } }

        static double SpringPullPixels(int start, int dy, int room, int pointerTravel)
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

        static double Rebound(double rows, double elapsed)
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

        static int ScarfGradient(double fraction)
        {
            // Subtracting the clock from a deadline can put the same length
            // either side of a half-channel rounding boundary.
            fraction = Math.Round(fraction, 12);
            if (fraction <= .125) return BlendScarf(OriginalPink, 0xFF647D, fraction / .125);
            if (fraction <= .25) return BlendScarf(0xFF647D, 0xFF9959, (fraction - .125) / .125);
            if (fraction <= .5) return BlendScarf(0xFF9959, 0xFFE278, (fraction - .25) / .25);
            return BlendScarf(0xFFE278, 0x50E3C0, (fraction - .5) / .5);
        }

        int SpringTint(int pixels, int room)
        {
            return saved.scarfColor == PetState.LengthGradient
                ? ScarfGradient(room > 0 ? pixels / (double)room : 0) : PetState.SpringBlue;
        }

        // Returns null when no digits are needed. Keep fractional length until
        // the last step so long timers still move by one screen pixel at a time.
        string PositionScarf()
        {
            double pixels = 0;
            string label = PlayingWindowLong && Now < scarfArrivalUntil ? "00:00" : null;
            scarfRgb = OriginalPink;
            if (ElasticScarf)
            {
                double rows = PullingScarf ? springRows : Rebound(springRows, Now - springStarted);
                if (!PullingScarf && Now - springStarted >= SettleTime) springRows = 0;
                int room = rows > 0 ? ScarfRoom : 0;
                if (rows > 0) pixels = Math.Min(room, rows * saved.scale);
                scarfRgb = SpringTint((int)Math.Round(pixels), room);
            }
            else if (TimerScarf && (ScarfTimerRunning || PullingScarf))
            {
                label = PullingScarf ? ScarfRenderer.Clock(draftHundredths) : ScarfTimerStatus;
                double ratio = PullingScarf ? (draftHundredths > 0 ? 1 : 0) :
                    Math.Min(1, ScarfRemaining * 100 / scarfDurationHundredths);
                int room = ScarfRoom;
                double span = Math.Min(room, (PullingScarf ? draftRows : timerRows) * saved.scale);
                pixels = span * ratio;
                // A full drag ends on the last whole step. A compressed preset
                // may also use the fractional step below it. Keep that part in
                // the gradient so the colour starts changing as soon as it shrinks.
                double fullLength = Math.Max(room - room % ScarfStepPixels, span);
                double lengthFraction = fullLength > 0 ? pixels / fullLength : 0;
                scarfRgb = ScarfGradient(config.scarfGradient == "ratio" ? ratio : lengthFraction);
            }
            baseScarfRgb = scarfRgb;
            int paint = RainbowScarf.Paint(saved, Now);
            if (paint >= 0) scarfRgb = paint;
            ScarfExtension = (int)Math.Round(pixels);
            Point target = new Point(scarfAnchor.X, scarfAnchor.Y + ScarfExtension);
            if (Feet != target)
            {
                pendingLogicalOrigin = Walking.Window(target, saved.scale);
                SetCenter(target);
            }
            return label;
        }
    }
}
