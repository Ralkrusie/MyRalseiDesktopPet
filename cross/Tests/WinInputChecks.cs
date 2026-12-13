using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace RalseiPet;

internal static class WinInputChecks
{
    internal static void Run()
    {
        // No global keyboard or mouse hook is installed by these checks.
        var bound = new Dictionary<int, uint>();
        var hotkeys = new WindowsHotkeys((id, key) =>
        {
            if (key.Key == 'F' || bound.ContainsValue(key.Key)) return false;
            return bound.TryAdd(id, key.Key);
        }, id => bound.Remove(id));

        static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }

        int menu = 0, follow = 0;
        string Apply(string m, string f) => hotkeys.Update(m, f, () => ++menu, () => ++follow);
        int Id(char c) => bound.Single(pair => pair.Value == c).Key;
        Check(Apply("Ctrl+Alt+R", "Ctrl+Alt+G") == null && bound.Count == 2, "Hotkey setup");
        int first = Id('R'), second = Id('G');
        hotkeys.Lookup(first)();
        hotkeys.Lookup(second)();
        Check(menu == 1 && follow == 1, "Hotkey dispatch");
        Check(Apply("Ctrl+Alt+G", "Ctrl+Alt+R") == null && bound.Count == 2, "Hotkey swap");
        hotkeys.Lookup(first)();
        Check(menu == 1 && follow == 2, "Hotkey callback after swap");
        Check(Apply("Ctrl+Alt+F", "Ctrl+Alt+Z") != null && Id('G') == second &&
            hotkeys.Lookup(first) == null && bound.Count == 2, "Occupied shortcut preserves the previous key");
        Check(Apply(null, "Ctrl+Alt+Z") == null && hotkeys.Lookup(second) == null && bound.Count == 1, "Disable menu");
        Check(Apply("Ctrl+Alt+F", "Ctrl+Alt+Z") != null && bound.Count == 1, "Occupied shortcut on startup");
        hotkeys.Clear();
        Check(bound.Count == 0, "Hotkey cleanup");
        var fallback = new WindowsHotkeys((_, key) => key.Mask != 3, _ => { });
        Check(fallback.Update(MenuKey.Default, null, () => {}, () => {}) == null &&
            fallback.ActiveMenu == "Ctrl+Alt+Shift+R", "Default menu fallback");
        Check(fallback.Update(MenuKey.Default, "Ctrl+Alt+Shift+R", () => {}, () => {}) != null &&
            fallback.ActiveMenu == null, "Fallback must not take the fleet shortcut");

        int menusOpened = 0;
        var beforeCapture = new WindowsInput.RightMenuRegistration(() => menusOpened++);
        Action queuedRelease = beforeCapture.Invoke;
        beforeCapture.Cancel();
        var afterCapture = new WindowsInput.RightMenuRegistration(() => menusOpened++);
        queuedRelease();
        beforeCapture.Invoke();
        Check(menusOpened == 0, "A stale right-click reopened the menu after capture");
        afterCapture.Invoke();
        Check(menusOpened == 1, "New menu registration did not receive the next right-click");

        var detector = new CursorLockEvidence();
        var desktop = new Rectangle(-1920, 0, 3840, 1080);
        var game = new Rectangle(-1920, 0, 1920, 1080);
        var center = new Point(-960, 540);
        bool Sample(double t, Rectangle clip, bool hidden, bool moved) =>
            detector.Sample(t, 1, clip, desktop, game, hidden, center, moved);
        Check(Sample(0, new Rectangle(center, new Size(1, 1)), false, false), "Point clip");
        Check(!Sample(.1, desktop, false, false) && !Sample(10, desktop, false, false),
            "Stationary unlocked pointer");
        Check(!Sample(11, game, true, false) && Sample(11.3, game, true, false), "Hidden game capture");
        Check(!Sample(12, desktop, false, false), "Pointer release");
        Check(!Sample(13, desktop, true, false) && detector.NeedsMotion &&
            !Sample(13.1, desktop, true, true) && Sample(13.2, desktop, true, true), "Raw relative motion");
        Console.WriteLine("Windows input passed · hotkey changes, collisions, cleanup and game cursor evidence");
    }
}
