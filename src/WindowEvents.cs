using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        const int RefreshHostWindows = 0x8003;
        HostEvents hostEvents;
        bool hostUpdatePending;
        // Only the primary posts and drains refresh messages for the roster.
        bool hostRefreshPosted, hostOrderPending;
        double lastHostMotion;

        void WatchHost()
        {
            foreach (PetWindow other in Companions)
            {
                if (other.hostEvents == null || other.windowSupport.HostThread != windowSupport.HostThread) continue;
                hostEvents = other.hostEvents;
                break;
            }
            if (hostEvents == null) hostEvents = new HostEvents(windowSupport.HostThread);
            hostEvents.Members.Add(this);
            lastHostMotion = Double.NegativeInfinity;
        }

        void StopWatchingHost()
        {
            if (hostEvents == null) return;
            hostEvents.Members.Remove(this);
            if (hostEvents.Members.Count == 0) hostEvents.Dispose();
            hostEvents = null;
            hostUpdatePending = false;
        }

        void QueueHostChange(bool repairOrder)
        {
            if (closing || !IsHandleCreated) return;
            hostOrderPending |= repairOrder;
            if (!hostRefreshPosted)
                hostRefreshPosted = Native.PostMessage(Handle, RefreshHostWindows, IntPtr.Zero, IntPtr.Zero);
        }

        void ApplyHostChanges()
        {
            if (!hostRefreshPosted || closing) return;
            hostRefreshPosted = false;
            if (hostOrderPending)
            {
                hostOrderPending = false;
                UpdatePetWindowOrder(true);
            }
            foreach (PetWindow member in Companions)
                if (member.hostUpdatePending && member.windowSupport != null && !member.closing)
                    member.TickWindowSupport();
        }

        // OUTOFCONTEXT delivers events on the registering UI thread. The roster
        // shares the hooks for a host thread until the last pet detaches.
        sealed class HostEvents : IDisposable
        {
            const uint Foreground = 3, MoveStart = 10, MoveEnd = 11;
            const uint Destroy = 0x8001, HideWindow = 0x8003, LocationChange = 0x800B;
            delegate void WinEventProc(IntPtr hook, uint kind, IntPtr window, int obj, int child, uint thread, uint time);
            [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last,
                IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
            [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

            internal readonly List<PetWindow> Members = new List<PetWindow>();
            readonly WinEventProc callback;
            readonly IntPtr[] hooks;

            internal HostEvents(uint thread)
            {
                callback = OnEvent;
                // Separate ranges avoid subscribing to mouse, focus and text events.
                // A failed subscription simply leaves the existing timer in charge.
                hooks = new[] {
                    SetWinEventHook(LocationChange, LocationChange, IntPtr.Zero, callback, 0, thread, 0),
                    SetWinEventHook(Foreground, Foreground, IntPtr.Zero, callback, 0, thread, 0),
                    SetWinEventHook(MoveStart, MoveEnd, IntPtr.Zero, callback, 0, thread, 0),
                    SetWinEventHook(Destroy, HideWindow, IntPtr.Zero, callback, 0, thread, 0)
                };
            }

            void OnEvent(IntPtr hook, uint kind, IntPtr window, int obj, int child, uint thread, uint time)
            {
                if (obj != 0 || child != 0) return; // OBJID_WINDOW, CHILDID_SELF
                // Do not move windows from a reentrant native callback. Mark the
                // affected grips and read the latest frame once messages resume.
                PetWindow primary = null;
                bool repairOrder = kind == Foreground || kind == MoveStart || kind == MoveEnd;
                foreach (PetWindow member in Members)
                {
                    if (member.windowSupport.Host != window) continue;
                    member.hostUpdatePending = true;
                    primary = member.companionRoster.PrimaryCompanion;
                    if (kind == LocationChange)
                    {
                        // Some applications move without entering the system move loop.
                        double now = member.Now;
                        if (now - member.lastHostMotion > .15) repairOrder = true;
                        member.lastHostMotion = now;
                    }
                }
                if (primary != null) primary.QueueHostChange(repairOrder);
            }

            public void Dispose()
            {
                foreach (IntPtr hook in hooks)
                    if (hook != IntPtr.Zero) UnhookWinEvent(hook);
                GC.KeepAlive(callback);
            }
        }
    }
}
