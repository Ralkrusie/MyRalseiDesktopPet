using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;

namespace RalseiPet;

internal sealed partial class PetView
{
    static MenuItem Shortcut(MenuItem item, Key key, string tip = null)
    {
        if (key != Key.None) item.InputGesture = new KeyGesture(key);
        if (tip != null) ToolTip.SetTip(item, tip);
        return item;
    }

    static MenuItem Item(string text, Action select, bool selected = false, bool enabled = true,
        Key key = Key.None, string tip = null)
    {
        var item = new MenuItem { Header = (selected ? "✓  " : "") + text, IsEnabled = enabled, Tag = select };
        item.Click += (_, _) => select();
        return Shortcut(item, key, tip);
    }

    static MenuItem Group(string title, params Control[] children) =>
        new() { Header = title, ItemsSource = children };

    static MenuItem Hint(string text) => new() { Header = text, IsEnabled = false };

    static Key NumberKey(int index) => index switch
    {
        >= 0 and < 9 => Key.D1 + index,
        9 => Key.D0,
        >= 10 and < 36 => Key.A + (index - 10),
        _ => Key.None
    };

    // InputGesture displays the shortcut in the Fluent menu. Resolve it only
    // in the current submenu, independently of labels, counts and check marks.
    void MenuKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None || !ContextMenu.IsOpen) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ContextMenu.Close();
            return;
        }

        var items = ContextMenu.Items.OfType<MenuItem>();
        while (items.FirstOrDefault(i => i.IsSubMenuOpen) is MenuItem open)
            items = open.Items.OfType<MenuItem>();
        var key = e.Key is >= Key.NumPad0 and <= Key.NumPad9 ? Key.D0 + (e.Key - Key.NumPad0) : e.Key;
        var item = items.FirstOrDefault(i => i.InputGesture?.Key == key);
        if (item?.IsEnabled != true) return;
        e.Handled = true;
        if (item.Tag is Action run)
        {
            if (!item.StaysOpenOnClick) ContextMenu.Close();
            run();
        }
        else
        {
            item.Focus();
            item.IsSubMenuOpen = true;
        }
    }

    string FollowCaption
    {
        get
        {
            if (config.multiplayerEnabled)
                return group.Locked ? (group.Enabled ? "解锁后保持解散" : "解锁后集合") : group.Enabled ? "解散舰队" : "集合舰队";
            if (group.Locked) return group.Enabled ? "解锁后保持自由活动" : "解锁后跟随鼠标";
            if (OperatingSystem.IsWindows() && Main.State.syncMouse)
                return group.Enabled ? "关闭鼠标同步" : "开启鼠标同步";
            return group.Enabled ? "停止跟随鼠标" : "开始跟随鼠标";
        }
    }

    MenuItem FollowToggle(Key key) => Item(FollowCaption, group.Toggle, enabled: Main.pointer.SupportsTracking,
        key: key, tip: OperatingSystem.IsWindows() ? $"全局快捷键  {config.fleetHotkey}" : null);

    MenuItem ThroughItem()
    {
        var state = Main.State;
        return Item(OperatingSystem.IsWindows() ? "跟随时左键穿透" : "跟随时穿透所有鼠标点击",
            () => Main.ApplyFleetPreferences(state.fleetFollowStyle, !state.fleetClickThrough),
            state.fleetClickThrough, Main.pointer.SupportsClickThrough, Key.T);
    }

    MenuItem FollowMenu(Key key = Key.J)
    {
        var state = Main.State;
        MenuItem Follow(string label, FollowStyle style) =>
            Item(label, () => Main.ApplyFleetPreferences(style, state.fleetClickThrough),
                state.fleetFollowStyle == style, key: NumberKey((int)style));
        var controls = new List<Control>();
        if (OperatingSystem.IsWindows())
        {
            var owner = group.Fleet.FirstOrDefault() ?? this;
            controls.Add(Item("持续跟随", () => group.Start(owner, state.fleetFollowStyle, false), !state.syncMouse,
                key: Key.C, tip: "立即开始跟随，鼠标锁定时继续跟随。"));
            controls.Add(Item("同步鼠标", () => group.Start(owner, state.fleetFollowStyle, true), state.syncMouse,
                key: Key.M, tip: "立即启用同步，锁定时恢复预选活动。"));
            controls.Add(new Separator());
        }
        controls.Add(Follow("普通跟随", FollowStyle.Direct));
        controls.Add(Follow("弹簧跟随", FollowStyle.Spring));
        controls.Add(Follow("路径跟随", FollowStyle.Path));
        controls.Add(Hint("切换方式会保留当前跟随开关"));
        controls.Add(new Separator());
        if (!config.multiplayerEnabled || group.Fleet.Count != 0)
            controls.Add(FollowToggle(config.multiplayerEnabled ? Key.G : Key.K));
        controls.Add(ThroughItem());
        controls.Add(Hint("指针停在屏幕左上角 1 秒可恢复交互"));
        return Shortcut(Group("跟随设置", controls.ToArray()), key);
    }

    MenuItem ActivityMenu()
    {
        MenuItem Activity(string label, string mode, Key key) =>
            Item(label, () => SelectActivity(mode), State.movementMode == mode, key: key);
        var rows = new List<Control>();
        if (pet.Following && (Main.State.syncMouse || config.multiplayerEnabled))
            rows.Add(Hint(Main.State.syncMouse ? "鼠标锁定时的活动" : "离开跟随后恢复的活动"));
        rows.Add(Activity("原地陪伴", Walking.Still, Key.D1));
        rows.Add(Activity("附近散步", Walking.Nearby, Key.D2));
        rows.Add(Activity("桌边漫游", Walking.Edge, Key.D3));
        rows.Add(new Separator());
        rows.Add(Item("把这里设为固定落点", () =>
        {
            State.homeX = pet.Feet.X;
            State.homeY = pet.Feet.Y;
            State.hasHome = true;
            Save();
        }, key: Key.P));
        rows.Add(Item(Joined && pet.Following ? "这只离队并回到固定落点" : "回到固定落点", FlyHome, enabled: State.hasHome, key: Key.C));
        AddWindowCommands(rows);
        return Shortcut(Group("活动与落点", rows.ToArray()), Key.M);
    }

    void ChangeForm(string form)
    {
        if (State.form == form) return;
        if (Hanging || falling || splat) ResetWindowPose();
        pet.SwitchForm(Now);
        Save();
    }

    MenuItem Sizes(bool all)
    {
        var sizes = Enumerable.Range(1, 8).Select(n =>
            Item($"{n} 倍" + (n == config.defaultScale ? "（默认）" : ""), () =>
            {
                foreach (var v in group.Windows)
                    if ((all || v == this) && v.Zoom != n) v.pet.Resize(n, Now);
                group.Reconcile();
                Save();
            }, all ? group.Windows.All(v => v.Zoom == n) : Zoom == n, key: NumberKey(n - 1)));
        return Shortcut(Group(all ? "统一调整大小" : "桌宠大小", sizes.ToArray()), all ? Key.None : Key.S);
    }

    MenuItem AppearanceMenu()
    {
        bool white = State.form == "white";
        var forms = Shortcut(Group("切换形态",
            Item("白羊（不戴帽子）", () => ChangeForm("white"), white, key: Key.W),
            Item("黑羊（戴帽子）", () => ChangeForm("black"), !white, key: Key.B)), Key.F);
        var personal = Item(config.multiplayerEnabled ? "个人幽魂形态" : "幽魂形态",
            () => SetPersonalGhost(!State.ghostMode), State.ghostMode, pointer.SupportsClickThrough, Key.Y,
            config.multiplayerEnabled && pet.Following ? "离队或解散后生效，跟随期间使用舰队幽魂设置。" : "左右键穿透，可从托盘退出幽魂。");
        return Shortcut(Group("外观与穿透", forms, Sizes(false), personal,
            Item("启用风", () => Main.ApplyWindPreference(!Main.State.windEnabled), Main.State.windEnabled)), Key.V);
    }

    internal void BuildMenu()
    {
        var menu = ContextMenu.Items;
        menu.Clear();
        sceneMarks.Clear();
        var dismiss = Item("什么也不做", ContextMenu.Close, key: Key.Escape);
        dismiss.Name = "dismissMenu";
        menu.Add(dismiss);
        if (config.multiplayerEnabled) menu.Add(Named(Hint($"{Identity}  ·  共 {group.Windows.Count} 只"), "identity"));
        if ((group.Warning ?? Main.shortcutWarning ?? Main.obsFailure) is string warning) menu.Add(Hint(warning));
        menu.Add(new Separator());
        if (Main.pointer.SupportsTracking)
        {
            if (!config.multiplayerEnabled) menu.Add(FollowToggle(Key.K));
            else if (Joined) menu.Add(FollowToggle(Key.G));
            menu.Add(FollowMenu());
        }
        else menu.Add(Hint(pointer.IsWaylandSession ? "Wayland 下无法全局跟随" : "无法读取全局鼠标位置"));
        if (config.multiplayerEnabled)
        {
            if (!Joined) menu.Add(JoinItem());
            else
            {
                menu.Add(FleetGhostItem());
                if (group.Fleet[0] == this) menu.Add(AddMembers());
                if (slot == 0)
                {
                    menu.Add(TailItem(false, true));
                    menu.Add(TailItem(true, true));
                }
                if (group.Fleet.Count > 1) menu.Add(LeaveItem());
            }
            menu.Add(FleetMenu());
            if (slot != 0) menu.Add(SendBackItem());
        }
        menu.Add(new Separator());
        bool white = State.form == "white";
        menu.Add(Item(white ? "戴上帽子" : "摘下帽子", () => ChangeForm(white ? "black" : "white")));
        menu.Add(Chapters(false));
        menu.Add(Favorites());
        menu.Add(ActivityMenu());
        menu.Add(AppearanceMenu());
        menu.Add(new Separator());
        menu.Add(Partners());
        if (config.showObsMenu || Main.obsFailure != null) menu.Add(Main.ObsMenu());
        menu.Add(Item("全局设置…", Main.EditSettings, key: Key.S));
        menu.Add(Item("退出桌宠", Main.Close, key: Key.X));
    }
}
