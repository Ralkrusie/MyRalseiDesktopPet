using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        ToolStripMenuItem GatheringItem(string name)
        {
            return new ToolStripMenuItem("", null, delegate { ToggleFleetGathering(); }) { Name = name };
        }

        void SetGatheringCaption(ToolStripMenuItem item)
        {
            item.Text = (FleetDispersed ? "舰队集合" : "舰队解散") + "(&G)";
            item.ShortcutKeyDisplayString = companionRoster.PrimaryCompanion.fleetShortcut ?? "";
            item.Enabled = FleetMembers.Count > 0;
        }

        FleetEditItem BuildTailCommand(bool sendBack)
        {
            FleetEditItem item = null;
            item = new FleetEditItem("", delegate {
                var owner = item.Owner;
                PetWindow tail = RemovableFleetTail;
                if (tail == null) return;
                if (sendBack) tail.SendBackCompanion();
                else RemoveFleetTail();
                if (IsDisposed || owner == null || owner.IsDisposed) return;
                if (owner != menu) RefreshTailCommands(owner.Items);
                if (MenuVisible) RefreshFleetMenu();
            }) { Name = sendBack ? "sendBackFleetTail" : "removeFleetTail" };
            return item;
        }

        void RefreshTailCommands(ToolStripItemCollection items)
        {
            var remove = items["removeFleetTail"];
            var send = items["sendBackFleetTail"];
            PetWindow tail = RemovableFleetTail;
            string target = tail == null ? (FleetMembers.Count == 0 ? "舰队已结束" : "只剩队首") :
                tail.CompanionName + (tail == this ? "（这只）" : "");
            remove.Text = "移出队尾 · " + target + "(&R)";
            send.Text = "送回队尾 · " + target + "(&B)";
            remove.Enabled = tail != null;
            send.Enabled = tail != null && tail.IsInvitedCompanion;
            send.ToolTipText = tail != null && !tail.IsInvitedCompanion ? "伙伴0是常驻伙伴。" : "送回队尾伙伴并清除它的个人记录。";
        }

        ToolStripMenuItem FleetGhostItem(string name)
        {
            return new ToolStripMenuItem("舰队幽魂形态(&Y)", null, delegate { ToggleFleetGhost(); })
            {
                Name = name, ToolTipText = "舰队跟随时使用这个开关。舰队解散后，伙伴恢复各自的个人幽魂设置。"
            };
        }

        void RefreshFleetGhost(ToolStripMenuItem item)
        {
            item.Enabled = FleetMembers.Count > 0;
            item.Checked = FleetGhostEnabled;
            item.ShortcutKeyDisplayString = FleetDispersed ? "集合后生效" : "";
        }

        ToolStripMenuItem BuildAddMembersMenu()
        {
            var group = new FleetSubmenu("添加队员(&A)…") { Name = "addMembers" };
            group.DropDownItems.Add("载入名单");
            group.DropDownOpening += delegate {
                ClearMenu(group);
                var invite = new FleetEditItem("邀请一位并加入(&N)", delegate {
                    if (FleetMembers.Count == 0) return;
                    InviteFleetMember();
                    RefreshAddRows(group);
                }) { Name = "inviteFleetMember" };
                foreach (PetWindow member in Companions)
                {
                    if (member.IsFleetMember) continue;
                    PetWindow target = member;
                    var row = new FleetEditItem(target.CompanionName + " · " + FormName(target) +
                        MemberKey(group.DropDownItems.Count), delegate {
                            if (FleetMembers.Count > 0 && !target.IsDisposed && !target.IsFleetMember) target.JoinFleet();
                            RefreshAddRows(group);
                        }) { Tag = target };
                    group.DropDownItems.Add(row);
                }
                if (group.DropDownItems.Count == 0)
                    group.DropDownItems.Add(new ToolStripMenuItem("伙伴已全部入队") { Enabled = false });
                group.DropDownItems.Add(new ToolStripSeparator());
                group.DropDownItems.Add(invite);
                RefreshAddRows(group);
            };
            return group;
        }

        void RefreshAddRows(ToolStripMenuItem group)
        {
            foreach (ToolStripItem item in group.DropDownItems)
            {
                var row = item as ToolStripMenuItem;
                if (row == null) continue;
                var target = row.Tag as PetWindow;
                if (target == null) continue;
                int index = FleetMembers.IndexOf(target);
                row.Checked = index >= 0;
                row.Enabled = !target.IsDisposed && !target.closing && index < 0;
                row.ShortcutKeyDisplayString = index >= 0 ? "已加入 · 第 " + (index + 1) + " 位" : "";
            }
            var invite = (ToolStripMenuItem)group.DropDownItems["inviteFleetMember"];
            invite.Enabled = Companions.Count < MaxCompanions;
            invite.ShortcutKeyDisplayString = invite.Enabled ? Companions.Count + " / " + MaxCompanions : "桌面已满 " + MaxCompanions + " 只";
            if (MenuVisible) RefreshFleetMenu();
        }

        ToolStripMenuItem BuildFleetRosterMenu()
        {
            var roster = new ToolStripMenuItem("队员名单(&M)") { Name = "fleetRoster" };
            roster.DropDownItems.Add("载入名单");
            roster.DropDownOpening += delegate {
                ClearMenu(roster);
                for (int i = 0; i < FleetMembers.Count; i++)
                {
                    PetWindow target = FleetMembers[i];
                    var row = new ToolStripMenuItem((i + 1) + " · " + (i == 0 ? "队首 · " : "") +
                        target.CompanionName + " · " + FormName(target) + MemberKey(i)) { Tag = target };
                    row.DropDownItems.Add(new ToolStripMenuItem("伙伴菜单(&O)", null,
                        delegate(object sender, EventArgs e) { OpenMemberMenu(target, (ToolStripItem)sender); })
                        { Name = "openMember" });
                    if (FleetMembers.Count > 1)
                    {
                        row.DropDownItems.Add(new ToolStripMenuItem("这只离队(&L)", null, delegate {
                            if (!target.IsDisposed && FleetMembers.Count > 1) target.LeaveFleet();
                        }) { Name = "leaveFleet", ShortcutKeyDisplayString = i == 0 ? FleetMembers[1].CompanionName + " 接任" : "" });
                    }
                    else row.DropDownItems.Add(EndFleetItem());
                    roster.DropDownItems.Add(row);
                }
            };
            return roster;
        }

        ToolStripMenuItem EndFleetItem()
        {
            return new ToolStripMenuItem("结束舰队(&E)…", null, delegate {
                int count = FleetMembers.Count;
                if (count > 0 && MessageBox.Show(this, "清空这 " + count + " 位伙伴的舰队名单？伙伴都会留在桌面。",
                    "结束舰队", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK)
                    EndFleet();
            }) { Name = "endFleet" };
        }

        void AddStyleChoices(ToolStripMenuItem group)
        {
            foreach (FollowStyle choice in Enum.GetValues(typeof(FollowStyle)))
            {
                var style = choice;
                string label = style == FollowStyle.Direct ? "普通跟随(&1)" : style == FollowStyle.Spring ? "弹簧跟随(&2)" : "路径跟随(&3)";
                group.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate { SetFleetFollowStyle(style); })
                    { Name = "fleetFollowStyle" + style, Tag = style });
            }
            group.DropDownOpening += delegate {
                foreach (ToolStripItem row in group.DropDownItems)
                    if (row.Tag is FollowStyle) ((ToolStripMenuItem)row).Checked = (FollowStyle)row.Tag == FleetFollowStyle;
            };
        }

        ToolStripMenuItem BuildAllSizesMenu()
        {
            var group = new ToolStripMenuItem("统一调整大小") { Name = "allSizes", ToolTipText = "一次调整桌面上的所有伙伴，包括舰队外的伙伴。之后仍可单独调整。" };
            for (int i = 1; i <= 8; i++)
            {
                int scale = i;
                group.DropDownItems.Add(new ToolStripMenuItem("&" + scale + " 倍", null, delegate {
                    foreach (PetWindow member in Companions)
                    {
                        if (member.saved.scale == scale) continue;
                        member.EndFollow(true);
                        member.ChangeScale(scale);
                    }
                }) { Name = "scale" + scale, Tag = scale });
            }
            group.DropDownOpening += delegate {
                int common = Companions[0].saved.scale;
                foreach (PetWindow member in Companions)
                    if (member.saved.scale != common) { common = 0; break; }
                foreach (ToolStripMenuItem row in group.DropDownItems) row.Checked = (int)row.Tag == common;
            };
            return group;
        }

        sealed class FleetManagementMenu : FleetSubmenu
        {
            internal FleetManagementMenu(PetWindow pet) : base("舰队管理(&Q)…")
            {
                Name = "fleetManagement";
                var styles = new ToolStripMenuItem("跟随方式(&S)") { Name = "fleetFollowStyle" };
                pet.AddStyleChoices(styles);
                var through = new ToolStripMenuItem("跟随时左键穿透(&T)", null, delegate {
                    pet.SetFleetClickThrough(!pet.FleetClickThrough);
                }) { Name = "followThrough", ToolTipText = "指针碰到任一队员时，正在跟随的舰队成员一起变淡。" };
                var ghost = pet.FleetGhostItem("fleetGhost");
                var gather = pet.GatheringItem("toggleFleetGathering");
                DropDownItems.AddRange(new ToolStripItem[] {
                    pet.BuildFleetRosterMenu(), pet.BuildAddMembersMenu(), pet.BuildTailCommand(false), pet.BuildTailCommand(true),
                    new ToolStripSeparator(), pet.BuildAllSizesMenu(),
                    new ToolStripMenuItem("随机分配落点", null, delegate { pet.RandomizeFleetHomes(); }) {
                        Name = "randomFleetHomes", ToolTipText = "替换舰队成员的固定落点，下次解散时飞往新位置。" },
                    new ToolStripSeparator(), styles, through, ghost,
                    new ToolStripSeparator(), gather, pet.EndFleetItem()
                });
                DropDownOpening += delegate {
                    pet.RefreshTailCommands(DropDownItems);
                    pet.SetGatheringCaption(gather);
                    styles.ShortcutKeyDisplayString = StyleName(pet.FleetFollowStyle);
                    foreach (ToolStripMenuItem choice in styles.DropDownItems)
                        choice.Checked = (FollowStyle)choice.Tag == pet.FleetFollowStyle;
                    through.Checked = pet.FleetClickThrough;
                    pet.RefreshFleetGhost(ghost);
                };
            }

            static string StyleName(FollowStyle style)
            {
                return style == FollowStyle.Direct ? "普通跟随" : style == FollowStyle.Spring ? "弹簧跟随" : "路径跟随";
            }
        }

        class FleetSubmenu : ToolStripMenuItem
        {
            internal FleetSubmenu(string label) : base(label) { }
            protected override ToolStripDropDown CreateDefaultDropDown()
            {
                return new FleetDropDown { OwnerItem = this, ShowItemToolTips = true };
            }
        }

        internal sealed class FleetClickTracker
        {
            FleetEditItem pressed;

            internal bool Handle(ToolStripDropDown list, ref Message m)
            {
                const int leftDown = 0x201, leftUp = 0x202, leftDouble = 0x203;
                if (m.Msg != leftDown && m.Msg != leftDouble && m.Msg != leftUp) return false;
                var row = list.GetItemAt(new Point(unchecked((int)m.LParam.ToInt64()))) as FleetEditItem;
                if (m.Msg == leftUp)
                {
                    if (pressed == null) return false;
                    bool matched = row == pressed;
                    pressed = null;
                    if (matched) row.Edit();
                    return true;
                }
                if (row == null) return false;
                pressed = row;
                if (row.Enabled) row.Select();
                return true;
            }

            internal void Reset() { pressed = null; }
        }

        sealed class FleetDropDown : ToolStripDropDownMenu
        {
            readonly FleetClickTracker click = new FleetClickTracker();
            protected override void WndProc(ref Message m)
            {
                if (!click.Handle(this, ref m)) base.WndProc(ref m);
            }
            protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
            {
                click.Reset();
                base.OnClosed(e);
            }
        }

        sealed class FleetEditItem : ToolStripMenuItem
        {
            readonly Action execute;
            internal FleetEditItem(string label, Action execute) : base(label) { this.execute = execute; }
            internal void Edit() { if (Enabled && Available) execute(); }
            protected override void OnClick(EventArgs e) { Edit(); base.OnClick(e); }
            protected override bool DismissWhenClicked { get { return false; } }
            protected override bool ProcessMnemonic(char key)
            {
                if (!Enabled || !Control.IsMnemonic(key, Text)) return false;
                Edit();
                return true;
            }
            protected override bool ProcessDialogKey(Keys key)
            {
                if (Enabled && (key == Keys.Enter || key == Keys.Space)) { Edit(); return true; }
                return base.ProcessDialogKey(key);
            }
        }
    }
}
