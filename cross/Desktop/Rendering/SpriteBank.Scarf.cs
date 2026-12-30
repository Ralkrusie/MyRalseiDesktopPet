using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using ScarfSample = RalseiPet.SpriteFrame.ScarfSample;
using System.IO;
using SkiaSharp;
using static RalseiPet.AssetBank;

namespace RalseiPet;

internal sealed partial class SpriteBank
{
    static Color DrawingColor(SKColor c) => Color.FromArgb(unchecked((int)(uint)c));

    // Keep coordinates for Omega in the original pose. Only the output index
    // flips, after dyeing both layers of a fade in their own coordinate spaces.
    static ScarfSample[] ScarfMask(ScarfPixel[] cloth, SKColor[] canvas, int width, int pad, int top,
        FrameKey key, SpriteFrame idle)
    {
        int Index(int x, int y) => y * width + (key.Mirror ? width - 1 - x : x);
        if (idle == null)
            return Array.ConvertAll(cloth, dot => new ScarfSample(Index(dot.X, dot.Y), dot));

        // A fade only needs a pair of samples where at least one layer is cloth.
        var pairs = new Dictionary<int, ScarfSample>();
        foreach (var sample in idle.Scarf)
        {
            var dot = sample.Scene;
            int x = dot.X + pad, y = dot.Y + top, i = Index(x, y);
            var original = ScarfPixel.Plain(DrawingColor(canvas[y * width + x]));
            pairs[i] = new ScarfSample(i, original, dot, key.Mix);
        }
        foreach (var dot in cloth)
        {
            int i = Index(dot.X, dot.Y);
            var other = pairs.TryGetValue(i, out var pair) ? pair.Idle :
                ScarfPixel.Plain(DrawingColor(idle.At(dot.X - pad, dot.Y - top)));
            pairs[i] = new ScarfSample(i, dot, other, key.Mix);
        }
        return pairs.Values.ToArray();
    }

    SpriteFrame knotSource;

    internal SpriteFrame KnotPreview(int paint, ref SpriteFrame output)
    {
        knotSource ??= CropKnot();
        return knotSource.PaintScarf(paint, ref output, knot: true);
    }

    SpriteFrame CropKnot()
    {
        var pose = Get("windowHangRight", 0);
        // Keep just the knot. The same image is reused at every cursor position.
        var pixels = new SKColor[17 * 15];
        for (int y = 0; y < 15; y++)
            for (int x = 0; x < 17; x++)
            {
                var c = pose.At(9 + x, y);
                var rgb = (uint)c & 0xffffff;
                pixels[y * 17 + x] = new SKColor((uint)(c.Alpha * 3 / 5) << 24 | rgb);
            }
        var mask = pose.Scarf.Where(s => s.Scene.X is >= 9 and < 26 && s.Scene.Y < 15)
            .Select(s => s with { Index = s.Scene.Y * 17 + s.Scene.X - 9 }).ToArray();
        return new SpriteFrame(17, 15, pixels, scarf: mask);
    }

    // Both connectors retain their original transparent margins. These are
    // distinct sprite segments, not scaled copies of the entire hanging pose.
    internal SpriteFrame LongPose(int left, int right)
    {
        int width = Width + left + right;
        var canvas = new SKColor[width * Height];
        foreach (var prop in config.animations["windowHangRight"].props)
        {
            if (prop.sprite.EndsWith("_torso", StringComparison.Ordinal)) continue;
            var knot = Load(prop.sprite, prop.frame);
            for (int i = 0; i < knot.Pixels.Length; ++i)
            {
                if (knot.Pixels[i].Alpha == 0) continue;
                int x = left + prop.x - knot.Meta.origin[0] + i % knot.Meta.width;
                int y = prop.y - knot.Meta.origin[1] + i / knot.Meta.width;
                for (int r = 0; r < prop.repeatRows; ++r) Paint(x, y + r, knot.Pixels[i]);
            }
        }

        double rear = .85 * (1 + left / 16d), front = .85 * (1 + right / 16d);
        Part(0, 3, 19, 1);
        Part(1, 7 - .1 * 36 * rear, 19, rear, left + Math.Min(33, 26 + right));
        Part(2, 2 + left, 19, 1);
        Part(3, 7 + left - right + .2 * 36 * front, 19, front);
        Part(4, 2 + left + right, 20, 1);
        return new SpriteFrame(width, Height, canvas);

        void Paint(int x, int y, SKColor c)
        {
            if (c.Alpha == 0 || (uint)x >= width || (uint)y >= Height) return;
            ref var back = ref canvas[y * width + x];
            int wa = back.Alpha * (255 - c.Alpha), wb = c.Alpha * 255;
            back = wa == 0 ? c : Combine(back, wa, c, wb, (wa + wb + 127) / 255, (wa + wb) / 2);
        }

        void Part(int index, double x, int y, double scale, int limit = int.MaxValue)
        {
            var part = Load("spr_plat_ralsei_hanging_long_1", index);
            if (part.Meta.width != 36 || part.Meta.height != 26) throw new InvalidDataException("悬挂彩蛋素材尺寸不符。");
            int end = Math.Min(Math.Min(width, limit), (int)Math.Ceiling(x + 36 * scale - .5));
            for (int i = Math.Max(0, (int)Math.Ceiling(x - .5)); i < end; ++i)
            {
                int col = (int)((i + .5 - x) / scale);
                for (int j = 0; j < 26; ++j) Paint(i, y + j, part.Pixels[j * 36 + col]);
            }
        }
    }
}
