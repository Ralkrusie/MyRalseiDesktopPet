using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // Only the preference is saved. A window handle belongs to this session.
        WindowSupport windowSupport;
        bool windowSuspended;
        double nextExposureCheck, windowPressedUntil;
        int HangingHeight { get { return (AssetBank.Ground - 7) * saved.scale; } }
        static readonly Predicate<IntPtr> IgnorePetWindow = delegate(IntPtr handle) {
            Control control = Control.FromHandle(handle);
            return control is PetWindow || control is FlyingHat || control is ToolStripDropDown || control is ConfigEditor;
        };

        void ToggleWindowSnap()
        {
            saved.windowSnapEnabled = !saved.windowSnapEnabled;
            try { WriteState(); }
            catch (Exception ex)
            {
                saved.windowSnapEnabled = !saved.windowSnapEnabled;
                MessageBox.Show(this, "无法保存窗口吸附设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!saved.windowSnapEnabled && windowSupport != null)
            {
                DetachFromWindow();
                StartIdle();
                ScheduleWalk();
            }
        }

        void DetachFromWindow()
        {
            windowSupport = null;
            if (!windowSuspended) return;
            windowSuspended = false;
            if (!closing) Show();
        }

        void TryAttachToWindow(Point release)
        {
            if (!saved.windowSnapEnabled || FollowingMouse || SwitchingForm || clickThrough) return;
            var target = WindowSupport.Find(Feet, release, saved.scale, HangingHeight, IgnorePetWindow);
            Point position;
            if (target == null || target.GetAnchor(saved.scale, HangingHeight, false, IgnorePetWindow, out position)
                != WindowSupport.AnchorState.Visible) return;
            windowSupport = target;
            windowPressedUntil = 0;
            nextExposureCheck = Now + .2;
            PlaceFeet(position);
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
            if (FollowingMouse || landingFlight != null)
            {
                DetachFromWindow();
                return false;
            }
            if (clicks.Pressed) return true;
            double now = Now;
            if (windowSuspended && now < nextExposureCheck) return true;
            // The press already drew on mouse-up. Keep the ordinary double-click
            // window for changing form, without replaying a normal idle greeting.
            if (clicks.Pending) clicks.TakeSingle(now, SystemInformation.DoubleClickTime);
            Point target;
            bool checkExposure = windowSuspended || (now >= nextExposureCheck && !MenuVisible);
            var state = windowSupport.GetAnchor(saved.scale, HangingHeight, checkExposure, IgnorePetWindow, out target);
            if (checkExposure) nextExposureCheck = now + .2;
            if (state == WindowSupport.AnchorState.Hidden)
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
