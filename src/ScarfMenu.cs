using System;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        ToolStripMenuItem scarfMenu, scarfCancel;
        static readonly int[] ScarfPresets = { 5, 15, 25 };
        static readonly string[] ScarfColorNames = { "晴空蓝", "丁香紫", "草莓红", "杏子橙", "薄荷青" };

        void SetScarfPreference(string mode, string color)
        {
            string oldMode = saved.scarfMode, oldColor = saved.scarfElasticColor;
            if (mode == oldMode && color == oldColor) return;
            saved.scarfMode = mode;
            saved.scarfElasticColor = color;
            try { WriteState(); }
            catch (Exception ex)
            {
                saved.scarfMode = oldMode;
                saved.scarfElasticColor = oldColor;
                MessageBox.Show(this, "无法保存围巾设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ScarfSettingsChanged();
        }

        ToolStripMenuItem BuildScarfMenu()
        {
            scarfMenu = new ToolStripMenuItem("悬挂围巾(&S)") {
                Name = "hangingScarf", ToolTipText = "挂在窗沿后，按住 Shift 向下拉动弹性或柔性围巾。"
            };
            var items = scarfMenu.DropDownItems;
            items.Add(new ToolStripMenuItem("普通围巾(&1)", null, delegate { SetScarfPreference("plain", saved.scarfElasticColor); }) {
                Name = "scarfPlain", ShortcutKeyDisplayString = "固定长度"
            });
            items.Add(new ToolStripMenuItem("弹性围巾(&2)", null, delegate { SetScarfPreference("spring", saved.scarfElasticColor); }) {
                Name = "scarfSpring", ShortcutKeyDisplayString = "Shift 下拉回弹"
            });
            items.Add(new ToolStripMenuItem("柔性围巾(&3)", null, delegate { SetScarfPreference("timer", saved.scarfElasticColor); }) {
                Name = "scarfTimer", ShortcutKeyDisplayString = "Shift 下拉计时"
            });
            var palette = new ToolStripMenuItem("弹性围巾颜色(&C)") { Name = "scarfElasticColor" };
            for (int i = 0; i < PetState.ScarfColors.Length; i++)
            {
                string color = PetState.ScarfColors[i];
                var swatch = new Bitmap(16, 16);
                using (var graphics = Graphics.FromImage(swatch))
                using (var brush = new SolidBrush(ColorTranslator.FromHtml(color)))
                    graphics.FillRectangle(brush, 2, 2, 12, 12);
                var choice = new ToolStripMenuItem(ScarfColorNames[i] + MemberKey(i), swatch,
                    delegate { SetScarfPreference(saved.scarfMode, color); }) { Tag = color };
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
            scarfMenu.DropDownOpening += delegate { UpdateScarfMenu(); };
            UpdateScarfMenu();
            return scarfMenu;
        }

        bool CanStartScarfPreset { get { return saved.scarfMode == "timer" && HangingFromWindow && !windowSuspended; } }

        void UpdateScarfMenu()
        {
            var items = scarfMenu.DropDownItems;
            bool timer = saved.scarfMode == "timer", spring = saved.scarfMode == "spring";
            ((ToolStripMenuItem)items["scarfPlain"]).Checked = !timer && !spring;
            ((ToolStripMenuItem)items["scarfSpring"]).Checked = spring;
            ((ToolStripMenuItem)items["scarfTimer"]).Checked = timer;
            var palette = (ToolStripMenuItem)items["scarfElasticColor"];
            palette.Available = spring;
            foreach (ToolStripMenuItem color in palette.DropDownItems)
                color.Checked = (string)color.Tag == saved.scarfElasticColor;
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
