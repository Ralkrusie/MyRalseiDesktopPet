using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RalseiPet;

// One timer per desktop group. Waiting for a DispatcherTimer after each UI
// tick can round a 16.7 ms delay up to two Windows timer periods. WM_TIMER
// keeps a periodic deadline and coalesces missed ticks on the window thread.
internal sealed class FrameClock : IDisposable
{
    const int TimerId = 0x524C;
    readonly DispatcherTimer fallback = new();
    readonly Action tick;
    Window owner;
    IntPtr hwnd;
    bool fast, active, inTick;

    public FrameClock(Action tick)
    {
        this.tick = tick;
        fallback.Tick += (_, _) => Dispatch();
    }

    public void Start(Window host)
    {
        if (active) return;
        active = true;
        if (OperatingSystem.IsWindows() && host.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } handle)
        {
            owner = host;
            hwnd = handle.Handle;
            Win32Properties.AddWndProcHookCallback(owner, OnMessage);
        }
        Schedule();
    }

    public void SetMoving(bool moving)
    {
        if (fast == moving) return;
        fast = moving;
        if (active) Schedule();
    }

    void Schedule()
    {
        if (owner != null)
        {
            if (SetTimer(hwnd, TimerId, fast ? 15u : 31u, IntPtr.Zero) != 0) return;
            Detach();
        }
        fallback.Interval = TimeSpan.FromSeconds(1d / (fast ? 60 : 30));
        if (!fallback.IsEnabled) fallback.Start();
    }

    IntPtr OnMessage(IntPtr h, uint message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == 0x113 && wParam == TimerId && h == hwnd)
        {
            handled = true;
            Dispatch();
        }
        return IntPtr.Zero;
    }

    void Dispatch()
    {
        if (!active || inTick) return;
        inTick = true;
        try { tick(); }
        finally { inTick = false; }
    }

    void Detach()
    {
        if (owner == null) return;
        KillTimer(hwnd, TimerId);
        Win32Properties.RemoveWndProcHookCallback(owner, OnMessage);
        owner = null;
    }

    public void Dispose()
    {
        active = false;
        fallback.Stop();
        Detach();
    }

    [DllImport("user32.dll")] static extern nuint SetTimer(IntPtr window, nuint id, uint milliseconds, IntPtr callback);
    [DllImport("user32.dll")] static extern bool KillTimer(IntPtr window, nuint id);
}
