using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
#if !NET
using System.Windows.Forms;
#else
using Screen = RalseiPet.WindowsWorkArea;
#endif

namespace RalseiPet
{
    // Session-only attachment. The feet and the visible frame are both in screen pixels.
    internal sealed class WindowSupport
    {
        const int ExtendedFrameBounds = 9, Cloaked = 14;
        const int ExStyle = -20, Topmost = 0x8, ToolWindow = 0x80, NoActivate = 0x08000000, Transparent = 0x20;
        const uint RootWindow = 2;
        // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER | ASYNCWINDOWPOS.
        // A slow application on another input queue must not block the pet's UI.
        const uint ReorderOnly = 0x1 | 0x2 | 0x10 | 0x200 | 0x4000;

        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int left, top, right, bottom;
            public bool Contains(Point p) { return p.X >= left && p.X < right && p.Y >= top && p.Y < bottom; }
        }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr window, StringBuilder name, int count);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect rect, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        readonly IntPtr window;
        readonly uint thread, process;
        internal IntPtr Host { get { return window; } }
        internal uint HostThread { get { return thread; } }
        internal readonly bool Standing;
        double fraction;
        Point probe;
        bool? topmostBeforePin;
        IntPtr lastAbove;

        WindowSupport(IntPtr window, int x, Rect frame, bool standing = false)
        {
            this.window = window;
            Standing = standing;
            thread = GetWindowThreadProcessId(window, out process);
            fraction = (double)(x - frame.left) / (frame.right - frame.left);
        }

        bool IsCurrent()
        {
            uint owner;
            return thread != 0 && GetWindowThreadProcessId(window, out owner) == thread && owner == process;
        }

        internal bool IsTopmost { get { return (Native.GetWindowLong(window, ExStyle) & Topmost) != 0; } }
        internal bool PinsWindow { get { return topmostBeforePin.HasValue; } }
        internal bool SameHost(WindowSupport other)
        {
            return other != null && window == other.window && thread == other.thread && process == other.process;
        }

        internal void SetPinned(bool enabled, WindowSupport otherPin)
        {
            if (Standing || enabled == PinsWindow) return;
            if (enabled)
            {
                if (!IsCurrent()) return;
                // All requests on the same host inherit the state from before the first one.
                // A new request also raises an already pinned host without activating it.
                bool original = otherPin == null ? IsTopmost : otherPin.topmostBeforePin.Value;
                if (Native.SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, ReorderOnly))
                    topmostBeforePin = original;
            }
            else
            {
                bool restore = otherPin == null && !topmostBeforePin.Value;
                topmostBeforePin = null;
                // Do not skip the restore if an asynchronous raise is still queued.
                if (restore && IsCurrent())
                    Native.SetWindowPos(window, new IntPtr(-2), 0, 0, 0, 0, ReorderOnly);
            }
        }

        internal IntPtr VisibleTopmostHost
        {
            get { return IsCurrent() && IsTopmost && IsWindowVisible(window) && !IsIconic(window) ? window : IntPtr.Zero; }
        }

        internal bool PinnedOrderChanged()
        {
            if (!PinsWindow) return false;
            // A host can raise itself without activating or moving. Sample just
            // its neighbour to avoid enumerating every window on each tick.
            IntPtr above = Native.GetWindow(window, 3 /* GW_HWNDPREV */);
            if (above == lastAbove) return false;
            lastAbove = above;
            return true;
        }

        internal static void KeepAbove(ICollection<IntPtr> overlays, HashSet<IntPtr> hosts)
        {
            if (overlays.Count == 0 || hosts.Count == 0) return;
            // Snapshot the current order before moving anything. Only pets below
            // the frontmost host need repair, in their existing front-to-back order.
            IntPtr previous = IntPtr.Zero;
            List<IntPtr> covered = null;
            int remaining = overlays.Count;
            Native.EnumWindows(delegate(IntPtr handle, IntPtr unused) {
                if (overlays.Contains(handle))
                {
                    if (covered != null) covered.Add(handle);
                    remaining--;
                }
                if (covered == null)
                {
                    if (hosts.Contains(handle)) covered = new List<IntPtr>();
                    else previous = handle;
                }
                return remaining > 0;
            }, IntPtr.Zero);
            if (covered == null || covered.Count == 0) return;
            // Keep unrelated topmost windows and menus in front. Never activate
            // a pet or change the relative order of the applications underneath.
            if (previous == IntPtr.Zero || (Native.GetWindowLong(previous, ExStyle) & Topmost) == 0)
                previous = new IntPtr(-1);
            foreach (IntPtr overlay in covered)
                if (Native.SetWindowPos(overlay, previous, 0, 0, 0, 0, ReorderOnly)) previous = overlay;
        }

        static bool VisibleFrame(IntPtr handle, out Rect frame)
        {
            // GetWindowRect can include invisible resize borders. DWM can be unavailable
            // for a newly created window or on an inactive desktop.
            if (DwmGetWindowAttribute(handle, ExtendedFrameBounds, out frame, 16) != 0 ||
                frame.right <= frame.left || frame.bottom <= frame.top)
            {
                if (!GetWindowRect(handle, out frame)) return false;
            }
            // A maximized window's resize border can sit outside the monitor.
            if (IsZoomed(handle))
            {
                Rectangle work = Screen.FromHandle(handle).WorkingArea;
                frame.top = Math.Max(frame.top, work.Top);
                frame.left = Math.Max(frame.left, work.Left);
                frame.right = Math.Min(frame.right, work.Right);
            }
            int hidden;
            return frame.right > frame.left && frame.bottom > frame.top &&
                (DwmGetWindowAttribute(handle, Cloaked, out hidden, 4) != 0 || hidden == 0);
        }

        static bool CanAttach(IntPtr handle)
        {
            return IsWindowVisible(handle) && !IsIconic(handle) &&
                (Native.GetWindowLong(handle, ExStyle) & (ToolWindow | NoActivate | Transparent)) == 0;
        }

        static bool DesktopSurface(IntPtr handle)
        {
            var name = new StringBuilder(64);
            GetClassName(handle, name, name.Capacity);
            switch (name.ToString())
            {
                case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                    return true;
                default: return false;
            }
        }

        internal static WindowSupport Find(Point feet, Point release, int scale, int hangDrop, Predicate<IntPtr> ignore)
        {
            if (scale <= 0 || hangDrop <= 0) return null;
            WindowSupport result = null;
            int nearest = int.MaxValue;
            int margin = Math.Max(20, 6 * scale);
            // Test the body, not the larger transparent animation canvas. Either the
            // pointer or the body must actually overlap the horizontal span of the edge.
            int left = feet.X - AssetBank.Center * scale;
            int right = left + AssetBank.BodyWidth * scale;
            int top = feet.Y - AssetBank.Ground * scale;
            Native.EnumWindows(delegate(IntPtr handle, IntPtr unused) {
                Rect frame;
                if (!CanAttach(handle) || (ignore != null && ignore(handle)) ||
                    !GetWindowRect(handle, out frame) || frame.top > Math.Max(feet.Y, release.Y) + margin ||
                    frame.bottom < Math.Min(top, release.Y) - margin ||
                    frame.right <= Math.Min(left, release.X) || frame.left > Math.Max(right - 1, release.X) ||
                    !VisibleFrame(handle, out frame)) return true;

                int distance = Math.Abs(release.Y - frame.top);
                bool pointer = distance <= margin && release.X >= frame.left && release.X < frame.right;
                bool body = frame.top >= top - margin && frame.top <= feet.Y + margin &&
                    left < frame.right && right > frame.left;
                if ((!pointer && !body) || DesktopSurface(handle)) return true;

                // A deliberate pointer drop wins over a nearby edge crossed by the
                // sprite. Break ties in the order Windows enumerates the windows.
                int x = Math.Max(frame.left, Math.Min(body ? feet.X : release.X, frame.right - 1));
                if (!pointer) distance = margin + 1 + Math.Abs(feet.Y - hangDrop - frame.top) + Math.Abs(x - feet.X);
                if (distance >= nearest) return true;
                var candidate = new WindowSupport(handle, x, frame);
                Point landing;
                if (candidate.thread == 0 || !candidate.Place(frame, scale, hangDrop, out landing) ||
                    !candidate.IsExposed(ignore)) return true;
                // Clamping the body away from a corner must not move a drop
                // through an occluder onto a different, exposed part of the edge.
                int contact = pointer ? release.X : x;
                if (contact != landing.X && !candidate.ExposedAt(new Point(contact, candidate.probe.Y), ignore))
                    return true;
                nearest = distance;
                result = candidate;
                return nearest != 0;
            }, IntPtr.Zero);
            return result;
        }

        internal enum AnchorState { Closed, Hidden, Unavailable, Visible }

        // Sweep the feet from the last presented position to the next one.
        // Native enumeration is in z-order, which need not be the order of
        // contact. Unlike a deliberate drag, a fall has no snap margin.
        internal static WindowSupport FindLanding(Point from, int nextY, int scale,
            Predicate<IntPtr> ignore, out int landingY)
        {
            WindowSupport result = null;
            int nearest = nextY;
            Native.EnumWindows(delegate(IntPtr handle, IntPtr unused) {
                Rect frame;
                // Cheap rejection before asking DWM for the visible border.
                if (!IsWindowVisible(handle) || IsIconic(handle) || !GetWindowRect(handle, out frame) ||
                    frame.top > nearest || frame.bottom <= from.Y || from.X < frame.left || from.X >= frame.right ||
                    (Native.GetWindowLong(handle, ExStyle) & (ToolWindow | NoActivate | Transparent)) != 0 ||
                    (ignore != null && ignore(handle)) || !VisibleFrame(handle, out frame)) return true;
                if (frame.top < from.Y || frame.top > nearest || (result != null && frame.top == nearest) ||
                    from.X < frame.left || from.X >= frame.right || DesktopSurface(handle)) return true;

                var candidate = new WindowSupport(handle, from.X, frame, standing: true);
                Point contact;
                if (candidate.thread == 0 || !candidate.Place(frame, scale, 0, out contact) ||
                    !candidate.IsExposed(ignore)) return true;
                nearest = contact.Y;
                result = candidate;
                return nearest > from.Y;
            }, IntPtr.Zero);
            landingY = nearest;
            return result;
        }

        // An unusable position is temporary. Only a destroyed or reused HWND
        // invalidates the binding and its relative position on the original host.
        internal AnchorState GetAnchor(int scale, int hangDrop, bool checkExposure, Predicate<IntPtr> ignore, out Point feet)
        {
            feet = Point.Empty;
            Rect frame;
            if (!IsCurrent()) return AnchorState.Closed;
            if (!CanAttach(window)) return AnchorState.Hidden;
            // A moving edge may briefly be outside the work area or race a hit test.
            // Unlike minimization or a hidden host, this needs a second look.
            if (!VisibleFrame(window, out frame) || !Place(frame, scale, hangDrop, out feet) ||
                (checkExposure && !IsExposed(ignore))) return AnchorState.Unavailable;
            return AnchorState.Visible;
        }

        // Keep the existing pin and host identity while moving the grip. Only
        // commit a new relative position when that part of the edge is visible.
        internal bool TrySlide(int x, int scale, int hangDrop, Predicate<IntPtr> ignore, out Point feet, bool clamp = false)
        {
            feet = Point.Empty;
            Rect frame;
            if (Standing || !IsCurrent() || !CanAttach(window) || !VisibleFrame(window, out frame)) return false;
            if (clamp) x = Math.Max(frame.left, Math.Min(frame.right - 1, x));
            if (x < frame.left || x >= frame.right || !PlaceAt(frame, x, scale, hangDrop, out feet) ||
                !IsExposed(ignore) || (!clamp && feet.X != x && !ExposedAt(new Point(x, probe.Y), ignore))) return false;
            fraction = (double)(feet.X - frame.left) / (frame.right - frame.left);
            return true;
        }

        bool Place(Rect frame, int scale, int hangDrop, out Point feet)
        {
            int x = Math.Min(frame.right - 1, frame.left + (int)Math.Round((frame.right - frame.left) * fraction));
            return PlaceAt(frame, x, scale, hangDrop, out feet);
        }

        bool PlaceAt(Rect frame, int x, int scale, int hangDrop, out Point feet)
        {
            feet = Point.Empty;
            var edge = new Point(x, frame.top);
            Rectangle work = Screen.FromPoint(edge).WorkingArea;
            if (Standing)
            {
                // Align the soles with the frame, including near its corners.
                // Never move the landing sideways to make a different edge fit.
                if (!work.Contains(edge) || Walking.Fit(edge, work, scale) != edge) return false;
                feet = edge;
                probe = new Point(x, Math.Min(frame.bottom - 1, frame.top + 1));
                return true;
            }
            // The knot straddles the edge when there is space. At the monitor top
            // align its first row instead. A pressed foot is one pixel lower.
            int y = Math.Max(frame.top + hangDrop, work.Top + AssetBank.Ground * scale);
            if (!work.Contains(edge) || y + scale > work.Bottom)
                return false;

            // Keep the body on screen, allowing it to overhang a narrow host.
            int left = AssetBank.Center * scale, right = 22 * scale;
            int minX = Math.Max(work.Left + left, frame.left);
            int maxX = Math.Min(work.Right - right, frame.right - 1);
            if (minX > maxX) return false;
            int insetLeft = Math.Max(minX, frame.left + left);
            int insetRight = Math.Min(maxX, frame.right - right);
            if (insetLeft <= insetRight)
            {
                minX = insetLeft;
                maxX = insetRight;
            }
            x = Math.Max(minX, Math.Min(x, maxX));
            feet = new Point(x, y);
            probe = new Point(x, Math.Min(frame.bottom - 1, frame.top + 1));
            return true;
        }

        // Sample inside the current edge less often than we update position.
        // A large animation or another pet can cover this pixel.
        bool IsExposed(Predicate<IntPtr> ignore)
        {
            return IsWindowVisible(window) && !IsIconic(window) && ExposedAt(probe, ignore);
        }

        bool ExposedAt(Point probe, Predicate<IntPtr> ignore)
        {
            IntPtr hit = Native.WindowFromPoint(new Native.Point(probe.X, probe.Y));
            IntPtr root = Native.GetAncestor(hit, RootWindow);
            if (root == window) return true;

            // Hit-testing can return an ignored pet, an invisible resize border
            // or a window behind a disabled host. Check the actual stack in those
            // cases, stopping at the first obstruction or the target.
            bool exposed = false;
            Native.EnumWindows(delegate(IntPtr handle, IntPtr unused) {
                if (handle == window) { exposed = true; return false; }
                Rect r;
                if (!IsWindowVisible(handle) || IsIconic(handle) || !GetWindowRect(handle, out r) ||
                    !r.Contains(probe) || (ignore != null && ignore(handle)) ||
                    (Native.GetWindowLong(handle, ExStyle) & Transparent) != 0) return true;
                return !VisibleFrame(handle, out r) || !r.Contains(probe);
            }, IntPtr.Zero);
            return exposed;
        }
    }
}
