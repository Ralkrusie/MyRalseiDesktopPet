using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using SkiaSharp;
using static RalseiPet.AssetBank;

namespace RalseiPet;

internal sealed partial class SpriteBank(string root, PetConfig config) : IDisposable
{
    readonly record struct FrameKey(string Clip, int Image, int Mix, string Form, bool Mirror);
    readonly record struct Sprite(SpriteMetadata Meta, SKColor[] Pixels);
    readonly Dictionary<string, SpriteMetadata> metadata = new();
    readonly Dictionary<(string, int), Sprite> sources = new();
    readonly Dictionary<string, Rectangle> bounds = new();
    readonly Dictionary<FrameKey, SpriteFrame> frames = new();
    readonly Queue<FrameKey> order = new();
    readonly ScarfPixel.Builder scarf = new();

    internal int Validate()
    {
        int framesChecked = 0;
        foreach (var (name, clip) in config.animations)
            for (int i = 0; i < clip.frames.Length; ++i)
            {
                Get(name, clip.ImageIndex(i));
                framesChecked++;
            }
        using var longPose = LongPose(32, 32);
        return framesChecked;
    }

    Sprite Load(string sprite, int index)
    {
        if (sources.TryGetValue((sprite, index), out var source)) return source;
        string directory = Path.Combine(root, "assets", "sprites", sprite);
        if (!metadata.TryGetValue(sprite, out var meta))
        {
            meta = Json.Read<SpriteMetadata>(Path.Combine(directory, "metadata.json"));
            PetConfig.Require(meta?.origin?.Length == 2, "素材缺少原点：" + sprite);
            metadata.Add(sprite, meta);
        }
        string path = Path.Combine(directory, index.ToString("00", CultureInfo.InvariantCulture) + ".png");
        using var codec = SKCodec.Create(path);
        if (codec == null || codec.Info.Width != meta.width || codec.Info.Height != meta.height)
            throw new InvalidDataException("无法读取素材或尺寸与元数据不符：" + path);
        // Decode straight alpha. Premultiplying here would lose colors in faint pixels
        // before the scene's translucent props have been composited.
        var info = new SKImageInfo(meta.width, meta.height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        using var image = SKBitmap.Decode(codec, info) ?? throw new InvalidDataException("素材解码失败：" + path);
        return sources[(sprite, index)] = new Sprite(meta, image.Pixels);
    }

    public SpriteFrame Get(string clip, int imageIndex, int mix = 16, string form = "white", bool mirrored = false)
    {
        var key = new FrameKey(clip, imageIndex, mix, mix == 16 ? null : form, mirrored);
        if (frames.TryGetValue(key, out var frame)) return frame;
        Clip data = config.animations[clip];
        // With animated props, repeated character frames can represent different pictures.
        int sequence = 0;
        while (sequence < data.frames.Length && data.ImageIndex(sequence) != imageIndex) ++sequence;
        if (sequence == data.frames.Length) throw new InvalidDataException("未知动画帧：" + clip + "/" + imageIndex);
        frame = Compose(data, sequence, key);

        // Galleries and pets can hold all 128 slots. Scan at most once, then
        // allow the cache to grow until a viewer releases its current frame.
        int remaining = order.Count;
        while (frames.Count >= 128 && remaining-- > 0)
        {
            var candidate = order.Dequeue();
            var oldest = frames[candidate];
            if (oldest.Viewers != 0) { order.Enqueue(candidate); continue; }
            frames.Remove(candidate);
            oldest.Dispose();
        }
        frames.Add(key, frame);
        order.Enqueue(key);
        return frame;
    }

    internal SpriteFrame ForPet(Pose pose, string form, bool mirrored, int paint, ref SpriteFrame output)
    {
        var frame = Get(pose.Clip, pose.Image, pose.Mix, form, mirrored);
        return frame.PaintScarf(paint, ref output);
    }

    SpriteFrame Compose(Clip clip, int sequence, FrameKey key)
    {
        int width = clip.sceneCanvas ? SceneWidth : Width, height = clip.sceneCanvas ? SceneHeight : Height;
        int pad = clip.sceneCanvas ? SceneLeft : 0, top = clip.sceneCanvas ? SceneTop - clip.sceneBelow : 0;
        var canvas = new SKColor[width * height];
        var body = Load(clip.sprite, clip.frames[sequence]);
        if (key.Clip == "windowHangUp")
        {
            var pressed = Load(clip.sprite, 2);
            var head = (SKColor[])body.Pixels.Clone();
            for (int y = 12; y < 19; y++)
                Array.Copy(pressed.Pixels, y * body.Meta.width + 12, head, y * body.Meta.width + 12, 10);
            body = new Sprite(body.Meta, head);
        }
        int left = pad + 6 - body.Meta.origin[0] + clip.offsetX;
        if (key.Clip is "whiteClimbSideLeft" or "whiteClimbSideRight")
        {
            var ink = SpriteFrame.Bounds(body.Pixels, body.Meta.width);
            if (clip.mirrorX) ink.X = body.Meta.width - ink.Right;
            left = key.Clip == "whiteClimbSideLeft" ? -ink.Left : BodyWidth - ink.Right;
        }

        scarf.Begin(pad, top);
        DrawProps(true);
        Draw(body, left, top + 2 - body.Meta.origin[1] + clip.offsetY, clip.mirrorX);
        DrawProps(false);
        // Finish before looking up idle, which can recursively compose another frame.
        var cloth = scarf.Finish();
        SpriteFrame idle = null;
        if (key.Mix != 16)
        {
            string name = key.Form + "Idle";
            idle = Get(name, config.animations[name].ImageIndex(0));
        }
        var mask = ScarfMask(cloth, canvas, width, pad, top, key, idle);
        if (idle != null)
        {
            for (int y = 0; y < height; ++y)
                for (int x = 0; x < width; ++x)
                {
                    int i = y * width + x;
                    canvas[i] = Fade(idle.At(x - pad, y - top), canvas[i], key.Mix);
                }
        }
        if (key.Mirror)
            for (int y = 0; y < height; ++y) Array.Reverse(canvas, y * width, width);
        return new SpriteFrame(width, height, canvas, scarf: mask);

        void DrawProps(bool behind)
        {
            if (clip.props == null) return;
            foreach (var prop in clip.props)
            {
                if (prop.behind != behind) continue;
                var img = Load(prop.sprite, prop.frames?[sequence] ?? prop.frame);
                Draw(img, pad + prop.x - img.Meta.origin[0], top + prop.y - img.Meta.origin[1], prop.mirrorX, prop);
            }
        }

        void Draw(Sprite sprite, int dx, int dy, bool mirror, Prop prop = null)
        {
            int w = sprite.Meta.width;
            string actor = prop == null ? clip.sprite :
                prop.sprite == "spr_ralsei_nuzzle" || prop.sprite.StartsWith("spr_plat_ralsei_hanging_", StringComparison.Ordinal)
                    ? prop.sprite : null;
            for (int i = 0; i < sprite.Pixels.Length; ++i)
            {
                var c = sprite.Pixels[i];
                if (c.Alpha == 0) continue;
                if (prop != null)
                {
                    static byte Mul(int a, int b) => (byte)((a * b + 127) / 255);
                    c = new SKColor(Mul(c.Red, prop.tint >> 16), Mul(c.Green, (prop.tint >> 8) & 255),
                        Mul(c.Blue, prop.tint & 255), Mul(c.Alpha, prop.opacity));
                    if (c.Alpha == 0) continue;
                }
                int x = dx + (mirror ? w - 1 - i % w : i % w), y = dy + i / w;
                if ((uint)x >= width || (uint)y >= height) throw new InvalidDataException("素材超出画布：" + key.Clip);
                int count = prop?.repeatRows ?? 1;
                if (count < 1 || count > height - y) throw new InvalidDataException("道具超出画布：" + key.Clip);
                for (int row = y; row < y + count; row++)
                {
                    int pos = row * width + x;
                    var back = canvas[pos];
                    if (prop is { behind: false } && !clip.sceneCanvas && back.Alpha != 0)
                        throw new InvalidDataException("道具遮挡角色：" + key.Clip);
                    scarf.Draw(actor, i % w, i / w, DrawingColor(c), x, row, c.Alpha == 255 ? default : DrawingColor(back));
                    int wa = back.Alpha * (255 - c.Alpha), wb = c.Alpha * 255;
                    canvas[pos] = wa == 0 ? c : Combine(back, wa, c, wb, (wa + wb + 127) / 255, (wa + wb) / 2);
                }
            }
        }
    }

    internal static SKColor Fade(SKColor idle, SKColor scene, int mix)
    {
        int wa = idle.Alpha * (16 - mix), wb = scene.Alpha * mix;
        return Combine(idle, wa, scene, wb, (wa + wb + 8) / 16, 0);
    }

    // Match the original compositor: source-over rounds RGB, the idle/scene fade truncates it.
    static SKColor Combine(SKColor a, int wa, SKColor b, int wb, int alpha, int rounding)
    {
        if (alpha == 0) return default;
        byte Channel(int x, int y) => (byte)((x * wa + y * wb + rounding) / (wa + wb));
        return new SKColor(Channel(a.Red, b.Red), Channel(a.Green, b.Green), Channel(a.Blue, b.Blue), (byte)alpha);
    }

    Rectangle? blackHover, whiteHover;
    internal Rectangle HoverBounds(string form) => form == "black"
        ? blackHover ??= Rectangle.Union(BoundsOf("blackFloatLeft"), BoundsOf("blackFloatRight"))
        : whiteHover ??= Rectangle.Union(BoundsOf("whiteFloatLeft"), BoundsOf("whiteFloatRight"));

    internal Rectangle BoundsOf(string name)
    {
        if (bounds.TryGetValue(name, out var result)) return result;
        Clip clip = config.animations[name];
        for (int i = 0; i < clip.frames.Length; ++i)
        {
            Rectangle ink = Get(name, clip.ImageIndex(i)).Ink;
            if (!ink.IsEmpty) result = result.IsEmpty ? ink : Rectangle.Union(result, ink);
        }
        return bounds[name] = result;
    }

    readonly Dictionary<(string Action, string Form), Rectangle> performanceBounds = new();

    Rectangle PerformanceBounds(string action, string form)
    {
        if (performanceBounds.TryGetValue((action, form), out var cached)) return cached;
        string[] stages = config.actions[action];
        Clip first = config.animations[stages[0]];
        int pad = first.sceneCanvas ? SceneLeft : 0, top = first.sceneCanvas ? SceneTop - first.sceneBelow : 0;
        Rectangle ink = BoundsOf(form + "Idle");
        ink.Offset(pad, top);
        foreach (string stage in stages)
        {
            var next = BoundsOf(stage);
            if (!next.IsEmpty) ink = Rectangle.Union(ink, next);
        }
        return performanceBounds[(action, form)] = ink;
    }

    // On XWayland the compositor can apply a move and a resize on different
    // frames. Keep the feet in a fixed viewport across the whole animation.
    internal Rectangle StableCrop(Pose pose, string form, SpriteFrame frame, bool mirrored)
    {
        // PetEffects already reserves space for the hat's entire flight.
        if (pose.Clip == "watchHat") return new Rectangle(0, 0, frame.Width, frame.Height);
        var ink = pose.Action == null ? BoundsOf(pose.Clip) : PerformanceBounds(pose.Action, form);
        if (mirrored) ink.X = frame.Width - ink.Right;
        if (!config.animations[pose.Clip].sceneCanvas && !mirrored)
        {
            // Keep walking, standing, waving and changing expression in the
            // same small window. The hand reaches one column past the body.
            var body = new Rectangle(0, 0, BodyWidth + 1, Height);
            ink = ink.IsEmpty ? body : Rectangle.Union(body, ink);
        }
        return ink.IsEmpty ? new Rectangle(0, 0, frame.Width, frame.Height) : ink;
    }

    // Choose one offset for the entire performance, including the standing pose during
    // fades. Only mirror if that reduces how far the pet has to move away from the edge.
    public (Point Offset, bool Mirrored) Layout(string action, string form, Point logical, Rectangle work, double scale)
    {
        if (action == null || config.EventFor(action) == null) return (Point.Empty, false);
        Clip first = config.animations[config.actions[action][0]];
        int pad = first.sceneCanvas ? SceneLeft : 0, top = first.sceneCanvas ? SceneTop - first.sceneBelow : 0;
        int width = first.sceneCanvas ? SceneWidth : Width;
        Rectangle ink = PerformanceBounds(action, form);

        int Px(int n) => (int)Math.Round(n * scale);
        static int Fit(int a, int b) => Math.Clamp(0, Math.Min(a, b), Math.Max(a, b));
        int left = work.Left - logical.X, right = work.Right - logical.X;
        int normal = Fit(left - Px(ink.Left - pad), right - Px(ink.Right - pad));
        int pivot = BodyWidth + pad;
        int flipped = Fit(left - Px(pivot - ink.Right), right - Px(pivot - ink.Left));
        bool mirror = Math.Abs(flipped) < Math.Abs(normal);
        int dx = mirror ? Px(pivot - width) + flipped : normal - Px(pad);
        int dy = Fit(work.Top - logical.Y - Px(ink.Top - top), work.Bottom - logical.Y - Px(ink.Bottom - top));
        return (new Point(dx, dy - Px(top)), mirror);
    }

    public void Dispose()
    {
        foreach (SpriteFrame frame in frames.Values) frame.Dispose();
        frames.Clear();
        knotSource?.Dispose();
        order.Clear();
        sources.Clear();
    }
}
