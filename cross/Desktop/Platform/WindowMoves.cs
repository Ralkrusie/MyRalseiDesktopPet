using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace RalseiPet;

// All pets are top-level windows on the same UI thread. Submit position
// changes together before testing which sprites are under the mouse.
internal sealed class WindowMoves
{
    readonly List<(Window Window, IntPtr Handle, PixelPoint Target)> pending = new();
    bool flushing;

    public void Add(Window window, PixelPoint target)
    {
        if (!flushing && OperatingSystem.IsWindows() &&
            window.TryGetPlatformHandle() is { HandleDescriptor: "HWND" } platform && platform.Handle != IntPtr.Zero)
            pending.Add((window, platform.Handle, target));
        else window.Position = target;
    }

    public bool Flush()
    {
        if (pending.Count == 0 || flushing) return false;
        flushing = true;
        try
        {
            if (pending.Count > 1 && TryBatch()) return true;
            // Single moves and failed batches use the normal Avalonia path.
            foreach (var item in pending) item.Window.Position = item.Target;
            return false;
        }
        finally
        {
            pending.Clear();
            flushing = false;
        }
    }

    bool TryBatch()
    {
        const uint noSize = 1, noZOrder = 4, noActivate = 16, noOwnerZOrder = 0x200;
        var batch = BeginDeferWindowPos(pending.Count);
        if (batch == IntPtr.Zero) return false;
        foreach (var item in pending)
        {
            batch = DeferWindowPos(batch, item.Handle, IntPtr.Zero, item.Target.X, item.Target.Y,
                0, 0, noSize | noZOrder | noActivate | noOwnerZOrder);
            // A failed DeferWindowPos invalidates the entire batch.
            if (batch == IntPtr.Zero) return false;
        }
        return EndDeferWindowPos(batch);
    }

    [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int count);
    [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr window, IntPtr after,
        int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr batch);
}
