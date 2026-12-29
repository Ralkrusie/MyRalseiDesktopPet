using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // Only the preference is saved. A window handle belongs to this session.
        WindowSupport windowSupport;
        bool StandingOnWindow { get { return windowSupport != null && windowSupport.Standing; } }
        bool HangingFromWindow { get { return windowSupport != null && !windowSupport.Standing; } }
        enum SlideGrab { None, Body, Scarf }
        SlideGrab slideGrab;
        bool windowSuspended, slidingOnWindow;
        bool windowLookingUp, skipWindowSingle;
        double nextExposureCheck, windowPressedUntil, confirmHiddenAt;
        double nextWindowOrderCheck;
        int HangingHeight { get { return (AssetBank.Ground - 7) * saved.scale; } }
        static readonly Predicate<IntPtr> IgnorePetWindow = delegate(IntPtr handle) {
            Control control = Control.FromHandle(handle);
            return control is PetWindow || control is ClickThroughSprite || control is ToolStripDropDown ||
                control is ConfigEditor || control is AnimationFinder;
        };

        void ToggleWindowOption(bool pin)
        {
            if (config.desktopOnly) return;
            bool previous = pin ? saved.windowPinEnabled : saved.windowSnapEnabled;
            if (pin) saved.windowPinEnabled = !previous;
            else saved.windowSnapEnabled = !previous;
            try { WriteState(); }
            catch (Exception ex)
            {
                if (pin) saved.windowPinEnabled = previous;
                else saved.windowSnapEnabled = previous;
                MessageBox.Show(this, "无法保存悬挂设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (windowSupport == null) return;
            if (pin) SetWindowPin(saved.windowPinEnabled);
            else if (!saved.windowSnapEnabled)
            {
                DetachFromWindow();
                StartIdle();
                ScheduleWalk();
            }
        }

        void SetWindowPin(bool enabled)
        {
            if (!HangingFromWindow || windowSupport.PinsWindow == enabled) return;
            // The open companions are the source of truth, including suspended ones.
            WindowSupport otherPin = null;
            foreach (PetWindow member in Companions)
            {
                if (member == this || !windowSupport.SameHost(member.windowSupport) || !member.windowSupport.PinsWindow) continue;
                otherPin = member.windowSupport;
                break;
            }
            windowSupport.SetPinned(enabled, otherPin);
            if (enabled) companionRoster.PrimaryCompanion.UpdatePetWindowOrder(true);
        }

        // The primary's timer also runs while its own attachment is hidden.
        void UpdatePetWindowOrder(bool immediate = false)
        {
            if (closing || (!immediate && Now < nextWindowOrderCheck)) return;
            nextWindowOrderCheck = Now + .1;
            if (config.desktopOnly) { UpdateDesktopOrder(); return; }
            if (trayMenu != null && trayMenu.Visible) return;
            HashSet<IntPtr> hosts = null;
            foreach (PetWindow member in Companions)
            {
                if (member.MenuVisible) return;
                if (member.windowSupport == null) continue;
                IntPtr host = member.windowSupport.VisibleTopmostHost;
                if (host == IntPtr.Zero) continue;
                if (hosts == null) hosts = new HashSet<IntPtr>();
                hosts.Add(host);
            }
            if (hosts == null) return;
            var pets = new HashSet<IntPtr>();
            foreach (PetWindow member in Companions)
                if (!member.closing && member.Visible && member.IsHandleCreated) pets.Add(member.Handle);
            WindowSupport.KeepAbove(pets, hosts);
            if (settingsDialog != null && settingsDialog.Visible && settingsDialog.WindowState != FormWindowState.Minimized)
            {
                // A modal validation prompt takes precedence over its disabled owner.
                IntPtr target = settingsDialog.Enabled ? settingsDialog.Handle :
                    Native.GetWindow(settingsDialog.Handle, 6 /* GW_ENABLEDPOPUP */);
                hosts.UnionWith(pets);
                if (target != IntPtr.Zero) WindowSupport.KeepAbove(new[] { target }, hosts);
            }
        }

        void DetachFromWindow()
        {
            slideGrab = SlideGrab.None;
            slidingOnWindow = false;
            if (windowSupport != null)
            {
                if (HangingFromWindow) ResetScarfBinding();
                EndWindowLong();
                if (!clicks.Pressed) clicks.Clear();
                windowLookingUp = skipWindowSingle = false;
            }
            StopWatchingHost();
            SetWindowPin(false);
            windowSupport = null;
            confirmHiddenAt = 0;
            if (!windowSuspended) return;
            windowSuspended = false;
            if (!closing) Show();
        }

        void TryAttachToWindow(Point release)
        {
            // A mouse-up can cross the drag threshold without a preceding move.
            if (windowSupport != null) DetachFromWindow();
            Point position;
            var target = FindSnapTarget(release, out position);
            if (target == null) return;
            PlaceFeet(position);
            BindWindow(target);
        }

        SlideGrab BeginWindowSlide()
        {
            if (!HangingFromWindow || pressButton != MouseButtons.Left || ScarfShiftDown()) return SlideGrab.None;
            // The knot stays at the anchor, while the first ear (row 20)
            // follows the body. Lock the hit region for this entire drag.
            int scale = saved.scale;
            int x = dragStartCursor.X - dragStartWindow.X;
            int y = dragStartCursor.Y - dragStartWindow.Y + ScarfExtension;
            if (y < 0 || y >= 20 * scale + ScarfExtension) return SlideGrab.Body;
            bool knot = y < 15 * scale;
            return x >= (knot ? 9 : 13) * scale && x < (knot ? 26 : 20) * scale
                ? SlideGrab.Scarf : SlideGrab.Body;
        }

        bool TrySlideOnWindow(Point cursor)
        {
            if (slideGrab == SlideGrab.None || !HangingFromWindow) return false;
            bool locked = slideGrab == SlideGrab.Scarf;
            int dx = cursor.X - dragStartCursor.X, dy = Math.Abs(cursor.Y - dragStartCursor.Y);
            // Start horizontally, then tolerate a little vertical drift even
            // when reversing direction. Measure from the grab, not the knot.
            if (!locked && (ScarfShiftDown() || (!slidingOnWindow && Math.Abs(dx) < dy) ||
                dy > Math.Max(12, 6 * saved.scale))) return false;
            int x = Walking.Feet(dragStartWindow, saved.scale).X + dx;
            Point anchor;
            if (!windowSupport.TrySlide(x, saved.scale, HangingHeight, IgnorePetWindow, out anchor, locked))
            {
                // Keep the last visible grip if the requested spot is covered.
                if (locked) slidingOnWindow = true;
                return locked;
            }
            slidingOnWindow = true;
            scarfAnchor = anchor;
            windowPressedUntil = 0;
            PresentHangingPet(false);
            return true;
        }

        void FinishWindowSlide()
        {
            slideGrab = SlideGrab.None;
            slidingOnWindow = false;
            clicks.Clear();
            Capture = false;
            if (!closing) SaveState();
        }

        void BindWindow(WindowSupport target)
        {
            windowSupport = target;
            if (!target.Standing) scarfAnchor = Feet;
            windowPressedUntil = 0;
            nextExposureCheck = Now + .2;
            WatchHost();
            if (saved.windowPinEnabled && !target.Standing) SetWindowPin(true);
        }

        void PresentHangingPet(bool force)
        {
            string label = PositionScarf();
            if (PlayingWindowLong && PresentWindowLong(force, label)) return;
            Point pointer = pointerPosition();
            int eye = LogicalLocation.Y + 32 * saved.scale;
            if (pointer.Y < eye - saved.scale) windowLookingUp = true;
            else if (pointer.Y > eye + saved.scale) windowLookingUp = false;
            string clip = PullingScarf || Now < windowPressedUntil ? "windowHangPressed" :
                windowLookingUp ? "windowHangUp" :
                pointer.X < Feet.X ? "windowHangLeft" : "windowHangRight";
            // At the lowest grip, keep the pressed eyes without lowering
            // the body if the last outline row would touch the taskbar.
            if (clip == "windowHangPressed" && ScarfExtension == 0 && Feet.Y > ScarfPressLimit)
                clip = "windowHangUp";
            PresentScarfFrame(clip, 0, 0, label, force);
        }

        bool TickWindowSupport()
        {
            bool notified = hostUpdatePending;
            hostUpdatePending = false;
            if (FollowingMouse || landingFlight != null)
            {
                DetachFromWindow();
                return false;
            }
            // Sliding and stretching both keep the host live, including loss of its grip.
            if (clicks.Pressed && !PullingScarf && !slidingOnWindow) return true;
            double now = Now;
            if (windowSuspended && !notified && now < nextExposureCheck) return true;
            Point target;
            bool checkExposure = windowSuspended || confirmHiddenAt != 0 || (now >= nextExposureCheck && !MenuVisible);
            var state = windowSupport.GetAnchor(saved.scale, HangingHeight, checkExposure, IgnorePetWindow, out target);
            if (checkExposure) nextExposureCheck = now + .2;
            if (state == WindowSupport.AnchorState.Unavailable && !windowSuspended)
            {
                // Keep the last valid grip while the edge crosses a screen boundary.
                // Recheck on the next update instead of waiting for the exposure poll.
                if (confirmHiddenAt == 0) confirmHiddenAt = now + .1;
                if (now < confirmHiddenAt) return true;
            }
            confirmHiddenAt = 0;
            // A ledge supports the feet only while it is exposed. A hanging
            // scarf, by contrast, waits for a hidden host to reappear.
            if (state == WindowSupport.AnchorState.Closed || (StandingOnWindow && state != WindowSupport.AnchorState.Visible))
            {
                StartWindowFall();
                return true;
            }
            if (state == WindowSupport.AnchorState.Hidden || state == WindowSupport.AnchorState.Unavailable)
            {
                if (!windowSuspended)
                {
                    CancelScarfPull();
                    springRows = 0;
                    EndWindowLong();
                    windowSuspended = true;
                    windowPressedUntil = 0;
                    slideGrab = SlideGrab.None;
                    slidingOnWindow = false;
                    clicks.Clear();
                    Capture = false;
                    Hide();
                }
                return true;
            }
            if (windowSupport.PinnedOrderChanged()) companionRoster.PrimaryCompanion.QueueHostChange(true);
            if (HangingFromWindow) scarfAnchor = target;
            else if (target != Feet)
            {
                PlaceFeet(target);
                SetCenter(target);
                if (StandingOnWindow)
                {
                    PrepareEventLayout(action);
                    if (pendingLogicalOrigin.HasValue) Present(true);
                }
            }
            // Let the ordinary timeline finish the impact and handle idle
            // gestures, with no hanging gaze, press or Easter egg.
            if (StandingOnWindow) return false;
            // Roll only for a confirmed single while the grip is still valid.
            if (clicks.TakeSingle(now, SystemInformation.DoubleClickTime) && !skipWindowSingle &&
                !PlayingWindowLong && !clickThrough && !EffectiveGhostMode && random.Next(10) == 0)
                StartWindowLong();
            // Position and redraw before revealing the pet, even if the host was
            // moved to another display or resized while it was obscured.
            PresentHangingPet(windowSuspended);
            if (windowSuspended)
            {
                windowSuspended = false;
                Show();
            }
            return true;
        }
    }
}
