using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace RalseiPet;

internal static class SettingsChecks
{
    static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    public static void Run(string root)
    {
        var dir = Directory.CreateTempSubdirectory("ralsei-settings-");
        string source = Path.Combine(root, "pet.config.json");
        string bundled = File.ReadAllText(source);
        string target = Path.Combine(dir.FullName, "pet.config.json");
        try
        {
            Check(!SettingsProfile.Load(root, null).obsEnabled, "Smoke test must not enable OBS");
            var profile = new SettingsProfile(root, target);
            Check(profile.EditablePath() == target && File.Exists(target) &&
                JsonNode.DeepEquals(profile.Fields, JsonNode.Parse(File.ReadAllText(target))), "Editor should open the user copy");
            File.WriteAllText(target, "{");
            Check(profile.EditablePath() == target && File.ReadAllText(target) == "{", "Opening the editor overwrote an external edit");
            Check(new SettingsProfile(root, target).Recovered, "Invalid user profile should fall back to bundled data");
            File.WriteAllText(target, "[]");
            Check(new SettingsProfile(root, target).Recovered && File.ReadAllText(target) == "[]",
                "Invalid profile root should be recoverable without overwriting the file");
            var copy = JsonNode.Parse(bundled).AsObject();
            copy["custom"] = new JsonObject { ["keep"] = 5 };
            File.WriteAllText(target, copy.ToJsonString());

            PetConfig applied = null;
            bool reject = true;
            int attempts = 0;
            var window = new SettingsWindow(root, target, (candidate, persist) =>
            {
                ++attempts;
                if (reject) throw new InvalidOperationException("Mock shortcut conflict");
                persist();
                applied = candidate;
            });
            try
            {
                T Field<T>(string name) where T : Control =>
                    window.GetVisualDescendants().OfType<T>().Single(item => item.Name == name);
                void Page(string name)
                {
                    window.OpenPage(name);
                    Dispatcher.UIThread.RunJobs();
                }
                window.Show();
                Page("外观与声音");
                Check(Field<Button>("openConfigFile").IsEnabled, "Missing configuration editor button");
                var opacity = Field<TextBox>("opacityPercent");
                opacity.Text = "oops";
                Check(!window.SaveDraft() && attempts == 0, "Invalid number");
                opacity.Text = "110";
                Check(!window.SaveDraft() && attempts == 0, "Opacity range");
                opacity.Text = "83";
                Field<Slider>("sceneVolumePercent").Value = 42;
                Field<ToggleSwitch>("multiplayerEnabled").IsChecked = true;
                Check(!window.GetVisualDescendants().OfType<Control>().Any(c => c.Name is
                    "scarfSecondsPerStep" or "scarfGradient" or "defaultWindowSnapEnabled" or "defaultWindowPinEnabled"),
                    "Scarf controls duplicated on the appearance page");
                Page("围巾设置");
                Field<ToggleSwitch>("defaultWindowSnapEnabled").IsChecked = false;
                Field<ToggleSwitch>("defaultWindowPinEnabled").IsChecked = true;
                var step = Field<TextBox>("scarfSecondsPerStep");
                step.Text = "0.001";
                Check(!window.SaveDraft() && attempts == 0, "Sub-centisecond time accepted");
                Field<ComboBox>("scarfPresets").SelectedItem = .25m;
                Check(decimal.Parse(step.Text) == .25m, "Scarf preset did not update the editable field");
                step.Text = "0.1";
                Field<ComboBox>("scarfGradient").SelectedIndex = 1;
                foreach (string page in new[] { "鼠标与移动", "收藏播放", "快捷键", "通用与普通跟随", "弹簧跟随", "路径跟随" })
                    Page(page);
                Field<TextBox>("followPathVerticalOffset").Text = "-13";
                Page("风向系统");
                Field<TextBox>("windCalmProbability").Text = "25";
                Page("动画播放");
                var action = Field<ComboBox>("holdAction");
                Check(action.ItemCount == 68, "Animation list");
                action.SelectedIndex = 5;
                Field<ComboBox>("holdMode").SelectedIndex = 2;
                Page("OBS 浏览器源");
                Field<ToggleSwitch>("obsEnabled").IsChecked = false;
                Check(!window.SaveDraft() && attempts == 1 && File.ReadAllText(target) == copy.ToJsonString(), "Preflight must precede write");
                reject = false;
                Check(window.SaveDraft() && applied?.opacityPercent == 83 && applied.multiplayerEnabled &&
                    applied.interaction.followPathVerticalOffset == -13 && !applied.obsEnabled &&
                    applied.windCalmProbability == .25 && applied.sceneVolumePercent == 42 &&
                    !applied.defaultWindowSnapEnabled && applied.defaultWindowPinEnabled &&
                    applied.scarfGradient == "ratio" && applied.scarfSecondsPerStep == .1m, "Settings across pages");
                string id = Enumerable.Range(1, 5).SelectMany(applied.MenuAnimations).ElementAt(5).action;
                Check(!applied.actionFinalFrameHolds[id], "Hold override");
                var saved = JsonNode.Parse(File.ReadAllText(target)).AsObject();
                Check(saved["custom"]["keep"].GetValue<int>() == 5 &&
                    JsonNode.DeepEquals(saved["animations"], copy["animations"]) &&
                    JsonNode.DeepEquals(saved["actions"], copy["actions"]), "Raw profile expanded or lost custom fields");
                Check(File.ReadAllText(target + ".bak") == copy.ToJsonString(), "Backup");
                opacity.Text = "79";
                Check(window.SaveDraft() && SettingsProfile.Load(root, target).opacityPercent == 79, "Save twice");
                File.WriteAllText(target, bundled);
                Check(!window.SaveDraft() && File.ReadAllText(target) == bundled, "Overwrote other editor's changes");
                Check(File.ReadAllText(source) == bundled, "Modified bundled configuration");
            }
            finally { window.Close(); }
            Preferences(root, target);
            Console.WriteLine("Settings passed · 11 pages, editor, shared preferences, validation, backups, overrides and conflicts");
        }
        finally { dir.Delete(recursive: true); }
    }

