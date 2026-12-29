using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RalseiPet;

// Quartz supplies point coordinates with the top-left of the main display as
// origin, just like Avalonia's macOS window positions. Only own windows change level.
internal sealed class MacEdges : IEdgeSource
{
    const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string ObjC = "/usr/lib/libobjc.A.dylib";
    [StructLayout(LayoutKind.Sequential)]
    struct Bounds { internal double X, Y, Width, Height; }
    [DllImport(Graphics)] static extern nint CGWindowListCopyWindowInfo(uint option, uint relative);
    [DllImport(Graphics)] static extern byte CGRectMakeWithDictionaryRepresentation(nint dictionary, out Bounds rect);
    [DllImport(Foundation)] static extern nint CFArrayGetCount(nint array);
    [DllImport(Foundation)] static extern nint CFArrayGetValueAtIndex(nint array, nint index);
    [DllImport(Foundation)] static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(Foundation)] static extern byte CFNumberGetValue(nint number, int type, out int value);
    [DllImport(Foundation)] static extern byte CFBooleanGetValue(nint value);
    [DllImport(Foundation)] static extern void CFRelease(nint value);
    [DllImport(ObjC)] static extern nint sel_registerName(string name);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SetLevel(nint window, nint selector, nint level);
    readonly nint graphics, number, owner, bounds, layer, onscreen;

    internal MacEdges()
    {
        graphics = NativeLibrary.Load(Graphics);
        nint Key(string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(graphics, name));
        try
        {
            number = Key("kCGWindowNumber");
            owner = Key("kCGWindowOwnerPID");
            bounds = Key("kCGWindowBounds");
            layer = Key("kCGWindowLayer");
            onscreen = Key("kCGWindowIsOnscreen");
        }
        catch { NativeLibrary.Free(graphics); throw; }
    }

    static int Number(nint dictionary, nint key)
    {
        nint value = CFDictionaryGetValue(dictionary, key);
        return value != 0 && CFNumberGetValue(value, 3, out int result) != 0 ? result : 0;
    }

    public bool SupportsPin => false;
    public IReadOnlyList<HostFrame> Read()
    {
        nint list = CGWindowListCopyWindowInfo(16 /* ExcludeDesktopElements */, 0);
        if (list == 0) return null;
        try
        {
            var frames = new List<HostFrame>();
            int count = (int)CFArrayGetCount(list);
            for (int i = 0; i < count; i++)
            {
                nint item = CFArrayGetValueAtIndex(list, i);
                int pid = Number(item, owner), id = Number(item, number);
                if (id == 0 || pid == Environment.ProcessId || pid <= 0) continue;
                nint box = CFDictionaryGetValue(item, bounds);
                if (box == 0 || CGRectMakeWithDictionaryRepresentation(box, out var b) == 0) continue;
                nint visible = CFDictionaryGetValue(item, onscreen);
                int level = Number(item, layer);
                var rect = new Rectangle((int)Math.Round(b.X), (int)Math.Round(b.Y), (int)Math.Round(b.Width), (int)Math.Round(b.Height));
                frames.Add(new HostFrame(id, pid, rect, visible == 0 || CFBooleanGetValue(visible) == 0,
                    CanAttach: level == 0 && rect.Width >= 48 && rect.Height >= 24));
            }
            return frames;
        }
        finally { CFRelease(list); }
    }

    public bool Above(HostFrame host, bool enabled) => false;
    public void Desktop(nint window, bool enabled)
    {
        // Below ordinary application windows, above the desktop background.
        SetLevel(window, sel_registerName("setLevel:"), enabled ? -1 : 3);
    }

    public void Dispose() => NativeLibrary.Free(graphics);
}
