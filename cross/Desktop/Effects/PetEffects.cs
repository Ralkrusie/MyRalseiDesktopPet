using System;
using System.Drawing;
using System.IO;
using SkiaSharp;

namespace RalseiPet;

// Keep the hat on the pet's transparent canvas. Native display, hit testing and
// OBS then see exactly the same flight, without a second top-level window.
internal sealed class PetEffects(string root) : IDisposable
{
    readonly SceneAudio audio = new(root);
    SpriteFrame hat, composite;
    int lastBodyId;
    Point lastLocation, lastOffset;

    public (SpriteFrame Frame, Point Offset) Update(PetConfig config, Pose pose, double now, bool ghost,
        SpriteFrame body, Point offset, Point origin, Rectangle work, int scale)
    {
        audio.Update(config, pose, ghost);
        if (pose.Clip != "watchHat")
        {
            composite?.Dispose();
            composite = null;
            return (body, offset);
        }

        if (hat == null)
        {
            using var png = SKBitmap.Decode(Path.Combine(root, "assets", "sprites", "spr_ralsei_hat", "00.png"))
                ?? throw new InvalidDataException("无法读取飞行帽子素材。");
            hat = new SpriteFrame(png.Width, png.Height, png.Pixels);
        }

        double duration = config.animations[pose.Clip].CycleSeconds(config.gameFramesPerSecond);
        double t = Math.Clamp((now - pose.StartedAt) / duration, 0, 1);
        // Match HatFlight.cs. Choose the open side and limit the height to the work area.
        var brim = new Point(origin.X + offset.X + 7 * scale, origin.Y + offset.Y + 7 * scale);
        int right = (work.Right - brim.X - hat.Width * scale) / scale;
        int left = (brim.X - work.Left) / scale;
        int direction = right >= 64 || right >= left ? 1 : -1;
        int reach = Math.Clamp(direction > 0 ? right : left, 0, 58);
        int rise = Math.Clamp((brim.Y - work.Top) / scale, 0, 42);
        double remaining = 1 - t;
        double drift = reach * remaining * remaining - Math.Sin(t * 7) * Math.Min(7, remaining * 28);
        var location = new Point(7 + direction * (int)Math.Round(drift), 7 - (int)Math.Round(rise * (1 - t * t)));

        // Pad once for the entire flight, including seven pixels of sway. The
        // desktop window never resizes on individual frames and feet stay put.
        var pad = new Point(direction < 0 ? reach : 0, Math.Max(0, rise - 7));
        int width = Math.Max(body.Width, 14 + (direction > 0 ? reach : 0) + hat.Width) + pad.X;
        int height = Math.Max(body.Height, 7 + hat.Height) + pad.Y;
        if (composite == null || lastBodyId != body.Id || lastLocation != location ||
            lastOffset != pad || composite.Width != width)
        {
            var pixels = new SKColor[width * height];
            for (int y = 0; y < body.Height; ++y)
                for (int x = 0; x < body.Width; ++x)
                    pixels[(y + pad.Y) * width + x + pad.X] = body.At(x, y);
            // The original hat has binary alpha.
            for (int y = 0; y < hat.Height; ++y)
                for (int x = 0; x < hat.Width; ++x)
                    if (hat.ContainsInk(x, y))
                        pixels[(y + location.Y + pad.Y) * width + x + location.X + pad.X] = hat.At(x, y);
            composite?.Dispose();
            composite = new SpriteFrame(width, height, pixels);
            lastBodyId = body.Id;
            lastLocation = location;
            lastOffset = pad;
        }
        return (composite, new Point(offset.X - pad.X * scale, offset.Y - pad.Y * scale));
    }

    public void Dispose()
    {
        audio.Dispose();
        composite?.Dispose();
        hat?.Dispose();
    }
}
