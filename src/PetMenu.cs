using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        ToolStripMenuItem Command(string label, Action execute)
        {
            return new ToolStripMenuItem(label, null, delegate { EndFollow(true); execute(); });
        }

        bool MenuVisible { get { return menu != null && menu.Visible; } }
        void FindAnimation()
        {
            menu.Close();
            using (var finder = new AnimationFinder(config, saved.form, SharedFavorites, ToggleSharedFavorite,
                assets, SharedRecent, config.multiplayerEnabled ? CompanionName : "Ralsei", () => RainbowScarf.Paint(saved, Now)))
            {
                finder.Text = "动画图鉴 · " + (config.multiplayerEnabled ? CompanionName + " · " : "") + FormName(this);
                if (finder.ShowDialog(this) != DialogResult.OK || closing || IsDisposed) return;
                EndFollow(true);
                PlayManualAnimation(finder.ActionId);
            }
        }
        ContextMenuStrip GetPetMenu() { return menu ?? (menu = BuildMenu()); }

        ContextMenuStrip BuildMenu()
        {
            var result = new PetMenu();
            var dismissMenu = new ToolStripMenuItem("什么也不做", null, delegate { result.Close(); })
                { Name = "dismissMenu", ShortcutKeyDisplayString = "Esc" };
            var identity = new ToolStripMenuItem { Name = "identity", Enabled = false };
            var scenes = new AnimationGroup("场景动画(&I)", ToggleFavorite) { Name = "events" };
            var favorites = new AnimationGroup("收藏动画(&F)", ToggleFavorite) { Name = "favorites" };
            var join = new ToolStripMenuItem("", null, delegate {
                if (!IsFleetMember) JoinFleet();
            }) { Name = "joinFleet" };
            var leave = new ToolStripMenuItem("这只离队(&K)", null, delegate {
                if (IsInvitedCompanion && IsFleetMember && FleetMembers.Count > 1) LeaveFleet();
            }) { Name = "leaveFleet" };
            var departureSeparator = new ToolStripSeparator();
            var sendBack = new ToolStripMenuItem("送回这只（清除记录）(&D)", null, delegate { SendBackCompanion(); }) {
                Name = "sendBackCompanion", Enabled = IsInvitedCompanion,
                ToolTipText = "只关闭" + CompanionName + "并清除它的个人记录，其他伙伴和收藏保留。"
            };
            var tail = BuildTailCommand(false);
            var sendTail = BuildTailCommand(true);
            var directAdd = BuildAddMembersMenu();
            var manager = new FleetManagementMenu(this);
            var styles = BuildFollowSettings("跟随方式(&J)", "fleetFollowStyle");
            var fleetGhost = FleetGhostItem("directFleetGhost");
            // Partner zero can grow a solo fleet without closing this menu.
            EventHandler returnFromFleetEdit = delegate {
                if (result.Visible && !IsInvitedCompanion && FleetMembers.Count > 1) tail.Available = sendTail.Available = true;
            };
            directAdd.DropDownClosed += returnFromFleetEdit;
            manager.DropDownClosed += returnFromFleetEdit;
            var first = GatheringItem("toggleFleetGatheringFirst");
            var last = GatheringItem("toggleFleetGatheringLast");
            var appearance = new ToolStripMenuItem("外观与穿透(&V)") { Name = "appearance" };
            var forms = new ToolStripMenuItem("切换形态(&F)") { Name = "forms" };
            var white = Command("白羊（不戴帽子）(&W)", delegate { SwitchForm("white"); });
            var black = Command("黑羊（戴帽子）(&B)", delegate { SwitchForm("black"); });
            forms.DropDownItems.AddRange(new ToolStripItem[] { white, black });
            var sizes = new ToolStripMenuItem("调整大小(&S)") { Name = "sizes" };
            for (int i = 1; i <= 8; i++)
            {
                int scale = i;
                var size = Command("&" + i + " 倍", delegate { ChangeScale(scale); });
                size.Tag = scale;
                sizes.DropDownItems.Add(size);
            }
            var ghost = new ToolStripMenuItem("个人幽魂形态(&Y)", null, delegate { TogglePersonalGhost(); }) { Name = "ghostMode" };
            appearance.DropDownItems.AddRange(new ToolStripItem[] { forms, sizes, ghost });
            var settings = new ToolStripMenuItem("全局设置(&S)…", null, delegate { EditConfig(); }) { Name = "settings" };
            var followMouse = GatheringItem("soloFollow");
            var followSettings = BuildFollowSettings("跟随设置(&J)", "soloFollowSettings");
            followSettings.DropDownItems.Add(new ToolStripSeparator());
            var through = new ToolStripMenuItem("跟随时左键穿透(&T)", null, delegate { SetFleetClickThrough(!FleetClickThrough); }) { Name = "followThrough" };
            followSettings.DropDownItems.Add(through);
            followSettings.DropDownOpening += delegate { through.Checked = FleetClickThrough; };
            var companions = BuildCompanionManagementMenu();
            var recovery = RecoveryCommand();
            recovery.Available = false;
            var obsDisplay = BuildObsDisplayMenu();
            result.Items.AddRange(new ToolStripItem[] {
                identity, dismissMenu, new ToolStripSeparator(), followMouse, followSettings, first, join, directAdd, tail, sendTail, last, styles, manager, fleetGhost,
                departureSeparator, leave, sendBack,
                new ToolStripSeparator(), scenes, favorites, BuildMovementMenu(), BuildScarfMenu(), appearance,
                new ToolStripSeparator(), companions, recovery, obsDisplay, settings,
                new ToolStripMenuItem("退出桌宠程序(&X)", null, delegate { ExitApplication(); }) { Name = "exitApplication" }
            });
            foreach (ToolStripItem item in result.Items)
                if (item is ToolStripMenuItem) item.Padding = new Padding(2, 4, 2, 4);
            Action refreshCommands = delegate
            {
                bool member = IsFleetMember, head = IsFleetHead;
                first.Available = member && (head || FleetDispersed);
                last.Available = member && !head && !FleetDispersed;
                identity.Available = config.multiplayerEnabled;
                obsDisplay.Available = config.showObsMenu;
                followMouse.Available = followSettings.Available = !config.multiplayerEnabled;
                styles.ShortcutKeyDisplayString = followSettings.ShortcutKeyDisplayString = FollowSettingsSummary;
                UpdateScarfStatus();
                join.Available = config.multiplayerEnabled && !member;
                join.Text = (FleetMembers.Count == 0 ? "跟随鼠标" : "加入队尾") + "(&K)";
                departureSeparator.Available = sendBack.Available = config.multiplayerEnabled && IsInvitedCompanion;
                leave.Available = member && IsInvitedCompanion && FleetMembers.Count > 1;
                leave.ToolTipText = head && FleetMembers.Count > 1 ? FleetMembers[1].CompanionName + " 将接任队首。" : "";
                directAdd.Available = head;
                tail.Available = sendTail.Available = !IsInvitedCompanion && FleetMembers.Count > 1;
                styles.Available = manager.Available = member;
                fleetGhost.Available = member;
                RefreshFleetMenu();
            };
            // A first invitation can switch modes while the submenu is still in use.
            // Wait until the pointer leaves it before changing the parent layout.
            companions.DropDownClosed += delegate {
                if (result.Visible && identity.Available != config.multiplayerEnabled) refreshCommands();
            };
            result.Opening += delegate(object sender, CancelEventArgs e)
            {
                if (!Enabled || closing || SwitchingForm || clicks.Pressed) { e.Cancel = true; return; }
                menuFollowPointer = pointerPosition();
                attention.Reset(); clicks.Clear();
                refreshCommands();
                white.Checked = saved.form == "white"; black.Checked = !white.Checked;
                foreach (ToolStripMenuItem size in sizes.DropDownItems)
                {
                    int scale = (int)size.Tag;
                    size.Text = "&" + scale + " 倍" + (scale == config.defaultScale ? "（默认）" : "");
                    size.Checked = scale == saved.scale;
                }
                PopulateScenes(scenes);
                PopulateFavorites(favorites);
                Log("menu-open", new { form = saved.form });
            };
            result.Closed += delegate { menuFollowPointer = null; };
            return result;
        }

        string IdentityText
        {
            get
            {
                int pos = FleetMembers.IndexOf(this);
                string name = IsInvitedCompanion ? CompanionName : CompanionName + "（常驻）";
                if (pos < 0) return name + (FleetMembers.Count > 0 ? " · 舰队外" : "") + " · 自由活动";
                return name + (pos == 0 ? " · 队首 " : " · 队员 ") + (pos + 1) + "/" + FleetMembers.Count +
                    (FleetManuallyDispersed ? " · 舰队已散开" : PointerLocked ? " · 鼠标锁定，" + ActivityName(saved.movementMode) : " · 跟随中");
            }
        }

        // Keep the initial command positions until this popup closes. In particular,
        // removing the pet under the pointer still leaves a repeatable tail command.
        void RefreshFleetMenu()
        {
            menu.Items["identity"].Text = IdentityText;
            menu.Items["joinFleet"].Enabled = !IsFleetMember;
            menu.Items["leaveFleet"].Enabled = IsInvitedCompanion && IsFleetMember && FleetMembers.Count > 1;
            menu.Items["addMembers"].Enabled = IsFleetHead;
            menu.Items["fleetManagement"].Enabled = IsFleetMember;
            RefreshTailCommands(menu.Items);
            SetGatheringCaption((ToolStripMenuItem)menu.Items["soloFollow"], "(&K)");
            SetGatheringCaption((ToolStripMenuItem)menu.Items["toggleFleetGatheringFirst"]);
            SetGatheringCaption((ToolStripMenuItem)menu.Items["toggleFleetGatheringLast"]);
            menu.Items["toggleFleetGatheringFirst"].Enabled = menu.Items["toggleFleetGatheringLast"].Enabled = IsFleetMember;
            RefreshFleetGhost((ToolStripMenuItem)menu.Items["directFleetGhost"]);
            menu.Items["directFleetGhost"].Enabled = IsFleetMember;
            var ghost = (ToolStripMenuItem)((ToolStripMenuItem)menu.Items["appearance"]).DropDownItems["ghostMode"];
            ghost.Checked = saved.ghostMode;
            ghost.Text = config.multiplayerEnabled ? "个人幽魂形态(&Y)" : "幽魂形态(&Y)";
            ghost.ShortcutKeyDisplayString = config.multiplayerEnabled && FollowingMouse ? "离队或散开后生效" : "";
            ghost.ToolTipText = config.multiplayerEnabled ? "跟随时使用舰队幽魂设置。个人幽魂可从托盘的「退出幽魂」中关闭。" : "左右键穿透。可从托盘打开菜单关闭幽魂形态。";
        }

        void RefreshOpenFollowMenus()
        {
            if (trayMenu != null && trayMenu.Visible)
            {
                SetGatheringCaption((ToolStripMenuItem)trayMenu.Items["trayToggleFleetGathering"], "");
                RefreshOpenFleetManagement(trayMenu.Items);
            }
            foreach (PetWindow member in Companions)
                if (member.MenuVisible)
                {
                    member.RefreshFleetMenu();
                    member.RefreshOpenFleetManagement(member.menu.Items);
                }
        }

        void RefreshOpenFleetManagement(ToolStripItemCollection items)
        {
            var manager = (ToolStripMenuItem)items["fleetManagement"];
            if (manager.DropDown.Visible)
                SetGatheringCaption((ToolStripMenuItem)manager.DropDownItems["toggleFleetGathering"]);
        }

        void OpenMemberMenu(PetWindow target, ToolStripItem source)
        {
            Point location = Cursor.Position;
            ToolStripDropDown list = source.Owner as ToolStripDropDown;
            while (list != null && list.OwnerItem != null && list.OwnerItem.Owner is ToolStripDropDown)
                list = (ToolStripDropDown)list.OwnerItem.Owner;
            if (list != null) list.Close();
            BeginInvoke((Action)delegate { if (!target.IsDisposed) target.ShowPetMenu(location); });
        }

        ToolStripMenuItem BuildCompanionManagementMenu()
        {
            var group = new FleetSubmenu("伙伴管理(&P)") { Name = "companionManagement" };
            FleetEditItem invite = null;
            invite = new FleetEditItem("邀请伙伴(&A)", delegate {
                InviteCompanion();
                // Keep the solo popup compact until it reopens. Adding rows near
                // the screen edge would move another command under the pointer.
                RefreshInviteCount(invite);
                if (group.DropDownItems["greetNearby"].Available) RefreshSocialMenuItems(group);
            }) { Name = "inviteCompanion" };
            var restore = new ToolStripMenuItem("恢复上次的伙伴(&R)", null, delegate { SetCompanionMode(true); }) {
                Name = "restoreCompanions", ToolTipText = "开启多桌宠模式，恢复上次的伙伴和编队。"
            };
            var members = new ToolStripMenuItem("伙伴菜单(&M)") { Name = "companionMenus" };
            var solo = new ToolStripMenuItem("切回单桌宠模式(&S)", null, delegate { SetCompanionMode(false); }) {
                Name = "switchToSolo", ToolTipText = "只显示常驻伙伴，保留其他伙伴的设置和编队。"
            };
            group.DropDownItems.AddRange(new ToolStripItem[] { invite, restore, members, solo, RecoveryCommand() });
            AddSocialMenuItems(group);
            group.DropDownOpening += delegate {
                bool multi = config.multiplayerEnabled;
                int count = companionRoster.SavedCompanionCount;
                restore.Available = !multi && count > 0;
                restore.ShortcutKeyDisplayString = count + " 只";
                invite.Available = !restore.Available;
                RefreshInviteCount(invite);
                invite.ToolTipText = companionRoster.RosterUnreadable ? "无法读取伙伴存档，请检查 data/companions.json 和备份。" :
                    "每点一次邀请一只独立活动的伙伴，按 Esc 收起菜单。";
                members.Available = solo.Available = multi;
                RefreshSocialMenuItems(group);
            };
            members.DropDownItems.Add("载入名单");
            members.DropDownOpening += delegate {
                ClearMenu(members);
                foreach (PetWindow member in Companions)
                {
                    PetWindow target = member;
                    var row = new ToolStripMenuItem(target.IdentityText + " · " + FormName(target) +
                        (target.EffectiveGhostMode ? "（幽魂）" : "") + MemberKey(members.DropDownItems.Count),
                        null, delegate(object sender, EventArgs e) { OpenMemberMenu(target, (ToolStripItem)sender); })
                        { Tag = target, Enabled = target.Enabled && !target.SwitchingForm };
                    members.DropDownItems.Add(row);
                }
            };
            return group;
        }

        void RefreshInviteCount(ToolStripMenuItem invite)
        {
            invite.Enabled = Companions.Count < MaxCompanions && !companionRoster.RosterUnreadable;
            invite.ShortcutKeyDisplayString = companionRoster.RosterUnreadable ? "存档无法读取" :
                invite.Enabled ? Companions.Count + " / " + MaxCompanions : "桌面已满 " + MaxCompanions + " 只";
        }

        static void ClearMenu(ToolStripMenuItem group)
        {
            while (group.DropDownItems.Count > 0) group.DropDownItems[0].Dispose();
        }
        static string FormName(PetWindow member) { return member.saved.form == "white" ? "白羊" : "黑羊"; }
        static string MemberKey(int index)
        {
            const string keys = "1234567890AB";
            return index < keys.Length ? "(&" + keys[index] + ")" : "";
        }

        void PopulateScenes(ToolStripMenuItem scenes)
        {
            while (scenes.DropDownItems.Count > 0) scenes.DropDownItems[0].Dispose();
            foreach (int chapter in PetConfig.MenuGroups)
            {
                ToolStripMenuItem group = null;
                foreach (PetEvent scene in config.MenuAnimations(chapter))
                {
                    if (group == null)
                    {
                        string label = PetConfig.MenuGroupNames[chapter];
                        if (chapter > 0) label += "(&" + PetConfig.MenuGroupKeys[chapter] + ")";
                        group = new AnimationGroup(label, ToggleFavorite);
                        scenes.DropDownItems.Add(group);
                    }
                    AddEventItem(group, scene);
                }
            }
            scenes.DropDownItems.Add(new ToolStripSeparator());
            scenes.DropDownItems.Add(new ToolStripMenuItem("动画图鉴（查找动画）(&S)…", null, delegate { FindAnimation(); })
                { Name = "findAnimation", ToolTipText = "查找、预览、收藏动画或查看最近播放。" });
            scenes.DropDownItems.Add(Command((config.actions.ContainsKey(action) ? "停止本次动画" : "回到站姿") + "(&T)", delegate {
                PauseWalking(); StopManualAnimation();
            }));
            scenes.DropDownItems.Add(new ToolStripMenuItem("右键动画可收藏") { Enabled = false });
        }

        void PopulateFavorites(ToolStripMenuItem favorites)
        {
            while (favorites.DropDownItems.Count > 0) favorites.DropDownItems[0].Dispose();
            foreach (string id in SharedFavorites)
            {
                PetEvent scene = config.MenuAnimationFor(id);
                if (scene != null) AddEventItem(favorites, scene);
            }
            if (favorites.DropDownItems.Count == 0)
                favorites.DropDownItems.Add(new ToolStripMenuItem("在「场景动画」中右键动画即可收藏") { Enabled = false });
        }

        void ToggleFavorite(ToolStripMenuItem item)
        {
            string id = (string)item.Tag;
            bool added = ToggleSharedFavorite(id);
            RefreshFavoriteMarks(((ToolStripMenuItem)menu.Items["events"]).DropDownItems, id, added);
            PopulateFavorites((ToolStripMenuItem)menu.Items["favorites"]);
        }

        void RefreshFavoriteMarks(ToolStripItemCollection items, string id, bool starred)
        {
            foreach (ToolStripItem entry in items)
            {
                var option = entry as ToolStripMenuItem;
                if (option == null) continue;
                if ((string)option.Tag == id) SetFavoriteMark(option, starred);
                if (option.HasDropDownItems) RefreshFavoriteMarks(option.DropDownItems, id, starred);
            }
        }

        void SetFavoriteMark(ToolStripMenuItem item, bool starred)
        {
            item.ShortcutKeyDisplayString = starred ? "★" : "";
            string change = starred ? "取消收藏" : "收藏";
            var entry = config.MenuAnimationFor((string)item.Tag);
            string play = entry == null || entry.form == saved.form ? "左键播放" :
                "左键临时切换为" + (entry.form == "white" ? "白羊" : "黑羊") + "播放，播完恢复";
            item.ToolTipText = play + "，右键" + change + "（Ctrl+D）";
            item.AccessibleDescription = item.ToolTipText;
        }

        void AddEventItem(ToolStripMenuItem group, PetEvent scene)
        {
            const string keys = PetConfig.MenuItemKeys;
            int index = group.DropDownItems.Count;
            string key = index < keys.Length ? "(&" + keys[index] + ")" : "";
            string label = (scene.form == "white" ? "白羊 · " : "黑羊 · ") + scene.label.Replace("&", "&&") + key;
            ToolStripMenuItem item = Command(label, delegate { PlayManualAnimation(scene.action); });
            item.Tag = scene.action;
            item.Enabled = config.CanPlay(scene.action, scene.form);
            SetFavoriteMark(item, SharedFavorites.Contains(scene.action));
            group.DropDownItems.Add(item);
        }
    }

    internal sealed class AnimationGroup : ToolStripMenuItem
    {
        readonly Action<ToolStripMenuItem> toggle;
        internal AnimationGroup(string label, Action<ToolStripMenuItem> toggle) : base(label) { this.toggle = toggle; }
        protected override ToolStripDropDown CreateDefaultDropDown()
        {
            return new AnimationDropDown(toggle) { OwnerItem = this };
        }
    }

    internal sealed class AnimationDropDown : ToolStripDropDownMenu
    {
        readonly Action<ToolStripMenuItem> toggle;
        ToolStripMenuItem pressed;
        internal AnimationDropDown(Action<ToolStripMenuItem> toggle) { this.toggle = toggle; ShowItemToolTips = true; }

        protected override void WndProc(ref Message m)
        {
            const int rightDown = 0x204, rightUp = 0x205, rightDouble = 0x206;
            if (m.Msg == rightDown || m.Msg == rightDouble || m.Msg == rightUp)
            {
                var row = GetItemAt(new Point(unchecked((int)m.LParam.ToInt64()))) as ToolStripMenuItem;
                if (m.Msg != rightUp) pressed = row;
                else
                {
                    bool same = row != null && row == pressed && row.Tag is string;
                    pressed = null;
                    if (same) toggle(row);
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool ProcessCmdKey(ref Message m, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.D))
                foreach (ToolStripItem entry in Items)
                    if (entry.Selected && entry.Tag is string) { toggle((ToolStripMenuItem)entry); return true; }
            return base.ProcessCmdKey(ref m, keyData);
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            pressed = null;
            base.OnClosed(e);
        }
    }

    internal sealed class PetMenu : ContextMenuStrip, IMessageFilter
    {
        readonly Font menuFont = new Font("Microsoft YaHei UI", 10);
        readonly PetWindow.FleetClickTracker click = new PetWindow.FleetClickTracker();

        internal PetMenu()
        {
            Font = menuFont;
            ShowItemToolTips = true;
            if (!SystemInformation.HighContrast) Renderer = new PetMenuRenderer();
        }

        protected override void OnOpening(CancelEventArgs e)
        {
            base.OnOpening(e);
            if (!e.Cancel) Application.AddMessageFilter(this);
        }

        bool IMessageFilter.PreFilterMessage(ref Message m)
        {
            if (!Visible || m.Msg != 0x0100) return false;
            Keys key = (Keys)m.WParam.ToInt32();
            if (key == Keys.Escape)
            {
                Close(ToolStripDropDownCloseReason.Keyboard);
                return true;
            }
            return false;
        }

        protected override void WndProc(ref Message m)
        {
            if (!click.Handle(this, ref m)) base.WndProc(ref m);
        }

        protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
        {
            click.Reset();
            Application.RemoveMessageFilter(this);
            base.OnClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Application.RemoveMessageFilter(this);
            base.Dispose(disposing);
            if (disposing) menuFont.Dispose();
        }
    }

    internal sealed class PetMenuRenderer : ToolStripProfessionalRenderer
    {
        static readonly Color ink = Color.FromArgb(34, 57, 48);
        static readonly Color hint = Color.FromArgb(81, 106, 92);

        internal PetMenuRenderer() : base(new PetMenuColors()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var item = e.Item as ToolStripMenuItem;
            if (!(e.ToolStrip is PetMenu) || item == null || !item.Enabled || item.RightToLeft == RightToLeft.Yes)
            { base.OnRenderItemText(e); return; }

            // Keep the real mnemonic on the item for keyboard and accessibility clients.
            // Give the label and its key separate columns on the main menu.
            bool label = e.Text == item.Text;
            int key = label ? e.Text.LastIndexOf("(&", StringComparison.Ordinal) : -1;
            string letter = null;
            if (key >= 0 && key + 4 == e.Text.Length)
            {
                letter = e.Text.Substring(key + 2, 1);
                e.Text = e.Text.Substring(0, key);
            }
            e.TextColor = label ? ink : hint;
            base.OnRenderItemText(e);
            if (letter == null || !String.IsNullOrEmpty(item.ShortcutKeyDisplayString)) return;
            Rectangle bounds = e.TextRectangle;
            bounds.Width = item.Width - 2 * bounds.Left;
            TextRenderer.DrawText(e.Graphics, letter, e.TextFont, bounds, hint,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class PetMenuColors : ProfessionalColorTable
    {
        static readonly Color paper = Color.FromArgb(252, 252, 247);
        static readonly Color mint = Color.FromArgb(218, 239, 226);
        static readonly Color line = Color.FromArgb(198, 213, 202);
        public override Color ToolStripDropDownBackground { get { return paper; } }
        public override Color ImageMarginGradientBegin { get { return paper; } }
        public override Color ImageMarginGradientMiddle { get { return paper; } }
        public override Color ImageMarginGradientEnd { get { return paper; } }
        public override Color MenuItemSelected { get { return mint; } }
        public override Color MenuItemBorder { get { return line; } }
        public override Color MenuBorder { get { return line; } }
        public override Color CheckBackground { get { return mint; } }
        public override Color SeparatorDark { get { return line; } }
        public override Color SeparatorLight { get { return paper; } }
    }
}
