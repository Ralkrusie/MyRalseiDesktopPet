using System;
using System.Linq;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace RalseiPet;

internal sealed partial class PetView
{
    // The Win32 tray presenter reads NativeMenu.Items directly, without a
    // NeedsUpdate event. Publish a snapshot after changes, never mid-click.
    Action<NativeMenu> publishTray;
    bool trayQueued;
    readonly record struct TrayMember(PetView View, string Identity, bool Ghost, int Scale, string Timer);
    readonly record struct TrayOptions(bool Multiplayer, bool Following, bool Locked, bool Sync, FollowStyle Style,
        bool Through, bool FleetGhost, int DefaultScale, bool ShowObs, string Display, object Screens);
    TrayMember[] trayMembers = [];
    TrayOptions trayOptions;

    internal void ConnectTray(Action<NativeMenu> publish)
    {
        publishTray = publish;
        Opened += (_, _) => RequestTrayRefresh();
        if (IsVisible) RequestTrayRefresh();
    }

    void RequestTrayRefresh()
    {
        if (publishTray == null || trayQueued || group.Closing) return;
        trayQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            trayQueued = false;
            if (group.Closing || !IsVisible) return;
            var options = new TrayOptions(config.multiplayerEnabled, group.Enabled, group.Locked, State.syncMouse,
                State.fleetFollowStyle, State.fleetClickThrough, State.fleetGhostMode == true,
                config.defaultScale, config.showObsMenu, State.obsDisplayName, config.showObsMenu ? Displays() : null);
            var members = group.Windows.Select(v => new TrayMember(v, v.Identity, v.State.ghostMode, v.Zoom, v.TimerText)).ToArray();
            if (options == trayOptions && members.SequenceEqual(trayMembers)) return;
            trayOptions = options;
            trayMembers = members;
            publishTray(BuildTrayMenu());
        });
    }

    sealed class TrayCommand(Action run) : ICommand
    {
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => run();
    }

    static NativeMenuItem TrayAction(string label, Action run) =>
        new(label) { Command = new TrayCommand(run) };

    // Reuse the pet's management commands, enabled states and confirmations.
    NativeMenuItem TrayGroup(MenuItem item)
    {
        string label = item.Header?.ToString() ?? "";
        if (item.Tag is Action command)
        {
            var action = TrayAction(label, () =>
            {
                if (group.Closing || !group.Windows.Contains(this)) return;
                command();
            });
            action.IsEnabled = item.IsEnabled;
            action.ToolTip = ToolTip.GetTip(item) as string;
            return action;
        }
        var result = new NativeMenuItem(label) { IsEnabled = item.IsEnabled };
        if (item.Items.Count == 0) return result;
        result.Menu = new NativeMenu();
        foreach (var child in item.Items)
        {
            // A tray menu has no implicit owner. Leave via the named roster.
            if (child is MenuItem { Name: "leave" }) continue;
            if (child is MenuItem entry) result.Menu.Items.Add(TrayGroup(entry));
            else if (child is Separator) result.Menu.Items.Add(new NativeMenuItemSeparator());
        }
        return result;
    }

    NativeMenu BuildTrayMenu()
    {
        var menu = new NativeMenu();
        var dismiss = TrayAction("什么也不做", static () => { });
        if (OperatingSystem.IsWindows()) dismiss.Gesture = new KeyGesture(Key.Escape);
        menu.Items.Add(dismiss);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(TrayAction("桌宠菜单", ShowAccessMenu));
        var timers = new NativeMenu();
        foreach (var member in group.Windows.Where(v => v.TimerText.Length != 0))
        {
            string action = member.scarf.Finished ? "清除提醒" : "取消计时";
            timers.Items.Add(TrayAction($"{member.Label}  ·  {member.TimerText}  ·  {action}", member.StopTimer));
        }
        if (timers.Items.Count > 0) menu.Items.Add(new NativeMenuItem("围巾倒计时") { Menu = timers });
        var ghosts = new NativeMenu();
        if (config.multiplayerEnabled && group.Fleet.Count > 0 && State.fleetGhostMode == true)
            ghosts.Items.Add(TrayAction("舰队", () => SetFleetGhost(false)));
        foreach (var member in group.Windows.Where(v => v.State.ghostMode).OrderBy(v => v.slot))
            ghosts.Items.Add(TrayAction(member.Label, () => member.SetPersonalGhost(false)));
        if (ghosts.Items.Count > 0)
            menu.Items.Add(config.multiplayerEnabled
                ? new NativeMenuItem("退出幽魂") { Menu = ghosts }
                : TrayAction("退出幽魂", () => SetPersonalGhost(false)));
        if (pointer.SupportsTracking)
        {
            if (!config.multiplayerEnabled || group.Fleet.Count > 0)
                menu.Items.Add(TrayAction(FollowCaption, group.Toggle));
            else
            {
                var heads = new NativeMenu();
                foreach (var member in group.Windows.OrderBy(v => v.slot))
                    heads.Items.Add(TrayAction(member.Identity, () =>
                    {
                        if (group.Fleet.Count == 0 && group.Windows.Contains(member)) group.Join(member);
                    }));
                menu.Items.Add(new NativeMenuItem("选择队首并开始跟随") { Menu = heads });
            }
        }
        menu.Items.Add(TrayAction("停止跟随并召回", Recall));
        menu.Items.Add(TrayAction("找回所有桌宠", RecoverEveryone));
        if (config.multiplayerEnabled)
        {
            menu.Items.Add(new NativeMenuItemSeparator());
            if (group.Fleet.Count > 0) menu.Items.Add(group.Fleet[0].TrayGroup(group.Fleet[0].FleetMenu()));
        }
        menu.Items.Add(TrayGroup(Partners()));
        if (config.showObsMenu)
        {
            var screens = new NativeMenu();
            foreach (var (id, label) in ObsDisplays())
            {
                var choice = TrayAction(label, () => SelectObsDisplay(id));
                choice.ToggleType = NativeMenuItemToggleType.Radio;
                choice.IsChecked = (State.obsDisplayName ?? "") == (id ?? "");
                screens.Items.Add(choice);
            }
            menu.Items.Add(new NativeMenuItem("OBS 采集显示器") { Menu = screens });
        }
        menu.Items.Add(TrayAction("全局设置…", EditSettings));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(TrayAction("退出桌宠", Close));
        return menu;
    }
}
