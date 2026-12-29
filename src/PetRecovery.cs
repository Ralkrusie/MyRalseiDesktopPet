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
            var points = new Point[scales.Length];
            // Try natural spacing first, then reduce the spacing, not the sprites.
            // Each row starts at the center and alternates right and left.
            for (int spacing = 100; spacing >= 0; spacing -= 5)
            {
                int bottom = work.Bottom, rowHeight = 0, rowStart = 0, i = 0;
                int center = work.Left + work.Width / 2, left = center, right = center;
                int leftWidth = 0, rightWidth = 0;
                while (i < scales.Length)
                {
                    int scale = scales[i], height = AssetBank.Ground * scale;
                    if (spacing > 0 && bottom - height < work.Top) break;
                    int x = center;
                    int before = AssetBank.Center * scale, after = (AssetBank.BodyWidth - AssetBank.Center) * scale;
                    if (i != rowStart)
                    {
                        int nextLeft = left - Math.Max(1, (leftWidth + after + 6) * spacing / 100);
                        int nextRight = right + Math.Max(1, (rightWidth + before + 6) * spacing / 100);
                        bool fitsLeft = nextLeft - before >= work.Left;
                        bool fitsRight = nextRight + after <= work.Right;
                        if (!fitsLeft && !fitsRight)
                        {
                            bottom -= Math.Max(1, (rowHeight + 6) * spacing / 100);
                            rowStart = i;
                            rowHeight = 0;
                            continue;
                        }
                        x = fitsRight && (!fitsLeft || (i - rowStart) % 2 == 1) ? nextRight : nextLeft;
                    }
                    if (x <= center) { left = x; leftWidth = before; }
                    if (x >= center) { right = x; rightWidth = after; }
                    rowHeight = Math.Max(rowHeight, height);
                    points[i++] = Walking.Fit(new Point(x, bottom), work, scale);
                }
                if (i == scales.Length) break;
            }
            return points;
        }
    }
}
