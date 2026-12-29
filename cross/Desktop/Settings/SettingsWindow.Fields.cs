using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace RalseiPet;

internal sealed partial class SettingsWindow
{
    static string Unit(string key) => key switch
    {
        "opacityPercent" or "followHoverOpacityPercent" or "windCalmProbability" => "%",
        "followGap" or "followResumeMargin" or "followPathHorizontalDistance" or "followPathVerticalOffset"
            or "followPathBobAmplitude" or "nearbyRadius" or "pixelsPerCycle" or "landingLiftPixels" => "原图像素",
        "followSpringMaxSpeed" or "pixelsPerSecond" => "原图像素/秒",
        "followSpringWakePixels" => "屏幕像素",
        "followSpringPassSpeed" or "followPathFastCursorSpeed" => "屏幕像素/秒",
        "followSpringHz" => "Hz",
        "gameFramesPerSecond" => "帧/秒",
        "defaultScale" => "倍",
        "scarfSecondsPerStep" => "秒",
        "intervalSecondsMin" or "intervalSecondsMax" or "edgePause" or "nearbyPauseMin" or "nearbyPauseMax" => "秒",
        _ when key.EndsWith("Seconds", StringComparison.Ordinal) => "秒",
        _ when key.EndsWith("Multiplier", StringComparison.Ordinal) => "倍",
        _ => ""
    };

    Control Row(object section, string key)
    {
        string group = section switch
        {
            MovementConfig => "movement",
            InteractionConfig => "interaction",
            AmbientConfig => "ambient",
            _ => null
        };
        var info = Notes[key].Split('|');
        string label = info[0], note = info[1];
        if (key == "followPathHorizontalDistance")
        {
            label = "悬浮时的水平距离";
            note = "调大后，单只桌宠会离鼠标更远。多只跟随时会增大椭圆队形的间距。";
        }
        if (key == "followFinishIdleAnimation")
        {
            label = "播完收藏动画再跟随";
            note = "单只桌宠或舰队队首在停稳后会先播完收藏，再继续追随鼠标。";
        }
        if (key == "dimWhileSyncFollowing" && !OperatingSystem.IsWindows())
            note = "自动检测游戏锁定鼠标目前仅在 Windows 上可用。";

        // Read defaults from the validated model, including options omitted by old profiles.
        var property = section.GetType().GetProperty(key);
        object value = property.GetValue(section) ?? true;
        Control input;
        Func<object> read;
        if (key == "scarfGradient" || key == "desktopOnly")
        {
            bool layer = key == "desktopOnly";
            var choice = new ComboBox
            {
                ItemsSource = layer ? new[] { "始终置顶", "仅在桌面显示" } : new[] { "按拉伸长度", "按剩余比例" },
                SelectedIndex = value is true or "ratio" ? 1 : 0, Width = 157
            };
            input = choice;
            read = () => layer ? choice.SelectedIndex == 1 : (choice.SelectedIndex == 1 ? "ratio" : "length");
        }
        else if (value is bool enabled)
        {
            var toggle = new ToggleSwitch { IsChecked = enabled, OnContent = "开", OffContent = "关" };
            if (key == "sceneSoundsEnabled") audioEnabled = toggle;
            input = toggle;
            read = () => toggle.IsChecked == true;
        }
        else if (value is string shortcut)
        {
            var modifiers = new[] { "Ctrl", "Alt", "Ctrl+Alt", "Ctrl+Shift", "Alt+Shift", "Ctrl+Alt+Shift" };
            var keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Select(c => c.ToString())
                .Concat(Enumerable.Range(1, 11).Select(n => "F" + n)).ToArray();
            int split = shortcut.LastIndexOf('+');
            var first = new ComboBox { Width = 144, ItemsSource = modifiers, SelectedItem = shortcut[..split] };
            var last = new ComboBox { Width = 84, ItemsSource = keys, SelectedItem = shortcut[(split + 1)..] };
            AutomationProperties.SetName(first, label + " · 修饰键");
            AutomationProperties.SetName(last, label + " · 按键");
            input = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { first, last } };
            read = () => $"{first.SelectedItem}+{last.SelectedItem}";
        }
        else
        {
            bool percent = key == "windCalmProbability";
            var culture = CultureInfo.CurrentCulture;
            string text = percent ? ((double)value * 100).ToString("0.######", culture) : Convert.ToString(value, culture);
            var field = new TextBox { Text = text, Width = 103, HorizontalContentAlignment = HorizontalAlignment.Right };
            input = field;
            read = () =>
            {
                if (field.Text == text) return value;
                if (value is decimal)
                {
                    if (TryStep(field.Text, out var seconds)) return seconds;
                    throw new FormatException(PetConfig.ScarfStepError);
                }
                if (value is int)
                {
                    if (int.TryParse(field.Text, NumberStyles.Integer, culture, out int integer)) return integer;
                    throw new FormatException($"「{label}」需要填写整数。");
                }
                if ((!double.TryParse(field.Text, NumberStyles.Float, culture, out double number) &&
                    !double.TryParse(field.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) || !double.IsFinite(number))
                    throw new FormatException($"请在「{label}」中填写有效数字。");
                return percent ? number / 100 : number;
            };
        }
        if (key == "dimWhileSyncFollowing" && !OperatingSystem.IsWindows()) input.IsEnabled = false;
        edits.Add((current, input, draft =>
        {
            object next = read();
            if (value.Equals(next)) return;
            JsonObject target = draft;
            if (group != null)
            {
                draft[group] ??= new JsonObject();
                target = draft[group].AsObject();
            }
            target[key] = JsonValue.Create(next);
        }));
        return FieldRow(input, key, label, note, group);
    }

