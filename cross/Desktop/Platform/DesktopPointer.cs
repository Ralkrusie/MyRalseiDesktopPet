using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace RalseiPet;

// One per pet, owned by the UI thread. Only a real Win32 window needs a
// message callback. macOS and X11 handles are borrowed only during a call.
internal sealed class DesktopPointer : IDisposable
{
    private IntPtr display, root, setIgnoresMouseEvents;
    private bool localShape;
    private IntPtr shapeWindow;
    private Rectangle? lastInput;
    private WindowsInput windows;

    // A modifier can change while a held pointer stays still. Reuse the
    // existing X11 query so preview refreshes do not add server round-trips.
    bool xShift;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal bool ShiftDown(bool fallback)
    {
        if (!SupportsTracking || positionSource != null) return fallback;
        if (OperatingSystem.IsWindows()) return (GetAsyncKeyState(0x10) & 0x8000) != 0;
        if (OperatingSystem.IsMacOS()) return (Mac.CGEventSourceFlagsState(0) & (1UL << 17)) != 0;
        return xShift;
    }

    public bool IsWaylandSession => WaylandSession;
    internal static bool WaylandSession { get; } = OperatingSystem.IsLinux() &&
        (string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase) ||
         !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
         !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_SOCKET")));

    public bool SupportsTracking { get; private set; }
    public bool SupportsClickThrough { get; private set; }

    readonly Func<System.Drawing.Point?> positionSource;
    readonly Func<bool> lockSource;
    // Tests can drive real window and fleet logic without installing system hooks.
    internal DesktopPointer(Func<System.Drawing.Point?> position = null, Func<bool> locked = null)
    {
        positionSource = position;
        lockSource = locked;
        SupportsTracking = position != null;
    }

    public static DesktopPointer Open(Func<System.Drawing.Point?> position = null, Func<bool> locked = null)
    {
        var pointer = new DesktopPointer(position, locked);
        try
        {
            if (OperatingSystem.IsWindows())
                pointer.SupportsTracking = pointer.SupportsClickThrough = true;
            else if (OperatingSystem.IsMacOS())
            {
                pointer.SupportsTracking = true;
                pointer.setIgnoresMouseEvents = Mac.sel_registerName("setIgnoresMouseEvents:");
                pointer.SupportsClickThrough = pointer.setIgnoresMouseEvents != IntPtr.Zero;
            }
            else if (OperatingSystem.IsLinux())
            {
                pointer.display = X11.XOpenDisplay(IntPtr.Zero);
                if (pointer.display == IntPtr.Zero) return pointer;
                // XWayland can restrict input on our own X window. It cannot
                // reliably report the pointer outside X11, so never query it.
                if (!pointer.IsWaylandSession)
                {
                    pointer.root = X11.XDefaultRootWindow(pointer.display);
                    pointer.SupportsTracking = pointer.root != IntPtr.Zero;
                }
                bool shape =
                    X11.XShapeQueryExtension(pointer.display, out _, out _) != 0 &&
                    X11.XShapeQueryVersion(pointer.display, out int major, out int minor) != 0 &&
                    (major > 1 || (major == 1 && minor >= 1));
                pointer.localShape = pointer.IsWaylandSession && shape;
                pointer.SupportsClickThrough = !pointer.IsWaylandSession && shape;
            }
        }
        catch (Exception error) when (NativeUnavailable(error))
        {
            // Missing optional libXext should leave XQueryPointer usable.
            pointer.SupportsClickThrough = false;
        }
        return pointer;
    }

    public void Attach(Window host, Func<int, int, bool> hit, Action openMenu)
    {
        if (localShape && host.TryGetPlatformHandle() is { HandleDescriptor: "XID" } surface)
            shapeWindow = surface.Handle;
        if (!OperatingSystem.IsWindows() || !SupportsTracking || positionSource != null || windows != null) return;
        var handle = host.TryGetPlatformHandle();
        if (handle?.HandleDescriptor == "HWND" && handle.Handle != IntPtr.Zero)
            windows = new WindowsInput(host, handle.Handle, hit, openMenu);
    }

    // Only the input region follows the ink. Transparent padding outside the
    // old tight window must not intercept clicks on the underlying desktop.
    internal static Rectangle InputBounds(Rectangle ink, Rectangle crop, int scale) =>
        new((ink.X - crop.X) * scale, (ink.Y - crop.Y) * scale, ink.Width * scale, ink.Height * scale);

    internal void SetInputBounds(Rectangle ink, Rectangle crop, int scale)
    {
        if (shapeWindow == IntPtr.Zero || ink.IsEmpty) return;
        var rect = InputBounds(ink, crop, scale);
        if (lastInput == rect) return;
        var region = new X11.XRectangle
        {
            X = (short)rect.X, Y = (short)rect.Y, Width = (ushort)rect.Width, Height = (ushort)rect.Height
        };
        try
        {
            const int shapeInput = 2, shapeSet = 0, unsorted = 0;
            X11.XShapeCombineRectangles(display, shapeWindow, shapeInput, 0, 0, ref region, 1, shapeSet, unsorted);
            X11.XFlush(display);
            lastInput = rect;
        }
        catch (Exception e) when (NativeUnavailable(e)) { shapeWindow = IntPtr.Zero; }
    }

    public string SetHotkeys(string menu, string follow, Action openMenu, Action toggleFollow) =>
        windows?.SetHotkeys(menu, follow, openMenu, toggleFollow);

    public bool SetRightMenu(bool enabled) => windows?.SetRightMenu(enabled) ?? !enabled;

    public string ActiveMenu => windows?.ActiveMenu;

