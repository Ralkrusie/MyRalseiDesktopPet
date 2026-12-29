using System;
using System.Collections.Generic;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace RalseiPet;

internal sealed partial class SettingsWindow
{
    readonly SceneAudio preview;
    ToggleSwitch audioEnabled;
    DesktopLogin login;
    ToggleSwitch loginChoice;
    Button repairLogin, manageLogin;
    TextBlock loginInfo;
    bool savedLogin, replacePath;

    Control VolumeRow(PetConfig cfg)
    {
        var slider = new Slider
        {
            Name = "sceneVolumePercent", Minimum = 0, Maximum = 100, Value = cfg.sceneVolumePercent,
            Width = 134, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(slider, "桌宠音量");
        var percent = Label(cfg.sceneVolumePercent + "%", 13, Pine, true);
        percent.Width = 40;
        percent.VerticalAlignment = VerticalAlignment.Center;
        slider.ValueChanged += (_, _) => percent.Text = (int)Math.Round(slider.Value) + "%";
        var play = new Button { Content = "试听", Name = "volumePreview" };
        play.Click += (_, _) =>
        {
            int value = (int)Math.Round(slider.Value);
            preview.Stop();
            if (audioEnabled.IsChecked != true) Notice("请先打开「播放动画音效」。");
            else if (value == 0) Notice("音量为 0%，当前已静音。");
            else if (preview.PlayCue("snd_bell", value, true)) Notice($"试听音量 {value}%。保存后对所有伙伴生效。");
            else Notice("无法播放试听音效，请检查音频输出设备。", true);
        };
        edits.Add((current, slider, draft =>
        {
            int next = (int)Math.Round(slider.Value);
            if (cfg.sceneVolumePercent != next) draft["sceneVolumePercent"] = next;
        }));
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { slider, percent, play } };
        return FieldRow(panel, "volumeControls", "桌宠音量", "所有伙伴共用。0% 静音，100% 为原音量。");
    }

    void AddDesktopSettings(StackPanel list, PetConfig cfg)
    {
        var rows = new List<Control>();
        if (pet == null || pet.Party.Edges.CanLayer) rows.Add(Row(cfg, "desktopOnly"));
        login = DesktopLogin.Open();
        if (login != null)
        {
            loginChoice = new ToggleSwitch { OnContent = "开", OffContent = "关" };
            loginInfo = Label("", 12.5, Muted);
            repairLogin = new Button { Content = "改用当前路径" };
            repairLogin.Click += (_, _) =>
            {
                replacePath = true;
                loginChoice.IsChecked = true;
                loginInfo.Text = "保存后改用当前程序路径。";
            };
            manageLogin = new Button { Content = "打开启动应用" };
            manageLogin.Click += (_, _) =>
            {
                try { using var process = Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); }
                catch (Exception e) { Notice(e.Message, true); }
            };
            var row = FieldRow(loginChoice, "loginStartup", "开机自启", "登录系统时自动启动桌宠，仅对当前用户生效。");
            rows.Add(new StackPanel
            {
                Spacing = 5, Children =
                {
                    row, loginInfo,
                    new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal, Children = { repairLogin, manageLogin } }
                }
            });
            RefreshLogin(true);
        }
        if (rows.Count != 0) AddSection(list, "桌面与启动", rows);
    }

    void RefreshLogin(bool force = false)
    {
        if (loginChoice == null || (!force && (replacePath || savedLogin != loginChoice.IsChecked))) return;
        login.Refresh();
        replacePath = false;
        savedLogin = login.Enabled;
        loginChoice.IsChecked = savedLogin;
        loginChoice.IsEnabled = login.Error == null;
        manageLogin.IsVisible = OperatingSystem.IsWindows() && (login.Denied || login.Error != null);
        repairLogin.IsVisible = login.OtherPath != null && login.Error == null;
        loginInfo.Text = login.Error ?? (login.Denied ? "系统已禁用此启动项。可重新开启并保存，或检查电脑管家的自启管理。"
            : login.OtherPath != null ? "保留原路径 · " + login.OtherPath : "");
        loginInfo.IsVisible = loginInfo.Text.Length != 0;
    }

    bool ApplyLogin()
    {
        if (loginChoice == null || (!replacePath && loginChoice.IsChecked == savedLogin)) return true;
        bool ok;
        try { ok = login.Save(loginChoice.IsChecked == true); }
        catch (Exception e) { Notice("其他设置已保存。自启设置未能应用。" + e.Message, true); return false; }
        finally { RefreshLogin(true); }
        if (!ok) Notice("其他设置已保存。请在系统或电脑管家中允许开机自启。", true);
        return ok;
    }
}
