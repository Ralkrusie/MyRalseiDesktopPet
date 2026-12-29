using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RalseiPet
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Point { public int x, y; public Point(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] internal struct Size { public int cx, cy; public Size(int w, int h) { cx = w; cy = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] internal struct Blend { public byte operation, flags, alpha, format; }
        [StructLayout(LayoutKind.Sequential)] internal struct BitmapInfo
        {
            public uint size; public int width, height; public ushort planes, bitCount;
            public uint compression, imageSize; public int xPels, yPels; public uint used, important;
        }
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dc, ref Point dest, ref Size size, IntPtr source, ref Point origin, int colorKey, ref Blend blend, int flags);
        [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessageTimeout(IntPtr hwnd, int msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        internal delegate bool EnumWindowProc(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowProc callback, IntPtr parameter);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern int SetWindowLong(IntPtr hwnd, int index, int style);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] internal static extern IntPtr GetDesktopWindow();
        internal delegate IntPtr MouseHook(int code, IntPtr message, IntPtr info);
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr SetWindowsHookEx(int kind, MouseHook hook, IntPtr module, uint thread);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr info);
    }

#if !NET
    internal sealed class Surface : IDisposable
    {
        IntPtr dc, bitmap, previous, bits;
        readonly int width, height;
        readonly int scale;
        readonly bool[] ink;
        readonly Func<int, int, bool> customInk;
        internal string SharedKey;
        internal int CacheOwners;
        public readonly int inkLeft, inkRight; // Window pixels, right edge exclusive.
        public Surface(Bitmap frame, int scale)
        {
            width = frame.Width * scale; height = frame.Height * scale;
            this.scale = scale;
            ink = new bool[frame.Width * frame.Height];
            byte[] pixels = AssetBank.ScalePixels(frame, scale);
            inkLeft = width;
            for (int y = 0; y < height; y += scale)
                for (int x = 0; x < width; x += scale)
                    if (pixels[(y * width + x) * 4 + 3] != 0)
                    {
                        ink[(y / scale) * frame.Width + x / scale] = true;
                        inkLeft = Math.Min(inkLeft, x);
                        inkRight = Math.Max(inkRight, x + scale);
                    }
            Upload(pixels, null);
        }

        // Dynamic frames can include non-interactive decoration and sub-tile
        // offsets. The caller supplies premultiplied pixels and the body mask.
        internal Surface(int width, int height, int[] pixels, int left, int right, Func<int, int, bool> hit)
        {
            this.width = width; this.height = height;
            inkLeft = left; inkRight = right; customInk = hit;
            Upload(null, pixels);
        }

        void Upload(byte[] bytes, int[] pixels)
        {
            try
            {
                dc = Native.CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) throw new Win32Exception();
                Native.BitmapInfo info = new Native.BitmapInfo { size = 40, width = width, height = -height, planes = 1, bitCount = 32 };
                bitmap = Native.CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (bitmap == IntPtr.Zero) throw new Win32Exception();
                if (bytes != null) Marshal.Copy(bytes, 0, bits, bytes.Length);
                else Marshal.Copy(pixels, 0, bits, width * height);
                previous = Native.SelectObject(dc, bitmap);
            }
            catch { Dispose(); throw; }
        }
        public bool ContainsInk(int x, int y)
        {
            if (x < 0 || x >= width || y < 0 || y >= height) return false;
            return customInk != null ? customInk(x, y) : ink[(y / scale) * (width / scale) + x / scale];
        }
        static int nextFrameId;
        internal readonly int FrameId = System.Threading.Interlocked.Increment(ref nextFrameId);
        string obsPng;
        internal string ObsPng()
        {
            if (obsPng == null)
            {
                using (var image = new Bitmap(width, height, width * 4, System.Drawing.Imaging.PixelFormat.Format32bppPArgb, bits))
                using (var stream = new System.IO.MemoryStream())
                {
                    image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                    obsPng = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
                }
            }
            return obsPng;
        }
        internal System.Drawing.Size PixelSize { get { return new System.Drawing.Size(width, height); } }
        public void Present(IntPtr hwnd, System.Drawing.Point location, byte alpha = 255)
        {
            Native.Point dest = new Native.Point(location.X, location.Y), origin = new Native.Point(0, 0);
            Native.Size size = new Native.Size(width, height);
            Native.Blend blend = new Native.Blend { alpha = alpha, format = 1 };
            if (!Native.UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dest, ref size, dc, ref origin, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        public void Dispose()
        {
            if (dc != IntPtr.Zero && previous != IntPtr.Zero) Native.SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            dc = bitmap = previous = IntPtr.Zero;
        }
    }
#endif
}
