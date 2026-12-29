using System;
using System.Drawing;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace RalseiPet;

internal sealed partial class PetView
{
    readonly record struct HangKey(string Clip, int Left, int Right, int Scale, int Extra, int Color, int Edge,
        string Label, int Step, int Count, int RoomLeft, int RoomRight);
    HangKey lastHang;
    SpriteFrame windowFrame;
    Point windowOffset;
    double pinStart = -1;
    bool animatePin;
    SpriteFrame noticeFrame;
    (int Id, int Zoom, Point Offset, string Label) lastNotice;
    Rectangle noticeCrop, noticeInput;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool Animations(uint action, uint param, out int enabled, uint flags);

    int PinColor(double now)
    {
        if (edge?.Lit != true) { pinStart = -1; return -1; }
        if (pinStart < 0)
        {
            pinStart = now;
            animatePin = !OperatingSystem.IsWindows() || !Animations(0x1042, 0, out int enabled, 0) || enabled != 0;
        }
        if (!animatePin) return 0xC0FFC0;
        double elapsed = now - pinStart;
        double phase = Math.Floor(Math.Max(0, elapsed - .2) * 15) * Math.PI / 18;
        int tint = elapsed < .2 ? 192 + (int)(elapsed * 315) : 224 + (int)Math.Round(31 * Math.Cos(phase));
        return (tint << 16) | 0xff00 | tint;
    }

    void ReleaseWindowFrame()
    {
        if (windowFrame != null && image.Frame == windowFrame) image.Show(null, default);
        windowFrame?.Dispose();
        windowFrame = null;
        lastHang = default;
        pinStart = -1;
    }

    void DrawHanging(double now, Point? cursor)
    {
        var work = GripArea;
        int room = Room;
        string text = scarf.Display(State, config.scarfGradient, room, now);
        pet.MoveToGrip(new Point(grip.X, grip.Y + scarf.Extension));
        int eye = pet.Origin.Y + 32 * Zoom;
        if (cursor?.Y < eye - Zoom) lookingUp = true;
        else if (cursor?.Y > eye + Zoom) lookingUp = false;
        bool pressed = scarf.Pulling || now < pressedUntil;
        string name = pressed ? "windowHangPressed" : lookingUp ? "windowHangUp" :
            cursor?.X < grip.X ? "windowHangLeft" : "windowHangRight";
        if (pressed && room == 0 && grip.Y + (edge.Lit ? 2 : 1) * Zoom > work.Bottom) name = "windowHangUp";
        int left = 0, right = 0;
        if (LongAt(now))
        {
            int reach = ScarfMotion.LongReach((int)((now - longStarted) * 30));
            int leftSpace = Math.Max(0, (grip.X - work.Left) / Zoom - 13);
            int rightSpace = Math.Max(0, (work.Right - grip.X) / Zoom - 22);
            left = Math.Min(leftSpace, Math.Max(reach, reach * 2 - rightSpace));
            right = Math.Min(rightSpace, reach * 2 - left);
            name = now < arrivalUntil ? "windowHangUp" : "windowHangRight";
            if (now < arrivalUntil) text ??= "00:00";
        }
        int step = scarf.RulerStep;
        var key = new HangKey(name, left, right, Zoom, scarf.Extension, scarf.Color, PinColor(now), text,
            step, step == 0 ? 0 : room / (2 * Zoom), text == null ? 0 : grip.X - work.Left,
            text == null ? 0 : work.Right - grip.X);
        var old = windowFrame;
        if (windowFrame == null || lastHang != key)
        {
            using var stretched = left + right == 0 ? null : sprites.LongPose(left, right);
            var pose = stretched ?? sprites.Get(name, config.animations[name].ImageIndex(0));
            windowFrame = ScarfRenderer.Render(pose, Zoom, key.Extra, left, key.Color, key.Edge, text,
                step, key.Count, key.RoomLeft, key.RoomRight, out windowOffset);
            lastHang = key;
        }
        var origin = Walking.Window(grip, Zoom);
        ShowArt(windowFrame, new Point(origin.X + windowOffset.X, origin.Y + windowOffset.Y), 1);
        if (old != windowFrame) old?.Dispose();
    }