    public bool IsLocked(bool syncEnabled, double now) =>
        windows?.IsLocked(syncEnabled, now) ?? (syncEnabled && lockSource?.Invoke() == true);

    // Same desktop coordinates as Avalonia Window.Position. On Retina these
    // are points (the backing scale is irrelevant). X11 uses root pixels.
    public bool TryGetPosition(out int x, out int y)
    {
        x = y = 0;
        if (!SupportsTracking) return false;
        if (positionSource != null)
        {
            if (positionSource() is not System.Drawing.Point p) return false;
            x = p.X;
            y = p.Y;
            return true;
        }
        try
        {
            if (OperatingSystem.IsWindows()) return WindowsInput.TryGetPosition(out x, out y);
            if (OperatingSystem.IsMacOS())
            {
                // Quartz already uses the main display's top left as origin.
                IntPtr snapshot = Mac.CGEventCreate(IntPtr.Zero);
                if (snapshot == IntPtr.Zero) return false;
                try
                {
                    var point = Mac.CGEventGetLocation(snapshot);
                    x = (int)Math.Floor(point.X);
                    y = (int)Math.Floor(point.Y);
                    return true;
                }
                finally { Mac.CFRelease(snapshot); }
            }
            bool ok = X11.XQueryPointer(display, root, out _, out _, out x, out y, out _, out _, out uint mask) != 0;
            xShift = (mask & 1) != 0;
            return ok;
        }
        catch (Exception error) when (NativeUnavailable(error))
        {
            SupportsTracking = false;
            return false;
        }
    }

    // All buttons pass through. The caller must keep an independent way to
    // disable this mode (e.g. a tray menu) or only use it for empty margins.
    public bool TrySetClickThrough(IntPtr window, string handleDescriptor, bool enabled)
    {
        if (!SupportsClickThrough || window == IntPtr.Zero) return false;
        try
        {
            if (OperatingSystem.IsWindows())
                return handleDescriptor == "HWND" && WindowsInput.TrySetClickThrough(window, enabled);
            if (OperatingSystem.IsMacOS())
            {
                if (handleDescriptor != "NSWindow") return false;
                Mac.SendBool(window, setIgnoresMouseEvents, enabled);
            }
            else
            {
                if (handleDescriptor != "XID") return false;
                // SHAPE 1.1: an empty rectangle list discards all input.
                // A None mask restores the default, including future resizes.
                const int shapeInput = 2, shapeSet = 0, unsorted = 0;
                if (enabled)
                    X11.XShapeCombineRectangles(display, window, shapeInput, 0, 0, IntPtr.Zero, 0, shapeSet, unsorted);
                else
                    X11.XShapeCombineMask(display, window, shapeInput, 0, 0, IntPtr.Zero, shapeSet);
                X11.XSync(display, 0);
            }
            return true;
        }
        catch (Exception error) when (NativeUnavailable(error))
        {
            SupportsClickThrough = false;
            return false;
        }
    }

    public void Dispose()
    {
        windows?.Dispose();
        windows = null;
        shapeWindow = IntPtr.Zero;
        SupportsTracking = SupportsClickThrough = false;
        if (display == IntPtr.Zero) return;
        X11.XCloseDisplay(display);
        display = IntPtr.Zero;
    }

    private static bool NativeUnavailable(Exception error) =>
        error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    private static class Mac
    {
        private const string Quartz = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
        private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        private const string ObjC = "/usr/lib/libobjc.A.dylib";

        [StructLayout(LayoutKind.Sequential)]
        internal struct CGPoint { public double X, Y; }

        [DllImport(Quartz)] internal static extern ulong CGEventSourceFlagsState(int source);
        [DllImport(Quartz)] internal static extern IntPtr CGEventCreate(IntPtr source);
        [DllImport(Quartz)] internal static extern CGPoint CGEventGetLocation(IntPtr snapshot);
        [DllImport(Foundation)] internal static extern void CFRelease(IntPtr value);
        [DllImport(ObjC)] internal static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")]
        internal static extern void SendBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);
    }

    private static class X11
    {
        private const string Xlib = "libX11.so.6", Xext = "libXext.so.6";

        [DllImport(Xlib)] internal static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport(Xlib)] internal static extern int XCloseDisplay(IntPtr display);
        [DllImport(Xlib)] internal static extern IntPtr XDefaultRootWindow(IntPtr display);
        [DllImport(Xlib)] internal static extern int XSync(IntPtr display, int discard);
        [DllImport(Xlib)] internal static extern int XFlush(IntPtr display);
        [StructLayout(LayoutKind.Sequential)]
        internal struct XRectangle { internal short X, Y; internal ushort Width, Height; }
        [DllImport(Xext)] internal static extern void XShapeCombineRectangles(IntPtr display, IntPtr window,
            int kind, int x, int y, ref XRectangle rectangles, int nRectangles, int op, int ordering);
        [DllImport(Xlib)] internal static extern int XQueryPointer(IntPtr display, IntPtr window,
            out IntPtr root, out IntPtr child, out int rootX, out int rootY, out int x, out int y, out uint mask);
        [DllImport(Xext)] internal static extern int XShapeQueryExtension(IntPtr display, out int events, out int errors);
        [DllImport(Xext)] internal static extern int XShapeQueryVersion(IntPtr display, out int major, out int minor);
        [DllImport(Xext)] internal static extern void XShapeCombineRectangles(IntPtr display, IntPtr window,
            int kind, int x, int y, IntPtr rectangles, int count, int operation, int ordering);
        [DllImport(Xext)] internal static extern void XShapeCombineMask(IntPtr display, IntPtr window,
            int kind, int x, int y, IntPtr mask, int operation);
    }
}
