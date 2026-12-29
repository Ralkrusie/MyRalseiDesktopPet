using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        FlyingHat flyingHat;

        void UpdateFlyingHat(string clip, double now)
        {
            if (action != "put-on-hat" || clip != "watchHat") { CloseFlyingHat(); return; }
            int scale = saved.scale;
            if (flyingHat == null || flyingHat.PixelScale != scale)
            {
                CloseFlyingHat();
                flyingHat = new FlyingHat(root, scale, config.desktopOnly);
            }
            double duration = config.animations[clip].CycleSeconds(config.gameFramesPerSecond);
            double t = Math.Min(1, Math.Max(0, (now - animation.startedAt) / duration));
            // The cupboard scene eases across the screen, sways, then falls onto the brim.
            // Express the path in source pixels and bring it in from the open side at a wall.
            Rectangle work = WorkArea;
            Point brim = new Point(Left + 7 * scale, Top + 7 * scale);
            int rightSpace = (work.Right - brim.X - flyingHat.Width) / scale;
            int leftSpace = (brim.X - work.Left) / scale;
            int direction = rightSpace >= 64 || rightSpace >= leftSpace ? 1 : -1;
            int reach = Math.Min(58, Math.Max(0, direction > 0 ? rightSpace : leftSpace));
            int rise = Math.Min(42, Math.Max(0, (brim.Y - work.Top) / scale));
            double remaining = 1 - t;
            double drift = reach * remaining * remaining - Math.Sin(t * 7) * Math.Min(7, remaining * 28);
            Point location = new Point(brim.X + direction * (int)Math.Round(drift) * scale,
                brim.Y - (int)Math.Round(rise * (1 - t * t)) * scale);
            flyingHat.Draw(this, location, CurrentOpacity);
        }

        void CloseFlyingHat()
        {
            if (flyingHat == null) return;
            flyingHat.Dispose();
            flyingHat = null;
        }
    }

    // The original hat is a separate scene object. Its non-activating, click-through
    // window lets it fly above the pet without changing the pet's saved bounds.
    internal sealed class FlyingHat : ClickThroughSprite
    {
        public readonly int PixelScale;
        public FlyingHat(string root, int scale, bool desktopOnly) : base(LoadHat(root, scale), desktopOnly)
        {
            PixelScale = scale;
        }
        static Surface LoadHat(string root, int scale)
        {
            using (Bitmap hat = new Bitmap(Path.Combine(root, "assets", "sprites", "spr_ralsei_hat", "00.png")))
                return new Surface(hat, scale);
        }
    }

    internal class ClickThroughSprite : Form
    {
        Surface surface;
        bool needsRedraw;
        readonly bool desktopOnly;
        internal ClickThroughSprite(Surface surface, bool desktopOnly)
        {
            this.desktopOnly = desktopOnly;
            this.surface = surface;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = !desktopOnly;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = surface.PixelSize;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void WndProc(ref Message m)
        {
            if (!desktopOnly || !DesktopLayer.HandleMessage(ref m)) base.WndProc(ref m);
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x08000000 | 0x80; return cp; }
        }
        byte shownAlpha;
        internal void ReplaceSurface(Surface next)
        {
            surface.Dispose();
            surface = next;
            if (ClientSize != next.PixelSize) ClientSize = next.PixelSize;
            needsRedraw = true;
        }
        internal void AddObsSprite(ObsSnapshot snapshot)
        {
            if (Visible) snapshot.Add(Handle, surface, Location, shownAlpha);
        }
        internal bool ContainsInk(Point screen)
        {
            return Visible && surface.ContainsInk(screen.X - Left, screen.Y - Top);
        }
        public void Draw(Form owner, Point position, byte alpha)
        {
            if (!needsRedraw && Visible && Location == position && alpha == shownAlpha) return;
            Location = position;
            surface.Present(Handle, position, alpha);
            needsRedraw = false;
            shownAlpha = alpha;
            if (!Visible)
            {
                if (desktopOnly) DesktopLayer.Place(Handle, owner.Handle);
                Show(owner);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && surface != null) surface.Dispose();
            base.Dispose(disposing);
        }
    }
}
