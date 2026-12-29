using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        const int OpenThroughMenu = 0x8002;
        const int TransparentStyle = 0x20;
        Native.MouseHook rightButtonHook;
        IntPtr hookHandle;
        bool clickThrough, passingGameClicks;
        PetWindow rightMenuTarget;
        byte shownAlpha = 255;
        byte fadeAlpha = 255;
        byte fadeFrom = 255, fadeTarget = 255;
        double fadeStarted;
        bool hoveredLastFrame;
        double hoverEnded = double.NegativeInfinity;
        byte CurrentOpacity
        {
            get
            {
                if (Recovering) return 255;
                return EffectiveGhostMode ? config.DisplayAlpha(config.interaction.followHoverOpacityPercent) : fadeAlpha;
            }
        }
        bool ContainsShownInk(Point screen)
        {
            if (!loaded || closing || !Visible || (EffectiveGhostMode && CurrentOpacity == 0)) return false;
            Surface surface;
            return (shownKey != null && surfaces.TryGetValue(shownKey, out surface) && InkAt(surface, screen)) ||
                (flyingHat != null && flyingHat.ContainsInk(screen));
        }
        void TickFollowOpacity()
        {
            double now = Now;
            bool active = FleetClickThrough && (config.multiplayerEnabled ? !FleetDispersed && FleetMembers.Count != 0 : FollowingMouse);
            bool hovered = false;
            if (active)
            {
                Point screen = pointerPosition();
                foreach (PetWindow member in FollowMembers)
                    if (!member.Recovering && member.ContainsShownInk(screen) && (!config.desktopOnly || member.PetAboveHitWindow(screen)))
                    { hovered = true; break; }
            }
            if (!active) hoverEnded = double.NegativeInfinity;
            else if (!hovered && hoveredLastFrame) hoverEnded = now;
            hoveredLastFrame = hovered;
            bool hold = hovered || now - hoverEnded < config.interaction.followHoverHoldSeconds;
            // Use one clock sample for the fleet, including pets fading back after leaving it.
            foreach (PetWindow member in Companions)
                member.AdvanceOpacity(now, active && hold);
        }

        void AdvanceOpacity(double now, bool hoverDimmed)
        {
            bool dim = FollowingMouse && (hoverDimmed || (SyncMouse && config.interaction.dimWhileSyncFollowing));
            byte target = config.DisplayAlpha(dim || EffectiveGhostMode ? config.interaction.followHoverOpacityPercent : 100);
            if (target != fadeTarget)
            {
                fadeFrom = Recovering ? fadeAlpha : shownAlpha;
                fadeTarget = target;
                fadeStarted = now;
            }
            double duration = config.interaction.followHoverFadeSeconds;
            double t = EffectiveGhostMode || duration == 0 ? 1 : Math.Min(1, (now - fadeStarted) / duration);
            fadeAlpha = (byte)Math.Round(fadeFrom + (target - fadeFrom) * t * t * (3 - 2 * t));
            if (fadeAlpha != shownAlpha) ApplyCurrentOpacity();
        }

        void ApplyCurrentOpacity()
        {
            if (!loaded || closing) return;
            byte alpha = CurrentOpacity;
            Surface surface;
            if (alpha != shownAlpha && shownKey != null && surfaces.TryGetValue(shownKey, out surface))
            {
                PresentSurface(surface, alpha);
                shownAlpha = alpha;
            }
            if (flyingHat != null && flyingHat.Visible) flyingHat.Draw(this, flyingHat.Location, alpha);
        }
        Point rightRelease;

        bool InkAt(Surface surface, Point screen)
        {
            return surface.ContainsInk(screen.X - Left, screen.Y - Top);
        }
        void UpdateClickThrough()
        {
            if (closing) return;
            // Changing the resume preference mid-flight must not intercept the
            // game's next click. Keep passing input until this capture ends.
            passingGameClicks = PointerLocked && (passingGameClicks || saved.isFollowingMouse);
            bool enable = passingGameClicks || (!Recovering && (EffectiveGhostMode || (FollowingMouse && FleetClickThrough)));
            if (enable != clickThrough)
            {
                int style = Native.GetWindowLong(Handle, -20);
                Native.SetWindowLong(Handle, -20, enable ? style | TransparentStyle : style & ~TransparentStyle);
                clickThrough = enable;
            }
            companionRoster.PrimaryCompanion.RefreshCompanionMouseHook();
        }
        bool NeedsRightMenu { get { return loaded && !closing && clickThrough && FollowingMouse && !EffectiveGhostMode; } }
        void RefreshCompanionMouseHook()
        {
            bool needed = false;
            if (!closing && FleetClickThrough)
                foreach (PetWindow member in FollowMembers)
                    if (member.NeedsRightMenu) { needed = true; break; }
            if (!needed)
            {
                // Complete a right gesture that we have already withheld from Windows.
                if (closing || rightMenuTarget == null) ReleaseMouseHook();
                return;
            }
            if (hookHandle != IntPtr.Zero) return;
            rightButtonHook = OnThroughMouse;
            hookHandle = Native.SetWindowsHookEx(14, rightButtonHook, Native.GetModuleHandle(null), 0);
            if (hookHandle == IntPtr.Zero) companionRoster.DisableFailedClickThrough(this);
        }
        IntPtr OnThroughMouse(int code, IntPtr message, IntPtr info)
        {
            // One hook serves the whole desktop, including when the main pet is a ghost.
            int msg = message.ToInt32();
            if (code >= 0 && !closing && (msg == 0x204 || msg == 0x205))
            {
                Point screen = new Point(Marshal.ReadInt32(info), Marshal.ReadInt32(info, 4));
                if (msg == 0x204 && (MouseButtons & ~MouseButtons.Right) == 0)
                {
                    rightMenuTarget = null;
                    foreach (PetWindow member in FollowMembers)
                    {
                        Surface surface;
                        if (!member.NeedsRightMenu || !member.Enabled || member.MenuVisible || member.SwitchingForm ||
                            member.shownKey == null || !member.surfaces.TryGetValue(member.shownKey, out surface) ||
                            !member.InkAt(surface, screen) || !member.PetAboveHitWindow(screen)) continue;
                        rightMenuTarget = member;
                        return (IntPtr)1;
                    }
                }
                if (msg == 0x205 && rightMenuTarget != null)
                {
                    PetWindow target = rightMenuTarget;
                    rightMenuTarget = null;
                    if (!target.IsDisposed && target.IsHandleCreated && target.NeedsRightMenu)
                    {
                        target.rightRelease = screen;
                        Native.PostMessage(target.Handle, OpenThroughMenu, IntPtr.Zero, IntPtr.Zero);
                    }
                    RefreshCompanionMouseHook();
                    return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(hookHandle, code, message, info);
        }
        bool PetAboveHitWindow(Point screen)
        {
            IntPtr hit = Native.WindowFromPoint(new Native.Point(screen.X, screen.Y));
            if (hit != IntPtr.Zero && hit != Native.GetDesktopWindow())
            {
                IntPtr window = Native.GetAncestor(hit, 2);
                while (window != IntPtr.Zero && window != Handle) window = Native.GetWindow(window, 3);
                if (window == IntPtr.Zero) return false;
            }
            // WindowFromPoint can skip every click-through member. Check actual Z order.
            foreach (PetWindow other in Companions)
            {
                Surface surface;
                if (other == this || other.EffectiveGhostMode || other.closing || !other.Visible ||
                    other.shownKey == null || !other.surfaces.TryGetValue(other.shownKey, out surface) ||
                    !other.InkAt(surface, screen)) continue;
                for (IntPtr above = Native.GetWindow(Handle, 3); above != IntPtr.Zero; above = Native.GetWindow(above, 3))
                    if (above == other.Handle) return false;
            }
            return true;
        }
        void ReleaseMouseHook()
        {
            if (hookHandle != IntPtr.Zero) Native.UnhookWindowsHookEx(hookHandle);
            hookHandle = IntPtr.Zero;
            rightMenuTarget = null;
            rightButtonHook = null;
        }
    }
}
