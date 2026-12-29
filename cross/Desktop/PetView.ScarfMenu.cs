using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace RalseiPet;

internal sealed partial class PetView
{
    internal string TimerText { get; private set; } = "";
    MenuItem timerMenu;
    static readonly string[] Palette = ["晴空蓝", "丁香紫", "草莓红", "杏子橙", "薄荷青"];

    void UpdateTimerStatus(double now)
    {
        if (!scarf.Running && !scarf.Finished && TimerText.Length == 0) return;
        string status = scarf.Status(now);
        if (TimerText == status) return;
        TimerText = status;
        if (timerMenu != null) timerMenu.Header = "悬挂围巾" + (status == "" ? "" : "  ·  " + status);
        Main.RequestTrayRefresh();
    }

    internal void StopTimer()
    {
        scarf.Cancel();
        arrivalUntil = 0;
        UpdateTimerStatus(Now);
    }

    void AddWindowCommands(List<Control> rows)
    {
        if (!group.Edges.Available) return;
        rows.Add(new Separator());
        rows.Add(Item("吸附应用窗口" + (OnEdge ? "  ·  站在窗沿" : Hanging ? "  ·  悬挂中" : ""), () =>
        {
            State.windowSnapEnabled = !State.windowSnapEnabled;
            if (!State.windowSnapEnabled) ResetWindowPose();
            Save();
        }, State.windowSnapEnabled, !OnDesktop, Key.W, "按住 Shift 松手可跳过本次吸附。"));
        if (group.Edges.CanPin)
            rows.Add(Item("悬挂时置顶窗口", () =>
            {
                State.windowPinEnabled = !State.windowPinEnabled;
                Pin(State.windowPinEnabled);
                Save();
            }, State.windowPinEnabled, !OnDesktop && State.windowSnapEnabled, Key.T));
        if (OnDesktop) rows.Add(Hint("仅在桌面显示时暂停吸附"));
        void Use(string mode, string color = null)
        {
            if (State.scarfMode != mode) scarf.ResetGrip();
            State.scarfMode = mode;
            if (color != null) State.scarfElasticColor = color;
            Save();
        }
        var items = new List<Control>
        {
            Item("普通围巾", () => Use("plain"), State.scarfMode == "plain", key: Key.D1),
            Item("弹性围巾  ·  Shift 下拉回弹", () => Use("spring"), State.scarfMode == "spring", key: Key.D2),
            Item("柔性围巾  ·  Shift 下拉计时", () => Use("timer"), State.scarfMode == "timer", key: Key.D3)
        };
        if (State.scarfMode == "spring")
        {
            var palette = PetState.ScarfColors.Select((color, i) =>
            {
                var choice = Item(Palette[i], () => Use("spring", color), State.scarfElasticColor == color, key: NumberKey(i));
                choice.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = Brush.Parse(color) };
                return choice;
            }).ToArray();
            items.Add(Shortcut(Group("弹性围巾颜色", palette), Key.C));
        }
        if (State.scarfMode == "timer")
        {
            items.Add(new Separator());
            foreach (var minutes in new[] { 5, 15, 25 })
                items.Add(Item($"计时 {minutes} 分钟", () =>
                {
                    if (!Hanging || hostHidden) return;
                    arrivalUntil = 0;
                    scarf.Start(minutes * 6000, config.ScarfStepHundredths, Now);
                    UpdateTimerStatus(Now);
                }, enabled: Hanging && !hostHidden));
            if (!Hanging || hostHidden) items.Add(Hint("请先挂在可见的应用窗沿上"));
        }
        if (scarf.Running || scarf.Finished)
            items.Add(Item(scarf.Running ? "取消倒计时" : "清除到点提醒", StopTimer, key: Key.X));
        timerMenu = Shortcut(Group("悬挂围巾" + (TimerText == "" ? "" : "  ·  " + TimerText), items.ToArray()), Key.S);
        rows.Add(timerMenu);
    }
}
