using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Avalonia.Media.Imaging;

namespace RalseiPet;

internal static class RendererChecks
{
    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        using var bank = new SpriteBank(root, config);
        int count = 0;
        foreach (var (name, clip) in config.animations)
        {
            for (int i = 0; i < clip.frames.Length; ++i)
            {
                SpriteFrame frame = bank.Get(name, clip.ImageIndex(i));
                if (frame.Width != (clip.sceneCanvas ? AssetBank.SceneWidth : AssetBank.Width) ||
                    frame.Height != (clip.sceneCanvas ? AssetBank.SceneHeight : AssetBank.Height) ||
                    frame.ContainsInk(-1, 0) || frame.ContainsInk(frame.Width, frame.Height - 1))
                    throw new InvalidOperationException("Invalid canvas or hit test for " + name);
                ++count;
            }
        }

        // SHA-256 of Windows AssetBank.ScalePixels(..., 1) using the bundled sprites.
        // Include both forms, a mirrored wall anchor, animated props, tint and a mid-fade.
        CheckPixels(bank.Get("whiteIdle", 0), "gTQJOaj2wwOBz5i90reVUJnPFQfe/ca8bntTfShH7nA=");
        CheckPixels(bank.Get("blackIdle", 0), "vabACe0SwPTvwByyDmZXRJeEWj0qzLlA72OtPsTA/8A=");
        CheckPixels(bank.Get("whiteClimbSideLeft", 5), "F1Ap2tpWr9qHKrSGoY/LBhfycY1/IvTVoD9z9orRaTE=");
        CheckPixels(bank.Get("cheeseTaste", 6), "otUE9/rV+Berq/Gzaa5gtwyeEumJtb7wK361fdLy/JA=");
        CheckPixels(bank.Get("e5LovelyBoyAt47", 0), "kABE+hwGRLfP3LuLtYRRS9sNjg2gOgZaaaPWfOcM5kg=");
        CheckPixels(bank.Get("teaReachCup", 0, 9), "58jxz+Y/IpzRyTALgNuMfJ/iVVF4USC6kJDCYN0i7yI=");

        var work = new Rectangle(-1920, 0, 1920, 1080);
        foreach (var scene in config.events)
        {
            foreach (var origin in new[] { work.Location, new Point(-64, 980) })
            {
                const int scale = 3;
                var (offset, mirror) = bank.Layout(scene.action, scene.form, origin, work, scale);
                foreach (string stage in config.actions[scene.action])
                {
                    var clip = config.animations[stage];
                    for (int i = 0; i < clip.frames.Length; ++i)
                    {
                        var ink = bank.Get(stage, clip.ImageIndex(i), mirrored: mirror).Ink;
                        if (ink.IsEmpty) continue;
                        var visible = new Rectangle(origin.X + offset.X + ink.Left * scale,
                            origin.Y + offset.Y + ink.Top * scale, ink.Width * scale, ink.Height * scale);
                        if (!work.Contains(visible)) throw new InvalidOperationException("Clipped scene: " + stage);
                    }
                }
            }
        }
        Console.WriteLine($"Renderer passed · {count} sequence frames, 6 Windows pixel hashes and both screen edges");
    }

    static void CheckPixels(SpriteFrame frame, string expected)
    {
        using var buffer = ((WriteableBitmap)frame.Bitmap).Lock();
        int stride = frame.Width * 4;
        var bytes = new byte[stride * frame.Height];
        for (int y = 0; y < frame.Height; ++y)
        {
            Marshal.Copy(buffer.Address + buffer.RowBytes * y, bytes, y * stride, stride);
            for (int x = 0; x < frame.Width; ++x)
                if (frame.ContainsInk(x, y) != (bytes[y * stride + x * 4 + 3] != 0))
                    throw new InvalidOperationException("Hit test disagrees with rendered alpha");
        }
        if (Convert.ToBase64String(SHA256.HashData(bytes)) != expected)
            throw new InvalidOperationException("Rendered BGRA differs from Windows reference " + expected);
    }
}