    void AddFollowPreferences(StackPanel list)
    {
        var savedStyle = pet.State.fleetFollowStyle;
        bool savedThrough = pet.State.fleetClickThrough;
        var style = new ComboBox
        {
            ItemsSource = new[] { "普通跟随", "弹簧跟随", "路径跟随" }, Width = 136,
            SelectedIndex = (int)savedStyle, IsEnabled = pet.CanTrack
        };
        var through = new ToggleSwitch
        {
            IsChecked = savedThrough, OnContent = "开", OffContent = "关", IsEnabled = pet.CanPassClicks
        };
        AddSection(list, "跟随设置", [
            FieldRow(style, "fleetFollowStyle", "跟随方式", pet.CanTrack
                ? "与桌宠菜单同步。停止跟随时也可以预选下次使用的方式。" : "当前桌面不支持全局跟随。"),
            FieldRow(through, "fleetClickThrough", OperatingSystem.IsWindows() ? "跟随时左键穿透" : "跟随时穿透所有鼠标点击",
                !pet.CanPassClicks ? "当前桌面不支持鼠标穿透。" : OperatingSystem.IsWindows()
                    ? "左键可以点击下方窗口，右键仍可打开桌宠菜单。" : "左右键都会穿透。将指针移到屏幕左上角停留 1 秒可恢复交互。")
        ]);
        savePreferences += () =>
        {
            // The menu remains active alongside this window. Merge only the
            // fields the user changed since opening this page or last saving.
            var next = style.SelectedIndex < 0 ? savedStyle : (FollowStyle)style.SelectedIndex;
            bool pass = through.IsChecked == true;
            if (next == savedStyle && pass == savedThrough) return;
            pet.ApplyFleetPreferences(next == savedStyle ? pet.State.fleetFollowStyle : next,
                pass == savedThrough ? pet.State.fleetClickThrough : pass);
            savedStyle = next;
            savedThrough = pass;
        };
    }

    void AddWindPreference(StackPanel list)
    {
        bool saved = pet.State.windEnabled;
        var wind = new ToggleSwitch { IsChecked = saved, OnContent = "开", OffContent = "关" };
        var info = Notes["windEnabled"].Split('|');
        AddSection(list, "全桌共享", [FieldRow(wind, "windEnabled", info[0], info[1])]);
        savePreferences += () =>
        {
            bool next = wind.IsChecked == true;
            if (saved == next) return;
            pet.ApplyWindPreference(next);
            saved = next;
        };
    }

