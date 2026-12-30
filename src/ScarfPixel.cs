using System;
using System.Collections.Generic;
using System.Drawing;

namespace RalseiPet
{
    // Identify cloth in source coordinates, before offsets, mirroring or other
    // actors can make an unrelated pink pixel look like part of the scarf.
    internal struct ScarfPixel
    {
        // All supported canvases fit in 160 x 104. Store the phase coordinates
        // relative to the idle pose, independent of scene padding and zoom.
        internal readonly byte X, Y;
        readonly sbyte localX, localY;
        readonly int basis;
        readonly byte strength;

        ScarfPixel(int x, int y, int left, int top, Color uncolored, int amount)
        {
            X = (byte)x; Y = (byte)y;
            localX = (sbyte)(x - left); localY = (sbyte)(y - top);
            basis = uncolored.ToArgb();
            strength = (byte)amount;
        }

#if NET
        // The other side of a fade can show an eye, a prop or a transparent pixel.
        internal static ScarfPixel Plain(Color color) { return new ScarfPixel(0, 0, 0, 0, color, 0); }
#endif

        int Channel(int value) { return ((value & 255) * strength + 127) / 255; }

        internal Color Dye(int paint)
        {
            if (strength == 0) return Color.FromArgb(basis);
            int rgb = RainbowScarf.Pigment(paint, localX, localY);
            if (strength == 255) return Color.FromArgb(basis | rgb);
            int tint = (Channel(rgb >> 16) << 16) | (Channel(rgb >> 8) << 8) | Channel(rgb);
            return Color.FromArgb(basis + tint);
        }

        // Reuse one scratch map during asset loading. Each opaque actor or prop
        // drawn later replaces any scarf sample at the same canvas position.
        internal sealed class Builder
        {
            readonly Dictionary<int, ScarfPixel> pixels = new Dictionary<int, ScarfPixel>();
            int left, top;

            internal void Begin(int left, int top)
            {
                this.left = left; this.top = top;
                pixels.Clear();
            }

            internal void Draw(string sprite, int x, int y, Color pixel, int tx, int ty, Color back)
            {
                int key = ty * AssetBank.SceneWidth + tx;
                int grey, amount = Cloth(sprite, x, y, pixel, out grey);
                if (amount == 0 && (pixel.A == 255 || back.A == 0))
                {
                    if (pixels.Count != 0) pixels.Remove(key);
                    return;
                }

                // Store the contribution of all other colors plus the visible
                // fraction of the dye. This preserves the stage lighting behind
                // the plush and any translucent effects crossing the scarf.
                Color basis = amount == 0 ? pixel : Color.FromArgb(pixel.A, grey, grey, grey);
                if (pixel.A < 255 && back.A > 0)
                {
                    ScarfPixel under;
                    if (pixels.TryGetValue(key, out under)) back = Color.FromArgb(under.basis);
                    else if (amount == 0) return;
                    int front = pixel.A * 255, rear = back.A * (255 - pixel.A);
                    basis = AssetBank.Over(basis, back);
                    amount = (amount * front + under.strength * rear + (front + rear) / 2) / (front + rear);
                    amount = Math.Min(amount, 255 - Math.Max(basis.R, Math.Max(basis.G, basis.B)));
                }
                if (amount > 0) pixels[key] = new ScarfPixel(tx, ty, left, top, basis, amount);
                else pixels.Remove(key);
            }

            static int Cloth(string sprite, int x, int y, Color pixel, out int grey)
            {
                grey = 0;
                if (sprite == null) return 0;
                int rgb = pixel.ToArgb() & 0xffffff;
                if (sprite == "spr_ralsei_zoosuit" || sprite == "spr_ralsei_zoosuit_cup")
                {
                    if (y >= 31) return 0; // separate waist trim
                    if (rgb == 0xca3eb7) return 202; // shaded folds
                }
                if (rgb == 0xff3eb7)
                {
                    // The little toy beside the sleeping pet has its own scarf.
                    if (sprite == "spr_flowerbed_ralsei_sleep_plushie" || sprite == "spr_flowerbed_ralsei_wake_plushie")
                        return 0;
                    return 255;
                }
                if (rgb == 0xf60e97)
                {
                    if (sprite == "spr_ralseib_sing" && x >= 32) return 0; // musical notes
                    if ((sprite == "spr_ralseid_blush" && y == 19) || (sprite == "spr_ralseil_blush" && y == 20)) return 0;
                    return 255;
                }
                if (rgb == 0xff3e8e && (sprite == "spr_chefs_ralsei" || sprite == "spr_ralsei_lightemup2")) return 255;
                if (sprite != "spr_gameshow_drowningRalsei_ralsei_origin_edit_battle_half") return 0;

                // The photographed scarf is shaded. Limit the color key to
                // its outline, leaving pink reflections on the face and paws.
                if (y < 13 || y > 29 || x < (y < 28 ? 6 : 5) || x > 26 || (y == 13 && x != 12) ||
                    pixel.R - pixel.G < 28) return 0;
                int strength = Math.Min(pixel.R, (pixel.R - pixel.G) * 3 / 2);
                grey = pixel.R - strength;
                return strength;
            }

            internal ScarfPixel[] Finish()
            {
                var result = new ScarfPixel[pixels.Count];
                pixels.Values.CopyTo(result, 0);
                return result;
            }
        }
    }

#if !NET
    public sealed partial class AssetBank
    {
        readonly Dictionary<Bitmap, ScarfPixel[]> scarfMasks = new Dictionary<Bitmap, ScarfPixel[]>();

        internal ScarfPixel[] ScarfOf(Bitmap image) { return scarfMasks[image]; }

        // Only previews and transitions need a temporary unscaled image. The
        // caller owns a non-null result. The shared art is never recolored.
        internal Bitmap DyedCopy(Bitmap image, int paint)
        {
            if (paint < 0) return null;
            ScarfPixel[] mask = ScarfOf(image);
            if (mask.Length == 0) return null;
            var copy = (Bitmap)image.Clone();
            foreach (var pixel in mask) copy.SetPixel(pixel.X, pixel.Y, pixel.Dye(paint));
            return copy;
        }

        internal Bitmap BlendDyedScene(Bitmap idle, Bitmap scene, int mix, int sceneBelow, int paint)
        {
            // Blend the two painted poses, including transparent edges. Matching
            // pink after a crossfade would lose pixels mixed with another color.
            using (Bitmap a = DyedCopy(idle, paint))
            using (Bitmap b = DyedCopy(scene, paint))
                return BlendScene(a ?? idle, b ?? scene, mix, sceneBelow);
        }
    }
#endif
}
