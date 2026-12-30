using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Bitmap = Avalonia.Media.Imaging.Bitmap;

namespace RalseiPet;

// Keep the canvas in source pixels. The desktop scales the bitmap with nearest-neighbor
// sampling, so changing scale or moving between monitors never invalidates the cache.
internal sealed class SpriteFrame : IDisposable
{
    readonly SKColor[] pixels;
    WriteableBitmap bitmap;
    internal readonly record struct ScarfSample(int Index, ScarfPixel Scene, ScarfPixel Idle = default, int Mix = 16);
    internal readonly ScarfSample[] Scarf;
    int sourceId, tint;
    readonly Func<int, int, bool> hit;
    static int nextId;
    string png;
    internal int Id { get; private set; } = System.Threading.Interlocked.Increment(ref nextId);
    public int Width { get; }
    internal int Viewers;
    public int Height { get; }
    public Rectangle Ink { get; private set; }
    public Bitmap Bitmap => bitmap ??= Upload();

    internal string ObsPng()
    {
        if (png != null) return png;
        using var stream = new MemoryStream();
        Bitmap.Save(stream);
        return png = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
    }

    internal SpriteFrame(int width, int height, SKColor[] pixels, Func<int, int, bool> hit = null,
        ScarfSample[] scarf = null)
    {
        Width = width;
        Height = height;
        this.hit = hit;
        this.pixels = pixels;
        Scarf = scarf;
        Ink = Bounds(pixels, width);
    }

    // ScarfRenderer supplies a transient premultiplied buffer. Preserve the
    // separate body-only mask so neither an outline nor a timer steals clicks.
    internal SpriteFrame(int width, int height, int[] buffer, int left, int right, Func<int, int, bool> hit)
    {
        Width = width;
        Height = height;
        this.hit = hit;
        pixels = new SKColor[width * height];
        for (int i = 0; i < pixels.Length; ++i)
        {
            int p = buffer[i];
            if (p == 0) continue;
            var c = new SKColor(unchecked((uint)p));
            if (c.Alpha is > 0 and < 255)
                c = new SKColor((byte)(c.Red * 255 / c.Alpha), (byte)(c.Green * 255 / c.Alpha),
                    (byte)(c.Blue * 255 / c.Alpha), c.Alpha);
            pixels[i] = c;
        }
        Ink = Bounds(pixels, width);
    }

    internal int[] Argb() => Array.ConvertAll(pixels, c => unchecked((int)(uint)c));

    internal SpriteFrame TintScarf(int paint)
    {
        SpriteFrame result = null;
        PaintScarf(paint, ref result);
        return result ?? new SpriteFrame(Width, Height, (SKColor[])pixels.Clone());
    }

    // Only source frames store the sparse mask. A pet or gallery owns one
    // reusable output regardless of the number of colors and phases shown.
    internal SpriteFrame PaintScarf(int paint, ref SpriteFrame output, bool knot = false)
    {
        if (paint < 0 || Scarf == null || Scarf.Length == 0) return this;
        if (output?.sourceId == Id && output.tint == paint) return output;
        if (output == null || output.Width != Width || output.Height != Height)
        {
            output?.Dispose();
            output = new SpriteFrame(Width, Height, (SKColor[])pixels.Clone());
        }
        else
        {
            if (output.sourceId != Id)
            {
                pixels.CopyTo(output.pixels, 0);
                output.Ink = Ink;
            }
            // A reused bitmap still needs a new OBS token and an Avalonia redraw.
            output.Id = System.Threading.Interlocked.Increment(ref nextId);
            output.png = null;
        }
        foreach (var dot in Scarf)
        {
            int ink = knot ? RainbowScarf.HangingPigment(paint, dot.Scene.X, dot.Scene.Y, 1, 0) : paint;
            var color = new SKColor((uint)dot.Scene.Dye(ink).ToArgb());
            if (knot) color = color.WithAlpha(pixels[dot.Index].Alpha);
            if (dot.Mix != 16)
                color = SpriteBank.Fade(new SKColor((uint)dot.Idle.Dye(paint).ToArgb()), color, dot.Mix);
            output.pixels[dot.Index] = color;
        }
        output.sourceId = Id;
        output.tint = paint;
        if (output.bitmap != null) output.Upload();
        return output;
    }

    public bool ContainsInk(int x, int y) =>
        (uint)x < Width && (uint)y < Height && (hit?.Invoke(x, y) ?? pixels[y * Width + x].Alpha != 0);

    internal SKColor At(int x, int y) => (uint)x < Width && (uint)y < Height ? pixels[y * Width + x] : default;

    internal static Rectangle Bounds(SKColor[] pixels, int width)
    {
        int left = width, right = 0, top = pixels.Length / width, bottom = 0;
        for (int i = 0; i < pixels.Length; ++i)
        {
            if (pixels[i].Alpha == 0) continue;
            int x = i % width, y = i / width;
            left = Math.Min(left, x);
            right = Math.Max(right, x + 1);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y + 1);
        }
        return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
    }

    WriteableBitmap Upload()
    {
        var target = bitmap ?? new WriteableBitmap(new Avalonia.PixelSize(Width, Height), new Avalonia.Vector(96, 96),
            PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = target.Lock();
        byte[] row = new byte[Width * 4];
        for (int y = 0; y < Height; ++y)
        {
            for (int x = 0; x < Width; ++x)
            {
                SKColor c = pixels[y * Width + x];
                row[4 * x] = (byte)(c.Blue * c.Alpha / 255);
                row[4 * x + 1] = (byte)(c.Green * c.Alpha / 255);
                row[4 * x + 2] = (byte)(c.Red * c.Alpha / 255);
                row[4 * x + 3] = c.Alpha;
            }
            Marshal.Copy(row, 0, buffer.Address + y * buffer.RowBytes, row.Length);
        }
        return target;
    }

    public void Dispose() => bitmap?.Dispose();
}
