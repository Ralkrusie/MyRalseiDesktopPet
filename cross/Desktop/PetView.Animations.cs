using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace RalseiPet;

internal sealed partial class PetView
{
    readonly List<Action> sceneMarks = new();
    MenuItem favorites;

    AnimationGallery gallery;
    List<string> History => Main.State.recentAnimations ??= [];

    void RememberScene(string id)
    {
        var list = History;
        if (list.Count != 0 && list[0] == id) return;
        list.Remove(id);
        list.Insert(0, id);
        if (list.Count > PetState.RecentLimit) list.RemoveRange(PetState.RecentLimit, list.Count - PetState.RecentLimit);
        Save();
    }

    void RequestScene(string id)
    {
        if (Hanging || falling || splat) ResetWindowPose();
        pet.RequestScene(id, Now);
    }

    void ShowGallery()
    {
        if (gallery == null)
        {
            gallery = new AnimationGallery(config, sprites, State.favoriteAnimations, History, RequestScene, ToggleFavorite);
            gallery.Closed += (_, _) => gallery = null;
            gallery.Show();
        }
        if (gallery.WindowState == WindowState.Minimized) gallery.WindowState = WindowState.Normal;
        gallery.Activate();
    }

    MenuItem Scene(PetEvent scene, int index, bool edit = false, bool inFavorites = false)
    {
        string id = scene.action;
        string form = scene.form == "black" ? "黑羊" : "白羊";
        var entry = Item("", () =>
        {
            if (edit) ToggleFavorite(id);
            else RequestScene(id);
        }, key: NumberKey(index));

        void UpdateMark()
        {
            bool added = State.favoriteAnimations.Contains(id);
            entry.Header = (added ? "★  " : "") + scene.label + "  ·  " + form;
            ToolTip.SetTip(entry, (edit ? "点击" : "左键播放，右键或 Ctrl+D ") + (added ? "取消收藏" : "收藏"));
        }
        UpdateMark();
        if (!inFavorites) sceneMarks.Add(UpdateMark);

        void Star()
        {
            ToggleFavorite(id);
            foreach (var update in sceneMarks) update();
            RefreshFavoritesMenu();
        }
        entry.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(entry).Properties.IsRightButtonPressed) return;
            e.Handled = true;
            Star();
        }, RoutingStrategies.Tunnel);
        entry.KeyDown += (_, e) =>
        {
            if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control) { e.Handled = true; Star(); }
        };
        return entry;
    }

    MenuItem Chapters(bool edit)
    {
        var rows = new List<Control>();
        foreach (int n in new[] { 1, 2, 3, 4, 5, 0 })
        {
            var scenes = config.MenuAnimations(n).Select((e, i) => Scene(e, i, edit)).ToArray();
            if (scenes.Length == 0) continue;
            rows.Add(Shortcut(Group(n == 0 ? "其他动画" : $"第 {n} 章", scenes), n == 0 ? Key.None : Key.A + (n - 1)));
        }
        if (edit) return Group("添加或取消收藏", rows.ToArray());
        rows.Add(new Separator());
        rows.Add(Item("动画图鉴（查找动画）…", ShowGallery, key: Key.S));
        rows.Add(Item(pet.CurrentAction == null ? "回到站姿" : "停止本次动画", () => pet.Rest(Now), key: Key.T));
        rows.Add(Hint("右键动画或按 Ctrl+D 可切换收藏"));
        return Shortcut(Group("场景动画", rows.ToArray()), Key.I);
    }

    MenuItem Favorites()
    {
        favorites = Shortcut(new MenuItem { Header = "收藏动画" }, Key.F);
        favorites.Items.Add(Item("待机时自动播放", () =>
        {
            bool enabled = !Main.State.automaticIdle;
            foreach (var v in group.Windows) v.State.automaticIdle = enabled;
            Save();
        }, State.automaticIdle));
        favorites.Items.Add(Chapters(true));
        favorites.Items.Add(new Separator());
        RefreshFavoritesMenu();
        return favorites;
    }

    void RefreshFavoritesMenu()
    {
        var rows = favorites.Items;
        while (rows.Count > 3) rows.RemoveAt(rows.Count - 1);
        int count = 0;
        foreach (var scene in State.favoriteAnimations.Select(config.MenuAnimationFor).OfType<PetEvent>())
            rows.Add(Scene(scene, count++, inFavorites: true));
        if (count == 0) rows.Add(Hint("在「场景动画」中右键动画即可收藏"));
        favorites.Header = $"收藏动画  ·  {count}";
    }
}
