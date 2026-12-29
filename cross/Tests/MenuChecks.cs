using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace RalseiPet;

internal static class MenuChecks
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    static void Press(Control target, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        target.RaiseEvent(args);
        Dispatcher.UIThread.RunJobs();
        Check(args.Handled, "Menu did not handle " + key);
    }

    internal static void Run(string root)
    {
        var dir = Directory.CreateTempSubdirectory("ralsei-menu-");
        string file = Path.Combine(dir.FullName, "state.json");
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.obsEnabled = config.sceneSoundsEnabled = false;
        Json.WriteAtomic(file, new PetState { scale = 3, form = "white", movementMode = Walking.Edge, hasHome = true,
            homeX = 100, homeY = 100, ghostMode = true, soloFollowEnabled = true, favoriteAnimations = ["wave"] });
        System.Drawing.Point? mouse = new(330, 260);
        var view = new PetView(root, config, file, new DesktopPointer(() => mouse));
        var menu = view.ContextMenu;
        void Open()
        {
            view.OpenMenu();
            Dispatcher.UIThread.RunJobs();
            Check(menu.IsOpen, "Access menu did not open");
        }
        void Keys(params Key[] keys)
        {
            Open();
            foreach (var key in keys) Press(menu, key);
            Check(!menu.IsOpen, "Menu did not dismiss after " + keys.Last());
        }
        try
        {
            view.Show();
            Dispatcher.UIThread.RunJobs();
            view.Session.Play("wave", 0);
            var before = File.ReadAllText(file);
            Open();
            var dismiss = (MenuItem)menu.Items[0];
            Check(Equals(dismiss.Header, "什么也不做") && dismiss.InputGesture.Key == Key.Escape, "First command");
            dismiss.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Check(!menu.IsOpen && menu.Items.Count == 0, "Dismissed menu retained command references");
            view.OpenMenu();
            menu.Close();
            view.OpenMenu();
            Dispatcher.UIThread.RunJobs();
            Check(menu.IsOpen && menu.Items.Count > 0, "Deferred cleanup erased a reopened menu");
            Press(menu, Key.Escape);
            Open();
            Press(menu, Key.I);
            Press(menu, Key.B);
            var chapter = menu.Items.OfType<MenuItem>().Single(i => i.IsSubMenuOpen)
                .Items.OfType<MenuItem>().Single(i => i.IsSubMenuOpen);
            Press(chapter.Items.OfType<MenuItem>().First(), Key.Escape);
            Check(!menu.IsOpen && view.Session.Following && view.Session.CurrentAction == "wave" &&
                view.State.ghostMode && view.State.hasHome && File.ReadAllText(file) == before &&
                !File.Exists(file + ".bak"), "Dismiss changed a saved preference or stopped playback");
            // A menu can temporarily take the pointer away from the desktop.
            // The saved aim must stay available while the current clip finishes.
            view.Session.Play("wave", -120);
            Open();
            mouse = null;
            view.Party.Tick();
            Check(view.Session.MenuOpen && view.Session.Following && view.Session.CurrentAction == null &&
                menu.IsOpen && File.ReadAllText(file) == before, "Menu froze playback or dropped the follow target");
            mouse = new(330, 260);
            Press(menu, Key.Escape);
            Check(!view.Session.MenuOpen, "Closing the menu did not restore live tracking");
            view.Session.Play("wave", 0);
            Keys(Key.I, Key.T);
            Check(view.Session.CurrentAction == null && view.Session.Following && view.State.movementMode == Walking.Edge,
                "Manual rest must preserve selected activity and following");
            Keys(Key.K);
            Check(!view.Party.Enabled, "Solo toggle");
            Keys(Key.J, Key.D3);
            Check(!view.Party.Enabled && PetState.Load(file, 1).fleetFollowStyle == FollowStyle.Path, "Style restarted follow");
            Keys(Key.V, Key.S, Key.D5);
            Check(PetState.Load(file, 1).scale == 5, "Size shortcut");
            Keys(Key.V, Key.F, Key.B);
            Check(PetState.Load(file, 1).form == "black", "Form shortcut");
            view.Session.Rest(0);
            Keys(Key.F, Key.D1);
            Check(view.Session.Switching && view.Session.DisplayForm == "white" && view.State.form == "black",
                "Favorite should take off the hat without changing the saved form");
            view.Session.Tick(999, null);
            Check(view.State.form == "black" && view.Session.DisplayForm == "black" &&
                view.State.recentAnimations?.FirstOrDefault() == "wave", "Favorite playback and restore");
            Open();
            Press(menu, Key.I);
            Press(menu, Key.B);
            var scenes = menu.Items.OfType<MenuItem>().Single(i => i.IsSubMenuOpen);
            var animation = scenes.Items.OfType<MenuItem>().Single(i => i.IsSubMenuOpen)
                .Items.OfType<MenuItem>().First(i => i.Header.ToString().Contains("挥挥手"));
            Press(animation, Key.D, KeyModifiers.Control);
            Check(menu.IsOpen && view.State.favoriteAnimations.Count == 0 && !animation.Header.ToString().StartsWith("★") &&
                menu.Items.OfType<MenuItem>().Any(i => Equals(i.Header, "收藏动画  ·  0")), "Live favorite removal");
            Press(menu, Key.Escape);
            var multi = PetConfig.Load(root);
            multi.multiplayerEnabled = true;
            multi.obsEnabled = multi.sceneSoundsEnabled = false;
            view.ApplyConfig(multi, () => { });
            view.Party.Join(view);
            Open();
            Press(menu, Key.A);
            Press(menu, Key.N);
            Press(menu, Key.N);
            Check(menu.IsOpen && view.Party.Fleet.Count == 3 && view.Party.Windows.Count == 3, "Repeated invitation");
            Press(menu, Key.Escape);
            Open();
            Press(menu, Key.R);
            Press(menu, Key.B);
            Check(view.Party.Fleet.Count == 1 && view.Party.Windows.Count == 2 && menu.IsOpen, "Repeat tail removal");
            Press(menu, Key.Escape);
            Keys(Key.G);
            Keys(Key.J, Key.D1);
            Check(!view.Party.Enabled && view.Party.Fleet.Count == 1 && view.State.fleetFollowStyle == FollowStyle.Direct,
                "Style regathered dispersed fleet");
            Console.WriteLine("Menus passed · dismiss without changes, nested Esc, rest, shortcuts, live stars, repeat fleet edits");
        }
        finally
        {
            view.Close();
            dir.Delete(recursive: true);
        }
    }
}
