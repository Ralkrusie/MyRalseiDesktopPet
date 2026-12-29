using System;
using System.Drawing;
using System.Drawing.Imaging;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        bool eventMirrored;
        Surface displayedSurface;
        Point? pendingLogicalOrigin;
        Point eventOffset;
        // All movement and saves continue to use the original 64x48 window origin.
        Point LogicalLocation
        {
            get { return pendingLogicalOrigin ?? new Point(Left - eventOffset.X, Top - eventOffset.Y); }
            set
            {
                if (pendingLogicalOrigin.HasValue) pendingLogicalOrigin = value;
                else Location = new Point(value.X + eventOffset.X, value.Y + eventOffset.Y);
            }
        }

        static int FitOffset(int first, int last, int min, int max)
        {
            // If even the ink exceeds a tiny monitor, keep the nearest placement.
            int a = min - first, b = max - last;
            return Math.Max(Math.Min(a, b), Math.Min(0, Math.Max(a, b)));
        }

        void PrepareEventLayout(string name)
        {
            Point logical = LogicalLocation;
            bool mirror = false;
            Point offset = Point.Empty;
            bool falling = name == "window-fall" || name == "window-splat";
            if (falling || (name != null && config.EventFor(name) != null))
            {
                // Fit the whole fall once horizontally so a wider impact frame
                // cannot make the pet jump sideways against the work-area edge.
                string[] stages = falling ? WindowFallClips : config.actions[name];
                Clip first = config.animations[stages[0]];
                int pad = first.sceneCanvas ? AssetBank.SceneLeft : 0;
                int top = first.sceneCanvas ? AssetBank.SceneTop - first.sceneBelow : 0;
                int width = first.sceneCanvas ? AssetBank.SceneWidth : AssetBank.Width;
                int scale = saved.scale;
                Rectangle ink = Rectangle.Empty;
                foreach (string stage in stages)
                {
                    Rectangle r = assets.BoundsOf(stage);
                    if (!r.IsEmpty) ink = ink.IsEmpty ? r : Rectangle.Union(ink, r);
                }
                // A transition can also show the original standing pose.
                Rectangle idle = assets.BoundsOf(DisplayForm + "Idle");
                idle.Offset(pad, top);
                ink = ink.IsEmpty ? idle : Rectangle.Union(ink, idle);
                Rectangle work = WorkArea;
                int left = logical.X + (ink.Left - pad) * scale;
                int right = logical.X + (ink.Right - pad) * scale;
                int normalFit = FitOffset(left, right, work.Left, work.Right);
                int pivot = logical.X + (AssetBank.BodyWidth + pad) * scale;
                int mirrorFit = FitOffset(pivot - ink.Right * scale, pivot - ink.Left * scale, work.Left, work.Right);
                mirror = Math.Abs(mirrorFit) < Math.Abs(normalFit);
                offset.X = mirror ? (AssetBank.BodyWidth + pad - width) * scale + mirrorFit : -pad * scale + normalFit;
                int upper = logical.Y + (ink.Top - top) * scale, lower = logical.Y + (ink.Bottom - top) * scale;
                // Near the monitor top the taller airborne pose may have been
                // shifted down. The shorter impact must touch the actual ledge.
                int verticalFit = name == "window-splat" && StandingOnWindow ? 0 : FitOffset(upper, lower, work.Top, work.Bottom);
                offset.Y = -top * scale + verticalFit;
            }
            if (mirror == eventMirrored && offset == eventOffset) return;
            eventMirrored = mirror;
            eventOffset = offset;
            // UpdateLayeredWindow will swap the pixels and move the window together.
            // Moving it here would briefly display the previous pose 31 columns away.
            pendingLogicalOrigin = logical;
        }

        void PresentSurface(Surface surface, byte alpha)
        {
            Point destination = Location;
            if (pendingLogicalOrigin.HasValue)
            {
                Point logical = pendingLogicalOrigin.Value;
                destination = new Point(logical.X + eventOffset.X, logical.Y + eventOffset.Y);
            }
            surface.Present(Handle, destination, alpha);
            displayedSurface = surface;
            // A layered-window move can leave Control.Bounds at the preceding
            // location. Refresh before later frames, saves or hit tests read Left.
            if (pendingLogicalOrigin.HasValue) UpdateBounds();
            pendingLogicalOrigin = null;
        }

        string EventSurfaceKey(string clip, int frame)
        {
            return AssetBank.Key(clip, frame) + (eventMirrored ? ":mirror" : "");
        }

        Surface MakeEventSurface(Bitmap image)
        {
            if (!eventMirrored) return new Surface(image, saved.scale);
            using (Bitmap mirror = image.Clone(new Rectangle(0, 0, image.Width, image.Height), PixelFormat.Format32bppArgb))
            {
                mirror.RotateFlip(RotateFlipType.RotateNoneFlipX);
                return new Surface(mirror, saved.scale);
            }
        }
    }
}
