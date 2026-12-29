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
    Bitmap bitmap;
    readonly Func<int, int, bool> hit;
    static int nextId;
    string png;
    internal int Id { get; } = System.Threading.Interlocked.Increment(ref nextId);
    public int Width { get; }
    internal int Viewers;
    public int Height { get; }
    public Rectangle Ink { get; }
    public Bitmap Bitmap => bitmap ??= Upload();

    internal string ObsPng()
    {
        if (png != null) return png;
        using var stream = new MemoryStream();
        Bitmap.Save(stream);
        return png = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
    }

    internal SpriteFrame(int width, int height, SKColor[] pixels)
    {
        Width = width;
        Height = height;
        this.pixels = pixels;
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

    internal SpriteFrame TintScarf(int rgb) => new(Width, Height, Array.ConvertAll(pixels, c =>
        ((uint)c & 0xffffff) == 0xff3eb7 ? new SKColor(((uint)c & 0xff000000) | (uint)rgb) : c));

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

    Bitmap Upload()
    {
        var target = new WriteableBitmap(new Avalonia.PixelSize(Width, Height), new Avalonia.Vector(96, 96),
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
