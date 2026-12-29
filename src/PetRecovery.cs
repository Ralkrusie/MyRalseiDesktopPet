using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        Point recoveryMenuPoint;
        double recoveryUntil;
        bool recoveryPaused;
        bool Recovering { get { return recoveryUntil > 0; } }

        ToolStripMenuItem RecoveryCommand()
        {
            return new ToolStripMenuItem("找回所有桌宠(&Z)", null, delegate {
                // Use the monitor where the menu opened, even when its submenu
                // appears on a different display. Resolve the work area afresh.
                companionRoster.PrimaryCompanion.RecoverAll(Screen.FromPoint(recoveryMenuPoint).WorkingArea);
            }) {
                Name = "recoverAll",
                ToolTipText = "让所有在场伙伴在这块屏幕底部显形并停留 3 秒。保留固定落点和编队。"
            };
        }

        void RecoverAll(Rectangle work)
        {
            // Companions is kept in slot order and excludes stored but inactive profiles.
            int[] scales = new int[Companions.Count];
            for (int i = 0; i < scales.Length; i++) scales[i] = Companions[i].saved.scale;
            Point[] targets = RecoveryPositions(work, scales);
            double until = Now + 3;
            for (int i = 0; i < scales.Length; i++) Companions[i].RecoverAt(targets[i], until);
            if (config.desktopOnly) UpdateDesktopOrder();
            else foreach (PetWindow member in RecoveryBackToFront()) DesktopLayer.RestoreTopmost(member.Handle);
            // All invited pets share one file. Write it once, after all positions
            // are final, even for a full roster of 64.
            SaveState();
            if (Companions.Count > 1) Companions[1].SaveState();
        }

        // When space is tight, keep lower heads in front. A smaller pet can
        // otherwise disappear behind a larger one even on the same row.
        IList<PetWindow> RecoveryBackToFront()
        {
            var order = new List<PetWindow>(Companions);
            order.Sort((a, b) => a.Top == b.Top ? b.companionSlot - a.companionSlot : a.Top.CompareTo(b.Top));
            return order;
        }

        void RecoverAt(Point feet, double until)
        {
            ClearFleetGesture();
            bool reveal = windowSuspended;
            windowSuspended = false;
            DetachFromWindow();
            StopAction("recover-all");
            // Suspend motion without scattering the fleet or saving intermediates.
            follow = landingFlight = null;
            gatheringFleet = gatheringIntoPathFormation = false;
            leg = null;
            attention.Reset();
            recoveryUntil = until;
            recoveryPaused = true;
            UpdateClickThrough();
            Point location = Walking.Window(feet, saved.scale);
            pendingLogicalOrigin = location;
            saved.x = location.X;
            saved.y = location.Y;
            saved.positioned = true;
            if (!FollowingMouse && saved.movementMode == Walking.Nearby) SetCenter(feet);
            StartIdle();
            if (reveal) Show();
        }

        // A new action may run immediately. Keep the short visibility override
        // separate so an interrupted ghost can still finish the drag it started.
        void InterruptRecovery() { recoveryPaused = false; }

        bool TickRecovery()
        {
            if (!Recovering) return false;
            if (Now >= recoveryUntil && !clicks.Pressed && !Capture)
            {
                recoveryUntil = 0;
                UpdateClickThrough();
                ApplyCurrentOpacity();
                if (recoveryPaused && !FollowingMouse) RestoreMovement();
                recoveryPaused = false;
                return false;
            }
            if (!recoveryPaused || clicks.Pressed || clicks.Pending) return false;
            var greeting = companionRoster.PrimaryCompanion.socialGreeting;
            if (windowSupport != null || leg != null || landingFlight != null || follow != null ||
                (greeting != null && (greeting.first == this || greeting.second == this)))
            {
                InterruptRecovery();
                return false;
            }
            Present(false);
            return true;
        }

        static Point[] RecoveryPositions(Rectangle work, int[] scales)
        {
            return RecoveryLayout.Positions(work, scales);
        }
    }
}
