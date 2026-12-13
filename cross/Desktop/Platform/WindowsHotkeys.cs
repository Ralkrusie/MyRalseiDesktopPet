using System;
using System.Collections.Generic;

namespace RalseiPet;

// Register new combinations before releasing previous ones. An occupied
// replacement must not strand a click-through pet without a recovery shortcut.
internal sealed class WindowsHotkeys(Func<int, MenuKey, bool> register, Action<int> unregister)
{
    sealed record Binding(int Id, string Key, Action Run);
    Binding menu, follow;
    const string MenuFallback = "Ctrl+Alt+Shift+R";
    internal string ActiveMenu => menu?.Key;

    public Action Lookup(int id) => menu?.Id == id ? menu.Run : follow?.Id == id ? follow.Run : null;

    public string Update(string menuKey, string followKey, Action openMenu, Action toggleFollow)
    {
        if (!string.IsNullOrEmpty(menuKey) && menuKey == followKey)
            return "菜单与跟随不能使用相同的快捷键。";

        var warnings = new List<string>();
        // Two old and two pending bindings at most. Moving a key between
        // actions reuses its current registration, including a full swap.
        int next = 0x5240;
        Binding Bind(string key, string otherKey, Binding previous, Action run, bool allowFallback = false)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (menu?.Key == key) return menu with { Run = run };
            if (follow?.Key == key) return follow with { Run = run };
            while (menu?.Id == next || follow?.Id == next) ++next;
            if (MenuKey.TryParse(key, out var parsed) && register(next, parsed))
                return new Binding(next++, key, run);
            if (allowFallback && key == MenuKey.Default && otherKey != MenuFallback)
                return Bind(MenuFallback, otherKey, previous, run);
            if (previous != null && previous.Key != otherKey)
            {
                warnings.Add($"快捷键 {key} 不可用，继续使用 {previous.Key}。");
                return previous with { Run = run };
            }
            warnings.Add($"快捷键 {key} 不可用。");
            return null;
        }

        var newMenu = Bind(menuKey, followKey, menu, openMenu, true);
        var newFollow = Bind(followKey, menuKey, follow, toggleFollow);
        foreach (var old in new[] { menu, follow })
            if (old != null && old.Id != newMenu?.Id && old.Id != newFollow?.Id) unregister(old.Id);
        menu = newMenu;
        follow = newFollow;
        return warnings.Count == 0 ? null : string.Join(" ", warnings);
    }

    public void Clear() => Update(null, null, null, null);
}
