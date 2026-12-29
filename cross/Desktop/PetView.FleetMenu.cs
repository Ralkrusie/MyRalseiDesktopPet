using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace RalseiPet;

internal sealed partial class PetView
{
    string Identity
    {
        get
        {
            int index = group.Fleet.IndexOf(this);
            string role = index < 0 ? "队外" : (index == 0 ? "队首" : "队员") + $" {index + 1}/{group.Fleet.Count}";
            string form = State.form == "white" ? "白羊" : "黑羊";
            string status = index < 0 ? "" : !group.Enabled ? "  ·  已解散" : group.Locked ? "  ·  鼠标锁定" : "  ·  跟随中";
            return $"{Label}  ·  {form}  ·  {role}{status}" + (Ghost ? "  ·  幽魂" : "");
        }
    }

    MenuItem SendBackItem() => Item("送回这只（清除记录）", Close, key: Key.D, tip: "送回后会清除这只伙伴的个人记录。");

    MenuItem Partners() => Named(Shortcut(Group("伙伴管理", PartnerRows()), Key.P), "partners");

    Control[] PartnerRows()
    {
        var recover = Item("找回所有桌宠", RecoverEveryone, key: Key.Z);
        if (!config.multiplayerEnabled)
        {
            int saved = group.Stored;
            return [Item(saved == 0 ? "邀请伙伴" : $"恢复上次的伙伴  ·  {saved} 只",
                () => SetMultiplayer(true, saved == 0), key: Key.A), recover];
        }
        var members = group.Windows.OrderBy(v => v.slot)
            .Select((v, i) => Item(v.Identity, () => Dispatcher.UIThread.Post(v.OpenMenu), key: NumberKey(i))).ToArray();
        var invite = Named(Repeat("邀请伙伴", Key.A, () => group.Invite(this, false)), "invite");
        invite.IsEnabled = members.Length < FollowFormation.MaxCompanions;
        ToolTip.SetTip(invite, $"当前 {members.Length} / {FollowFormation.MaxCompanions} 只");
        var commands = new List<Control>
        {
            invite, recover,
            Item("向附近的伙伴打招呼", () => group.Greet(this), enabled: group.Nearest(this, false) != null, key: Key.H),
            Item("自动打招呼", () => { State.autoGreetEnabled = !State.autoGreetEnabled; Save(); }, State.autoGreetEnabled),
            Shortcut(Group("伙伴菜单", members), Key.M),
            Item("退出所有幽魂", () =>
            {
                Main.State.fleetGhostMode = false;
                foreach (var v in group.Windows) v.State.ghostMode = false;
                Main.UpdateKeys();
                Save();
            }, enabled: Main.State.fleetGhostMode == true || group.Windows.Any(v => v.State.ghostMode))
        };
        commands.Add(Item("切回单桌宠模式", () => SetMultiplayer(false, false)));
        return commands.ToArray();
    }

    MenuItem JoinItem() => Item(group.Fleet.Count > 0 ? "加入队尾" : "以这只为队首", () => group.Join(this), key: Key.K);

    MenuItem FleetGhostItem() => Item("舰队幽魂形态", () => SetFleetGhost(Main.State.fleetGhostMode != true),
        Main.State.fleetGhostMode == true, Main.pointer.SupportsClickThrough && group.Fleet.Count > 0,
        Key.Y, "集合跟随时生效。解散后各自恢复个人幽魂设置。");

    MenuItem EndFleet() => Shortcut(Group("结束舰队",
        Item("确认清空舰队名单", group.End, tip: "所有伙伴都会留在桌面上。")), Key.E);

    Control[] RosterRows() => group.Fleet.Select((v, i) =>
    {
        var open = Item("打开菜单", () => Dispatcher.UIThread.Post(v.OpenMenu), key: Key.O);
        var leave = group.Fleet.Count <= 1 ? EndFleet() :
            Item("这只离队", () => group.Leave(v), key: Key.L, tip: i == 0 ? group.Fleet[1].Label + " 将接任队首。" : null);
        return Shortcut(Group(v.Identity, open, leave), NumberKey(i));
    }).ToArray();

    // Keep the popup open for successive additions and tail edits. Resolve
    // the tail at activation time, since the previous one may have left.
    MenuItem Repeat(string label, Key key, Action edit)
    {
        var row = Item(label, () =>
        {
            edit();
            if (ContextMenu.IsOpen) RefreshFleetRows(ContextMenu.Items.OfType<MenuItem>());
        }, key: key);
        row.StaysOpenOnClick = true;
        return row;
    }

