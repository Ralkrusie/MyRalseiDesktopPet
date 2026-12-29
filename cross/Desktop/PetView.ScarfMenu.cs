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

    static IBrush ScarfSwatch(string color)
    {
        if (color.StartsWith('#')) return Brush.Parse(color);
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, color == PetState.OmegaColor ? 1 : 0, RelativeUnit.Relative)
        };
        void Stop(double position, int rgb) =>
            brush.GradientStops.Add(new GradientStop(Color.FromUInt32(0xff000000u | (uint)rgb), position));
        if (color == PetState.AutoColor)
        {
            Stop(.5, ScarfMotion.OriginalPink);
            Stop(.5, PetState.SpringBlue);
        }
        else if (color == PetState.LengthGradient)
        {
            foreach (double t in new[] { 0, .125, .25, .5, 1 }) Stop(t, ScarfMotion.ScarfGradient(t));
        }
        else
        {
            for (int i = 0; i < 12; ++i)
                Stop(i / 11d, color == PetState.OmegaColor
                    ? RainbowScarf.Pigment(RainbowScarf.Omega, i * 2, i) : RainbowScarf.Color(i));
        }
        return brush;
    }

    MenuItem ScarfPalette()
    {
        var choices = PetState.ScarfColors.Select((color, i) =>
        {
            Key key = color switch
            {
                PetState.AutoColor => Key.D, PetState.LengthGradient => Key.L,
                PetState.RainbowColor => Key.R, PetState.OmegaColor => Key.O,
                _ => NumberKey(i - 1)
            };
            var choice = Item(PetState.ScarfColorNames[i], () =>
            {
                State.scarfColor = color;
                Save();
                Refresh();
            }, State.scarfColor == color, key: key, tip: color switch
            {
                PetState.AutoColor => "日常保持原色，弹性围巾用蓝色，柔性计时按全局设置渐变。",
                PetState.LengthGradient => "弹性围巾按拉伸长度渐变，其他模式沿用默认配色。",
                PetState.RainbowColor => "整条围巾一起变色，每 12 秒循环一次。",
                PetState.OmegaColor => "悬挂时，斜向色带随围巾伸缩。同一种颜色最多出现两次。",
                _ => null
            });
            choice.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = ScarfSwatch(color) };
            return choice;
        }).ToArray();
        return Shortcut(Group("围巾颜色", choices), Key.C, "只改变这只桌宠的围巾。固定色和炫彩也会覆盖计时配色，场景动画保留原色。");
    }

    string ScarfCaption => SettingsWindow.ScarfPage + "  ·  " + (TimerText.Length != 0 ? TimerText :
        State.scarfMode switch { "spring" => "弹性", "timer" => "柔性", _ => "普通" });

    void UpdateTimerStatus(double now)
    {
        if (!scarf.Running && !scarf.Finished && TimerText.Length == 0) return;
        string status = scarf.Status(now);
        if (TimerText == status) return;
        TimerText = status;
        if (timerMenu != null) timerMenu.Header = ScarfCaption;
        Main.RequestTrayRefresh();
    }

    internal void StopTimer()
    {
        scarf.Cancel();
        arrivalUntil = 0;
        UpdateTimerStatus(Now);
    }

    MenuItem ScarfMenu()
    {
        // Even a desktop without window-edge support can recolor a walking pet.
        if (!group.Edges.Available) return Shortcut(Group(SettingsWindow.ScarfPage, ScarfPalette()), Key.W);

        var items = new List<Control>();
        items.Add(Item("吸附应用窗口" + (OnEdge ? "  ·  站在窗沿" : Hanging ? "  ·  悬挂中" : ""), () =>
        {
            State.windowSnapEnabled = !State.windowSnapEnabled;
            if (!State.windowSnapEnabled) ResetWindowPose();
            Save();
        }, State.windowSnapEnabled, !OnDesktop, Key.W, "左键拖到半透明围巾结处松手即可挂上。拖上方围巾只沿窗沿平移，拖身体可以摘下或换窗。右键拖动或按住 Shift 松开左键可跳过吸附。"));
        if (group.Edges.CanPin)
            items.Add(Item("悬挂时置顶窗口", () =>
            {
                State.windowPinEnabled = !State.windowPinEnabled;
                Pin(State.windowPinEnabled);
                Save();
            }, State.windowPinEnabled, !OnDesktop && State.windowSnapEnabled, Key.T));
        if (OnDesktop) items.Add(Hint("仅在桌面显示时暂停吸附"));

        void Use(string mode)
        {
            if (State.scarfMode != mode) scarf.ResetGrip();
            State.scarfMode = mode;
            Save();
        }
        items.Add(new Separator());
        items.AddRange([
            Item("普通围巾", () => Use("plain"), State.scarfMode == "plain", key: Key.D1),
            Item("弹性围巾  ·  右键或 Shift + 左键下拉回弹", () => Use("spring"), State.scarfMode == "spring", key: Key.D2),
            Item("柔性围巾  ·  右键或 Shift + 左键下拉计时", () => Use("timer"), State.scarfMode == "timer", key: Key.D3)
        ]);
        items.Add(ScarfPalette());
        if (State.scarfMode == "timer" || scarf.Running || scarf.Finished) items.Add(new Separator());
        if (State.scarfMode == "timer")
        {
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
        items.Add(new Separator());
        items.Add(Item("全局围巾设置…", () => Main.EditSettings(SettingsWindow.ScarfPage), key: Key.G,
            tip: "设置新伙伴的悬挂偏好，以及所有桌宠的每格时长和柔性围巾变色依据。"));
        timerMenu = Shortcut(Group(ScarfCaption, items.ToArray()), Key.W);
        return timerMenu;
    }
}
