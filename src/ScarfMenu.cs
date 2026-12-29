using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        ToolStripMenuItem scarfMenu, scarfCancel;
        static readonly int[] ScarfPresets = { 5, 15, 25 };

        void SetScarfPreference(string mode, string color)
        {
            string oldMode = saved.scarfMode, oldColor = saved.scarfColor;
            if (mode == oldMode && color == oldColor) return;
            saved.scarfMode = mode;
            saved.scarfColor = color;
            try { WriteState(); }
            catch (Exception ex)
            {
                saved.scarfMode = oldMode;
                saved.scarfColor = oldColor;
                MessageBox.Show(this, "无法保存围巾设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (mode != oldMode) ScarfSettingsChanged();
            else if (HangingFromWindow) PresentHangingPet(true);
        }

        ToolStripMenuItem BuildScarfMenu()
        {
            scarfMenu = new ToolStripMenuItem("围巾设置(&W)") {
                Name = "hangingScarf", ToolTipText = "挂在窗沿后，用右键或 Shift + 左键下拉围巾。计时中上推可减时，右键横拖可摘下。"
            };
            var items = scarfMenu.DropDownItems;
            var snap = new ToolStripMenuItem("吸附应用窗口(&W)", null, delegate { ToggleWindowOption(pin: false); }) {
                Name = "windowSnap", ToolTipText = "左键拖到窗沿，看到半透明围巾结后松手即可挂上。挂好后可沿窗沿左右拖动。右键拖动或按住 Shift 松开左键可跳过吸附。"
            };
            var pin = new ToolStripMenuItem("悬挂时置顶窗口(&T)", null, delegate { ToggleWindowOption(pin: true); }) {
                Name = "windowPin", ToolTipText = "挂上窗沿时将窗口置顶，成功时桌宠亮起一圈浅绿边。最后一只开启此项的桌宠离开后恢复原状。"
            };
            items.Add(snap);
            items.Add(pin);
            items.Add(new ToolStripSeparator());
            items.Add(new ToolStripMenuItem("普通围巾(&1)", null, delegate { SetScarfPreference("plain", saved.scarfColor); }) {
                Name = "scarfPlain", ShortcutKeyDisplayString = "固定长度"
            });
            items.Add(new ToolStripMenuItem("弹性围巾(&2)", null, delegate { SetScarfPreference("spring", saved.scarfColor); }) {
                Name = "scarfSpring", ShortcutKeyDisplayString = "右键下拉回弹"
            });
            items.Add(new ToolStripMenuItem("柔性围巾(&3)", null, delegate { SetScarfPreference("timer", saved.scarfColor); }) {
                Name = "scarfTimer", ShortcutKeyDisplayString = "右键下拉计时"
            });
            var palette = new ToolStripMenuItem("围巾颜色(&C)") {
                Name = "scarfColor", ToolTipText = "只改变这只桌宠的围巾。固定色和炫彩也会覆盖计时配色，场景动画保留原色。"
            };
            const string colorKeys = "D12345678LRO";
            for (int i = 0; i < PetState.ScarfColors.Length; i++)
            {
                string color = PetState.ScarfColors[i];
                var swatch = new Bitmap(16, 16);
                int solid = color[0] == '#' ? Convert.ToInt32(color.Substring(1), 16) : OriginalPink;
                for (int x = 0; x < 12; x++)
                for (int y = 0; y < 12; y++)
                {
                    int rgb = color == PetState.LengthGradient ? ScarfMotion.ScarfGradient(x / 11.0) :
                        color == PetState.RainbowColor ? RainbowScarf.Color(x) :
                        color == PetState.OmegaColor ? RainbowScarf.Pigment(RainbowScarf.Omega, 2 * x, y) : solid;
                    swatch.SetPixel(2 + x, 2 + y, Color.FromArgb(unchecked((int)0xff000000) | rgb));
                }
                string name = PetState.ScarfColorNames[i] + "(&" + colorKeys[i] + ")";
                var choice = new ToolStripMenuItem(name, swatch,
                    delegate { SetScarfPreference(saved.scarfMode, color); }) { Tag = color };
                switch (color)
                {
                    case PetState.AutoColor: choice.ToolTipText = "日常保持原色，弹性围巾用蓝色，柔性计时按全局设置渐变。"; break;
                    case PetState.LengthGradient: choice.ToolTipText = "弹性围巾按拉伸长度渐变，其他模式沿用默认配色。"; break;
                    case PetState.RainbowColor: choice.ToolTipText = "整条围巾一起变色，每 12 秒循环一次。"; break;
                    case PetState.OmegaColor: choice.ToolTipText = "斜向色带沿围巾流动，亮光反向掠过。悬挂时同一种颜色最多出现两段。"; break;
                }
                choice.Disposed += delegate { swatch.Dispose(); };
                palette.DropDownItems.Add(choice);
            }
            items.Add(palette);
            items.Add(new ToolStripSeparator { Name = "scarfTimerDivider" });
            foreach (int preset in ScarfPresets)
            {
                int minutes = preset;
                items.Add(new ToolStripMenuItem("计时 " + minutes + " 分钟", null, delegate {
                    if (CanStartScarfPreset) StartScarfTimer(minutes * 60);
                }) { Name = "scarfMinutes" + minutes, ToolTipText = "挂在窗沿上时可直接开始计时，替换当前倒计时。" });
            }
            scarfCancel = new ToolStripMenuItem("取消倒计时(&X)", null, delegate { CancelScarfTimer(); }) { Name = "cancelScarfTimer" };
            items.Add(scarfCancel);
            items.Add(new ToolStripSeparator());
            items.Add(new ToolStripMenuItem("全局围巾设置(&G)…", null, delegate { EditConfigPage("围巾设置"); }) {
                Name = "globalScarfSettings", ToolTipText = "调整所有伙伴的每格时长、柔性围巾变色依据和新伙伴的默认悬挂设置。"
            });
            scarfMenu.DropDownOpening += delegate { UpdateScarfMenu(); };
            UpdateScarfMenu();
            return scarfMenu;
        }

        bool CanStartScarfPreset { get { return saved.scarfMode == "timer" && HangingFromWindow && !windowSuspended; } }

        void UpdateScarfMenu()
        {
            var items = scarfMenu.DropDownItems;
            var snap = (ToolStripMenuItem)items["windowSnap"];
            var pin = (ToolStripMenuItem)items["windowPin"];
            snap.Checked = saved.windowSnapEnabled;
            snap.Enabled = pin.Enabled = !config.desktopOnly;
            snap.ShortcutKeyDisplayString = config.desktopOnly ? "仅在桌面显示" :
                windowSuspended ? "等待窗口显示" : StandingOnWindow ? "站在窗沿" : HangingFromWindow ? "悬挂中" :
                !saved.windowSnapEnabled ? "" : FollowingMouse ? "请先停止跟随" : "拖到窗口上沿";
            pin.Checked = saved.windowPinEnabled;
            pin.ShortcutKeyDisplayString = config.desktopOnly ? "仅在桌面显示" :
                !saved.windowPinEnabled ? "" : !saved.windowSnapEnabled ? "需开启吸附" :
                !HangingFromWindow ? "" : ScarfOutlined ? "已置顶" : "未能置顶";

            bool timer = saved.scarfMode == "timer", spring = saved.scarfMode == "spring";
            ((ToolStripMenuItem)items["scarfPlain"]).Checked = !timer && !spring;
            ((ToolStripMenuItem)items["scarfSpring"]).Checked = spring;
            ((ToolStripMenuItem)items["scarfTimer"]).Checked = timer;
            var palette = (ToolStripMenuItem)items["scarfColor"];
            palette.ShortcutKeyDisplayString = PetState.ScarfColorNames[Array.IndexOf(PetState.ScarfColors, saved.scarfColor)];
            foreach (ToolStripMenuItem color in palette.DropDownItems)
                color.Checked = (string)color.Tag == saved.scarfColor;
            foreach (int minutes in ScarfPresets)
            {
                var item = (ToolStripMenuItem)items["scarfMinutes" + minutes];
                item.Available = timer;
                item.Enabled = CanStartScarfPreset;
                item.ShortcutKeyDisplayString = item.Enabled ? "" : "请先悬挂";
            }
            UpdateScarfStatus();
        }

        void UpdateScarfStatus()
        {
            bool active = ScarfTimerRunning || ScarfTimerFinished;
            string status = active ? ScarfTimerStatus : "";
            scarfMenu.ShortcutKeyDisplayString = active ? status : saved.scarfMode == "timer" ? "柔性" : saved.scarfMode == "spring" ? "弹性" : "普通";
            scarfCancel.Text = ScarfTimerFinished ? "清除到点提醒(&X)" : "取消倒计时(&X)";
            scarfCancel.ShortcutKeyDisplayString = status;
            scarfCancel.Available = active;
            scarfMenu.DropDownItems["scarfTimerDivider"].Available = active || saved.scarfMode == "timer";
        }

        void RefreshScarfMenu()
        {
            if (scarfMenu != null && scarfMenu.Visible) UpdateScarfStatus();
            if (trayMenu != null && trayMenu.Visible && trayTimers.Available && trayTimers.DropDown.Visible)
                foreach (ToolStripMenuItem row in trayTimers.DropDownItems) RefreshTrayTimer(row);
        }
    }
}
