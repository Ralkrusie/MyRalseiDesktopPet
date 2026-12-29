using System;
using System.Collections.Generic;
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
            readonly List<int> scarf = new List<int>();

            public Surface Render(Surface frame, string clip, int index, bool mirror, int rgb)
            {
                int w = frame.width, h = frame.height, zoom = frame.scale;
                if (zoom < 1) return frame;
                if (source != frame)
                {
                    if (source != null && (w != source.width || h != source.height)) Dispose();
                    if (pixels == null) pixels = new int[w * h];
                    Marshal.Copy(frame.bits, pixels, 0, pixels.Length);
                    source = frame;
                    scarf.Clear();
                    // The DIB has nearest-neighbour blocks. Inspect one opaque
                    // sample per art pixel and keep only the scarf block offsets.
                    for (int y = 0; y < h; y += zoom)
                    for (int x = 0; x < w; x += zoom)
                    {
                        int offset = y * w + x, pixel = pixels[offset];
                        if ((pixel >> 24) != -1) continue;
                        int column = (mirror ? w - 1 - x : x) / zoom;
                        if (RainbowScarf.IsScarf(clip, index, column, y / zoom, pixel & 0xffffff))
                            scarf.Add(offset);
                    }
                }
                if (scarf.Count == 0) return frame;
                int left = (w / zoom - AssetBank.Width) / 2, top = h / zoom - AssetBank.Height;
                foreach (int offset in scarf)
                {
                    int px = offset % w / zoom - left, py = offset / w / zoom - top;
                    int ink = unchecked((int)0xff000000) | RainbowScarf.Pigment(rgb, px, py);
                    for (int y = 0; y < zoom; y++)
                        for (int x = 0; x < zoom; x++) pixels[offset + y * w + x] = ink;
                }
                if (output == null)
                    output = new Surface(w, h, pixels, frame.inkLeft, frame.inkRight, (x, y) => source.ContainsInk(x, y));
                else
                {
                    Marshal.Copy(pixels, 0, output.bits, pixels.Length);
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
                scarf.Clear();
            }
        }
    }
}
