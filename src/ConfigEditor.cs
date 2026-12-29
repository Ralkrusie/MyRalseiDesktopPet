using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        void SaveAndApplyConfig(string path, string original, string draft)
        {
            PetConfig candidate = PetConfig.LoadText(root, draft);
            CheckMenuShortcut(candidate);
            AssetBank replacement = new AssetBank(root, candidate);
            ApplyConfig(candidate, replacement, delegate
            {
                if (File.ReadAllText(path) != original)
                    throw new IOException("文件已被其他程序修改。请重新打开设置或菜单后再试。");
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, draft, new UTF8Encoding(false));
                    File.Replace(temp, path, path + ".bak");
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            });
        }

        void SetCompanionMode(bool enabled)
        {
            if (IsInvitedCompanion)
            {
                // Finish dispatching this menu click before closing its owner.
                PetWindow primary = companionRoster.PrimaryCompanion;
                primary.BeginInvoke((Action)delegate { primary.SetCompanionMode(enabled); });
                return;
            }
            if (closing || enabled == config.multiplayerEnabled) return;
            try
            {
                string path = Path.Combine(root, "pet.config.json");
                string original = File.ReadAllText(path);
                // Keep extension settings and the original chapter references, as in the editor.
                var fields = (Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(original);
                PetConfig.MigrateWindowPin(fields);
                if (enabled) fields["fleetHotkey"] = PetConfig.LoadText(root, original, true).fleetHotkey;
                fields["multiplayerEnabled"] = enabled;
                string draft = ConfigEditor.Format(fields, 0) + Environment.NewLine;
                SaveAndApplyConfig(path, original, draft);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法切换桌宠模式。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        internal bool PreviewVolume(int percent)
        {
            var owner = companionRoster.SoundOwner;
            if (owner != null) owner.StopSceneSound();
            return assets.Sounds.Preview(percent);
        }

        internal void StopVolumePreview() { assets.Sounds.StopPreview(); }

        ConfigEditor settingsDialog;
        void EditConfig() { EditConfigPage("外观与声音"); }

        void EditConfigPage(string initialPage)
        {
            if (IsInvitedCompanion) { companionRoster.PrimaryCompanion.EditConfigPage(initialPage); return; }
            try
            {
                string path = Path.Combine(root, "pet.config.json");
                string original = File.ReadAllText(path);
                using (var dialog = new ConfigEditor(path, original, delegate(string draft) {
                    SaveAndApplyConfig(path, original, draft);
                    original = draft;
                }, config, saved.windEnabled, SetWindEnabled, saved.automaticIdle, new LoginStartup(), initialPage))
                {
                    dialog.BindPetSettings(this);
                    // ShowDialog disables dragging. Keep the way out accessible even
                    // when the user reactivates a pinned host while editing settings.
                    foreach (PetWindow member in Companions)
                    {
                        var host = member.windowSupport;
                        if (host == null || (!host.PinsWindow && !host.IsTopmost)) continue;
                        dialog.TopMost = true;
                        settingsDialog = dialog;
                        break;
                    }
                    try { if (dialog.ShowDialog(this) == DialogResult.Retry) ReloadConfig(); }
                    finally { settingsDialog = null; }
                }
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法打开配置"); }
        }

    }

    internal sealed partial class ConfigEditor : Form
    {
        static readonly Color Pine = Color.FromArgb(34, 70, 56);
        static readonly Color Accent = Color.FromArgb(38, 90, 73);
        static readonly Color Ink = Color.FromArgb(35, 53, 44);
        static readonly Color Muted = Color.FromArgb(84, 104, 94);
        static readonly Color Paper = Color.FromArgb(246, 248, 245);
        static readonly Color Line = Color.FromArgb(215, 224, 217);
        static readonly Dictionary<string,string> Notes = ConfigNotes.Build();
        readonly Dictionary<string,object> data;
        readonly PetConfig animationCatalog;
        string lastSaved;
        bool pendingPinMigration;
        readonly Action<string> save;
        readonly Dictionary<string,Button> navigation = new Dictionary<string,Button>();
        readonly List<Func<bool>> edits = new List<Func<bool>>();
        readonly List<Action> measureRows = new List<Action>();
        readonly Panel body = new Panel { Dock = DockStyle.Fill };
        readonly Label heading = new Label(), feedback = new Label();
        readonly string configPath;
        readonly ToolTip tips = new ToolTip();
        PetWindow fleetSettingsOwner;
        FollowStyle initialStyle;
        bool initialThrough;
        readonly Dictionary<string,object> fleetDraft = new Dictionary<string,object>();

        readonly Dictionary<string,object> obsDraft = new Dictionary<string,object>();
        string initialObsDisplay;
        bool ObsDisplayChanged { get { return fleetSettingsOwner != null && (string)obsDraft["obsDisplayName"] != initialObsDisplay; } }

        // Startup belongs to this Windows user, never to the portable JSON profile.
        readonly LoginStartup login;
        readonly Dictionary<string,object> loginDraft = new Dictionary<string,object>();
        Action redrawLoginRow;
        bool repairLoginPath;
        // An old path is kept until the user explicitly chooses to migrate or remove it.
        bool LoginSelection { get { return login.Enabled || login.OtherPath != null; } }
        bool LoginChanged { get { return repairLoginPath || (bool)loginDraft["loginStartup"] != LoginSelection; } }
        const string StartupBlocked = "自启仍被禁用。请在「启动应用」中启用 Ralsei。";

        void RefreshLoginStartup()
        {
            // Keep unsaved choices. A pending retry can also be resolved in Windows.
            bool enabled = login.Enabled, disabled = login.DisabledByWindows;
            if (LoginChanged && !(disabled && login.OtherPath == null)) return;
            string error = login.Error, otherPath = login.OtherPath;
            login.Refresh();
            if (enabled != login.Enabled || disabled != login.DisabledByWindows ||
                error != login.Error || otherPath != login.OtherPath)
            {
                if (login.DisabledByWindows || feedback.Text == StartupBlocked) feedback.Text = "";
                ShowLoginStatus();
            }
        }

        void ShowLoginStatus()
        {
            loginDraft["loginStartup"] = LoginSelection;
            // Other editors can still contain uncommitted text. Only replace this row.
            if (redrawLoginRow != null) { redrawLoginRow(); Measure(); }
        }

        void OpenStartupApps()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })) { }
            }
            catch (Exception)
            {
                MessageBox.Show(this, "请按 Ctrl+Shift+Esc 打开任务管理器，在「启动应用」中启用 Ralsei 桌宠（RalseiDesktopPet）。",
                    "无法打开 Windows 设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        Control WithStartupHelp(Control input)
        {
            var open = FooterButton("打开启动应用", false);
            open.Name = "openStartupApps";
            open.Width = D(112);
            open.Click += delegate { OpenStartupApps(); };
            tips.SetToolTip(open, "在 Windows 中查找 Ralsei 桌宠或 RalseiDesktopPet。若再次被禁用，请检查电脑管家的自启动管理。");
            var panel = new Panel { Width = open.Width + D(12) + input.Width,
                Height = Math.Max(open.Height, input.Height), BackColor = Color.White };
            input.Location = new Point(panel.Width - input.Width, (panel.Height - input.Height) / 2);
            open.Top = (panel.Height - open.Height) / 2;
            panel.Controls.AddRange(new Control[] { input, open });
            return panel;
        }

        bool SaveLoginStartup()
        {
            try { return login.Save((bool)loginDraft["loginStartup"]); }
            finally
            {
                repairLoginPath = false;
                ShowLoginStatus();
            }
        }

        internal void BindPetSettings(PetWindow owner)
        {
            fleetSettingsOwner = owner;
            fleetDraft["fleetFollowStyle"] = initialStyle = owner.FleetFollowStyle;
            fleetDraft["fleetClickThrough"] = initialThrough = owner.FleetClickThrough;
            obsDraft["obsDisplayName"] = initialObsDisplay = owner.ObsDisplayName;
        }
        bool FleetSettingsChanged
        {
            get { return fleetSettingsOwner != null && ((FollowStyle)fleetDraft["fleetFollowStyle"] != initialStyle ||
                (bool)fleetDraft["fleetClickThrough"] != initialThrough); }
        }
        void SaveFleetSettings()
        {
            if (!FleetSettingsChanged) return;
            FollowStyle style = (FollowStyle)fleetDraft["fleetFollowStyle"];
            bool through = (bool)fleetDraft["fleetClickThrough"];
            fleetSettingsOwner.ApplyFleetPreferences(style == initialStyle ? fleetSettingsOwner.FleetFollowStyle : style,
                through == initialThrough ? fleetSettingsOwner.FleetClickThrough : through);
            initialStyle = style;
            initialThrough = through;
        }
        readonly Font pageFont, groupFont, strongFont;
        readonly float dpi;
        Panel side, list;
        PictureBox portrait;
        string page;
        bool measuring;

        internal ConfigEditor(string path, string original, Action<string> saveChanges, PetConfig appliedConfig = null)
            : this(path, original, saveChanges, appliedConfig, new PetState().windEnabled, null)
        {
        }

        internal ConfigEditor(string path, string original, Action<string> saveChanges, PetConfig appliedConfig,
            bool windEnabled, Action<bool> saveWind)
            : this(path, original, saveChanges, appliedConfig, windEnabled, saveWind, true) { }

        internal ConfigEditor(string path, string original, Action<string> saveChanges, PetConfig appliedConfig,
            bool windEnabled, Action<bool> saveWind, bool defaultFavoritePlayback)
            : this(path, original, saveChanges, appliedConfig, windEnabled, saveWind, defaultFavoritePlayback, new LoginStartup()) { }

        internal ConfigEditor(string path, string original, Action<string> saveChanges, PetConfig appliedConfig,
            bool windEnabled, Action<bool> saveWind, bool defaultFavoritePlayback, LoginStartup startup)
            : this(path, original, saveChanges, appliedConfig, windEnabled, saveWind, defaultFavoritePlayback, startup, "外观与声音") { }

        internal ConfigEditor(string path, string original, Action<string> saveChanges, PetConfig appliedConfig,
            bool windEnabled, Action<bool> saveWind, bool defaultFavoritePlayback, LoginStartup startup, string initialPage)
        {
            login = startup;
            loginDraft["loginStartup"] = LoginSelection;
            Activated += delegate { RefreshLoginStartup(); };
            this.saveWind = saveWind;
            windDraft["windEnabled"] = lastSavedWind = windEnabled;
            configPath = Path.GetFullPath(path);
            data = (Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(original);
            pendingPinMigration = PetConfig.MigrateWindowPin(data);
            // Read chapter names and legacy defaults from the same file as the draft.
            // An invalid external edit can still be corrected using the running catalog.
            try
            {
                animationCatalog = PetConfig.LoadText(Path.GetDirectoryName(configPath), original, true);
                data["fleetHotkey"] = animationCatalog.fleetHotkey;
            }
            catch (Exception) { if (appliedConfig == null) throw; animationCatalog = appliedConfig; }
            SupplyOptionalFields(defaultFavoritePlayback);
            lastSaved = Json.Encode(data);
            save = saveChanges;
            Text = "Ralsei · 桌宠设置";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            using (var graphics = CreateGraphics()) dpi = graphics.DpiX / 96f;
            Font = new Font("Microsoft YaHei UI", 9f);
            pageFont = new Font(Font.FontFamily, 21f, FontStyle.Bold);
            groupFont = new Font(Font.FontFamily, 10f, FontStyle.Bold);
            strongFont = new Font(Font, FontStyle.Bold);
            ForeColor = Ink;
            BackColor = Paper;
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(D(660),screen.Width), Math.Min(D(435),screen.Height));
            Size = new Size(Math.Min(D(910),screen.Width), Math.Min(D(620),screen.Height));
            BuildLayout();
            OpenPage(initialPage);
        }

        int D(int value) { return (int)Math.Round(value * dpi); }

        void BuildLayout()
        {
            side = new Panel { Dock = DockStyle.Left, Width = D(178), BackColor = Pine, AutoScroll = true };
            var main = new Panel { Dock = DockStyle.Fill };
            Controls.Add(main); Controls.Add(side);
            Icon = Icon.ExtractAssociatedIcon(typeof(PetWindow).Assembly.Location);
            portrait = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom,
                Bounds = new Rectangle(D(18), D(22), D(38), D(38)) };
            side.Controls.Add(portrait);
            side.Controls.Add(new Label { Text = "桌宠设置", Font = groupFont, ForeColor = Color.White,
                AutoSize = true, Location = new Point(D(65), D(30)) });
            int top = 80;
            NavGroup("常用设置", ref top, "外观与声音", "围巾设置", "鼠标与移动", "收藏播放", "快捷键");
            var advanced = new List<string> { "跟随参数", "移动参数", "风向系统", "动画播放", "OBS" };
            if (ExtensionGroups().Any()) advanced.Add("扩展参数");
            NavGroup("高级设置", ref top, advanced.ToArray());
            var openFile = new Button { Text = "打开配置文件…", AutoSize = true, Name = "openConfigFile",
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Pine,
                Location = new Point(D(18), D(top + 4)), Padding = new Padding(D(5),D(2),D(5),D(2)) };
            openFile.FlatAppearance.BorderColor = Color.FromArgb(115,145,128);
            tips.SetToolTip(openFile, "用记事本编辑 pet.config.json。保存文件后，点「重新读取配置」应用。");
            openFile.Click += delegate { OpenConfigFile(); };
            side.Controls.Add(openFile);
            var reload = new Button { Text = "重新读取配置", Name = "reloadConfig", AutoSize = true,
                FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Pine,
                Location = new Point(openFile.Left, openFile.Bottom + D(8)), Padding = openFile.Padding };
            reload.FlatAppearance.BorderColor = openFile.FlatAppearance.BorderColor;
            reload.Click += delegate {
                if (!Commit()) return;
                if ((Json.Encode(data) != lastSaved || LoginChanged || FleetSettingsChanged || ObsDisplayChanged || (bool)windDraft["windEnabled"] != lastSavedWind) &&
                    MessageBox.Show(this, "放弃此窗口中未保存的修改并重新读取配置？", "重新读取配置",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                DialogResult = DialogResult.Retry;
            };
            side.Controls.Add(reload);

            var header = new Panel { Dock = DockStyle.Top, Height = D(72), Padding = new Padding(D(28), D(2), D(24), 0) };
            heading.Dock = DockStyle.Fill; heading.Font = pageFont;
            heading.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(heading);
            var footer = new Panel { Dock = DockStyle.Bottom, Height = D(66), BackColor = Color.White };
            footer.Paint += delegate(object s, PaintEventArgs e) { e.Graphics.DrawLine(SystemPens.ControlLight,0,0,footer.Width,0); };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
                Padding = new Padding(0,D(14),D(22),0) };
            Button cancel = FooterButton("关闭", false), apply = FooterButton("保存并应用", true);
            tips.SetToolTip(cancel, "关闭窗口，放弃上次保存之后的修改。");
            cancel.DialogResult = DialogResult.Cancel; CancelButton = cancel;
            apply.Click += delegate { SaveDraft(); };
            buttons.Controls.Add(cancel); buttons.Controls.Add(apply);
            feedback.Dock = DockStyle.Fill; feedback.Padding = new Padding(D(22),0,0,0);
            feedback.TextAlign = ContentAlignment.MiddleLeft; feedback.ForeColor = Color.Maroon;
            footer.Controls.Add(feedback); footer.Controls.Add(buttons);
            main.Controls.Add(body); main.Controls.Add(header); main.Controls.Add(footer);
            body.Padding = new Padding(D(28),0,D(24),D(8));
        }

        Button FooterButton(string text, bool primary)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = primary ? Accent : Color.White,
                ForeColor = primary ? Color.White : Ink, Size = new Size(D(primary ? 120 : 75),D(35)),
                Margin = new Padding(D(7),0,0,0), UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? Accent : Line;
            return b;
        }

        void NavGroup(string name, ref int y, params string[] pages)
        {
            side.Controls.Add(new Label { Text = name, ForeColor = Color.FromArgb(185,208,193), AutoSize = true,
                Location = new Point(D(20),D(y)) });
            y += 26;
            foreach (string title in pages)
            {
                string target = title;
                Button b = new Button { Text = title, Name = "nav" + title, FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(D(12),0,0,0),
                    BackColor = Pine, ForeColor = Color.White, UseVisualStyleBackColor = false,
                    Bounds = new Rectangle(D(10),D(y),D(144),D(35)) };
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(60,95,78);
                b.Click += delegate { OpenPage(target); };
                navigation.Add(title,b); side.Controls.Add(b); y += 36;
            }
            y += 15;
        }

        Dictionary<string,object> Map(string key)
        {
            object result;
            return data.TryGetValue(key,out result) ? result as Dictionary<string,object> : null;
        }

        void SupplyOptionalFields(bool defaultFavoritePlayback)
        {
            var defaults = new PetConfig();
            AddMissing(data, "menuHotkey", defaults.menuHotkey);
            AddMissing(data, "menuHotkeyAllModes", defaults.menuHotkeyAllModes);
            AddMissing(data, "fleetHotkey", animationCatalog.fleetHotkey);
            AddMissing(data, "multiplayerEnabled", animationCatalog.multiplayerEnabled);
            AddMissing(data, "desktopOnly", defaults.desktopOnly);
            AddMissing(data, "defaultScale", defaults.defaultScale);
            AddMissing(data, "defaultWindowSnapEnabled", defaults.defaultWindowSnapEnabled);
            AddMissing(data, "defaultWindowPinEnabled", defaults.defaultWindowPinEnabled);
            AddMissing(data, "scarfGradient", defaults.scarfGradient);
            AddMissing(data, "scarfSecondsPerStep", defaults.scarfSecondsPerStep);
            AddMissing(data, "obsEnabled", defaults.obsEnabled);
            AddMissing(data, "showObsMenu", defaults.showObsMenu);
            AddMissing(data, "sceneSoundsEnabled", defaults.sceneSoundsEnabled);
            AddMissing(data, "sceneVolumePercent", defaults.sceneVolumePercent);
            AddMissing(data, "muteGhostSounds", defaults.muteGhostSounds);
            AddMissing(data, "opacityPercent", defaults.opacityPercent);
            AddMissing(data, "finalFrameHoldEnabled", defaults.finalFrameHoldEnabled);
            AddMissing(data, "finalFrameHoldSeconds", defaults.finalFrameHoldSeconds);
            AddMissing(data, "windIntervalSeconds", defaults.windIntervalSeconds);
            AddMissing(data, "windCalmProbability", defaults.windCalmProbability);
            SupplySection("interaction", animationCatalog.interaction);
            SupplySection("movement", animationCatalog.movement);
            SupplySection("ambient", animationCatalog.ambient);
            var ambient = Map("ambient");
            foreach (string key in new[] { "playSolo", "playForFleetHead", "playForFleetMembers", "playForDispersedFleet", "playOutsideFleet" })
                if (ambient[key] == null) ambient[key] = defaultFavoritePlayback;
        }

        void SupplySection(string key, object settings)
        {
            var fields = Map(key);
            if (fields == null) data[key] = fields = new Dictionary<string,object>();
            foreach (var field in settings.GetType().GetProperties())
                if (field.Name != "landingLiftPixels" && field.Name != "followSeconds")
                    AddMissing(fields, field.Name, field.GetValue(settings, null));
        }

        static void AddMissing(Dictionary<string,object> fields, string key, object value)
        {
            if (!fields.ContainsKey(key)) fields.Add(key, value);
        }

        bool UsesLegacyLanding()
        {
            var actions = Map("actions");
            return actions != null && actions.Values.OfType<object[]>().Any(stages =>
                stages.OfType<string>().Any(InteractionConfig.IsLegacyLanding));
        }

        bool Commit()
        {
            foreach (var edit in edits) if (!edit()) return false;
            return true;
        }

        void SaveDraft()
        {
            if (!Commit()) return;
            feedback.Text = "";
            bool configApplied = false;
            try
            {
                string current = Json.Encode(data);
                bool configChanged = current != lastSaved || pendingPinMigration;
                bool wind = (bool)windDraft["windEnabled"];
                bool windChanged = saveWind != null && wind != lastSavedWind;
                feedback.ForeColor = Accent;
                if (!configChanged && !windChanged && !LoginChanged && !FleetSettingsChanged && !ObsDisplayChanged) { feedback.Text = "没有待保存的修改"; return; }
                if (configChanged)
                {
                    save(Format(data,0) + Environment.NewLine);
                    lastSaved = current;
                    pendingPinMigration = false;
                    configApplied = true;
                }
                if (windChanged)
                {
                    saveWind(wind);
                    lastSavedWind = wind;
                }
                SaveFleetSettings();
                if (ObsDisplayChanged)
                {
                    string display = (string)obsDraft["obsDisplayName"];
                    fleetSettingsOwner.SaveObsDisplay(display);
                    initialObsDisplay = display;
                }
                if (LoginChanged && !SaveLoginStartup())
                {
                    feedback.ForeColor = Color.Maroon;
                    feedback.Text = StartupBlocked;
                    return;
                }
                feedback.Text = "已保存并应用  " + DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception ex)
            {
                string detail = configApplied ? "其他配置已保存并应用。\n\n" + ex.Message : ex.Message;
                MessageBox.Show(this, detail, "设置未全部保存或应用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void OpenPage(string name)
        {
            if (page == name || !Commit()) return;
            foreach (var pair in navigation)
            {
                bool active = pair.Key == name;
                pair.Value.BackColor = active ? Color.FromArgb(212,233,212) : Pine;
                pair.Value.ForeColor = active ? Pine : Color.White;
                pair.Value.Font = active ? strongFont : Font;
                pair.Value.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(221,238,221) : Color.FromArgb(60,95,78);
            }
            page = name;
            feedback.Text = "";
            heading.Text = name;
            RebuildPage();
        }

        void RebuildPage()
        {
            redrawLoginRow = null;
            edits.Clear(); measureRows.Clear(); list = null;
            body.SuspendLayout();
            try
            {
                while (body.Controls.Count != 0) body.Controls[0].Dispose();
                BuildForm(page);
            }
            finally { body.ResumeLayout(true); }
            Measure();
        }


        void OpenConfigFile()
        {
            try
            {
                string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
                if (!File.Exists(configPath)) throw new FileNotFoundException("找不到配置文件。", configPath);
                Process.Start(new ProcessStartInfo(notepad, "\"" + configPath + "\"") { UseShellExecute = false }).Dispose();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "无法打开配置文件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void BuildForm(string name)
        {
            if (name == "跟随参数") { BuildFollowTabs(); return; }
            StartList(body);
            var m = Map("movement"); var i = Map("interaction");
            switch (name)
            {
                case "OBS":
                    Group("浏览器源", data, "obsEnabled");
                    if (fleetSettingsOwner != null) Group("屏幕", obsDraft, "obsDisplayName");
                    Group("菜单", data, "showObsMenu");
                    break;
                case "外观与声音":
                    var desktop = GroupCard("桌面与启动");
                    AddRow(desktop, data, "desktopOnly");
                    AddRow(desktop, loginDraft, "loginStartup");
                    FitCardToRows(desktop);
                    Group("伙伴", data, "multiplayerEnabled");
                    var appearance = GroupCard("桌宠外观");
                    AddRow(appearance, data, "defaultScale");
                    AddRow(appearance, data, "opacityPercent");
                    FitCardToRows(appearance);
                    Group("淡化与幽魂", i, "dimWhileSyncFollowing followHoverOpacityPercent followHoverFadeSeconds");
                    Group("声音", data, "sceneSoundsEnabled sceneVolumePercent muteGhostSounds");
                    break;
                case "围巾设置":
                    Group("新伙伴的悬挂偏好", data, "defaultWindowSnapEnabled defaultWindowPinEnabled");
                    Group("柔性围巾计时", data, "scarfSecondsPerStep scarfGradient");
                    break;
                case "鼠标与移动":
                    Group("跟随鼠标", i, "followGap followFinishIdleAnimation");
                    Group("附近散步", m, "pixelsPerSecond nearbyRadius");
                    Group("鼠标互动", i, "hoverDelaySeconds petCooldownSeconds");
                    break;
                case "快捷键":
                    Group("打开桌宠菜单", data, "menuHotkey menuHotkeyAllModes");
                    Group("鼠标跟随", data, "fleetHotkey");
                    break;
                case "收藏播放":
                    Group("待机时自动播放收藏", Map("ambient"), (bool)data["multiplayerEnabled"] ?
                        "playForFleetHead playForFleetMembers playForDispersedFleet playOutsideFleet" : "playSolo");
                    Group("自动播放间隔", Map("ambient"), "intervalSecondsMin intervalSecondsMax");
                    Group("动画选择", Map("ambient"), "avoidRecentCount");
                    break;
                case "移动参数":
                    Group("步态与停留", m, "pixelsPerCycle nearbyPauseMin nearbyPauseMax");
                    Group("桌边漫游", m, "edgePause hoverSpeedMultiplier");
                    if (UsesLegacyLanding()) Group("落地动作", i, "landingLiftPixels");
                    break;
                case "风向系统":
                    BuildWindSettings();
                    break;
                case "动画播放":
                    Group("末帧停留", data, "finalFrameHoldEnabled finalFrameHoldSeconds");
                    var master = (CheckBox)list.Controls.Find("finalFrameHoldEnabled", true).Single();
                    var duration = list.Controls.Find("finalFrameHoldSeconds", true).Single();
                    duration.Parent.Enabled = master.Checked;
                    master.CheckedChanged += delegate { duration.Parent.Enabled = master.Checked; };
                    AddAnimationHoldOverrides(master);
                    Group("播放节奏", data, "gameFramesPerSecond");
                    break;
                case "扩展参数":
                    foreach (var group in ExtensionGroups())
                        AddGroup(group.Key == "" ? "配置文件" : group.Key,
                            group.Key == "" ? data : Map(group.Key), group.Value);
                    break;
            }
        }

        void StartList(Control parent)
        {
            list = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Paper, TabStop = false };
            parent.Controls.Add(list);
            list.SizeChanged += delegate { Measure(); };
        }

        int followTabIndex;
        void BuildFollowTabs()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill, Name = "followTabs", AccessibleName = "跟随参数分组",
                SizeMode = TabSizeMode.Fixed, DrawMode = TabDrawMode.OwnerDrawFixed, Appearance = TabAppearance.FlatButtons };
            foreach (string title in new[] { "通用设置", "普通跟随", "弹簧跟随", "路径跟随" })
                tabs.TabPages.Add(new TabPage(title) { BackColor = Paper, Padding = new Padding(0, D(10), 0, 0) });
            tabs.DrawItem += DrawFollowTab;
            tabs.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyData != Keys.Left && e.KeyData != Keys.Right) return;
                int step = e.KeyData == Keys.Right ? 1 : -1;
                tabs.SelectedIndex = (tabs.SelectedIndex + step + tabs.TabCount) % tabs.TabCount;
                e.SuppressKeyPress = true;
            };
            EventHandler fitToBody = delegate {
                // The native tab resizes itself while changing ItemSize, so measure its parent.
                int width = Math.Max(1, (body.ClientSize.Width - body.Padding.Horizontal - D(40)) / tabs.TabCount);
                var size = new Size(width, D(39));
                if (tabs.ItemSize != size) tabs.ItemSize = size;
            };
            body.ClientSizeChanged += fitToBody;
            tabs.Disposed += delegate { body.ClientSizeChanged -= fitToBody; };
            body.Controls.Add(tabs);
            fitToBody(body, EventArgs.Empty);
            tabs.SelectedIndex = followTabIndex;
            BuildFollowSection(tabs.SelectedTab);
            tabs.Deselecting += delegate(object sender, TabControlCancelEventArgs e) { e.Cancel = !Commit(); };
            tabs.SelectedIndexChanged += delegate {
                if (page != "跟随参数" || tabs.SelectedTab == null) return;
                followTabIndex = tabs.SelectedIndex;
                edits.Clear(); measureRows.Clear();
                list.Dispose(); list = null;
                BuildFollowSection(tabs.SelectedTab);
                feedback.Text = "";
                Measure();
            };
        }

        void DrawFollowTab(object sender, DrawItemEventArgs e)
        {
            var tabs = (TabControl)sender;
            bool selected = tabs.SelectedIndex == e.Index;
            bool contrast = SystemInformation.HighContrast;
            Color fill = selected ? (contrast ? SystemColors.Highlight : Accent) : (contrast ? SystemColors.Window : Color.White);
            Color ink = selected ? (contrast ? SystemColors.HighlightText : Color.White) : (contrast ? SystemColors.WindowText : Pine);
            Rectangle bounds = e.Bounds;
            bounds.Inflate(-D(1), -D(2));
            using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, bounds);
            ControlPaint.DrawBorder(e.Graphics, bounds, selected ? fill : (contrast ? ink : Muted), ButtonBorderStyle.Solid);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, selected ? strongFont : Font, bounds, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if ((e.State & DrawItemState.Focus) != 0)
            {
                bounds.Inflate(-D(4), -D(4));
                ControlPaint.DrawFocusRectangle(e.Graphics, bounds, ink, fill);
            }
        }

        void BuildFollowSection(TabPage tab)
        {
            StartList(tab);
            var i = Map("interaction");
            switch (tab.Text)
            {
                case "通用设置":
                    if (fleetSettingsOwner != null) Group("跟随设置", fleetDraft, "fleetFollowStyle fleetClickThrough");
                    Group("停靠", i, "followHaltDelaySeconds");
                    Group("散开与归位", i, "dispersalSpeedMultiplier");
                    Group("跟随时左键穿透", i, "followHoverHoldSeconds");
                    break;
                case "普通跟随":
                    Group("重新起步", i, "followResumeMargin");
                    Group("追赶鼠标的速度", i, "followMinSpeedMultiplier followMaxSpeedMultiplier");
                    break;
                case "弹簧跟随":
                    Group("拉回与滑行", i, "followSpringHz followSpringDamping");
                    Group("速度与起步", i, "followSpringMaxSpeed followSpringWakePixels followSpringPassSpeed");
                    break;
                case "路径跟随":
                    Group("悬浮位置", i, "followPathHorizontalDistance followPathVerticalOffset");
                    Group("上下浮动", i, "followPathBobAmplitude followPathBobPeriodSeconds");
                    Group("鼠标快速移动时", i, "followPathFastCursorSpeed followPathSlowDelaySeconds");
                    break;
            }
        }

        IEnumerable<KeyValuePair<string,string[]>> ExtensionGroups()
        {
            var sections = new Dictionary<string,Type> { { "", typeof(PetConfig) }, { "interaction", typeof(InteractionConfig) },
                { "movement", typeof(MovementConfig) } };
            foreach (var section in sections)
            {
                var source = section.Key == "" ? data : Map(section.Key);
                if (source == null) continue;
                var keys = source.Keys.Where(key => section.Value.GetProperty(key) == null &&
                    (section.Key != "interaction" || (key != "followPathDelaySeconds" && key != "followPathStartMaxSpeed"))).ToArray();
                if (keys.Length > 0) yield return new KeyValuePair<string,string[]>(section.Key,keys);
            }
        }

        void Group(string title, Dictionary<string,object> source, string keys)
        {
            if (source == null) return;
            AddGroup(title,source,keys.Split(' ').Where(source.ContainsKey).ToArray());
        }

        static string[] Describe(string key)
        {
            string note;
            return Notes.TryGetValue(key,out note) ? note.Split('|') : new[] {key,"配置文件中的扩展字段。"};
        }

        void AddGroup(string title,Dictionary<string,object> source,string[] keys)
        {
            if (keys.Length == 0) return;
            Panel section = GroupCard(title);
            foreach (string key in keys) AddRow(section,source,key);
            FitCardToRows(section);
        }

        void FitCardToRows(Panel section)
        {
            measureRows.Add(delegate { section.Height = section.Controls[section.Controls.Count-1].Bottom + 1; });
        }

        Panel GroupCard(string title)
        {
            var group = new Label { Text = title, Font = groupFont, ForeColor = Accent, AutoSize = true };
            list.Controls.Add(group);
            Panel section = new Panel { BackColor = Color.White };
            list.Controls.Add(section);
            measureRows.Add(delegate {
                int y = list.Controls.IndexOf(group) == 0 ? D(4) : PositionAfter(group) + D(15);
                group.Location = new Point(D(2),y);
                int width = Math.Max(1, Math.Min(list.ClientSize.Width, list.Width-SystemInformation.VerticalScrollBarWidth)-D(6));
                section.SetBounds(0,group.Bottom+D(6),width,section.Height);
            });
            return section;
        }

        int PositionAfter(Control control)
        {
            int ix = list.Controls.IndexOf(control);
            return ix == 0 ? 0 : list.Controls[ix-1].Bottom;
        }

        void Measure()
        {
            if (measuring || list == null || !list.IsHandleCreated) return;
            measuring = true;
            try
            {
                Point scroll = list.AutoScrollPosition;
                list.AutoScrollPosition = Point.Empty;
                foreach (var layout in measureRows) layout();
                list.AutoScrollPosition = new Point(-scroll.X,-scroll.Y);
            }
            finally { measuring = false; }
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Measure(); }

        static string UnitFor(string key)
        {
            if (key.EndsWith("Seconds", StringComparison.Ordinal)) return "秒";
            switch (key)
            {
                case "scarfSecondsPerStep": return "秒";
                case "intervalSecondsMin": case "intervalSecondsMax": case "edgePause":
                case "nearbyPauseMin": case "nearbyPauseMax": return "秒";
                case "opacityPercent": case "followHoverOpacityPercent": case "windCalmProbability": return "%";
                case "dispersalSpeedMultiplier":
                case "followMinSpeedMultiplier": case "followMaxSpeedMultiplier": case "hoverSpeedMultiplier": return "倍";
                case "followGap": case "followResumeMargin": case "followPathHorizontalDistance":
                case "followPathVerticalOffset": case "followPathBobAmplitude": case "nearbyRadius":
                case "pixelsPerCycle": case "landingLiftPixels": return "原图像素";
                case "followSpringMaxSpeed": case "pixelsPerSecond": return "原图像素/秒";
                case "followSpringWakePixels": return "屏幕像素";
                case "followSpringPassSpeed": case "followPathFastCursorSpeed": return "屏幕像素/秒";
                case "followSpringHz": return "Hz";
                default: return "";
            }
        }

        void ShowFollowCalculation(string key, Control input, Label note)
        {
            bool distance = key == "followResumeMargin";
            if (!distance && key != "followMinSpeedMultiplier" && key != "followMaxSpeedMultiplier") return;
            object basis = distance ? Map("interaction")["followGap"] : Map("movement")["pixelsPerSecond"];
            double baseValue;
            if (!Double.TryParse(Convert.ToString(basis, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out baseValue)) return;
            string description = note.Text;
            EventHandler update = delegate {
                double value;
                string hint = description;
                if (Double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                    value > 0 && value <= (distance ? 200 : 50) && (!distance || (value >= 2 && value == Math.Truncate(value))))
                {
                    if (distance)
                        hint = String.Format("鼠标距离超过 {0} 个原图像素时重新起步（跟随距离 {1} + 额外距离 {2}）。额外距离可填 2–200。",
                            baseValue + value, baseValue, value);
                    else
                        hint = String.Format("基础移动速度 {0} × {1} 倍，{2}为 {3:G6} 原图像素/秒。",
                            baseValue, value, key == "followMinSpeedMultiplier" ? "接近停靠点时的最低速度" : "远距离追赶的最高速度", baseValue * value);
                }
                if (hint == note.Text) return;
                input.AccessibleDescription = note.Text = hint;
                Measure();
            };
            input.TextChanged += update;
            update(input, EventArgs.Empty);
        }

        void AddRow(Panel host,Dictionary<string,object> source,string key)
        {
            var row = new Panel { BackColor = Color.White };
            var info = Describe(key);
            if (!(bool)data["multiplayerEnabled"])
            {
                if (key == "followFinishIdleAnimation") info = new[] { "播完收藏动画再跟随", "停稳时先播完当前收藏，再继续追随鼠标。" };
                if (key == "followPathHorizontalDistance") info = new[] { "悬浮时离鼠标的水平距离", "桌宠在鼠标一侧悬浮。距离以原图像素为单位，随桌宠大小缩放。" };
                if (key == "followPathVerticalOffset") info = new[] { "悬浮时相对鼠标的高度", "负数上移，正数下移。范围为 −200 到 200 个原图像素。" };
            }
            var name = new Label { Text = info[0], Font = strongFont, ForeColor = Ink, UseMnemonic = false };
            string path = key;
            foreach (var entry in data)
                if (Object.ReferenceEquals(entry.Value, source)) { path = entry.Key + "." + key; break; }
            var note = new Label { Text = info[1], ForeColor = Muted, UseMnemonic = false };
            var input = MakeInput(source,key,info[0]);
            string unit = UnitFor(key);
            var suffix = new Label { Text = unit, AutoSize = true, ForeColor = Muted, Visible = unit.Length > 0 };
            Action describeInput = delegate {
                if (source == loginDraft)
                {
                    note.Text = login.Error ?? (login.OtherPath == null ? info[1] :
                        "当前自启指向另一份桌宠。选择「改用当前路径」后保存即可迁移。");
                    if (login.DisabledByWindows) note.Text = login.OtherPath == null
                        ? "Windows 已禁用自启。打开开关并保存可重试。"
                        : "自启指向另一份桌宠，且已被 Windows 禁用。请先确认启动路径。";
                    input.Enabled = login.Error == null;
                    path = login.OtherPath ?? "此设置仅保存在当前 Windows 用户的启动项中。";
                    tips.SetToolTip(note, path);
                }
                input.Name = key == "sceneVolumePercent" ? "volumeControls" : key;
                input.AccessibleName = info[0];
                input.AccessibleDescription = note.Text;
                tips.SetToolTip(name,path); tips.SetToolTip(input,path);
                if (source == loginDraft && login.DisabledByWindows) input = WithStartupHelp(input);
            };
            describeInput();
            if (source == loginDraft) redrawLoginRow = delegate {
                input.Dispose();
                input = MakeInput(source,key,info[0]);
                describeInput();
                row.Controls.Add(input);
            };
            row.Controls.AddRange(new Control[] { name, note, input, suffix });
            int index = host.Controls.Count; host.Controls.Add(row);
            row.Paint += delegate(object s, PaintEventArgs e) {
                if (index > 0) using (var pen = new Pen(Line)) e.Graphics.DrawLine(pen,D(16),0,row.Width-D(16),0);
            };
            measureRows.Add(delegate {
                int width = host.Width;
                int pad = D(14), unitWidth = unit.Length == 0 ? 0 : suffix.PreferredWidth + D(4);
                int unitSpace = page == "跟随参数" ? TextRenderer.MeasureText("屏幕像素/秒", Font).Width + D(4) : unitWidth;
                int editX = width - pad - unitSpace - input.Width;
                bool stack = editX - 2*pad < D(150);
                int infoWidth = Math.Max(1, (stack ? width : editX) - 2*pad);
                var limit = new Size(infoWidth,Int32.MaxValue);
                int titleHeight = name.GetPreferredSize(limit).Height;
                int noteHeight = note.GetPreferredSize(limit).Height;
                int textHeight = titleHeight + D(3) + noteHeight;
                int height = 2*D(10) + (stack ? textHeight+D(6)+input.Height : Math.Max(input.Height,textHeight));
                row.SetBounds(0,index==0 ? 0 : host.Controls[index-1].Bottom,width,height);
                name.SetBounds(pad,D(10),infoWidth,titleHeight);
                note.SetBounds(pad,name.Bottom+D(3),infoWidth,noteHeight);
                input.Location = new Point(stack ? pad : editX, stack ? note.Bottom+D(6) : (height-input.Height)/2);
                suffix.Location = new Point(input.Right+D(4),input.Top+(input.Height-suffix.Height)/2);
            });
            if (page == "跟随参数") ShowFollowCalculation(key, input, note);
            if (key == "scarfSecondsPerStep")
            {
                EventHandler update = delegate {
                    decimal seconds;
                    bool valid = TryScarfSeconds(input.Text, out seconds);
                    decimal total = valid ? 10 * seconds : 0;
                    string time = (total >= 60 ? (int)(total / 60) + " 分钟" : "") +
                        (total % 60 != 0 ? (total % 60).ToString("0.##", CultureInfo.InvariantCulture) + " 秒" : "");
                    note.ForeColor = valid ? Muted : Color.Maroon;
                    input.AccessibleDescription = note.Text = valid ?
                        "拉 10 格（5 倍时约 100 像素）计时 " + time + "。" + info[1] :
                        PetConfig.ScarfStepError;
                    Measure();
                };
                input.TextChanged += update;
                update(input, EventArgs.Empty);
            }
        }

        static bool TryScarfSeconds(string text, out decimal seconds)
        {
            return Decimal.TryParse(text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds)
                && PetConfig.ValidScarfStep(seconds);
        }

        void StopVolumePreview()
        {
            if (fleetSettingsOwner != null) fleetSettingsOwner.StopVolumePreview();
        }

        void PreviewVolume(int percent)
        {
            StopVolumePreview();
            feedback.ForeColor = Color.Maroon;
            if (!(bool)data["sceneSoundsEnabled"])
                feedback.Text = "请先打开「播放动画音效」。";
            else if (percent == 0)
                feedback.Text = "当前音量为 0%，调高后可试听。";
            else
            {
                try
                {
                    if (fleetSettingsOwner != null && fleetSettingsOwner.PreviewVolume(percent))
                    {
                        feedback.ForeColor = Accent;
                        feedback.Text = "试听音量 " + percent + "%";
                    }
                    else feedback.Text = "无法播放试听音效，请检查音频输出设备。";
                }
                catch (Exception ex) { feedback.Text = "无法试听。" + ex.Message; }
            }
        }

        Control MakeInput(Dictionary<string,object> source,string key,string label)
        {
            object v = source[key];
            if (key == "scarfGradient")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(142) };
                box.Items.AddRange(new string[] { "按拉伸长度", "按剩余比例" });
                box.SelectedIndex = (v as string) == "ratio" ? 1 : (v as string) == "length" ? 0 : -1;
                box.SelectedIndexChanged += delegate { source[key] = box.SelectedIndex == 1 ? "ratio" : "length"; };
                return box;
            }
            if (key == "scarfSecondsPerStep")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = D(105) };
                box.Items.AddRange(new string[] { "0.01", "0.05", "0.1", "0.25", "0.5", "1", "5", "15", "30", "60", "120" });
                box.MaxDropDownItems = box.Items.Count;
                box.Text = Convert.ToString(v, CultureInfo.InvariantCulture);
                edits.Add(delegate {
                    decimal seconds;
                    if (!TryScarfSeconds(box.Text, out seconds))
                    {
                        feedback.ForeColor = Color.Maroon;
                        feedback.Text = PetConfig.ScarfStepError;
                        box.Focus();
                        box.SelectAll();
                        return false;
                    }
                    source[key] = seconds;
                    return true;
                });
                return box;
            }
            if (key == "sceneVolumePercent")
            {
                int initial = Convert.ToInt32(v);
                var number = new NumericUpDown { Name = "sceneVolumeValue", AccessibleName = "桌宠音量百分比",
                    Width = D(63), Minimum = 0, Maximum = 100, Value = initial, TextAlign = HorizontalAlignment.Center };
                var slider = new TrackBar { Name = key, AccessibleName = label, Minimum = 0, Maximum = 100,
                    SmallChange = 1, LargeChange = 10, TickStyle = TickStyle.None, AutoSize = false,
                    Size = new Size(D(146), D(26)), BackColor = Color.White, Value = initial };
                var unit = new Label { Text = "%", Font = Font, ForeColor = Muted, AutoSize = true };
                var preview = FooterButton("试听", false);
                preview.Name = "previewVolume";
                preview.Size = new Size(D(60), D(30));
                tips.SetToolTip(preview, "按当前音量播放一声铃音，无需保存。");
                var panel = new Panel { Height = Math.Max(preview.Height, number.Height), BackColor = Color.White };
                panel.Controls.AddRange(new Control[] { slider, number, unit, preview });
                slider.Top = (panel.Height - slider.Height) / 2;
                number.Location = new Point(slider.Right + D(8), (panel.Height - number.Height) / 2);
                unit.Location = new Point(number.Right + D(4), (panel.Height - unit.Height) / 2);
                preview.Location = new Point(unit.Right + D(8), (panel.Height - preview.Height) / 2);
                panel.Width = preview.Right;
                preview.Click += delegate { PreviewVolume((int)number.Value); };
                // The page is disposed on navigation and when the editor closes.
                preview.Disposed += delegate { StopVolumePreview(); };
                slider.ValueChanged += delegate {
                    number.Value = slider.Value;
                    source[key] = slider.Value;
                    StopVolumePreview();
                    feedback.Text = "";
                };
                number.ValueChanged += delegate { slider.Value = (int)number.Value; };
                edits.Add(delegate { source[key] = (int)number.Value; return true; });
                return panel;
            }
            if (key == "desktopOnly")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(142) };
                box.Items.AddRange(new string[] { "始终置顶", "仅在桌面显示" });
                box.SelectedIndex = (bool)v ? 1 : 0;
                box.SelectedIndexChanged += delegate { source[key] = box.SelectedIndex == 1; };
                return box;
            }
            if (source == loginDraft && login.OtherPath != null)
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(142) };
                box.Items.AddRange(new string[] { "保留原路径", "改用当前路径", "关闭自启" });
                box.SelectedIndex = !(bool)v ? 2 : repairLoginPath ? 1 : 0;
                box.SelectedIndexChanged += delegate {
                    repairLoginPath = box.SelectedIndex == 1;
                    source[key] = box.SelectedIndex != 2;
                };
                return box;
            }
            if (key == "obsDisplayName")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(230),
                    DisplayMember = "Value", ValueMember = "Key", DataSource = PetWindow.ObsDisplayChoices((string)v) };
                box.BindingContext = new BindingContext();
                box.SelectedValue = (string)v;
                box.SelectionChangeCommitted += delegate { source[key] = (string)box.SelectedValue; };
                return box;
            }
            if (key == "menuHotkey" || key == "fleetHotkey") return MenuKey.Editor(v as string, D, value => source[key] = value);
            if (key == "fleetFollowStyle")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(105) };
                box.Items.AddRange(new string[] { "普通", "弹簧", "路径" });
                box.SelectedIndex = (int)(FollowStyle)v;
                box.SelectedIndexChanged += delegate { source[key] = (FollowStyle)box.SelectedIndex; };
                return box;
            }
            if (v is bool || key == "finalFrameHoldEnabled")
            {
                var b = new SettingsSwitch { Checked = Convert.ToBoolean(v), Size = new Size(D(50),D(28)), ForeColor = Accent };
                b.CheckedChanged += delegate { source[key] = b.Checked; };
                if (key == "sceneSoundsEnabled")
                    b.CheckedChanged += delegate { StopVolumePreview(); feedback.Text = ""; };
                return b;
            }
            if (key == "defaultScale")
            {
                var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = D(105) };
                for (int n=1;n<=8;n++) box.Items.Add(n+" 倍");
                box.SelectedIndex = Convert.ToInt32(v)-1;
                box.SelectedIndexChanged += delegate { source[key] = box.SelectedIndex+1; };
                return box;
            }
            if (key == "opacityPercent" || key == "followHoverOpacityPercent" || key == "windCalmProbability")
            {
                bool probability = key == "windCalmProbability";
                decimal initial = probability ? Decimal.Round(Convert.ToDecimal(v) * 100, 2) : Convert.ToDecimal(v);
                var n = new NumericUpDown { Width=D(105), Minimum=0, Maximum=100, DecimalPlaces=probability ? 2 : 0,
                    Value=initial, TextAlign=HorizontalAlignment.Center };
                edits.Add(delegate {
                    // An untouched display of 33.33% must keep the original one-third probability.
                    decimal value = n.Value;
                    if (value == initial) source[key] = v;
                    else if (probability) source[key] = value / 100;
                    else source[key] = (int)value;
                    return true;
                });
                return n;
            }
            bool complex = v == null || v is IDictionary || v is object[];
            var text = new TextBox { Width = D(105), TextAlign = HorizontalAlignment.Center, MaxLength = 0,
                Text = v is string ? (string)v : Json.Encode(v) };
            if (complex) { text.Width=D(145); text.TextAlign=HorizontalAlignment.Left; }
            string before = text.Text;
            edits.Add(delegate {
                if (before == text.Text) return true;
                try
                {
                    object parsed = v is string ? text.Text : new JavaScriptSerializer().DeserializeObject(text.Text);
                    if (!complex && !(v is string) &&
                        (!(parsed is int || parsed is long || parsed is double || parsed is decimal) ||
                        (IntegerFields.Contains(key) && !(parsed is int)))) throw new FormatException();
                    if (key == "finalFrameHoldSeconds" && (!(Convert.ToDouble(parsed) >= 0) ||
                        !PetConfig.Finite(Convert.ToDouble(parsed)))) throw new FormatException();
                    source[key]=parsed; before=text.Text; feedback.Text=""; return true;
                }
                catch
                {
                    if (key == "finalFrameHoldSeconds" && !text.Enabled) { text.Text = before; return true; }
                    feedback.ForeColor=Color.Maroon; feedback.Text=label+"的格式有误"; text.Focus(); text.SelectAll(); return false;
                }
            });
            return text;
        }

        static readonly HashSet<string> IntegerFields = new HashSet<string>(
            "followGap followResumeMargin followSpringWakePixels followPathHorizontalDistance followPathVerticalOffset landingLiftPixels pixelsPerCycle nearbyRadius avoidRecentCount".Split(' '));

        internal static string Format(object v,int depth)
        {
            var map = v as IDictionary<string,object>;
            var array = v as object[];
            string pad = new string(' ',depth*2);
            if (map != null && map.Count>0)
                return "{\r\n" + String.Join(",\r\n",map.Select(p => pad+"  "+Json.Encode(p.Key)+": "+Format(p.Value,depth+1)))+"\r\n"+pad+"}";
            if (array != null && array.Any(x => x is IDictionary || x is object[]))
                return "[\r\n"+String.Join(",\r\n",array.Select(x => pad+"  "+Format(x,depth+1)))+"\r\n"+pad+"]";
            return Json.Encode(v);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tips.Dispose(); if (portrait != null && portrait.Image != null) portrait.Image.Dispose();
                pageFont.Dispose(); groupFont.Dispose(); strongFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SettingsSwitch : CheckBox
    {
        public SettingsSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
            Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int h=Height-6, w=Width-6;
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            using (var fill = new SolidBrush(Checked ? ForeColor : Color.FromArgb(120,133,125)))
            {
                path.AddArc(3,3,h,h,90,180); path.AddArc(3+w-h,3,h,h,270,180); path.CloseFigure();
                e.Graphics.FillPath(fill,path);
                e.Graphics.FillEllipse(Brushes.White,Checked ? 3+w-h+3 : 6,6,h-6,h-6);
            }
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle);
        }
    }
}
