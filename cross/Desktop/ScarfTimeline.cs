using System;
using System.Drawing;

namespace RalseiPet;

// One monotonic timeline per pet. A host move, resize or settings reload can
// change the available pixels without changing the captured time unit or deadline.
internal sealed class ScarfTimeline
{
    double deadline, timerRows, springRows, springAt, draftRows;
    int duration, step, initialHundredths, initialPixels, draft;
    Point start;
    string candidate;
    internal bool Running => deadline > 0;
    internal bool Finished { get; private set; }
    internal bool Pulling { get; private set; }
    internal int Extension { get; private set; }
    internal int Color { get; private set; } = ScarfMotion.OriginalPink;
    internal int RulerStep => Pulling && candidate == "timer" ? step : 0;
    internal int Remaining(double now) => (int)Math.Ceiling(Math.Max(0, (deadline - now) * 100 - 1e-6));
    internal string Status(double now) => Running ? ScarfRenderer.Clock(Remaining(now)) : Finished ? "时间到" : "";
    internal bool Moving(double now) => Pulling || (springRows > 0 && now - springAt < ScarfMotion.SettleTime);

    internal void Start(int hundredths, int perStep, double now, double rows = 0)
    {
        if (hundredths <= 0) { Cancel(); return; }
        step = perStep;
        duration = hundredths;
        timerRows = rows > 0 ? rows : hundredths * 2d / step;
        deadline = now + hundredths / 100d;
        Finished = false;
    }

    internal void Cancel()
    {
        deadline = 0;
        Finished = false;
    }

    internal bool Expired(double now)
    {
        if (!Running || now < deadline || (Pulling && candidate == "timer")) return false;
        deadline = 0;
        Finished = true;
        return true;
    }

    internal void ResetGrip()
    {
        candidate = null;
        Pulling = false;
        Extension = 0;
        springRows = 0;
    }

    internal void Begin(string mode, Point cursor, double now, bool shift)
    {
        candidate = shift && mode is "spring" or "timer" ? mode : null;
        start = cursor;
        initialPixels = Extension;
        initialHundredths = Remaining(now);
    }

    internal bool Move(Point cursor, int room, int workBottom, int scale, int configuredStep)
    {
        if (candidate == null) return false;
        int dy = cursor.Y - start.Y;
        if (!Pulling)
        {
            if (Math.Abs(dy) <= Math.Abs(cursor.X - start.X) || (dy < 0 && !(candidate == "timer" && Running)))
            {
                candidate = null;
                return false;
            }
            Pulling = true;
            if (!Running) step = configuredStep;
        }
        if (candidate == "spring")
            springRows = ScarfMotion.SpringPullPixels(initialPixels, dy, room, workBottom - 1 - start.Y) / scale;
        else
        {
            int pixels = 2 * scale;
            int steps = (int)Math.Round(dy / (double)pixels, MidpointRounding.AwayFromZero);
            steps = Math.Min(steps, Math.Max(0, room - initialPixels) / pixels);
            draft = (int)Math.Clamp(initialHundredths + (long)steps * step, 0, int.MaxValue);
            int length = initialPixels + steps * pixels;
            if (initialPixels > 0 && (-dy >= initialPixels || length <= 0)) draft = 0;
            draftRows = draft == 0 ? 0 : Math.Max(0, length) / (double)scale;
        }
        return true;
    }

    internal void Release(double now, bool commit)
    {
        if (Pulling && candidate == "spring") springAt = now;
        else if (Pulling && commit) Start(draft, step, now, draftRows);
        candidate = null;
        Pulling = false;
    }

    // Preserve the physical mode color separately so a fall can inherit it
    // even when a temporary paint override is removed during descent.
    internal int ModeColor { get; private set; } = ScarfMotion.OriginalPink;

    internal static int FoldedColor(PetState state) =>
        state.scarfMode == "spring" && state.scarfColor != PetState.LengthGradient
            ? PetState.SpringBlue : ScarfMotion.OriginalPink;

    internal string Display(PetState state, string gradient, int room, double now)
    {
        int scale = state.scale;
        Extension = 0;
        ModeColor = FoldedColor(state);
        string label = null;
        if (state.scarfMode == "spring")
        {
            double rows = Pulling ? springRows : ScarfMotion.Rebound(springRows, now - springAt);
            Extension = (int)Math.Round(Math.Min(room, rows * scale));
            if (state.scarfColor == PetState.LengthGradient && Extension > 0)
                ModeColor = ScarfMotion.ScarfGradient(Extension / (double)room);
        }
        else if (state.scarfMode == "timer" && (Pulling || Running))
        {
            double ratio = Pulling ? (draft > 0 ? 1 : 0) : Math.Clamp((deadline - now) * 100 / duration, 0, 1);
            double span = Math.Min(room, (Pulling ? draftRows : timerRows) * scale);
            double pixels = span * ratio;
            double full = Math.Max(room - room % (2 * scale), span);
            ModeColor = ScarfMotion.ScarfGradient(gradient == "ratio" ? ratio : full > 0 ? pixels / full : 0);
            Extension = (int)Math.Round(pixels);
            label = Pulling ? ScarfRenderer.Clock(draft) : Status(now);
        }
        int paint = RainbowScarf.Paint(state, now);
        Color = paint < 0 ? ModeColor : paint;
        return label;
    }
}
