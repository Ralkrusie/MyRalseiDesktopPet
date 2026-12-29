using System;
using System.Runtime.InteropServices;
#if !NET
using System.Windows.Forms;
#endif

namespace RalseiPet
{
#if !NET
    public sealed partial class PetWindow
    {
        void ApplyDisplayLayer()
        {
            if (!IsHandleCreated || closing) return;
            int style = Native.GetWindowLong(Handle, -20);
            if (config.desktopOnly == ((style & DesktopLayer.NoActivate) != 0)) return;

            // The config reload restarts actions, so remove the old hat before moving its owner.
            CloseFlyingHat();
            Native.SetWindowLong(Handle, -20, config.desktopOnly ? style | DesktopLayer.NoActivate : style & ~DesktopLayer.NoActivate);
            // Changing Form.TopMost on a live HWND activates it, even when the
            // settings dialog is modal. Use native non-activating moves in both directions.
            if (config.desktopOnly)
            {
                DesktopLayer.Place(Handle, DesktopLayer.Surface());
                // Lower a suspended pet before DetachFromWindow makes it visible again.
                if (windowSupport != null) DetachFromWindow();
            }
            else DesktopLayer.RestoreTopmost(Handle);
        }

        // Recheck the whole roster on one clock. Explorer can recreate the icon host
        // or raise it above tool windows during Show Desktop without notifying the pet.
        void UpdateDesktopOrder()
        {
            IntPtr below = DesktopLayer.Surface();
            foreach (PetWindow member in Recovering ? RecoveryBackToFront() : Companions)
            {
                if (member.closing || !member.Visible || !member.IsHandleCreated) continue;
                below = DesktopLayer.Place(member.Handle, below);
                if (member.flyingHat != null && member.flyingHat.Visible)
                    below = DesktopLayer.Place(member.flyingHat.Handle, below);
            }
        }
    }

#endif
    // Keep the windows top-level, in screen coordinates. Parenting a pet to Explorer
    // would destroy it on shell restart and complicate DPI changes across monitors.
    internal static class DesktopLayer
    {
        internal const int NoActivate = 0x08000000;
        const uint Reorder = 0x1 | 0x2 | 0x10 | 0x200; // NOSIZE, NOMOVE, NOACTIVATE, NOOWNERZORDER
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string name, string title);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);

        internal static IntPtr Surface()
        {
            // On different Explorer versions SHELLDLL_DefView belongs either to
            // Progman or to a WorkerW. Other WorkerW windows are not the desktop.
            IntPtr shell = Native.FindWindow("Progman", null);
            if (shell != IntPtr.Zero && FindWindowEx(shell, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return shell;
            IntPtr worker = IntPtr.Zero;
            while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    return worker;
            return shell;
        }

        [ThreadStatic] static IntPtr moving;

        internal static void RestoreTopmost(IntPtr handle)
        {
            Native.SetWindowPos(handle, new IntPtr(-1) /* HWND_TOPMOST */, 0, 0, 0, 0, Reorder);
        }

        internal static IntPtr Place(IntPtr handle, IntPtr below)
        {
            if (IsIconic(handle)) ShowWindow(handle, 4 /* SW_SHOWNOACTIVATE */);
            bool topmost = (Native.GetWindowLong(handle, -20) & 8) != 0;
            if (!topmost && Native.GetWindow(handle, 2 /* GW_HWNDNEXT */) == below) return handle;
            IntPtr previous = moving;
            moving = handle;
            try
            {
                // While Explorer isn't running, keep the pet at the bottom of the
                // normal band. Never reposition the shell or any application window.
                if (topmost || below == IntPtr.Zero)
                    Native.SetWindowPos(handle, new IntPtr(1) /* HWND_BOTTOM */, 0, 0, 0, 0, Reorder);
                if (below != IntPtr.Zero)
                {
                    IntPtr above = Native.GetWindow(below, 3 /* GW_HWNDPREV */);
                    if (above != handle)
                    {
                        if (above != IntPtr.Zero && (Native.GetWindowLong(above, -20) & 8) != 0)
                            above = IntPtr.Zero; // HWND_TOP stays below the topmost band.
                        Native.SetWindowPos(handle, above, 0, 0, 0, 0, Reorder);
                    }
                }
            }
            finally { moving = previous; }
            return handle;
        }

#if NET
        internal static bool BlockRaise(IntPtr hwnd, IntPtr position)
        {
            if (moving == hwnd || position == IntPtr.Zero) return false;
            int offset = 2 * IntPtr.Size + 4 * sizeof(int);
            Marshal.WriteInt32(position, offset, Marshal.ReadInt32(position, offset) | 0x4);
            return true;
        }
#else
        internal static bool HandleMessage(ref Message message)
        {
            if (message.Msg == 0x21 /* WM_MOUSEACTIVATE */)
            {
                message.Result = new IntPtr(3); // MA_NOACTIVATE: still deliver the mouse event.
                return true;
            }
            if (message.Msg == 0x112 && (message.WParam.ToInt64() & 0xfff0) == 0xf020 /* SC_MINIMIZE */)
                return true;
            if (message.Msg == 0x46 /* WM_WINDOWPOSCHANGING */ && moving != message.HWnd)
            {
                // Menu activation and Show() must not raise the sprite, even for one
                // frame. WINDOWPOS contains two pointers and four ints before flags.
                int offset = 2 * IntPtr.Size + 4 * sizeof(int);
                int flags = Marshal.ReadInt32(message.LParam, offset);
                Marshal.WriteInt32(message.LParam, offset, flags | 0x4 /* SWP_NOZORDER */);
            }
            return false;
        }
#endif
    }
}
