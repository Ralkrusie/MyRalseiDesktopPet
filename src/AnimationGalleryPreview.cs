using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace RalseiPet
{
    // Borrow the composed images, including props, without touching a pet's
    // playback, random number generator, audio, or layered window.
    internal sealed class GalleryAnimation
    {
        internal readonly PetEvent Scene;
        internal readonly bool HasSound;
        ActionPlayback timeline;
        internal ActionPlayback Timeline
        {
            get { return timeline ?? (timeline = new ActionPlayback(config, stages, new Random(0), 0, actionId: Scene.action)); }
        }
        internal readonly Rectangle Bounds;
        readonly PetConfig config;
        readonly AssetBank assets;
        readonly string[] stages;
        readonly Bitmap idle;
        Bitmap poster;
        Rectangle posterBounds;

        internal GalleryAnimation(PetConfig config, AssetBank assets, PetEvent scene)
        {
            this.config = config;
            this.assets = assets;
            Scene = scene;
            stages = config.actions[scene.action];
            HasSound = stages.Any(id => config.animations[id].sound != null);
            string stance = scene.form + "Idle";
            idle = assets.Get(stance, config.animations[stance].frames[0]);
            // Fit the entire sequence once. Refitting each frame would move the
            // feet whenever a prop appears or a companion enters the shot.
            foreach (string id in stages)
            {
                Rectangle ink = assets.BoundsOf(id);
                if (!ink.IsEmpty) Bounds = Bounds.IsEmpty ? ink : Rectangle.Union(Bounds, ink);
            }
            Clip first = config.animations[stages[0]];
            if (stages.Any(id => config.animations[id].fadeInTicks > 0 || config.animations[id].fadeOutTicks > 0))
            {
                Rectangle rest = assets.BoundsOf(stance);
                if (first.sceneCanvas) rest.Offset(AssetBank.SceneLeft, AssetBank.SceneTop - first.sceneBelow);
                Bounds = Bounds.IsEmpty ? rest : Rectangle.Union(Bounds, rest);
            }
        }

        internal Bitmap Frame(AnimationSample sample, int mix, int paint, out bool owned)
        {
            Clip clip = config.animations[sample.clip];
            Bitmap frame = assets.Get(sample.clip, clip.ImageIndex(sample.sequenceIndex));
            Bitmap copy = mix == 16 ? assets.DyedCopy(frame, paint) :
                assets.BlendDyedScene(idle, frame, mix, clip.sceneBelow, paint);
            owned = copy != null;
            return copy ?? frame;
        }

        internal int Mix(AnimationSample sample, double time) { return Timeline.SceneMix(config, sample, time); }

        // Only visible rows need a poster. Prefer a prominent pose near the middle
        // of the action, then skip transparent frames instead of showing a blank.
        internal Bitmap Poster
        {
            get
            {
                if (poster != null) return poster;
                foreach (int index in Enumerable.Range(0, stages.Length).OrderByDescending(i => {
                    var r = assets.BoundsOf(stages[i]);
                    return r.Width * r.Height * (2 - Math.Abs((2.0 * i + 1) / stages.Length - 1));
                }))
                {
                    string id = stages[index];
                    Clip clip = config.animations[id];
                    Rectangle box = assets.BoundsOf(id);
                    if (box.IsEmpty) continue;
                    for (int n = 0; n < clip.frames.Length; n++)
                    {
                        int sequence = (clip.frames.Length / 2 + n) % clip.frames.Length;
                        Bitmap image = assets.Get(id, clip.ImageIndex(sequence));
                        int left = box.Right, right = box.Left, top = box.Bottom, bottom = box.Top;
                        for (int y = box.Top; y < box.Bottom; y++)
                            for (int x = box.Left; x < box.Right; x++)
                            {
                                if (image.GetPixel(x, y).A == 0) continue;
                                left = Math.Min(x, left); right = Math.Max(x + 1, right);
                                top = Math.Min(y, top); bottom = Math.Max(y + 1, bottom);
                            }
                        if (left >= right) continue;
                        posterBounds = Rectangle.FromLTRB(left, top, right, bottom);
                        return poster = image;
                    }
                }
                posterBounds = assets.BoundsOf(Scene.form + "Idle");
                return poster = idle;
            }
        }

        internal void DrawPoster(Graphics graphics, Rectangle box, int paint, bool preview = false)
        {
            Bitmap original = Poster;
            using (Bitmap copy = assets.DyedCopy(original, paint))
                DrawPixels(graphics, copy ?? original, preview ? Bounds : posterBounds, box);
        }

        internal static void DrawPixels(Graphics graphics, Bitmap image, Rectangle ink, Rectangle box)
        {
            if (ink.Width <= 0 || ink.Height <= 0 || box.Width <= 0 || box.Height <= 0) return;
            double zoom = Math.Min((double)box.Width / ink.Width, (double)box.Height / ink.Height);
            if (zoom >= 1) zoom = Math.Floor(zoom);
            int width = (int)Math.Round(ink.Width * zoom), height = (int)Math.Round(ink.Height * zoom);
            var placement = new Rectangle(box.Left + (box.Width - width) / 2, box.Top + (box.Height - height) / 2, width, height);
            var saved = graphics.Save();
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(image, placement, ink, GraphicsUnit.Pixel);
            graphics.Restore(saved);
        }
    }

    internal sealed class GalleryPreview : Control
    {
        readonly Timer timer = new Timer { Interval = 20 };
        readonly Stopwatch clock = new Stopwatch();
        GalleryAnimation current;
        Bitmap frame;
        AnimationSample previous;
        int previousMix, previousPaint;
        readonly Func<int> scarfPaint;
        bool ownsFrame;

        internal GalleryPreview(Func<int> scarfPaint)
        {
            this.scarfPaint = scarfPaint;
            Name = "preview";
            DoubleBuffered = true;
            ResizeRedraw = true;
            AccessibleName = "静音预览，点击重播";
            AccessibleRole = AccessibleRole.PushButton;
            BackColor = Color.FromArgb(224, 238, 228);
            ForeColor = Color.FromArgb(50, 91, 74);
            timer.Tick += delegate { Sample(); };
        }

        internal void SelectAnimation(GalleryAnimation animation)
        {
            if (current == animation) return;
            current = animation;
            Cursor = current == null ? Cursors.Default : Cursors.Hand;
            Replay();
        }

        void ReleaseFrame()
        {
            // Never dispose a borrowed frame from the shared asset bank.
            if (ownsFrame) frame.Dispose();
            ownsFrame = false;
            frame = null;
        }

        void Replay()
        {
            timer.Stop();
            ReleaseFrame();
            clock.Reset();
            if (current != null)
            {
                clock.Start();
                timer.Start();
                Sample();
            }
            Invalidate();
        }

        void Sample()
        {
            if (current == null) return;
            double time = clock.Elapsed.TotalSeconds;
            AnimationSample sample = current.Timeline.Sample(time);
            if (sample.complete)
            {
                timer.Stop();
                clock.Stop();
                ReleaseFrame();
                Invalidate();
                return;
            }
            int mix = current.Mix(sample, time), paint = scarfPaint();
            if (frame != null && previous.clip == sample.clip && previous.sequenceIndex == sample.sequenceIndex &&
                previousMix == mix && previousPaint == paint) return;
            ReleaseFrame();
            frame = current.Frame(sample, mix, paint, out ownsFrame);
            previousPaint = paint;
            previous = sample;
            previousMix = mix;
            Invalidate();
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Replay(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Replay(); e.SuppressKeyPress = true; }
            else base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const TextFormatFlags alignment = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            if (current == null)
            {
                TextRenderer.DrawText(e.Graphics, "暂无预览", Font, ClientRectangle, ForeColor, alignment);
                return;
            }
            int line = Font.Height;
            var box = new Rectangle(line, line / 2, Width - line * 2, Height - line * 2 - line / 2);
            if (frame == null) current.DrawPoster(e.Graphics, box, scarfPaint(), true);
            else GalleryAnimation.DrawPixels(e.Graphics, frame, current.Bounds, box);
            TextRenderer.DrawText(e.Graphics, "静音预览  ·  点击重播", Font,
                new Rectangle(0, Height - line * 2, Width, line * 2), ForeColor, alignment);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3));
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); ReleaseFrame(); }
            base.Dispose(disposing);
        }
    }
}
