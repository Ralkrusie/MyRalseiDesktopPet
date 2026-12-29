using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RalseiPet;

internal sealed partial class SettingsWindow : Window
{
    static readonly IBrush Ink = Brush.Parse("#193E32");
    static readonly IBrush Pine = Brush.Parse("#23604A");
    static readonly IBrush Muted = Brush.Parse("#52695E");
    static readonly IBrush Line = Brush.Parse("#DCE5DF");
    static readonly IBrush Selected = Brush.Parse("#CFE8D7");
    static readonly IBrush Error = Brush.Parse("#A02D21");
    static readonly Dictionary<string, string> Notes = ConfigNotes.Build();

    readonly string root, path;
    readonly Action<PetConfig, Action> apply;
    readonly PetView pet;
    Action savePreferences;
    readonly Dictionary<string, Button> navigation = new();
    readonly Dictionary<string, Control> pages = new();
    readonly List<(string Page, Control Input, Action<JsonObject> Commit)> edits = new();
    readonly TextBlock heading = Label("", 24, Ink, true);
    readonly TextBlock feedback = Label("", 13, Muted);
    readonly ScrollViewer body = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly Button reload = new() { Content = "重新读取配置", Name = "reload" };
    SettingsProfile profile;
    string current;
    bool awaitingReload;

    internal const string ScarfPage = "围巾设置";

