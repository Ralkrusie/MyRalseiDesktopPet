using System;
using System.Drawing;
using System.Runtime.InteropServices;
#if !NET
using System.Windows.Forms;
#endif

namespace RalseiPet
{
    // One instance on the primary window. Poll and WM_INPUT both run on its UI thread.
    internal sealed class CursorLockDetector
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Rect
        {
            public int left, top, right, bottom;
            public Rectangle Bounds { get { return Rectangle.FromLTRB(left, top, right, bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct CursorInfo
        {
            public int size, flags;
            public IntPtr cursor;
            public Point position;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct RawDevice
        {
            public ushort page, usage;
            public uint flags;
            public IntPtr target;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct RawMousePacket
        {
            public uint type, size;
            public IntPtr device, wParam;
            public ushort flags;
            public uint buttons, rawButtons;
            public int dx, dy;
            public uint extra;
        }
        [DllImport("user32.dll")] static extern bool GetClipCursor(out Rect clip);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(ref RawDevice device, uint count, uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr input, uint command,
            out RawMousePacket packet, ref uint size, uint headerSize);

#if NET
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        // SM_XVIRTUALSCREEN through SM_CYVIRTUALSCREEN. Origins may be negative.
        static Rectangle DesktopBounds
        {
            get { return new Rectangle(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); }
        }
#else
        static Rectangle DesktopBounds { get { return SystemInformation.VirtualScreen; } }
#endif

        static readonly int cursorInfoSize = Marshal.SizeOf(typeof(CursorInfo));
        static readonly uint deviceSize = (uint)Marshal.SizeOf(typeof(RawDevice));
        static readonly uint packetSize = (uint)Marshal.SizeOf(typeof(RawMousePacket));
        static readonly uint headerSize = (uint)(8 + 2 * IntPtr.Size);
        readonly CursorLockEvidence evidence = new CursorLockEvidence();
        bool registered, locked;
        double nextPoll, nextRegistrationAttempt;
        long dx, dy;
        bool SignificantMotion { get { return Math.Abs(dx) >= 12 || Math.Abs(dy) >= 12; } }

        internal void ObserveRawMouse(IntPtr input)
        {
            if (!registered || SignificantMotion) return;
            RawMousePacket packet;
            uint size = packetSize;
            const uint readInput = 0x10000003;
            if (GetRawInputData(input, readInput, out packet, ref size, headerSize) != packetSize ||
                packet.type != 0 || (packet.flags & 1) != 0) return;
            dx += packet.dx;
            dy += packet.dy;
        }

        internal bool Poll(IntPtr window, double now)
        {
            if (now < nextPoll) return locked;
            nextPoll = now + .075;
            var info = new CursorInfo { size = cursorInfoSize };
            IntPtr foreground = GetForegroundWindow();
            Rect clip, client;
            Point origin = Point.Empty;
            if (foreground == IntPtr.Zero || !GetClipCursor(out clip) || !GetCursorInfo(ref info) ||
                !GetClientRect(foreground, out client) || !ClientToScreen(foreground, ref origin) ||
                (info.flags & 2) != 0) // Touch or pen suppressed the cursor.
            {
                evidence.Clear();
                locked = false;
            }
            else
            {
                Rectangle bounds = client.Bounds;
                bounds.Offset(origin);
                bool hidden = (info.flags & 1) == 0 || info.cursor == IntPtr.Zero;
                locked = evidence.Sample(now, foreground, clip.Bounds, DesktopBounds,
                    bounds, hidden, info.position, SignificantMotion);
            }
            dx = dy = 0;
            UpdateRegistration(evidence.NeedsMotion, window, now);
            return locked;
        }

        void UpdateRegistration(bool needed, IntPtr window, double now)
        {
            if (needed == registered || (needed && now < nextRegistrationAttempt)) return;
            // RIDEV_INPUTSINK leaves the foreground game's input delivery intact.
            var device = new RawDevice { page = 1, usage = 2, flags = needed ? 0x100u : 1u,
                target = needed ? window : IntPtr.Zero };
            if (RegisterRawInputDevices(ref device, 1, deviceSize)) registered = needed;
            else if (needed) nextRegistrationAttempt = now + 2;
        }

        internal void Reset()
        {
            UpdateRegistration(false, IntPtr.Zero, 0);
            evidence.Clear();
            locked = false;
            dx = dy = 0;
            nextPoll = nextRegistrationAttempt = 0;
        }
    }

    internal sealed class CursorLockEvidence
    {
        const double RecenterGrace = .4;
        IntPtr previousWindow;
        Rectangle previousClip;
        bool previouslyHidden, confirmed;
        Point anchor;
        double anchorSince, lastNearAnchor, lastMotion;
        internal bool NeedsMotion { get; private set; }

        internal void Clear()
        {
            previousWindow = IntPtr.Zero;
            NeedsMotion = confirmed = false;
        }

        static bool Near(Point a, Point b, int radius)
        {
            return Math.Abs(a.X - b.X) <= radius && Math.Abs(a.Y - b.Y) <= radius;
        }

        internal bool Sample(double now, IntPtr window, Rectangle clip, Rectangle desktop, Rectangle client,
            bool hidden, Point cursor, bool moved)
        {
            if (clip.Width >= 0 && clip.Width <= 4 && clip.Height >= 0 && clip.Height <= 4)
            {
                Clear();
                return true;
            }

            Point center = new Point(client.X + client.Width / 2, client.Y + client.Height / 2);
            bool centered = Near(cursor, center, hidden ? 10 : 2);
            bool near = Near(cursor, anchor, hidden ? 10 : 2);
            bool sameContext = previousWindow == window && previousClip == clip;
            bool recentlyNear = now - lastNearAnchor <= RecenterGrace;
            bool clientClipped = clip == client && clip != desktop;
            // Moving a pet out of hit testing can let the game hide the cursor again.
            // The opposite change is how the game exposes its menus.
            bool sameCapture = sameContext && (previouslyHidden == hidden || (hidden && confirmed && (near || recentlyNear)));
            Rectangle interior = Rectangle.Intersect(client, clip);
            interior.Inflate(-4, -4);
            // A freely moving pointer can stop against the edge even as raw deltas continue.
            if (!interior.Contains(cursor) || (!hidden && !centered && !clientClipped))
            {
                if (sameCapture && recentlyNear) return confirmed;
                Clear();
                return false;
            }

            previousWindow = window;
            previouslyHidden = hidden;
            previousClip = clip;
            if (!sameCapture || (!near && !recentlyNear))
            {
                anchor = centered ? center : cursor;
                anchorSince = lastNearAnchor = now;
                lastMotion = double.NegativeInfinity;
                confirmed = false;
                near = true;
                moved = false;
            }
            // GLFW confines to its client area and parks at its center. On a single
            // fullscreen monitor the default clip looks identical, so require motion there.
            bool confinedCenter = hidden && clientClipped && centered;
            if (near)
            {
                lastNearAnchor = now;
                if (confinedCenter && now - anchorSince >= .225) confirmed = true;
                if (moved)
                {
                    if (now - lastMotion <= .75) confirmed = true;
                    lastMotion = now;
                }
            }
            NeedsMotion = !confirmed && !confinedCenter && (hidden || centered || (near && now - anchorSince >= .15));
            return confirmed;
        }
    }
}
