using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

namespace RalseiPet;

internal static class StableFrameChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Run(string root, PetConfig config, SpriteBank bank)
    {
        var work = new Rectangle(0, 32, 1920, 1048);
        var state = new PetState(config) { scale = 4, form = "white", windEnabled = false, automaticIdle = false };
        var pet = new PetSession(config, state, work, _ => work, new Random(3));
        pet.Place(new Point(752, 434), 0);
        var idle = pet.Tick(0, null);
        var daily = bank.StableCrop(idle, "white", bank.Get(idle.Clip, idle.Image), false);
        pet.Click(1);
        int waves = 0;
        for (int tick = 0; tick <= 120; tick++)
        {
            var pose = pet.Tick(1 + tick / 30d, null);
            var frame = bank.Get(pose.Clip, pose.Image, pose.Mix);
            var crop = bank.StableCrop(pose, "white", frame, false);
            Check(crop == daily && crop.Contains(frame.Ink) && pet.Feet == new Point(752, 434),
                "Window moved during wave: " + pose.Clip);
            var input = DesktopPointer.InputBounds(frame.Ink, crop, state.scale);
            input.Offset(pet.Origin.X + crop.X * 4, pet.Origin.Y + crop.Y * 4);
            Check(input == new Rectangle(pet.Origin.X + frame.Ink.X * 4, pet.Origin.Y + frame.Ink.Y * 4,
                frame.Ink.Width * 4, frame.Ink.Height * 4), "Transparent padding expanded the input rectangle");
            if (pose.Clip == "waveLoop") waves++;
        }
        Check(waves >= 36, "Wave did not run");
        foreach (var (name, clip) in config.animations)
        {
            if (clip.sceneCanvas) continue;
            Rectangle? first = null;
            for (int i = 0; i < clip.frames.Length; ++i)
            {
                var pose = new Pose(name, clip.ImageIndex(i));
                var frame = bank.Get(name, pose.Image);
                var crop = bank.StableCrop(pose, "white", frame, false);
                first ??= crop;
                Check(first == crop && (frame.Ink.IsEmpty || crop.Contains(frame.Ink)), "Unstable " + name);
            }
        }

        // Hold a native client at the previous width, just as an asynchronous
        // XWayland configure can do. 26 -> 24 and 24 -> 21 produced a one-frame
        // stretch of 48px feet to 52px and 55px in the Debian recording.
        foreach (var (oldWidth, index) in new[] { (26, 1), (24, 2) })
        {
            var frame = bank.Get("waveLoop", index);
            var crop = frame.Ink;
            Check(crop.Width == (index == 1 ? 24 : 21), "Unexpected wave bounds");
            var sprite = new PetView.SpriteView();
            var host = new Window { Content = sprite, SystemDecorations = SystemDecorations.None,
                TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Background = Avalonia.Media.Brushes.Transparent, Width = oldWidth * 4, Height = crop.Height * 4 };
            try
            {
                host.Show();
                sprite.Show(frame, crop, new Avalonia.Size(crop.Width * 4, crop.Height * 4));
                Dispatcher.UIThread.RunJobs();
                using var bitmap = host.CaptureRenderedFrame();
                using var buffer = bitmap.Lock();
                Check(buffer.Size.Width == oldWidth * 4 && buffer.Size.Height == crop.Height * 4,
                    "Test must retain old surface width");
                int min = buffer.Size.Width, max = -1;
                for (int y = crop.Height * 4 - 24; y < crop.Height * 4; y++)
                    for (int x = 0; x < buffer.Size.Width; x++)
                    {
                        int pos = buffer.RowBytes * y + 4 * x;
                        if (Marshal.ReadByte(buffer.Address, pos + 3) == 0 || Marshal.ReadByte(buffer.Address, pos) < 200 ||
                            Marshal.ReadByte(buffer.Address, pos + 1) < 200 || Marshal.ReadByte(buffer.Address, pos + 2) < 200) continue;
                        min = Math.Min(min, x);
                        max = Math.Max(max, x);
                    }
                Check(max - min + 1 == 48, $"Wave feet stretched to {max - min + 1}px");
            }
            finally { sprite.Show(null, default); host.Close(); }
        }

        // The translucent knot can extend above the pet's canvas. Expanding
        // the viewport for it must not stretch or move the underlying sprite.
        {
            var frame = bank.Get("waveLoop", 1);
            var crop = new Rectangle(0, -15, frame.Width, frame.Height + 15);
            SpriteFrame preview = null;
            using var knot = bank.KnotPreview(0x5060EB, ref preview);
            var sprite = new PetView.SpriteView();
            var host = new Window { Content = sprite, SystemDecorations = SystemDecorations.None,
                TransparencyLevelHint = [WindowTransparencyLevel.Transparent],
                Background = Avalonia.Media.Brushes.Transparent, Width = crop.Width * 3, Height = crop.Height * 3 };
            try
            {
                host.Show();
                sprite.Show(frame, crop, new Avalonia.Size(host.Width, host.Height), knot, new Avalonia.Rect(0, 0, 51, 45));
                Dispatcher.UIThread.RunJobs();
                using var bitmap = host.CaptureRenderedFrame();
                using var buffer = bitmap.Lock();
                int blue = 0;
                for (int y = 0; y < crop.Height; y++)
                    for (int x = 0; x < crop.Width; x++)
                    {
                        var pixel = y < 15 ? knot.At(x, y) : frame.At(x, y - 15);
                        int offset = buffer.RowBytes * (y * 3 + 1) + 4 * (x * 3 + 1);
                        int alpha = Marshal.ReadByte(buffer.Address, offset + 3);
                        Check(Math.Abs(alpha - pixel.Alpha) <= 1, "Preview or body rendered at wrong position");
                        if (y < 15 && ((uint)pixel & 0xffffff) == 0x5060EB && Math.Abs(alpha - 153) <= 1) blue++;
                    }
                Check(blue > 5, "Missing translucent elastic knot");
            }
            finally { sprite.Show(null, default); host.Close(); }
        }

        // The same writable texture stays attached when only a hue changes.
        // Verify actual screen pixels, not only the compositor's CPU buffer.
        {
            var sprite = new PetView.SpriteView();
            var host = new Window { Content = sprite, SystemDecorations = SystemDecorations.None,
                Width = 128, Height = 96 };
            SpriteFrame output = null;
            try
            {
                host.Show();
                foreach (double now in new[] { 1d, 5d, 8d })
                {
                    var frame = bank.ForPet(new Pose("blackBlush", 0), "black", false, RainbowScarf.Color(now), ref output);
                    sprite.Show(frame, new Rectangle(0, 0, 64, 48), new Avalonia.Size(128, 96));
                    Dispatcher.UIThread.RunJobs();
                    using var target = host.CaptureRenderedFrame();
                    using var pixels = target.Lock();
                    int Rgb(int y)
                    {
                        int offset = pixels.RowBytes * (2 * y + 1) + 21 * 4;
                        int red = pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? 0 : 2;
                        int At(int channel) => Marshal.ReadByte(pixels.Address, offset + channel);
                        return At(red) << 16 | At(1) << 8 | At(2 - red);
                    }
                    Check(Rgb(29) == RainbowScarf.Color(now) && Rgb(21) == 0xF60E97,
                        $"Rainbow t={now}, pixel format {pixels.Format}, scarf={Rgb(29):X6}, blush={Rgb(21):X6}, expected={RainbowScarf.Color(now):X6}");
                }
            }
            finally { sprite.Show(null, default); output?.Dispose(); host.Close(); }
        }

        using var effects = new PetEffects(root);
        Rectangle? flight = null;
        for (int i = 0; i <= 36; ++i)
        {
            var pose = new Pose("watchHat", i < 9 ? 0 : 1, StartedAt: 2);
            var (frame, offset) = effects.Update(config, pose, 2 + i / 30d, false, bank.Get(pose.Clip, pose.Image),
                Point.Empty, pet.Origin, work, 4);
            var crop = bank.StableCrop(pose, "white", frame, false);
            Check(crop.Contains(frame.Ink), "Clipped hat");
            var rect = new Rectangle(offset.X + 4 * crop.X, offset.Y + 4 * crop.Y, 4 * crop.Width, 4 * crop.Height);
            flight ??= rect;
            Check(flight == rect, "Hat changed native placement");
        }
        Console.WriteLine("Stable viewport passed · 4x wave feet 48px, late native resize, walking and hat flight");
    }
}