    public SettingsWindow(string root, string userConfigPath, Action<PetConfig, Action> apply, PetView pet = null,
        string initialPage = null)
    {
        this.root = root;
        this.pet = pet;
        path = userConfigPath;
        this.apply = apply;
        profile = new SettingsProfile(root, path);

        Title = "Ralsei · 全局设置";
        RequestedThemeVariant = ThemeVariant.Light;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MinWidth = 710;
        MinHeight = 440;
        Width = 915;
        Height = 665;
        Background = Brush.Parse("#F6F8F6");
        var iconPath = Path.Combine(root, "assets", "spr_headralsei_00.png");
        Icon = new WindowIcon(iconPath);
        var portrait = new Bitmap(iconPath);
        preview = new SceneAudio(root);
        Closed += (_, _) => { portrait.Dispose(); preview.Dispose(); };
        Activated += (_, _) => RefreshLogin();

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("174,*") };
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Grid.SetColumn(right, 1);
        layout.Children.Add(Sidebar(portrait));
        layout.Children.Add(right);
        heading.Margin = new Thickness(26, 20, 26, 12);
        Grid.SetRow(body, 1);
        var footer = Footer();
        Grid.SetRow(footer, 2);
        right.Children.Add(heading);
        right.Children.Add(body);
        right.Children.Add(footer);
        Content = layout;
        OpenPage(initialPage != null && navigation.ContainsKey(initialPage) ? initialPage : "外观与声音");
        Notice(profile.Recovered ? "配置有误，已载入程序默认值。保存前保留原文件。" : "仅更改当前用户的设置", profile.Recovered);
    }

    static TextBlock Label(string text, double size, IBrush color, bool strong = false) => new()
    {
        Text = text, Foreground = color, FontSize = size, FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    Control Sidebar(Bitmap portrait)
    {
        var icon = new Image { Source = portrait, Width = 30, Height = 30 };
        RenderOptions.SetBitmapInterpolationMode(icon, BitmapInterpolationMode.None);
        var nav = new StackPanel { Margin = new Thickness(12, 18, 12, 14), Spacing = 3 };
        nav.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(9, 2, 0, 10),
            Children =
            {
                new Border { Child = icon, Background = Ink, CornerRadius = new CornerRadius(9), Padding = new Thickness(4) },
                Label("全局设置", 17, Pine, true)
            }
        });

        void Add(string title, params string[] names)
        {
            var group = Label(title, 12, Muted);
            group.Margin = new Thickness(12, 11, 0, 4);
            nav.Children.Add(group);
            foreach (var name in names)
            {
                if (name == ScarfPage && pet != null && !pet.Party.Edges.Available) continue;
                var button = new Button
                {
                    Content = name, Name = "nav" + name, Height = 35, Padding = new Thickness(12, 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Background = Brushes.Transparent, Foreground = Ink, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6)
                };
                button.Click += (_, _) => OpenPage(name);
                navigation.Add(name, button);
                nav.Children.Add(button);
            }
        }
        Add("常用", "外观与声音", ScarfPage, "鼠标与移动", "收藏播放", "快捷键");
        Add("跟随鼠标", "通用与普通跟随", "弹簧跟随", "路径跟随");
        Add("高级", "动画播放", "风向系统", "OBS 浏览器源");

        var openFile = new Button
        {
            Content = "打开配置文件…", Name = "openConfigFile", Margin = new Thickness(5, 12, 5, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        ToolTip.SetTip(openFile, path);
        openFile.Click += (_, _) => OpenConfigFile();
        nav.Children.Add(openFile);
        reload.Margin = new Thickness(5, 4, 5, 0);
        reload.HorizontalAlignment = HorizontalAlignment.Stretch;
        reload.HorizontalContentAlignment = HorizontalAlignment.Center;
        ToolTip.SetTip(reload, path);
        reload.Click += (_, _) => Reload();
        nav.Children.Add(reload);
        return new Border
        {
            Background = Brush.Parse("#EBF2EC"), BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer { Content = nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
        };
    }

    Control Footer()
    {
        var close = new Button { Content = "关闭", MinWidth = 78, HorizontalContentAlignment = HorizontalAlignment.Center };
        close.Click += (_, _) => Close();
        var save = new Button
        {
            Name = "apply", Content = "保存并应用", MinWidth = 112, HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = Pine, Foreground = Brushes.White, IsDefault = true
        };
        save.Resources["ButtonBackgroundPointerOver"] = Ink;
        save.Resources["ButtonForegroundPointerOver"] = Brushes.White;
        save.Resources["ButtonBackgroundPressed"] = Ink;
        save.Resources["ButtonForegroundPressed"] = Brushes.White;
        save.Click += (_, _) => SaveDraft();
        var buttons = new StackPanel
        {
            Spacing = 9, Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Children = { close, save }
        };
        Grid.SetColumn(buttons, 1);
        feedback.Margin = new Thickness(0, 0, 12, 0);
        feedback.MaxLines = 3;
        feedback.TextTrimming = TextTrimming.CharacterEllipsis;
        return new Border
        {
            Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 13),
            Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { feedback, buttons } }
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape) Close();
    }

    void Notice(string text, bool error = false)
    {
        feedback.Text = text;
        feedback.Foreground = error ? Error : Pine;
        ToolTip.SetTip(feedback, error ? text : path);
    }

    internal void OpenPage(string name)
    {
        if (current == name) return;
        if (current != null)
        {
            navigation[current].Background = Brushes.Transparent;
            navigation[current].FontWeight = FontWeight.Normal;
        }
        current = name;
        navigation[name].Background = Selected;
        navigation[name].FontWeight = FontWeight.SemiBold;
        heading.Text = name;
        if (!pages.TryGetValue(name, out var controls)) pages[name] = controls = BuildPage();
        body.Content = controls;
        body.Offset = Vector.Zero;
    }

    void OpenConfigFile()
    {
        ResetReload();
        try
        {
            string file = profile.EditablePath();
            string command = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "notepad.exe")
                : OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open";
            var start = new ProcessStartInfo(command) { UseShellExecute = false };
            if (OperatingSystem.IsMacOS()) start.ArgumentList.Add("-e");
            start.ArgumentList.Add(file);
            using var editor = Process.Start(start);
            Notice("打开的是已保存的配置。编辑文件后请点「重新读取配置」。");
        }
        catch (Exception e) { Notice("无法打开配置文件。" + e.Message, true); }
    }

    void Reload()
    {
        if (!awaitingReload)
        {
            awaitingReload = true;
            reload.Content = "确认重新读取";
            Notice("将放弃未保存的修改。请再次点击确认。", true);
            return;
        }
        ResetReload();
        try
        {
            var next = new SettingsProfile(root, path);
            if (next.Recovered) throw new InvalidDataException("配置文件有误，已保留当前设置。");
            apply(next.Catalog, () => { });
            preview.Stop();
            loginChoice = null;
            profile = next;
            edits.Clear();
            savePreferences = null;
            pages.Clear();
            string page = current;
            current = null;
            OpenPage(page);
            Notice("已重新读取并应用。");
        }
        catch (Exception e) { Notice(e.Message, true); }
    }

    void ResetReload()
    {
        awaitingReload = false;
        reload.Content = "重新读取配置";
    }

    internal bool SaveDraft()
    {
        ResetReload();
        try
        {
            var draft = profile.Fields.DeepClone().AsObject();
            foreach (var edit in edits)
            {
                try { edit.Commit(draft); }
                catch (FormatException)
                {
                    FocusField(edit.Page, edit.Input);
                    throw;
                }
            }
            profile.Apply(draft, apply);
            preview.Stop();
            savePreferences?.Invoke();
            if (!ApplyLogin()) return false;
            Notice("已保存并应用。");
            return true;
        }
        catch (InvalidDataException e)
        {
            string message = e.Message;
            foreach (var edit in edits)
            {
                if (edit.Input.Name == null || !message.Contains(edit.Input.Name, StringComparison.Ordinal) ||
                    !Notes.TryGetValue(edit.Input.Name, out var description)) continue;
                FocusField(edit.Page, edit.Input);
                message = message.Replace("interaction.", "").Replace(edit.Input.Name, "「" + description.Split('|')[0] + "」");
                break;
            }
            Notice(message, true);
            return false;
        }
        catch (Exception e)
        {
            Notice(e.Message, true);
            return false;
        }
    }

    void FocusField(string page, Control input)
    {
        OpenPage(page);
        // A field on a different page needs to join the visual tree first.
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible || page != current) return;
            input.Focus();
            input.BringIntoView();
        });
    }

    Control BuildPage()
    {
        var list = new StackPanel { Margin = new Thickness(26, 0, 26, 24), Spacing = 10 };
        var cfg = profile.Catalog;
        var movement = cfg.movement;
        var mouse = cfg.interaction;
        var ambient = cfg.ambient;

        void Group(string title, object section, params string[] keys) =>
            AddSection(list, title, keys.Select(key => Row(section, key)));

        switch (current)
        {
            case "外观与声音":
                AddDesktopSettings(list, cfg);
                AddSection(list, "声音", [Row(cfg, "sceneSoundsEnabled"), VolumeRow(cfg), Row(cfg, "muteGhostSounds")]);
                Group("桌宠与伙伴", cfg, "multiplayerEnabled", "defaultScale", "opacityPercent");
                Group("淡化与幽魂", mouse, "dimWhileSyncFollowing", "followHoverOpacityPercent",
                    "followHoverFadeSeconds", "followHoverHoldSeconds");
                break;
            case ScarfPage:
                var defaults = new List<Control> { Row(cfg, "defaultWindowSnapEnabled") };
                if (pet == null || pet.Party.Edges.CanPin) defaults.Add(Row(cfg, "defaultWindowPinEnabled"));
                AddSection(list, "新伙伴的悬挂偏好", defaults);
                Group("柔性围巾计时", cfg, "scarfSecondsPerStep", "scarfGradient");
                break;
            case "鼠标与移动":
                Group("注视与摸头", mouse, "hoverDelaySeconds", "petCooldownSeconds");
                Group("步态与附近散步", movement, "pixelsPerSecond", "pixelsPerCycle", "nearbyRadius", "nearbyPauseMin", "nearbyPauseMax");
                Group("桌边漫游", movement, "edgePause", "hoverSpeedMultiplier");
                if (cfg.actions.Values.Any(stages => stages.Any(InteractionConfig.IsLegacyLanding)))
                    Group("旧版落地动作", mouse, "landingLiftPixels");
                break;
            case "收藏播放":
                Group("单桌宠模式", ambient, "playSolo");
                Group("多桌宠模式", ambient, "playForFleetHead", "playForFleetMembers", "playForDispersedFleet", "playOutsideFleet");
                Group("播放间隔与重复限制", ambient, "intervalSecondsMin", "intervalSecondsMax", "avoidRecentCount");
                break;
            case "快捷键":
                if (!OperatingSystem.IsWindows())
                    list.Children.Add(Label("全局快捷键目前仅在 Windows 上可用。", 14, Muted));
                Group("打开菜单", cfg, "menuHotkey", "menuHotkeyAllModes");
                Group("切换跟随", cfg, "fleetHotkey");
                list.IsEnabled = OperatingSystem.IsWindows();
                break;
            case "通用与普通跟随":
                if (pet != null) AddFollowPreferences(list);
                Group("跟随与停靠", mouse, "followGap", "followHaltDelaySeconds", "followFinishIdleAnimation", "dispersalSpeedMultiplier");
                Group("普通跟随", mouse, "followResumeMargin", "followMinSpeedMultiplier", "followMaxSpeedMultiplier");
                break;
            case "弹簧跟随":
                Group("拉回与滑行", mouse, "followSpringHz", "followSpringDamping");
                Group("速度与起步", mouse, "followSpringMaxSpeed", "followSpringWakePixels", "followSpringPassSpeed");
                break;
            case "路径跟随":
                Group("悬浮位置", mouse, "followPathHorizontalDistance", "followPathVerticalOffset");
                Group("上下浮动", mouse, "followPathBobAmplitude", "followPathBobPeriodSeconds");
                Group("快速移动时", mouse, "followPathFastCursorSpeed", "followPathSlowDelaySeconds");
                break;
            case "动画播放":
                Group("播放节奏", cfg, "gameFramesPerSecond");
                Group("末帧停留", cfg, "finalFrameHoldEnabled", "finalFrameHoldSeconds");
                AddSection(list, "为单个动作调整末帧", [HoldOverrides(cfg)]);
                break;
            case "风向系统":
                if (pet != null) AddWindPreference(list);
                Group("风向与风力", cfg, "windIntervalSeconds", "windCalmProbability");
                break;
            case "OBS 浏览器源":
                Group("本机浏览器源", cfg, "obsEnabled", "showObsMenu");
                if (pet != null)
                {
                    var choices = pet.ObsDisplays().ToArray();
                    int saved = Math.Max(0, Array.FindIndex(choices, x => x.Id == pet.State.obsDisplayName));
                    var select = new ComboBox
                    {
                        Name = "obsDisplay", ItemsSource = choices.Select(x => x.Label).ToArray(),
                        SelectedIndex = saved, HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    savePreferences += () =>
                    {
                        if (saved == select.SelectedIndex || select.SelectedIndex < 0) return;
                        saved = select.SelectedIndex;
                        pet.SelectObsDisplay(choices[saved].Id);
                    };
                    AddSection(list, "采集显示器", [select]);
                }
                list.Children.Add(new TextBox { Text = ObsServer.Url, IsReadOnly = true });
                break;
        }
        return list;
    }

    static void AddSection(StackPanel list, string title, IEnumerable<Control> rows)
    {
        var caption = Label(title, 14, Pine, true);
        caption.Margin = new Thickness(2, 9, 0, 0);
        list.Children.Add(caption);
        var stack = new StackPanel();
        foreach (var row in rows)
        {
            if (stack.Children.Count > 0)
                stack.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(16, 0) });
            row.Margin = new Thickness(16, 13);
            stack.Children.Add(row);
        }
        list.Children.Add(new Border
        {
            Child = stack, CornerRadius = new CornerRadius(9), Background = Brushes.White,
            BorderBrush = Line, BorderThickness = new Thickness(1)
        });
    }
}
