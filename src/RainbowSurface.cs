using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RalseiPet
{
    internal sealed partial class Surface
    {
        // Original frames can be shared by several pets. Tint only this pet's
        // reusable output and keep the same input mask as the underlying pose.
        internal sealed class RainbowLayer : IDisposable
        {
            Surface source, output;
            int[] pixels;

            public Surface Render(Surface frame, ScarfPixel[] scarf, bool mirror, int rgb)
            {
                int w = frame.width, h = frame.height, zoom = frame.scale;
                if (zoom < 1 || scarf.Length == 0) return frame;
                bool changedPose = source != frame;
                if (changedPose)
                {
                    if (source != null && (w != source.width || h != source.height)) Dispose();
                    if (pixels == null) pixels = new int[w * h];
                    Marshal.Copy(frame.bits, pixels, 0, pixels.Length);
                    source = frame;
                }
                // A stationary large scene can hold for seconds. Re-upload only
                // the band touched by the scarf when just its color advances.
                int first = changedPose ? 0 : pixels.Length, end = changedPose ? pixels.Length : 0;
                foreach (var pixel in scarf)
                {
                    int x0 = mirror ? w - (pixel.X + 1) * zoom : pixel.X * zoom;
                    int offset = pixel.Y * zoom * w + x0;
                    first = Math.Min(first, offset);
                    end = Math.Max(end, offset + (zoom - 1) * w + zoom);
                    Color color = pixel.Dye(rgb);
                    int a = color.A;
                    int ink = a == 255 ? color.ToArgb() : (a << 24) | (color.R * a / 255 << 16) |
                        (color.G * a / 255 << 8) | color.B * a / 255;
                    for (int y = 0; y < zoom; y++)
                        for (int x = 0; x < zoom; x++) pixels[offset + y * w + x] = ink;
                }
                if (output == null)
                    output = new Surface(w, h, pixels, frame.inkLeft, frame.inkRight, (x, y) => source.ContainsInk(x, y));
                else
                {
                    Marshal.Copy(pixels, first, IntPtr.Add(output.bits, first * sizeof(int)), end - first);
                    output.obsPng = null;
                    output.FrameId = System.Threading.Interlocked.Increment(ref nextFrameId);
                }
                return output;
            }

            public void Dispose()
            {
                if (output != null) output.Dispose();
                source = output = null;
                pixels = null;
            }
        }
    }
}
