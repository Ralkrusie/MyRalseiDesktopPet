using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        const int MenuHotKeyId = 1;
        const int FleetHotKeyId = 3;
        const string MenuFallback = "Ctrl+Alt+Shift+R";
        NotifyIcon trayIcon;
        PetMenu trayMenu;
        ToolStripMenuItem trayTimers;
        Icon trayImage;
        string menuShortcut;
        string requestedShortcut;
        string fleetShortcut, requestedFleetKey;
        internal bool FleetGhostEnabled { get { return companionRoster.PrimaryCompanion.saved.fleetGhostMode.GetValueOrDefault(); } }
        PetWindow TrayAccessTarget
        {
            get
            {
                if (EffectiveGhostMode) return this;
                if (!FleetDispersed && FleetMembers.Count > 0 && FleetGhostEnabled) return FleetMembers[0];
                foreach (PetWindow member in Companions)
                    if (member.EffectiveGhostMode) return member;
                return this;
            }
        }

        void CreateTrayIcon()
        {
            trayImage = Icon.ExtractAssociatedIcon(typeof(PetWindow).Assembly.Location);
            trayMenu = new PetMenu();
            var toggle = GatheringItem("trayToggleFleetGathering");
            var choose = new ToolStripMenuItem("选择队首并开始跟随") { Name = "chooseFleetHead" };
            choose.DropDownItems.Add("选择桌宠");
            choose.DropDownOpening += delegate {
                while (choose.DropDownItems.Count > 0) choose.DropDownItems[0].Dispose();
                foreach (PetWindow member in Companions)
                {
                    PetWindow target = member;
                    choose.DropDownItems.Add(member.CompanionName + (member.saved.form == "white" ? " · 白羊" : " · 黑羊"), null,
                        delegate { if (!target.IsDisposed && !target.closing && FleetMembers.Count == 0) target.JoinFleet(); });
                }
            };
            var manage = new FleetManagementMenu(this);
            var exitGhost = new ToolStripMenuItem("退出幽魂") { Name = "exitGhost" };
            trayTimers = new ToolStripMenuItem("围巾倒计时(&S)") { Name = "scarfTimers" };
            var obsDisplay = BuildObsDisplayMenu();
            var dismissMenu = new ToolStripMenuItem("什么也不做", null, delegate { trayMenu.Close(); })
                { Name = "dismissMenu", ShortcutKeyDisplayString = "Esc" };
            trayMenu.Items.AddRange(new ToolStripItem[] { dismissMenu, new ToolStripSeparator(), RecoveryCommand(), exitGhost, trayTimers, toggle, choose, manage, BuildCompanionManagementMenu(),
                obsDisplay, new ToolStripMenuItem("全局设置…", null, delegate { EditConfig(); }),
                new ToolStripSeparator(), new ToolStripMenuItem("退出桌宠程序", null, delegate { ExitApplication(); }) });
            trayMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                recoveryMenuPoint = pointerPosition();
                // A form change blocks the personal menu. Keep recovery reachable
                // from the tray even while the hat is in flight.
                if (!config.multiplayerEnabled && !SwitchingForm)
                {
                    e.Cancel = true;
                    Point screen = recoveryMenuPoint;
                    BeginInvoke((Action)delegate { if (!closing) OpenPetMenu(screen, true); });
                    return;
                }
                menuFollowPointer = pointerPosition();
                obsDisplay.Available = config.showObsMenu;
                FillGhostRecovery(exitGhost);
                FillTrayTimers();
                choose.Available = config.multiplayerEnabled && FleetMembers.Count == 0;
                manage.Available = toggle.Available = config.multiplayerEnabled && FleetMembers.Count > 0;
                SetGatheringCaption(toggle, "");
            };
            trayMenu.Closed += delegate { if (!MenuVisible) menuFollowPointer = null; };
            trayIcon = new NotifyIcon { Icon = trayImage, ContextMenuStrip = trayMenu, Text = WindowTitle };
            // NotifyIcon already opens its ContextMenuStrip on right release.
            trayIcon.MouseClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left && !trayMenu.Visible)
                {
                    Native.SetForegroundWindow(Handle);
                    trayMenu.Show(this, PointToClient(Cursor.Position));
                }
            };
        }

        void FillTrayTimers()
        {
            ClearMenu(trayTimers);
            foreach (PetWindow member in Companions)
            {
                if (!member.ScarfTimerRunning && !member.ScarfTimerFinished) continue;
                PetWindow target = member;
                var row = new ToolStripMenuItem("", null, delegate {
                    if (!target.IsDisposed && !target.closing) target.CancelScarfTimer();
                }) { Tag = target };
                RefreshTrayTimer(row);
                trayTimers.DropDownItems.Add(row);
            }
            trayTimers.Available = trayTimers.DropDownItems.Count != 0;
        }

        static void RefreshTrayTimer(ToolStripMenuItem row)
        {
            var member = (PetWindow)row.Tag;
            row.Enabled = !member.IsDisposed && !member.closing && (member.ScarfTimerRunning || member.ScarfTimerFinished);
            row.Text = member.CompanionName + (member.ScarfTimerFinished ? " · 清除到点提醒" : " · 取消倒计时");
            row.ShortcutKeyDisplayString = row.Enabled ? member.ScarfTimerStatus : "";
        }

        void FillGhostRecovery(ToolStripMenuItem group)
        {
            while (group.DropDownItems.Count > 0) group.DropDownItems[0].Dispose();
            if (!FleetDispersed && FleetMembers.Count > 0 && FleetGhostEnabled)
            {
                group.DropDownItems.Add(new ToolStripMenuItem("舰队", null, delegate {
                    if (FleetMembers.Count > 0 && !FleetDispersed && FleetGhostEnabled) companionRoster.SetFleetGhost(this, false);
                }) { Name = "exitFleetGhost" });
            }
            foreach (PetWindow member in Companions)
            {
                if (member.FollowingMouse || !member.saved.ghostMode) continue;
                PetWindow target = member;
                group.DropDownItems.Add(new ToolStripMenuItem(target.CompanionName, null, delegate {
                    if (!target.IsDisposed && !target.closing && !target.FollowingMouse)
                        target.SetPersonalGhost(false);
                }) { Tag = target });
            }
            group.Available = group.DropDownItems.Count > 0;
        }

        void CloseCompanionMenus()
        {
            if (trayMenu != null && trayMenu.Visible) trayMenu.Close();
            foreach (PetWindow pet in Companions)
                if (pet.MenuVisible) pet.menu.Close();
        }

        internal void ApplyFleetPreferences(FollowStyle style, bool through)
        {
            companionRoster.SetFleetPreferences(this, style, through);
            if (FleetFollowStyle != style || FleetClickThrough != through)
                throw new InvalidOperationException("跟随设置未能应用。");
        }

        void ShowPetMenu(Point screen)
        {
            OpenPetMenu(screen, false);
        }

        void OpenPetMenu(Point screen, bool fromTray)
        {
            if (!Enabled || !loaded || closing || SwitchingForm || clicks.Pressed || MenuVisible) return;
            recoveryMenuPoint = fromTray ? screen : pointerPosition();
            var popup = GetPetMenu();
            popup.Items["recoverAll"].Available = fromTray;
            Native.SetForegroundWindow(Handle);
            popup.Show(this, PointToClient(screen));
        }

        void TogglePersonalGhost() { SetPersonalGhost(!saved.ghostMode); }

        void SetPersonalGhost(bool enabled)
        {
            if (saved.ghostMode == enabled) return;
            saved.ghostMode = enabled;
            try { WriteState(); }
            catch (Exception ex)
            {
                saved.ghostMode = !enabled;
                MessageBox.Show(this, "无法保存伙伴幽魂设置。\n" + ex.Message, WindowTitle);
                return;
            }
            if (config.multiplayerEnabled && FollowingMouse) return;
            RefreshGhostEffects();
            UpdateMenuShortcut();
            if (enabled) ShowGhostRecoveryHint(config.multiplayerEnabled ? CompanionName : "桌宠");
        }

        void ToggleFleetGhost()
        {
            if (FleetMembers.Count == 0) return;
            bool enabled = !FleetGhostEnabled;
            if (companionRoster.SetFleetGhost(this, enabled) && enabled && !FleetDispersed) ShowGhostRecoveryHint("舰队");
        }

        void ShowGhostRecoveryHint(string subject)
        {
            companionRoster.PrimaryCompanion.trayIcon.ShowBalloonTip(3500, subject + "已进入幽魂形态",
                config.multiplayerEnabled ? "单击任务栏的 Ralsei 图标，选择「退出幽魂 → " + subject + "」。" :
                "单击任务栏的 Ralsei 图标，在「外观与穿透」关闭「幽魂形态」。", ToolTipIcon.None);
        }

        void RefreshGhostEffects()
        {
            attention.Reset();
            if (EffectiveGhostMode)
            {
                if (config.muteGhostSounds) StopSceneSound();
                if (PullingScarf) CancelScarfPull();
                if (clicks.Pressed || clicks.Pending)
                {
                    bool dragged = clicks.Dragged;
                    clicks.Clear();
                    positionOnlyPress = false;
                    Capture = false;
                    if (dragged) Dropped();
                }
            }
            UpdateClickThrough();
            ApplyCurrentOpacity();
        }

        bool RegisterMenuKey(int id, string value)
        {
            MenuKey key = MenuKey.Parse(value);
            return Native.RegisterHotKey(Handle, id, key.Mask | 0x4000, key.Key);
        }

        void CheckMenuShortcut(PetConfig candidate)
        {
            if (IsInvitedCompanion) { companionRoster.PrimaryCompanion.CheckMenuShortcut(candidate); return; }
            bool followChanged = candidate.fleetHotkey != config.fleetHotkey;
            if (followChanged && !CanRegisterKey(candidate.fleetHotkey))
                throw new InvalidOperationException("跟随／舰队快捷键 " + candidate.fleetHotkey + " 已被占用。");
            if (candidate.menuHotkey == config.menuHotkey && candidate.menuHotkeyAllModes == config.menuHotkeyAllModes &&
                !(followChanged && candidate.fleetHotkey == menuShortcut)) return;
            if (CanRegisterKey(candidate.menuHotkey) || (candidate.menuHotkey == MenuKey.Default &&
                candidate.fleetHotkey != MenuFallback && CanRegisterKey(MenuFallback))) return;
            throw new InvalidOperationException("菜单快捷键 " + candidate.menuHotkey + " 已被占用。");
        }
        bool CanRegisterKey(string combination)
        {
            if (combination == menuShortcut || combination == fleetShortcut) return true;
            const int probe = 2;
            if (!RegisterMenuKey(probe, combination)) return false;
            Native.UnregisterHotKey(Handle, probe);
            return true;
        }

        void UpdateMenuShortcut(bool retryUnavailable = false)
        {
            if (IsInvitedCompanion) { companionRoster.PrimaryCompanion.UpdateMenuShortcut(retryUnavailable); return; }
            if (retryUnavailable)
            {
                if (menuShortcut == null) requestedShortcut = null;
                if (fleetShortcut == null) requestedFleetKey = null;
            }
            bool active = config.menuHotkeyAllModes;
            foreach (PetWindow member in Companions)
                if (member.EffectiveGhostMode) { active = true; break; }
            if (!active || requestedShortcut != config.menuHotkey || menuShortcut == config.fleetHotkey) ReleaseMenuShortcut();
            if (!CanToggleFollowGathering || requestedFleetKey != config.fleetHotkey) ReleaseFleetShortcut();
            if (CanToggleFollowGathering && requestedFleetKey == null)
            {
                requestedFleetKey = config.fleetHotkey;
                if (RegisterMenuKey(FleetHotKeyId, config.fleetHotkey)) fleetShortcut = config.fleetHotkey;
                else trayIcon.ShowBalloonTip(3500, "跟随快捷键不可用", config.fleetHotkey + " 已被占用。可从托盘菜单选择「" + FollowGatheringCommand + "」。", ToolTipIcon.Info);
            }
            if (active && requestedShortcut == null)
            {
                requestedShortcut = config.menuHotkey;
                if (RegisterMenuKey(MenuHotKeyId, config.menuHotkey))
                    menuShortcut = config.menuHotkey;
                else if (config.menuHotkey == MenuKey.Default && config.fleetHotkey != MenuFallback && RegisterMenuKey(MenuHotKeyId, MenuFallback))
                    menuShortcut = MenuFallback;
                else trayIcon.ShowBalloonTip(3500, "菜单快捷键不可用", config.menuHotkey + " 已被占用。单击托盘图标可打开菜单。", ToolTipIcon.Info);
            }
            PetWindow target = TrayAccessTarget;
            trayIcon.Text = (target.EffectiveGhostMode ? (!config.multiplayerEnabled ? "桌宠" : target.FollowingMouse ? "舰队" : target.CompanionName) +
                " · 幽魂形态\n单击可退出幽魂" : "Ralsei 桌宠 · 单击打开菜单") +
                (menuShortcut != null ? " · " + menuShortcut : active ? " · 快捷键不可用" : "");
        }

        void ReleaseMenuShortcut()
        {
            requestedShortcut = null;
            if (menuShortcut == null) return;
            Native.UnregisterHotKey(Handle, MenuHotKeyId);
            menuShortcut = null;
        }
        void ReleaseFleetShortcut()
        {
            requestedFleetKey = null;
            if (fleetShortcut == null) return;
            Native.UnregisterHotKey(Handle, FleetHotKeyId);
            fleetShortcut = null;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            hostRefreshPosted = false;
            if (cursorLockDetector != null) cursorLockDetector.Reset();
            ReleaseMenuShortcut();
            ReleaseFleetShortcut();
            base.OnHandleDestroyed(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (config.desktopOnly) DesktopLayer.Place(Handle, DesktopLayer.Surface());
            if (loaded && !closing && trayIcon != null) UpdateMenuShortcut();
        }

        void DisposeTrayIcon()
        {
            ReleaseMenuShortcut();
            ReleaseFleetShortcut();
            if (trayIcon != null) { trayIcon.Dispose(); trayIcon = null; }
            if (trayMenu != null) { trayMenu.Dispose(); trayMenu = null; }
            if (trayImage != null) { trayImage.Dispose(); trayImage = null; }
        }
    }
}
