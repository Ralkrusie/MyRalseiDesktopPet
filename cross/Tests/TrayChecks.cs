using System;
using System.Drawing;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RalseiPet;

internal static class TrayChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    static NativeMenuItem Find(NativeMenu menu, string name) =>
        menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == name);

    static void Click(NativeMenuItem item)
    {
        Check(item.IsEnabled && item.Command?.CanExecute(null) == true, $"Inactive tray command {item.Header}");
        item.Command.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.obsEnabled = config.sceneSoundsEnabled = false;
        config.showObsMenu = true;
        var dir = Directory.CreateTempSubdirectory("ralsei-tray-");
        string file = Path.Combine(dir.FullName, "state.json");
        Json.WriteAtomic(file, new PetState
        {
            form = "white", scale = 2, ghostMode = true, soloFollowEnabled = true, fleetSlots = []
        });
        var view = new PetView(root, config, file, new DesktopPointer(() => new Point(320, 240)));
        NativeMenu tray = null;
        view.ConnectTray(menu => tray = menu);
        try
        {
            view.Show();
            Dispatcher.UIThread.RunJobs();
            var first = tray;
            string before = File.ReadAllText(file);
            var dismiss = (NativeMenuItem)tray.Items[0];
            Check(dismiss.Header == "什么也不做", "First tray row should dismiss");
            Click(dismiss);
            Check(view.State.ghostMode && view.Session.Following && view.IsVisible &&
                File.ReadAllText(file) == before && !File.Exists(file + ".bak"), "Dismiss changed the session");
            view.Party.Reconcile();
            Dispatcher.UIThread.RunJobs();
            Check(tray == first, "Unchanged tray was rebuilt");
            Click(Find(tray, "退出幽魂"));
            Check(!view.State.ghostMode && view.Session.Following, "Solo ghost recovery stopped following");
            Click(Find(tray, "停止跟随鼠标"));
            Check(!view.Party.Enabled && Find(tray, "开始跟随鼠标").IsEnabled, "Stale follow toggle");
            var monitors = Find(tray, "OBS 采集显示器").Menu;
            Click((NativeMenuItem)monitors.Items[1]);
            Check(view.State.obsDisplayName == "1" &&
                ((NativeMenuItem)Find(tray, "OBS 采集显示器").Menu.Items[1]).IsChecked, "OBS selection");

            var multi = PetConfig.Load(root);
            multi.multiplayerEnabled = true;
            multi.showObsMenu = multi.obsEnabled = multi.sceneSoundsEnabled = false;
            view.ApplyConfig(multi, () => { });
            Dispatcher.UIThread.RunJobs();
            Check(tray.Items.OfType<NativeMenuItem>().All(i => i.Header != "OBS 采集显示器") &&
                Find(tray, "伙伴管理").Menu.Items.Count > 0, "Tray configuration did not refresh");
            Click(Find(Find(tray, "伙伴管理").Menu, "邀请伙伴"));
            var companion = view.Party.Windows[1];
            var heads = Find(tray, "选择队首并开始跟随").Menu;
            Click((NativeMenuItem)heads.Items[1]);
            Check(view.Party.Fleet.Single() == companion && view.Party.Enabled &&
                Find(tray, "舰队管理").Menu.Items.Count > 0, "Choosing a fleet head");
            view.State.ghostMode = true;
            view.State.fleetGhostMode = true;
            view.Party.Reconcile();
            Dispatcher.UIThread.RunJobs();
            Click(Find(Find(tray, "退出幽魂").Menu, "舰队"));
            Check(view.State.fleetGhostMode == false && view.State.ghostMode, "Unexpected personal ghost change");
            Click(Find(Find(tray, "退出幽魂").Menu, "伙伴0"));
            Check(!view.State.ghostMode && view.Party.Enabled, "Unexpected fleet change");
            Console.WriteLine("Tray passed · dismiss, live updates, ghost recovery, OBS, fleet selection");
        }
        finally
        {
            view.Close();
            dir.Delete(recursive: true);
        }
    }
}
