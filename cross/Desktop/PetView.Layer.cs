using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;

namespace RalseiPet;

internal sealed partial class PetView
{
    bool OnDesktop => group.Edges.CanLayer && config.desktopOnly;
    nint layerHandle;
    bool? desktopLayer;
    int initialNoActivate;

    void StartLayer()
    {
        var platform = TryGetPlatformHandle();
        if (platform == null) return;
        if (OperatingSystem.IsWindows() && platform.HandleDescriptor == "HWND")
        {
            layerHandle = platform.Handle;
            initialNoActivate = Native.GetWindowLong(layerHandle, -20) & DesktopLayer.NoActivate;
            Win32Properties.AddWndProcHookCallback(this, LayerMessage);
        }
        else if (platform.HandleDescriptor is "NSWindow" or "XID") layerHandle = platform.Handle;
        ApplyLayer();
    }

    void ApplyLayer()
    {
        if (desktopLayer == OnDesktop || layerHandle == 0) return;
        desktopLayer = OnDesktop;
        Topmost = !OnDesktop;
        if (OperatingSystem.IsWindows())
        {
            int style = Native.GetWindowLong(layerHandle, -20);
            Native.SetWindowLong(layerHandle, -20, (style & ~DesktopLayer.NoActivate) |
                (OnDesktop ? DesktopLayer.NoActivate : initialNoActivate));
            if (OnDesktop) DesktopLayer.Place(layerHandle, DesktopLayer.Surface());
            else DesktopLayer.RestoreTopmost(layerHandle);
        }
        else group.Edges.Lower(layerHandle, OnDesktop);
    }

    nint LayerMessage(nint h, uint msg, nint wp, nint lp, ref bool handled)
    {
        if (!OnDesktop) return 0;
        if (msg == 0x21) { handled = true; return 3; } // MA_NOACTIVATE
        if (msg == 0x112 && (wp & 0xfff0) == 0xf020) handled = true;
        if (msg == 0x46) DesktopLayer.BlockRaise(h, lp);
        return 0;
    }

    void EndLayer()
    {
        if (OperatingSystem.IsWindows() && layerHandle != 0)
            Win32Properties.RemoveWndProcHookCallback(this, LayerMessage);
        layerHandle = 0;
    }

    internal sealed partial class Roster
    {
        internal DesktopEdges Edges { get; private set; }
        double nextOrder;

        internal void UseEdges(DesktopEdges edges)
        {
            if (!Main.injected || Windows.Exists(v => v.WindowBound)) throw new InvalidOperationException();
            Edges.Dispose();
            Edges = edges;
        }

        bool IgnoreWindow(nint handle)
        {
            foreach (var w in Windows)
                if (w.layerHandle != 0 && w.layerHandle == handle) return true;
            return false;
        }

        void UpdateLayers(double now)
        {
            if (!OperatingSystem.IsWindows() || Main.layerHandle == 0 || now < nextOrder) return;
            nextOrder = now + .1;
            if (Main.OnDesktop)
            {
                nint previous = DesktopLayer.Surface();
                foreach (var w in Windows)
                    if (w.layerHandle != 0 && w.IsVisible) previous = DesktopLayer.Place(w.layerHandle, previous);
                return;
            }
            HashSet<nint> hosts = null;
            foreach (var w in Windows)
            {
                if (w.pet.MenuOpen) return;
                if (w.edge?.Win == null) continue;
                var id = w.edge.Win.VisibleTopmostHost;
                if (id != 0) (hosts ??= []).Add(id);
            }
            if (hosts == null) return;
            var pets = Windows.Where(v => v.layerHandle != 0 && v.IsVisible && !v.hostHidden).Select(v => v.layerHandle).ToHashSet();
            WindowSupport.KeepAbove(pets, hosts);
        }
    }
}
