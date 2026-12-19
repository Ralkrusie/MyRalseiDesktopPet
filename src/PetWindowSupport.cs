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
        bool windowSuspended;
        double nextExposureCheck, windowPressedUntil, confirmHiddenAt;
        double nextWindowOrderCheck;
        int HangingHeight { get { return (AssetBank.Ground - 7) * saved.scale; } }
        static readonly Predicate<IntPtr> IgnorePetWindow = delegate(IntPtr handle) {
            Control control = Control.FromHandle(handle);
            return control is PetWindow || control is FlyingHat || control is ToolStripDropDown || control is ConfigEditor;
        };

        void ToggleWindowOption(bool pin)
        {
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
            if (windowSupport == null || windowSupport.PinsWindow == enabled) return;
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
            if (!saved.windowSnapEnabled || FollowingMouse || SwitchingForm || clickThrough) return;
            var target = WindowSupport.Find(Feet, release, saved.scale, HangingHeight, IgnorePetWindow);
            Point position;
            if (target == null || target.GetAnchor(saved.scale, HangingHeight, false, IgnorePetWindow, out position)
                != WindowSupport.AnchorState.Visible) return;
            windowSupport = target;
            windowPressedUntil = 0;
            nextExposureCheck = Now + .2;
            PlaceFeet(position);
            WatchHost();
            if (saved.windowPinEnabled) SetWindowPin(true);
        }

        void PresentHangingPet(bool force)
        {
            // The chapter 5 head has independent left, right and stepped-on frames.
            // The torso and knot never flip when the cursor crosses the anchor.
            string clip = Now < windowPressedUntil ? "windowHangPressed" :
                pointerPosition().X < Feet.X ? "windowHangLeft" : "windowHangRight";
            PresentFrame(clip, config.animations[clip].frames[0], force);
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
            if (clicks.Pressed) return true;
            double now = Now;
            if (windowSuspended && !notified && now < nextExposureCheck) return true;
            // The press already drew on mouse-up. Keep the ordinary double-click
            // window for changing form, without replaying a normal idle greeting.
            if (clicks.Pending) clicks.TakeSingle(now, SystemInformation.DoubleClickTime);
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
            if (state == WindowSupport.AnchorState.Hidden || state == WindowSupport.AnchorState.Unavailable)
            {
                if (!windowSuspended)
                {
                    windowSuspended = true;
                    windowPressedUntil = 0;
                    clicks.Clear();
                    Hide();
                }
                return true;
            }
            if (state == WindowSupport.AnchorState.Closed)
            {
                DetachFromWindow();
                clicks.Clear();
                StopAction("window-lost");
                StartIdle();
                Rectangle work = WorkArea;
                FlyToLanding(saved.hasHome ? HomeLanding() : Walking.Fit(new Point(Feet.X, work.Bottom), work, saved.scale));
                return true;
            }
            if (windowSupport.PinnedOrderChanged()) companionRoster.PrimaryCompanion.QueueHostChange(true);
            if (target != Feet)
            {
                PlaceFeet(target);
                SetCenter(target);
            }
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
