using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RalseiPet;

// Give the shared Win32 attachment code the same native work areas as WinForms.
internal readonly struct WindowsWorkArea
{
    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int size;
        public int left, top, right, bottom;
        public int workLeft, workTop, workRight, workBottom, flags;
    }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    internal Rectangle WorkingArea { get; }
    internal static WindowsWorkArea FromHandle(IntPtr hwnd) => new(MonitorFromWindow(hwnd, 2));
    internal static WindowsWorkArea FromPoint(Point p) => new(MonitorFromPoint(p, 2));

    WindowsWorkArea(IntPtr monitor)
    {
        var info = new MonitorInfo { size = Marshal.SizeOf<MonitorInfo>() };
        WorkingArea = GetMonitorInfo(monitor, ref info)
            ? Rectangle.FromLTRB(info.workLeft, info.workTop, info.workRight, info.workBottom) : Rectangle.Empty;
    }
}