    static void Preferences(string root, string target)
    {
        string file = Path.Combine(Path.GetDirectoryName(target), "state.json");
        Json.WriteAtomic(file, new PetState { scale = 2, form = "white", fleetFollowStyle = FollowStyle.Direct });
        var config = PetConfig.Load(root);
        config.obsEnabled = config.multiplayerEnabled = false;
        var pet = new PetView(root, config, file, new DesktopPointer(() => new System.Drawing.Point(150, 100)));
        string original = File.ReadAllText(target);
        var settings = new SettingsWindow(root, target,
            (_, _) => throw new InvalidOperationException("Unexpected reconfiguration while editing state"), pet);
        try
        {
            T Field<T>(string name) where T : Control =>
                settings.GetVisualDescendants().OfType<T>().Single(item => item.Name == name);
            pet.Show();
            settings.Show();
            settings.OpenPage("外观与声音");
            Dispatcher.UIThread.RunJobs();
            Check(!settings.GetVisualDescendants().OfType<Control>().Any(c => c.Name is
                "nav围巾设置" or "defaultWindowSnapEnabled" or "defaultWindowPinEnabled" or "desktopOnly" or "scarfSecondsPerStep"),
                "Unsupported window controls should be hidden");
            pet.BuildMenu();
            var scarf = pet.ContextMenu.Items.OfType<MenuItem>().Single(i => i.InputGesture?.Key == Avalonia.Input.Key.W);
            var palette = scarf.Items.OfType<MenuItem>().Single();
            Check(palette.InputGesture?.Key == Avalonia.Input.Key.C && Equals(palette.Header, "围巾颜色") &&
                palette.Items.OfType<MenuItem>().Count() == PetState.ScarfColors.Length,
                "The full palette should appear even without window-edge support");
            settings.OpenPage("通用与普通跟随");
            Dispatcher.UIThread.RunJobs();
            var style = Field<ComboBox>("fleetFollowStyle");
            var pass = Field<ToggleSwitch>("fleetClickThrough");
            Check(style.SelectedIndex == 0 && pass.IsChecked == false, "Initial follow preferences");
            style.SelectedIndex = (int)FollowStyle.Path;
            settings.OpenPage("风向系统");
            Dispatcher.UIThread.RunJobs();
            Field<ToggleSwitch>("windEnabled").IsChecked = false;
            pet.ApplyFleetPreferences(FollowStyle.Direct, true);
            Check(settings.SaveDraft() && !pet.Party.Enabled, "Preferences started following");
            var saved = PetState.Load(file, 2);
            Check(saved.fleetFollowStyle == FollowStyle.Path && saved.fleetClickThrough && !saved.windEnabled,
                "Follow settings lost an independent menu edit");
            pet.ApplyWindPreference(true);
            pet.Party.Start(pet, FollowStyle.Spring, false);
            Check(settings.SaveDraft() && pet.State.windEnabled && pet.State.fleetFollowStyle == FollowStyle.Spring &&
                pet.Session.Following, "Stale settings overwrote menu preferences");
            Check(File.ReadAllText(target) == original, "Preferences rewrote the configuration file");
        }
        finally { settings.Close(); pet.Close(); }
    }
}
