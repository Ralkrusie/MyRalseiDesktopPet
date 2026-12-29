using System;
using System.Drawing;
using Avalonia.Input;

namespace RalseiPet;

internal sealed partial class PetView
{
    internal Point? PreviewAnchor { get; private set; }
    double nextGripCheck;
    SpriteFrame rainbowKnot;

    void ClearPreview()
    {
        PreviewAnchor = null;
        nextGripCheck = 0;
    }

    // Use the same fitted feet, visibility rules and grip as a real mouse-up.
    // Keep this visual cue out of the sprite hit mask and OBS stream.
    SpriteFrame PreviewKnot(Point origin, int scale, ref Rectangle crop, out Avalonia.Rect bounds)
    {
        bounds = default;
        if (grabButton != MouseButton.Left || !pet.Dragging || !CanHang ||
            (injected ? shiftHeld : Main.pointer.ShiftDown(shiftHeld)))
        {
            ClearPreview();
            return null;
        }
        double now = Now;
        if (now >= nextGripCheck)
        {
            var feet = pet.Feet;
            var cursor = new Point(feet.X + grab.X, feet.Y + grab.Y);
            var hit = FindGrip(Walking.Fit(feet, pet.Work, Zoom), cursor, now, out var anchor);
            PreviewAnchor = hit == null ? null : anchor;
            nextGripCheck = now + .035;
        }
        if (PreviewAnchor is not Point target) return null;
        int paint = RainbowScarf.Paint(State, now);
        var knot = sprites.KnotPreview(paint < 0 ? ScarfTimeline.FoldedColor(State) : paint, ref rainbowKnot);
        int x = target.X - 7 * Zoom - origin.X, y = target.Y - AssetBank.Ground * Zoom - origin.Y;
        int w = knot.Width * Zoom, h = knot.Height * Zoom;
        var padding = Rectangle.FromLTRB((int)Math.Floor(x / (double)scale), (int)Math.Floor(y / (double)scale),
            (int)Math.Ceiling((x + w) / (double)scale), (int)Math.Ceiling((y + h) / (double)scale));
        crop = Rectangle.Union(crop, padding);
        double dpi = DesktopScaling;
        bounds = new Avalonia.Rect((x - crop.X * scale) / dpi, (y - crop.Y * scale) / dpi, w / dpi, h / dpi);
        return knot;
    }
}
