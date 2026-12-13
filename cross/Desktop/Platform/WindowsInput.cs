using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RalseiPet;

// All windows and hook callbacks run on the Avalonia UI thread. Only the
// primary pet registers shortcuts and consumes relative motion for lock detection.
internal sealed class WindowsInput : IDisposable
{
    readonly Window window;
    readonly IntPtr hwnd;
    readonly Func<int, int, bool> hit;
    readonly Action openMenu;
    readonly WindowsHotkeys hotkeys;
    CursorLockDetector detector;
    bool disposed;

    public WindowsInput(Window window, IntPtr hwnd, Func<int, int, bool> hit, Action openMenu)
    {
        this.window = window;
        this.hwnd = hwnd;
        this.hit = hit;
        this.openMenu = openMenu;
        const uint noRepeat = 0x4000;
        hotkeys = new WindowsHotkeys(
            (id, key) => RegisterHotKey(hwnd, id, key.Mask | noRepeat, key.Key),
            id => UnregisterHotKey(hwnd, id));
        Win32Properties.AddWndProcHookCallback(window, OnMessage);
    }

    public static bool TryGetPosition(out int x, out int y)
    {
        bool ok = GetCursorPos(out var point);
        x = point.X;
        y = point.Y;
        return ok;
    }

    // DISPLAY numbers in old OBS shortcuts need not match Avalonia's screen order.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size;
        public Rectangle Monitor, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    internal static string DisplayNumber(Avalonia.PixelRect bounds)
    {
        var center = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        const string prefix = @"\\.\DISPLAY";
        return GetMonitorInfo(MonitorFromPoint(center, 0), ref info) &&
            info.Device.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? info.Device.Substring(prefix.Length) : null;
    }

    public static bool TrySetClickThrough(IntPtr handle, bool enabled)
    {
        const int exStyle = -20, transparent = 0x20, layered = 0x80000;
        int style = GetWindowLong(handle, exStyle);
        if (style == 0 && Marshal.GetLastPInvokeError() != 0) return false;
        // WS_EX_TRANSPARENT by itself does not guarantee click-through to
        // other processes. Keep Avalonia's existing alpha if already layered.
        int next = enabled ? style | transparent | layered : style & ~transparent;
        if (next == style) return true;
        if (SetWindowLong(handle, exStyle, next) == 0 && Marshal.GetLastPInvokeError() != 0) return false;
        if (enabled && (style & layered) == 0 && !SetLayeredWindowAttributes(handle, 0, 255, 2))
        {
            SetWindowLong(handle, exStyle, style);
            return false;
        }
        return (GetWindowLong(handle, exStyle) & transparent) == (next & transparent);
    }

    public string SetHotkeys(string menu, string follow, Action open, Action toggle) =>
        disposed ? null : hotkeys.Update(menu, follow, open, toggle);

    public string ActiveMenu => hotkeys.ActiveMenu;

    public bool IsLocked(bool enabled, double now)
    {
        if (enabled && !disposed) return (detector ??= new CursorLockDetector()).Poll(hwnd, now);
        detector?.Reset();
        detector = null;
        return false;
    }

    IntPtr OnMessage(IntPtr handle, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const uint rawInput = 0xff, hotkey = 0x312, destroy = 2;
        if (msg == rawInput) detector?.ObserveRawMouse(lParam); // Windows still needs default processing.
        if (msg == hotkey && hotkeys.Lookup((int)wParam) is Action callback)
        {
            handled = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (!disposed && callback == hotkeys.Lookup((int)wParam)) callback();
            });
        }
        if (msg == destroy) Dispose();
        return IntPtr.Zero;
    }

    // Use a single hook only while at least one following pet passes clicks.
    // Without one, both mouse buttons pass to the underlying application.
    static readonly Dictionary<IntPtr, WindowsInput> targets = new();
    static readonly MouseHook hookCallback = OnMouse;
    static IntPtr hook;
    static RightMenuRegistration pressed;
    RightMenuRegistration registration;

    // A press and its posted callback belong to one continuous registration.
    // Re-enabling the menu after a game capture must not revive old clicks.
    internal sealed class RightMenuRegistration(Action open)
    {
        public void Cancel() => open = null;
        public void Invoke() => open?.Invoke();
    }

    public bool SetRightMenu(bool enabled)
    {
        if (enabled && !disposed)
        {
            if (hook == IntPtr.Zero) hook = SetWindowsHookEx(14, hookCallback, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) return false;
            registration ??= new RightMenuRegistration(openMenu);
            targets[hwnd] = this;
            return true;
        }
        registration?.Cancel();
        registration = null;
        targets.Remove(hwnd);
        ReleaseIfIdle();
        return !enabled;
    }

    static void ReleaseIfIdle()
    {
        if (hook == IntPtr.Zero || targets.Count != 0 || pressed != null) return;
        UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    static WindowsInput TargetAt(Point p)
    {
        // WindowFromPoint skips click-through windows. Walk from the top down
        // only as far as the real recipient, so covered pets never steal clicks.
        var recipient = GetAncestor(WindowFromPoint(p), 2);
        var current = GetTopWindow(IntPtr.Zero);
        for (int i = 0; i < 1024 && current != IntPtr.Zero; ++i, current = GetWindow(current, 2))
        {
            if (targets.TryGetValue(current, out var input) && !input.disposed &&
                input.window.IsVisible && input.window.IsEnabled && input.window.ContextMenu?.IsOpen != true &&
                input.hit(p.X, p.Y)) return input;
            if (current == recipient) break;
        }
        return null;
    }

    static IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        const int rightDown = 0x204, rightUp = 0x205;
        if (code >= 0 && message == rightDown)
        {
            pressed = null;
            // Do not break drags, multi-button chords or game interactions.
            if (GetAsyncKeyState(1) >= 0 && GetAsyncKeyState(4) >= 0 &&
                GetAsyncKeyState(5) >= 0 && GetAsyncKeyState(6) >= 0)
                pressed = TargetAt(Marshal.PtrToStructure<Point>(data))?.registration;
            if (pressed != null) return 1;
        }
        if (code >= 0 && message == rightUp && pressed != null)
        {
            var owner = pressed;
            pressed = null;
            // Never build a menu within a low-level mouse callback.
            Dispatcher.UIThread.Post(owner.Invoke);
            ReleaseIfIdle();
            return 1;
        }
        return CallNextHookEx(hook, code, message, data);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (pressed == registration) pressed = null;
        SetRightMenu(false);
        IsLocked(false, 0);
        hotkeys.Clear();
        Win32Properties.RemoveWndProcHookCallback(window, OnMessage);
    }

    delegate IntPtr MouseHook(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", SetLastError = true)] static extern int GetWindowLong(IntPtr handle, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern int SetWindowLong(IntPtr handle, int index, int value);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr handle, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle, int id);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr handle, uint flag);
    [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type, MouseHook callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
}
