using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RalseiPet
{
    internal sealed partial class ConfigEditor
    {
        string selectedHoldAction;
        bool addedHoldMap;

        void AddAnimationHoldOverrides(CheckBox master)
        {
            // Match the scene menu's chapter order, including relocated scenes and gestures.
            string[] chapters = { "其他动画", "第一章", "第二章", "第三章", "第四章", "第五章" };
            var scenes = new[] { 1, 2, 3, 4, 5, 0 }.SelectMany(animationCatalog.MenuAnimations).ToList();
            if (scenes.Count == 0) return;

            Panel section = GroupCard("按动画调整末帧");
            var sceneLabel = new Label { Text = "场景动画", ForeColor = Ink, AutoSize = true };
            var modeLabel = new Label { Text = "末帧处理", ForeColor = Ink, AutoSize = true };
            var sceneBox = new ComboBox { Name = "holdAction", AccessibleName = sceneLabel.Text,
                DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 16, TabIndex = 0 };
            var modeBox = new ComboBox { Name = "holdActionMode", AccessibleName = modeLabel.Text,
                DropDownStyle = ComboBoxStyle.DropDownList, TabIndex = 1 };
            section.Controls.AddRange(new Control[] { sceneLabel, sceneBox, modeLabel, modeBox });

            foreach (PetEvent scene in scenes)
            {
                string form = scene.form == "white" ? "白羊" : "黑羊";
                string text = scene.label + "  ·  " + chapters[PetConfig.MenuChapterFor(scene)] + " / " + form;
                sceneBox.Items.Add(text);
                sceneBox.DropDownWidth = Math.Max(sceneBox.DropDownWidth,
                    TextRenderer.MeasureText(text, Font).Width + SystemInformation.VerticalScrollBarWidth + D(10));
            }
            modeBox.Items.AddRange(new object[] { "停顿", "不停顿" });
            bool loading = false;
            sceneBox.SelectedIndexChanged += delegate {
                if (sceneBox.SelectedIndex < 0) return;
                selectedHoldAction = scenes[sceneBox.SelectedIndex].action;
                loading = true;
                object value;
                bool savedHold;
                var overrides = Map("actionFinalFrameHolds");
                bool hold = overrides != null && overrides.TryGetValue(selectedHoldAction, out value) &&
                    Boolean.TryParse(Convert.ToString(value), out savedHold)
                    ? savedHold : animationCatalog.DefaultFinalFrameHold(selectedHoldAction);
                modeBox.SelectedIndex = hold ? 0 : 1;
                tips.SetToolTip(sceneBox, sceneBox.Text);
                loading = false;
            };
            modeBox.SelectedIndexChanged += delegate {
                if (loading || modeBox.SelectedIndex < 0) return;
                bool hold = modeBox.SelectedIndex == 0;
                var overrides = Map("actionFinalFrameHolds");
                if (hold == animationCatalog.DefaultFinalFrameHold(selectedHoldAction))
                {
                    if (overrides == null) return;
                    overrides.Remove(selectedHoldAction);
                    if (addedHoldMap && overrides.Count == 0) data.Remove("actionFinalFrameHolds");
                }
                else
                {
                    if (overrides == null)
                    {
                        overrides = new Dictionary<string,object>();
                        data["actionFinalFrameHolds"] = overrides;
                        addedHoldMap = true;
                    }
                    overrides[selectedHoldAction] = hold;
                }
            };
            sceneBox.SelectedIndex = Math.Max(0, scenes.FindIndex(s => s.action == selectedHoldAction));

            section.Enabled = master.Checked;
            master.CheckedChanged += delegate { section.Enabled = master.Checked; };

            measureRows.Add(delegate {
                int pad = D(16), width = section.Width - 2 * pad, modeWidth = D(105);
                bool stack = width < D(205) + pad + modeWidth;
                sceneLabel.Location = new Point(pad, D(12));
                sceneBox.SetBounds(pad, sceneLabel.Bottom + D(5), stack ? width : width - modeWidth - pad, sceneBox.Height);
                modeLabel.Location = stack ? new Point(pad, sceneBox.Bottom + D(12))
                    : new Point(sceneBox.Right + pad, sceneLabel.Top);
                modeBox.SetBounds(modeLabel.Left, modeLabel.Bottom + D(5), stack ? width : modeWidth, modeBox.Height);
                section.Height = modeBox.Bottom + D(14);
            });
        }
    }
}