    static bool TryStep(string text, out decimal seconds) =>
        (decimal.TryParse(text?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out seconds) ||
         decimal.TryParse(text?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds)) &&
        PetConfig.ValidScarfStep(seconds);

    static ComboBox StepPresets(TextBox field, TextBlock help, string note)
    {
        var choices = new ComboBox
        {
            Name = "scarfPresets", PlaceholderText = "常用值", Width = 103,
            ItemsSource = new decimal[] { .01m, .05m, .1m, .25m, .5m, 1, 5, 15, 30, 60, 120 }
        };
        AutomationProperties.SetName(choices, "每格秒数常用值");
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedItem is not decimal seconds) return;
            field.Text = seconds.ToString(CultureInfo.CurrentCulture);
            choices.SelectedIndex = -1;
        };
        void Update()
        {
            if (!TryStep(field.Text, out var seconds)) help.Text = PetConfig.ScarfStepError;
            else
            {
                decimal total = seconds * 10;
                string minutes = total >= 60 ? (int)(total / 60) + " 分钟" : "";
                string rest = total % 60 == 0 ? "" : (total % 60).ToString("0.##") + " 秒";
                help.Text = $"拉 10 格（5 倍时约 100 像素）计时 {minutes}{rest}。{note}";
            }
            AutomationProperties.SetHelpText(field, help.Text);
        }
        field.TextChanged += (_, _) => Update();
        Update();
        return choices;
    }

    static Control FieldRow(Control input, string key, string label, string note, string group = null)
    {
        input.Name = key;
        input.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(input, label);
        AutomationProperties.SetHelpText(input, note);
        ToolTip.SetTip(input, group == null ? key : group + "." + key);
        var help = Label(note, 12.5, Muted);
        var textColumn = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Margin = new Thickness(0, 0, 20, 0),
            Children = { Label(label, 14, Ink, true), help }
        };
        var controls = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Orientation = Orientation.Horizontal,
            Spacing = 7, Children = { input }
        };
        string unit = Unit(key);
        if (unit != "") controls.Children.Add(Label(unit, 13, Muted));
        if (key == "scarfSecondsPerStep" && input is TextBox field)
            controls.Children.Add(StepPresets(field, help, note));
        Grid.SetColumn(controls, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { textColumn, controls } };
    }

    Control HoldOverrides(PetConfig cfg)
    {
        var entries = Enumerable.Range(1, 5).SelectMany(cfg.MenuAnimations).ToList();
        if (entries.Count == 0) return Label("此配置没有可点播的动作。", 14, Muted);
        var options = profile.Fields["actionFinalFrameHolds"]?.DeepClone().AsObject() ?? new JsonObject();
        var action = new ComboBox
        {
            Name = "holdAction", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 10, 0),
            ItemsSource = entries.Select(e => $"第 {PetConfig.MenuChapterFor(e)} 章 · {e.label} · {(e.form == "white" ? "白羊" : "黑羊")}").ToList()
        };
        var mode = new ComboBox { Name = "holdMode", Width = 136, ItemsSource = new[] { "按原设定", "停顿", "不停顿" } };
        AutomationProperties.SetName(action, "场景动画");
        AutomationProperties.SetName(mode, "末帧处理");
        bool selecting = false;
        action.SelectionChanged += (_, _) =>
        {
            if (action.SelectedIndex < 0) return;
            selecting = true;
            string id = entries[action.SelectedIndex].action;
            mode.SelectedIndex = options[id]?.GetValue<bool>() switch { true => 1, false => 2, _ => 0 };
            selecting = false;
        };
        mode.SelectionChanged += (_, _) =>
        {
            if (selecting || mode.SelectedIndex < 0 || action.SelectedIndex < 0) return;
            string id = entries[action.SelectedIndex].action;
            if (mode.SelectedIndex == 0) options.Remove(id);
            else options[id] = mode.SelectedIndex == 1;
        };
        action.SelectedIndex = 0;
        edits.Add((current, action, draft =>
        {
            if (options.Count > 0 || draft.ContainsKey("actionFinalFrameHolds"))
                draft["actionFinalFrameHolds"] = options.DeepClone();
        }));
        Grid.SetColumn(mode, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { action, mode } };
    }
}
