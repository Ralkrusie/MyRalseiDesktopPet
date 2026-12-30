using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace RalseiPet
{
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
        static readonly Color Pine = Color.FromArgb(34, 70, 56);
        static readonly Color Accent = Color.FromArgb(38, 90, 73);
        static readonly Color Ink = Color.FromArgb(35, 53, 44);
        static readonly Color Muted = Color.FromArgb(84, 104, 94);
        static readonly Color Paper = Color.FromArgb(246, 248, 245);

        readonly TextBox query = new TextBox { Name = "query", AccessibleName = "查找动画", Anchor = AnchorStyles.Left | AnchorStyles.Right };
        readonly ComboBox formFilter = new ComboBox { Name = "formFilter", AccessibleName = "形态", DropDownStyle = ComboBoxStyle.DropDownList };
        readonly CheckBox favoritesOnly = FilterBox("favoritesOnly", "仅收藏");
        readonly CheckBox soundOnly = FilterBox("soundOnly", "有音效");
        readonly CheckBox recentOnly = FilterBox("recentOnly", "最近播放");
        readonly GalleryList results = new GalleryList();
        readonly GalleryPreview preview;
        readonly int posterPaint;
        readonly Label hint = new Label { Name = "hint", ForeColor = Muted, AutoSize = true, Anchor = AnchorStyles.Left };
        readonly Label title = InfoLabel("sceneName", Ink);
        readonly Label details = InfoLabel("sceneDetails", Accent);
        readonly Label transition = InfoLabel("transition", Muted);
        readonly Button favorite = new Button { Name = "favorite" };
        readonly Button play = new Button { Name = "play" };
        readonly List<ListViewItem> catalog = new List<ListViewItem>();
        readonly Dictionary<string, GalleryAnimation> entries = new Dictionary<string, GalleryAnimation>();
        readonly string form;
        readonly List<string> favorites;
        readonly IList<string> recent;
        readonly Font bold, heading;
        readonly ImageList rowHeight = new ImageList();
        readonly float dpi;
        bool filtering;
        internal string ActionId { get; private set; }

        internal AnimationFinder(PetConfig config, string form, List<string> favorites, Func<string, bool> toggleFavorite,
            AssetBank assets, IList<string> recent, string companionName, Func<int> scarfPaint)
        {
            // Thumbnails share a snapshot. Only the live preview needs a clock.
            posterPaint = scarfPaint();
            preview = new GalleryPreview(scarfPaint);
            this.form = form;
            this.favorites = favorites;
            this.recent = recent;
            Text = "动画图鉴 · " + companionName + " · " + FormLabel(form);
            Icon = Icon.ExtractAssociatedIcon(typeof(PetWindow).Assembly.Location);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            using (var graphics = CreateGraphics()) dpi = graphics.DpiX / 96f;
            Font = new Font("Microsoft YaHei UI", 9f);
            bold = new Font(Font, FontStyle.Bold);
            heading = new Font(Font.FontFamily, 14f, FontStyle.Bold);
            ForeColor = Ink;
            BackColor = Paper;
            Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(work.Width, D(650)), Math.Min(work.Height, D(455)));
            Size = new Size(Math.Min(work.Width, D(864)), Math.Min(work.Height, D(600)));
            BuildLayout(companionName);
            foreach (int group in PetConfig.MenuGroups)
            {
                int index = 0;
                foreach (PetEvent scene in config.MenuAnimations(group))
                {
                    string code = group > 0 && index < PetConfig.MenuItemKeys.Length ?
                        "  " + PetConfig.MenuGroupKeys[group] + PetConfig.MenuItemKeys[index] : "";
                    entries.Add(scene.action, new GalleryAnimation(config, assets, scene));
                    catalog.Add(new ListViewItem(new[] { Title(scene), FormLabel(scene.form),
                        PetConfig.MenuGroupNames[group] + code }) { Tag = scene });
                    index++;
                }
            }
            catalog = catalog.OrderBy(row => ((PetEvent)row.Tag).form != form).ToList();
            query.TextChanged += delegate { Filter(); };
            formFilter.SelectedIndexChanged += delegate { Filter(); };
            foreach (CheckBox option in new[] { favoritesOnly, soundOnly, recentOnly })
                option.CheckedChanged += delegate { Filter(); };
            query.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Down && results.Items.Count > 0) { results.Focus(); e.SuppressKeyPress = true; }
            };
            results.SelectedIndexChanged += delegate { if (!filtering) UpdateSelection(); };
            results.ItemActivate += delegate { play.PerformClick(); };
            results.MouseClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button != MouseButtons.Right) return;
                var row = results.GetItemAt(e.X, e.Y);
                if (row == null) return;
                row.Selected = true;
                favorite.PerformClick();
            };
            favorite.Click += delegate {
                if (results.SelectedItems.Count == 0) return;
                var row = results.SelectedItems[0];
                var scene = (PetEvent)row.Tag;
                toggleFavorite(scene.action);
                row.Text = Title(scene);
                if (favoritesOnly.Checked) Filter(row.Index);
                else { results.Invalidate(row.Bounds); UpdateSelection(); }
            };
            play.Click += delegate {
                if (results.SelectedItems.Count == 0) return;
                ActionId = ((PetEvent)results.SelectedItems[0].Tag).action;
                DialogResult = DialogResult.OK;
            };
            Shown += delegate { Filter(); query.Focus(); };
            FormClosed += delegate { preview.SelectAnimation(null); };
        }

        int D(int logical) { return (int)Math.Round(logical * dpi); }
        static string FormLabel(string value) { return value == "white" ? "白羊" : "黑羊"; }
        string Title(PetEvent scene) { return (favorites.Contains(scene.action) ? "★ " : "") + scene.label; }

        static CheckBox FilterBox(string name, string text)
        {
            return new CheckBox { Name = name, Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
        }
        static Label InfoLabel(string name, Color color)
        {
            return new Label { Name = name, Dock = DockStyle.Fill, AutoEllipsis = true,
                ForeColor = color, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
        }
        void StyleButton(Button button, string caption, int width, bool primary)
        {
            button.Size = new Size(D(width), D(34));
            button.FlatStyle = FlatStyle.Flat;
            button.Text = caption;
            button.BackColor = primary ? Accent : Color.White;
            button.ForeColor = primary ? Color.White : Accent;
            button.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(192, 212, 201);
        }

        void BuildLayout(string companionName)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5,
                Padding = new Padding(D(18), D(12), D(18), D(12)) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 32, 38, 0, 32, 42 })
                layout.RowStyles.Add(new RowStyle(height == 0 ? SizeType.Percent : SizeType.Absolute, height == 0 ? 100 : D(height)));
            var search = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 3, RowCount = 1 };
            search.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            search.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            search.Controls.Add(new Label { Text = "搜索", Font = bold, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            search.Controls.Add(query, 1, 0);
            search.Controls.Add(new Label { Text = "名称、别名、章节或编号", AutoSize = true, ForeColor = Muted, Anchor = AnchorStyles.Left }, 2, 0);
            layout.Controls.Add(search, 0, 0);
            var filters = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 5, RowCount = 1 };
            formFilter.Items.AddRange(new string[] { "全部形态", "白羊", "黑羊" });
            formFilter.SelectedIndex = 0;
            formFilter.Width = D(110);
            formFilter.Anchor = AnchorStyles.Left;
            foreach (Control filter in new Control[] { formFilter, favoritesOnly, soundOnly, recentOnly })
            {
                filter.Margin = new Padding(D(3), 0, D(16), D(6));
                filters.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                filters.Controls.Add(filter);
            }
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.Controls.Add(new Label { Text = companionName + "  ·  " + FormLabel(form), ForeColor = Pine,
                Anchor = AnchorStyles.Right, AutoSize = true, Font = bold }, 4, 0);
            layout.Controls.Add(filters, 0, 1);

            var panes = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1 };
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            rowHeight.ImageSize = new Size(1, Math.Min(256, D(56)));
            results.SmallImageList = rowHeight;
            results.Columns.Add("动画");
            results.SizeChanged += delegate { FitRows(); };
            results.DrawSubItem += DrawResult;
            results.Margin = new Padding(D(3), 0, D(6), 0);
            panes.Controls.Add(results, 0, 0);
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, ColumnCount = 1, RowCount = 4,
                Margin = new Padding(D(6), 0, D(3), 0), Padding = new Padding(D(14)) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 0, 40, 26, 46 })
                right.RowStyles.Add(new RowStyle(height == 0 ? SizeType.Percent : SizeType.Absolute, height == 0 ? 100 : D(height)));
            title.Font = heading;
            preview.Dock = DockStyle.Fill;
            preview.Margin = Padding.Empty;
            right.Controls.Add(preview, 0, 0);
            right.Controls.Add(title, 0, 1);
            right.Controls.Add(details, 0, 2);
            right.Controls.Add(transition, 0, 3);
            panes.Controls.Add(right, 1, 0);
            layout.Controls.Add(panes, 0, 2);
            layout.Controls.Add(hint, 0, 3);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 4, RowCount = 1 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 1; i < 4; i++) footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var suggest = new LinkLabel { Name = "suggest", Text = "去 GitHub 提议新动画…", AutoSize = true,
                LinkColor = Accent, Anchor = AnchorStyles.Left };
            suggest.LinkClicked += delegate { SuggestAnimation(); };
            var cancel = new Button { Text = "关闭", DialogResult = DialogResult.Cancel };
            StyleButton(favorite, "收藏", 90, false);
            StyleButton(play, "让" + companionName + "播放", 143, true);
            StyleButton(cancel, "关闭", 72, false);
            footer.Controls.Add(suggest, 0, 0);
            footer.Controls.Add(favorite, 1, 0);
            footer.Controls.Add(play, 2, 0);
            footer.Controls.Add(cancel, 3, 0);
            layout.Controls.Add(footer, 0, 4);
            Controls.Add(layout);
            AcceptButton = play;
            CancelButton = cancel;
        }

        bool fitting;
        void FitRows()
        {
            if (fitting || !results.IsHandleCreated) return;
            fitting = true;
            try
            {
                // The native list keeps a stale horizontal range when filtering
                // adds/removes the vertical bar. Fit its single column explicitly.
                int available = results.Width - 2;
                if (results.Items.Count * (rowHeight.ImageSize.Height + 1) > results.Height)
                    available -= SystemInformation.VerticalScrollBarWidth;
                results.Columns[0].Width = Math.Max(1, available);
                if (results.ClientSize.Height < results.Height) ShowScrollBar(results.Handle, 0, false);
            }
            finally { fitting = false; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowScrollBar(IntPtr handle, int bar, bool visible);

        // Draw the item's three fields as two lines so long labels do not crowd
        // out the shortcut. A single native column avoids horizontal scrolling.
        void DrawResult(object sender, DrawListViewSubItemEventArgs e)
        {
            if (e.ColumnIndex != 0) return;
            Rectangle r = e.Bounds;
            PetEvent scene = (PetEvent)e.Item.Tag;
            using (var brush = new SolidBrush(e.Item.Selected ? Color.FromArgb(212, 233, 219) : Color.White))
                e.Graphics.FillRectangle(brush, r);
            if (e.Item.Selected)
                using (var brush = new SolidBrush(Accent)) e.Graphics.FillRectangle(brush, r.Left, r.Top, D(3), r.Height);
            entries[scene.action].DrawPoster(e.Graphics, new Rectangle(r.Left + D(8), r.Top + D(6), D(64), r.Height - D(12)), posterPaint);
            int left = r.Left + D(80), star = favorites.Contains(scene.action) ? D(32) : 0;
            int width = Math.Max(1, r.Right - left - star - D(6));
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            var text = new Rectangle(left, r.Top + D(5), width, (r.Height - D(10)) / 2);
            TextRenderer.DrawText(e.Graphics, scene.label, bold, text, Ink, flags);
            text.Y += text.Height;
            TextRenderer.DrawText(e.Graphics, e.Item.SubItems[1].Text + "  ·  " + e.Item.SubItems[2].Text, Font, text, Muted, flags);
            if (star > 0)
                TextRenderer.DrawText(e.Graphics, "★", bold, new Rectangle(r.Right - star, r.Top, star, r.Height), Color.FromArgb(151, 100, 15), flags);
        }

        void Filter(int index = 0)
        {
            string[] words = query.Text.Replace("苏西", "Susie").Replace("克里斯", "Kris").Replace("抱抱", "拥抱")
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            filtering = true;
            results.BeginUpdate();
            results.Items.Clear();
            IEnumerable<ListViewItem> rows = catalog;
            if (recentOnly.Checked) rows = rows.OrderBy(row => recent.IndexOf(((PetEvent)row.Tag).action));
            foreach (var row in rows)
            {
                var scene = (PetEvent)row.Tag;
                if (formFilter.SelectedIndex == 1 && scene.form != "white" || formFilter.SelectedIndex == 2 && scene.form != "black" ||
                    favoritesOnly.Checked && !favorites.Contains(scene.action) ||
                    soundOnly.Checked && !entries[scene.action].HasSound || recentOnly.Checked && !recent.Contains(scene.action)) continue;
                string extra;
                aliases.TryGetValue(scene.action, out extra);
                string text = scene.label + " " + row.SubItems[1].Text + " " + row.SubItems[2].Text + " " + extra;
                if (words.All(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)) results.Items.Add(row);
            }
            results.EndUpdate();
            FitRows();
            if (results.Items.Count > 0)
            {
                var first = results.Items[Math.Min(index, results.Items.Count - 1)];
                first.Focused = first.Selected = true;
                first.EnsureVisible();
            }
            filtering = false;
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
            var row = results.SelectedItems.Count == 0 ? null : results.SelectedItems[0];
            var scene = row == null ? null : (PetEvent)row.Tag;
            var animation = scene == null ? null : entries[scene.action];
            play.Enabled = favorite.Enabled = scene != null;
            favorite.Text = scene != null && favorites.Contains(scene.action) ? "取消收藏" : "收藏";
            hint.Text = results.Items.Count == 0 ? "没有匹配的动画，请调整关键词或筛选条件。" :
                results.Items.Count + " 项匹配　双击或按 Enter 点播，右键或 Ctrl+D 收藏。";
            title.Text = scene == null ? "未选中动画" : scene.label;
            details.Text = scene == null ? "" : FormLabel(scene.form) + "  ·  " + row.SubItems[2].Text + "  ·  " +
                animation.Timeline.totalSeconds.ToString("0.##") + " 秒  ·  " + (animation.HasSound ? "有音效" : "无音效");
            transition.Text = scene == null ? "" : scene.form == form ? "当前形态可直接播放。" :
                "临时切换为" + FormLabel(scene.form) + "，播完恢复" + FormLabel(form) + "。换帽时间另计。";
            preview.SelectAnimation(animation);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { rowHeight.Dispose(); bold.Dispose(); heading.Dispose(); }
        }

        sealed class GalleryList : ListView
        {
            internal GalleryList()
            {
                Name = "results";
                AccessibleName = "匹配的动画";
                View = View.Details;
                Dock = DockStyle.Fill;
                FullRowSelect = true;
                MultiSelect = false;
                HideSelection = false;
                HeaderStyle = ColumnHeaderStyle.None;
                OwnerDraw = true;
                DoubleBuffered = true;
                BorderStyle = BorderStyle.None;
            }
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
