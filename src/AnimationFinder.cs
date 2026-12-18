using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        void FindAnimation()
        {
            menu.Close();
            using (var finder = new AnimationFinder(config, saved.form, SharedFavorites, ToggleSharedFavorite))
            {
                finder.Text = "查找动画 · " + (config.multiplayerEnabled ? CompanionName + " · " : "") + FormName(this);
                if (finder.ShowDialog(this) != DialogResult.OK || closing) return;
                EndFollow(true);
                PlayAction(finder.ActionId);
            }
        }
    }

    internal sealed class AnimationFinder : Form
    {
        // Search familiar descriptions as well as the exact labels and menu codes.
        static readonly Dictionary<string, string> aliases = new Dictionary<string, string> {
            { "e4Nuzzle", "蹭蹭 蹭鼻子" }, { "e5NuzzleIt", "蹭蹭 蹭鼻子 玩偶 Kris Susie" },
            { "e4Splat", "摔倒 趴下" }, { "e4Noogie", "摸头 摸摸头" }, { "ears", "摸头 摸摸头" },
            { "wave", "打招呼 挥手" }, { "lullaby", "唱歌" }, { "e3Vocal", "唱歌" },
            { "e4WaterfallTea", "喝茶" }, { "e5TowelLook", "洗澡 温泉" },
            { "e4SusieHugPush", "拥抱 Susie" }, { "e5NoseBoop", "点鼻子" },
            { "dailyWhiteGiggle", "捂嘴偷笑" }
        };
        readonly TextBox query = new TextBox { Name = "query", AccessibleName = "查找动画", Dock = DockStyle.Top };
        readonly ListView results = new ListView {
            Name = "results", AccessibleName = "匹配的动画", View = View.Details, Dock = DockStyle.Fill,
            FullRowSelect = true, MultiSelect = false, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable
        };
        readonly Label hint = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        readonly Button favorite = new Button { Name = "favorite", AutoSize = true };
        readonly Button play = new Button { Name = "play", Text = "播放", AutoSize = true };
        readonly string form;
        readonly List<string> favorites;
        readonly List<ListViewItem> catalog = new List<ListViewItem>();
        internal string ActionId { get; private set; }

        internal AnimationFinder(PetConfig config, string form, List<string> favorites, Func<string, bool> toggleFavorite)
        {
            this.form = form;
            this.favorites = favorites;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 10);
            int unit = Font.Height;
            MinimumSize = new Size(26 * unit, 17 * unit);
            ClientSize = new Size(30 * unit, 23 * unit);
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(unit / 2), ColumnCount = 4, RowCount = 5 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 1; i < 4; i++) panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < 5; i++) panel.RowStyles.Add(new RowStyle(i == 2 ? SizeType.Percent : SizeType.AutoSize, 100));
            var label = new Label { Text = "输入动作、形态或章节，例如「捂嘴笑」「黑羊 摇篮曲」「B9」", AutoSize = true };
            var suggest = new LinkLabel { Name = "suggest", Text = "去 GitHub 提议新动画…", AutoSize = true, Anchor = AnchorStyles.Left };
            var cancel = new Button { Text = "关闭", DialogResult = DialogResult.Cancel, AutoSize = true };
            panel.Controls.Add(label, 0, 0);
            panel.Controls.Add(query, 0, 1);
            panel.Controls.Add(results, 0, 2);
            panel.Controls.Add(hint, 0, 3);
            foreach (var control in new Control[] { label, query, results, hint }) panel.SetColumnSpan(control, 4);
            panel.Controls.Add(suggest, 0, 4);
            panel.Controls.Add(favorite, 1, 4);
            panel.Controls.Add(play, 2, 4);
            panel.Controls.Add(cancel, 3, 4);
            Controls.Add(panel);
            AcceptButton = play;
            CancelButton = cancel;
            results.Columns.Add("动画");
            results.Columns.Add("形态", 4 * unit);
            results.Columns.Add("菜单位置", 9 * unit);
            results.Resize += delegate { results.Columns[0].Width = Math.Max(6 * unit,
                results.ClientSize.Width - 13 * unit - SystemInformation.VerticalScrollBarWidth); };
            foreach (int group in PetConfig.MenuGroups)
            {
                int index = 0;
                foreach (var scene in config.MenuAnimations(group))
                {
                    string code = group > 0 && index < PetConfig.MenuItemKeys.Length ?
                        "  " + PetConfig.MenuGroupKeys[group] + PetConfig.MenuItemKeys[index] : "";
                    var row = new ListViewItem(new[] { Title(scene), scene.form == "white" ? "白羊" : "黑羊",
                        PetConfig.MenuGroupNames[group] + code }) { Tag = scene };
                    if (scene.form != form) row.ForeColor = SystemColors.GrayText;
                    catalog.Add(row);
                    index++;
                }
            }
            catalog = catalog.OrderBy(row => ((PetEvent)row.Tag).form != form).ToList();
            query.TextChanged += delegate { Filter(); };
            query.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Down && results.Items.Count > 0) { results.Focus(); e.SuppressKeyPress = true; }
            };
            results.SelectedIndexChanged += delegate { UpdateSelection(); };
            results.ItemActivate += delegate { play.PerformClick(); };
            results.MouseClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Right && results.GetItemAt(e.X, e.Y) != null) favorite.PerformClick();
            };
            favorite.Click += delegate {
                var row = results.SelectedItems[0];
                var scene = (PetEvent)row.Tag;
                toggleFavorite(scene.action);
                row.Text = Title(scene);
                UpdateSelection();
            };
            play.Click += delegate {
                ActionId = ((PetEvent)results.SelectedItems[0].Tag).action;
                DialogResult = DialogResult.OK;
            };
            suggest.LinkClicked += delegate { SuggestAnimation(); };
            Shown += delegate { Filter(); query.Focus(); };
        }

        string Title(PetEvent scene) { return (favorites.Contains(scene.action) ? "★ " : "") + scene.label; }

        void Filter()
        {
            string[] words = query.Text.Replace("苏西", "Susie").Replace("克里斯", "Kris").Replace("抱抱", "拥抱")
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            results.BeginUpdate();
            results.Items.Clear();
            foreach (var row in catalog)
            {
                var scene = (PetEvent)row.Tag;
                string extra;
                aliases.TryGetValue(scene.action, out extra);
                string text = scene.label + " " + row.SubItems[1].Text + " " + row.SubItems[2].Text + " " + extra;
                if (words.All(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) results.Items.Add(row);
            }
            results.EndUpdate();
            if (results.Items.Count > 0)
            {
                var first = results.Items[0];
                first.Focused = first.Selected = true;
                first.EnsureVisible();
            }
            UpdateSelection();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != (Keys.Control | Keys.D)) return base.ProcessCmdKey(ref msg, keyData);
            favorite.PerformClick();
            return true;
        }

        void UpdateSelection()
        {
            var scene = results.SelectedItems.Count == 0 ? null : (PetEvent)results.SelectedItems[0].Tag;
            play.Enabled = scene != null && scene.form == form;
            favorite.Enabled = scene != null;
            favorite.Text = scene != null && favorites.Contains(scene.action) ? "取消收藏" : "收藏";
            hint.Text = results.Items.Count == 0 ? "没找到匹配的动画。试试更短的关键词，或提议新动画。" :
                scene != null && !play.Enabled ? "双击桌宠切换形态后可播放，现在也可以收藏。" :
                results.Items.Count + " 项匹配　双击播放，右键收藏或取消收藏。";
        }

        void SuggestAnimation()
        {
            // Only open a blank suggestion draft. Never include the search or any profile data.
            const string url = "https://github.com/Ralkrusie/MyRalseiDesktopPet/issues/new";
            const string body = "想看的动作或表情\n\n适合白羊、黑羊，还是两种形态？\n\n希望什么时候出现？\n\n如果记得原作场景，请写下章节、地点或同伴。";
            try { Process.Start(url + "?title=" + Uri.EscapeDataString("动画建议 · ") + "&body=" + Uri.EscapeDataString(body)); }
            catch (System.ComponentModel.Win32Exception) { MessageBox.Show(this, "无法打开浏览器。请到项目的 Issues 页面提议动画。\n" + url, Text); }
        }
    }
}
