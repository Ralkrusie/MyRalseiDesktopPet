using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        ClickThroughSprite snapPreview;
        int previewTint;
        Point? previewCursor;
        Point lastPreviewCursor;
        double lastPreviewProbe = double.NegativeInfinity;

        // Previewing and dropping use the same visible edge and corner clamping.
        // A preview never owns the host, and the drop always does a fresh hit test.
        WindowSupport FindSnapTarget(Point release, out Point position)
        {
            position = Point.Empty;
            if (config.desktopOnly || !saved.windowSnapEnabled || FollowingMouse || SwitchingForm || clickThrough)
                return null;
            var target = WindowSupport.Find(Feet, release, saved.scale, HangingHeight, IgnorePetWindow);
            return target != null && target.GetAnchor(saved.scale, HangingHeight, false, IgnorePetWindow, out position)
                == WindowSupport.AnchorState.Visible ? target : null;
        }

        void UpdateSnapPreview(Point cursor)
        {
            previewCursor = cursor;
            TickSnapPreview();
        }

        void TickSnapPreview()
        {
            if (!previewCursor.HasValue) return;
            if (closing || !Visible || !Capture || !clicks.Pressed || !clicks.Dragged ||
                pressButton != MouseButtons.Left || positionOnlyPress || windowSupport != null)
            {
                ClearSnapPreview();
                return;
            }
            // Check Shift even when the mouse stops. Keep the last drag point so
            // releasing Shift can restore the marker without a further mouse move.
            if (ScarfShiftDown())
            {
                HideSnapPreview();
                lastPreviewProbe = double.NegativeInfinity;
                return;
            }
            Point cursor = previewCursor.Value;
            double now = Now;
            // Bound native window enumeration independently of mouse polling rate.
            if (now - lastPreviewProbe < (cursor == lastPreviewCursor ? .12 : .025)) return;
            lastPreviewCursor = cursor;
            lastPreviewProbe = now;
            Point anchor;
            if (FindSnapTarget(cursor, out anchor) == null)
            {
                HideSnapPreview();
                return;
            }

            // The knot occupies columns 9..25 and rows 0..14 of the hanging pose.
            // Its centre line is seven art pixels from the left of this crop.
            int scale = saved.scale;
            int rgb = RainbowScarf.Paint(saved, now);
            if (rgb < 0) rgb = ElasticScarf ? SpringTint(0, 0) : OriginalPink;
            if (snapPreview == null || previewTint != rgb)
            {
                var pose = assets.Get("windowHangRight", config.animations["windowHangRight"].frames[0]);
                using (var crop = pose.Clone(new Rectangle(9, 0, 17, 15), PixelFormat.Format32bppArgb))
                using (var knot = ScarfRenderer.Tint(crop, rgb, 9))
                {
                    var surface = new Surface(knot, scale);
                    if (snapPreview == null) snapPreview = new ClickThroughSprite(surface, false);
                    else snapPreview.ReplaceSurface(surface);
                    previewTint = rgb;
                }
            }
            var location = new Point(anchor.X - 7 * scale, anchor.Y - AssetBank.Ground * scale);
            snapPreview.Draw(this, location, (byte)(CurrentOpacity * 3 / 5));
        }

        void HideSnapPreview()
        {
            if (snapPreview == null) return;
            snapPreview.Dispose();
            snapPreview = null;
        }

        void ClearSnapPreview()
        {
            previewCursor = null;
            lastPreviewProbe = double.NegativeInfinity;
            HideSnapPreview();
        }
    }
}