    void DrawFall(string clip, int color)
    {
        var old = windowFrame;
        if (windowFrame == null || lastHang.Clip != clip || lastHang.Color != color)
        {
            windowFrame = ScarfRenderer.Tint(sprites.Get(clip, 0), color);
            lastHang = new HangKey(clip, 0, 0, Zoom, 0, color, 0, null, 0, 0, 0, 0);
        }
        var work = pet.Work;
        var rect = windowFrame.Ink;
        var origin = pet.Origin;
        int Fit(int v, int low, int high) => Math.Clamp(v, low, Math.Max(high, low));
        int x = Fit(origin.X - AssetBank.SceneLeft * Zoom, work.Left - rect.Left * Zoom, work.Right - rect.Right * Zoom);
        int y = Fit(origin.Y - AssetBank.SceneTop * Zoom, work.Top - rect.Top * Zoom, work.Bottom - rect.Bottom * Zoom);
        ShowArt(windowFrame, new Point(x, y), Zoom);
        if (old != windowFrame) old?.Dispose();
    }

    // The ribbon shares the pet's transparent canvas and OBS image. Preserve
    // the original stable viewport and body-only hit bounds when adding it.
    void AddNotice(ref SpriteFrame body, ref Point origin, ref int scale, Rectangle crop)
    {
        if (Hanging || (!scarf.Running && (!scarf.Finished || Now >= arrivalUntil)) ||
            !pet.Work.IntersectsWith(new Rectangle(origin.X, origin.Y, body.Width * scale, body.Height * scale)))
        {
            noticeFrame?.Dispose();
            noticeFrame = null;
            return;
        }
        int z = scale;
        var source = body;
        string label = scarf.Running ? scarf.Status(Now) : "00:00";
        var ribbon = ScarfRenderer.DetachedRibbon(label, pet.Feet, Zoom, pet.Work);
        ribbon.Offset(-origin.X, -origin.Y);
        int tagX = ribbon.X, tagY = ribbon.Y;
        var canvas = new Rectangle(0, 0, body.Width * z, body.Height * z);
        var bounds = Rectangle.Union(canvas, ribbon);
        static Rectangle Scaled(Rectangle r, int factor) =>
            new(r.X * factor, r.Y * factor, r.Width * factor, r.Height * factor);
        noticeInput = Scaled(body.Ink, z);
        var viewport = !crop.IsEmpty ? Scaled(crop, z) :
            !pointer.SupportsClickThrough && !noticeInput.IsEmpty ? noticeInput : canvas;
        noticeCrop = Rectangle.Union(viewport, ribbon);
        noticeInput.Offset(-bounds.X, -bounds.Y);
        noticeCrop.Offset(-bounds.X, -bounds.Y);

        var key = (body.Id, z, ribbon.Location, label);
        if (noticeFrame == null || lastNotice != key)
        {
            using var tag = ScarfRenderer.TimerRibbon(label);
            // Copy unpremultiplied pixels once, without a second screen-sized conversion buffer.
            var pixels = new SKColor[bounds.Width * bounds.Height];
            for (int y = source.Ink.Top * z; y < source.Ink.Bottom * z; ++y)
                for (int x = source.Ink.Left * z; x < source.Ink.Right * z; ++x)
                {
                    var color = source.At(x / z, y / z);
                    if (color.Alpha == 0) continue;
                    pixels[(y - bounds.Y) * bounds.Width + x - bounds.X] = color;
                }
            for (int y = 0; y < tag.Height; ++y)
                for (int x = 0; x < tag.Width; ++x)
                {
                    var c = tag.At(x, y);
                    if (c.Alpha != 0) pixels[(tagY + y - bounds.Y) * bounds.Width + tagX + x - bounds.X] = c;
                }
            noticeFrame?.Dispose();
            noticeFrame = new SpriteFrame(bounds.Width, bounds.Height, pixels, (x, y) =>
                x + bounds.X >= 0 && y + bounds.Y >= 0 && source.ContainsInk((x + bounds.X) / z, (y + bounds.Y) / z));
            lastNotice = key;
        }
        origin.Offset(bounds.Location);
        scale = 1;
        body = noticeFrame;
    }
}