    void RefreshFleetRows(IEnumerable<MenuItem> items)
    {
        foreach (var row in items)
        {
            switch (row.Name)
            {
                case "tail": case "sendTail":
                    row.IsVisible = true;
                    RefreshTail(row);
                    break;
                case "identity": row.Header = $"{Identity}  ·  共 {group.Windows.Count} 只"; break;
                case "roster": row.ItemsSource = RosterRows(); break;
                case "add": row.ItemsSource = AddRows(); break;
                case "partners":
                    if (row.IsSubMenuOpen && row.Items.OfType<MenuItem>().FirstOrDefault(i => i.Name == "invite") is MenuItem add)
                    {
                        add.IsEnabled = group.Windows.Count < FollowFormation.MaxCompanions;
                        ToolTip.SetTip(add, $"当前 {group.Windows.Count} / {FollowFormation.MaxCompanions} 只");
                        var list = row.Items.OfType<MenuItem>().FirstOrDefault(i => i.InputGesture?.Key == Key.M);
                        if (list != null) list.ItemsSource = group.Windows.OrderBy(v => v.slot)
                            .Select((v, i) => Item(v.Identity, () => Dispatcher.UIThread.Post(v.OpenMenu), key: NumberKey(i))).ToArray();
                    }
                    else row.ItemsSource = PartnerRows();
                    break;
                case "leave": row.IsEnabled = group.Fleet.Count > 1; break;
                case "manage": RefreshFleetRows(row.Items.OfType<MenuItem>()); break;
            }
        }
    }

    void RefreshTail(MenuItem row)
    {
        bool send = row.Name == "sendTail";
        var tail = group.Fleet.Count > 1 ? group.Fleet[^1] : null;
        row.Header = (send ? "送回队尾" : "移出队尾") + "  ·  " + (tail?.Label ?? "只剩队首");
        row.IsEnabled = tail != null && (!send || tail.slot != 0);
        ToolTip.SetTip(row, send ? "送回会清除该伙伴的记录，常驻伙伴0不能送回。" : "移出后伙伴继续留在桌面。");
    }

    MenuItem TailItem(bool send, bool topLevel = false)
    {
        var row = Repeat("", send ? Key.B : Key.R, () =>
        {
            if (group.Fleet.Count <= 1) return;
            var target = group.Fleet[^1];
            if (!send) group.Leave(target);
            else if (target.slot != 0) target.Close();
        });
        row.Name = send ? "sendTail" : "tail";
        row.IsVisible = !topLevel || group.Fleet.Count > 1;
        RefreshTail(row);
        return row;
    }

    Control[] AddRows()
    {
        var rows = group.Windows.Where(v => !v.Joined).OrderBy(v => v.slot)
            .Select((v, i) => (Control)Repeat(v.Identity, i < 12 ? NumberKey(i) : Key.None, () => group.Join(v))).ToList();
        if (rows.Count == 0) rows.Add(Hint("伙伴已全部入队"));
        rows.Add(new Separator());
        var invite = Repeat($"邀请新伙伴加入  ·  {group.Windows.Count} / {FollowFormation.MaxCompanions}",
            Key.N, () => group.Invite(this, true));
        invite.IsEnabled = group.Windows.Count < FollowFormation.MaxCompanions;
        rows.Add(invite);
        return rows.ToArray();
    }

    MenuItem AddMembers() => Named(Shortcut(Group("添加队员", AddRows()), Key.A), "add");

    static MenuItem Named(MenuItem item, string name)
    {
        item.Name = name;
        return item;
    }

    MenuItem LeaveItem() => Named(Item("这只离队", () => group.Leave(this), key: Key.K), "leave");

    MenuItem FleetMenu()
    {
        var commands = new List<Control>();
        if (!Joined) commands.Add(JoinItem());
        else if (group.Fleet.Count > 1) commands.Add(LeaveItem());
        if (group.Fleet.Count > 0)
        {
            commands.Add(Named(Shortcut(Group("队员名单", RosterRows()), Key.M), "roster"));
            commands.Add(AddMembers());
            commands.Add(TailItem(false));
            commands.Add(TailItem(true));
            commands.Add(new Separator());
            commands.Add(Item("随机分配落点", () => group.RandomHomes(pet.Work),
                tip: "替换所有队员的固定落点，下次解散时生效。"));
            if (Main.pointer.SupportsTracking)
            {
                commands.Add(FollowMenu(Key.S));
                commands.Add(ThroughItem());
                commands.Add(FleetGhostItem());
                commands.Add(FollowToggle(Key.G));
            }
            commands.Add(EndFleet());
        }
        commands.Add(Sizes(true));
        return Named(Shortcut(Group("舰队管理", commands.ToArray()), Key.Q), "manage");
    }
}
