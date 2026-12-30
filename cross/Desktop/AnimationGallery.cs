using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using SkiaSharp;

namespace RalseiPet;

internal sealed class AnimationGallery : Window
{
    internal sealed record Entry(PetEvent Scene, string Title, string Search, bool Sound, ActionPlayback Timeline)
    {
        internal string Details => $"{(Scene.form == "white" ? "白羊" : "黑羊")}  ·  {Timeline.totalSeconds:0.#} 秒  ·  {(Sound ? "有音效" : "无音效")}";
    }

    static string Alias(string id) => id switch
    {
        "e4Nuzzle" => "蹭蹭 蹭鼻子", "e5NuzzleIt" => "蹭蹭 蹭鼻子 玩偶 Kris Susie",
        "e4Splat" => "摔倒 趴下", "e4Noogie" or "ears" => "摸头 摸摸头",
        "wave" => "打招呼 挥手", "lullaby" or "e3Vocal" => "唱歌", "e4WaterfallTea" => "喝茶",
        "e5TowelLook" => "洗澡 温泉", "e4SusieHugPush" => "拥抱 Susie", "e5NoseBoop" => "点鼻子",
        "dailyWhiteGiggle" => "捂嘴偷笑", _ => ""
    };

    internal static IEnumerable<Entry> Catalog(PetConfig config)
    {
        foreach (int chapter in PetConfig.MenuGroups)
        {
            int index = 0;
            foreach (var scene in config.MenuAnimations(chapter))
            {
                var clips = config.actions[scene.action];
                string code = PetConfig.MenuGroupKeys[chapter] +
                    (index < PetConfig.MenuItemKeys.Length ? PetConfig.MenuItemKeys[index].ToString() : "");
                ++index;
                string title = $"{code}  ·  {scene.label}";
                string search = $"{title} {PetConfig.MenuGroupNames[chapter]} 第{chapter}章 {scene.action} {Alias(scene.action)} " +
                    (scene.form == "white" ? "白羊 white" : "黑羊 black");
                yield return new Entry(scene, title, search, clips.Any(k => !string.IsNullOrEmpty(config.animations[k].sound)),
                    new ActionPlayback(config, clips, new Random(23), 0, actionId: scene.action));
            }
        }
    }

    readonly PetConfig config;
    readonly SpriteBank sprites;
    readonly PetState state;
    readonly Func<double> now;
    readonly List<string> history;
    readonly Entry[] all;
    readonly Action<string> request, toggle;
    readonly Dictionary<string, SpriteFrame> posters = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(1000d / 30) };
    readonly Stopwatch clock = new();
    readonly TextBox query = new() { Name = "query", Watermark = "搜索动作、章节或快捷键，如 蹭鼻子、BD" };
    readonly ComboBox forms = new() { Name = "formFilter", ItemsSource = new[] { "全部形态", "白羊", "黑羊" }, SelectedIndex = 0 };
    readonly CheckBox stars = new() { Content = "仅收藏", Name = "favoritesOnly" };
    readonly CheckBox sound = new() { Content = "有音效", Name = "soundOnly" };
    readonly CheckBox recent = new() { Content = "最近播放", Name = "recentOnly" };
    readonly ListBox results = new() { Name = "results", Background = Brushes.White };
    readonly Button play = new() { Name = "playAnimation", Content = "点播", Background = Brush.Parse("#23604A"), Foreground = Brushes.White };
    readonly Button favorite = new() { Name = "toggleFavorite" };
    readonly Image preview = new() { Name = "preview", Stretch = Stretch.Uniform };
    readonly TextBlock caption = Text("", 18, true), details = Text("", 13), count = Text("", 12);
    Entry selected;
    SpriteFrame displayed, previewBuffer, posterBuffer;
    int displayedId, posterPaint;
    string posterChoice;

    static TextBlock Text(string value, int size, bool bold = false) => new()
    {
        Text = value, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = Brush.Parse(bold ? "#193E32" : "#52695E"), TextWrapping = TextWrapping.Wrap
    };

    internal AnimationGallery(PetConfig config, SpriteBank sprites, PetState state, List<string> history,
        Action<string> request, Action<string> toggle, Func<double> now)
    {
        this.config = config;
        this.sprites = sprites;
        this.state = state;
        this.now = now;
        this.history = history;
        this.request = request;
        this.toggle = toggle;
        all = Catalog(config).ToArray();
        Title = "Ralsei · 动画图鉴";
        RequestedThemeVariant = ThemeVariant.Light;
        Width = 865; Height = 610; MinWidth = 708; MinHeight = 465;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush.Parse("#F6F8F6");
        RenderOptions.SetBitmapInterpolationMode(preview, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        var filters = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 16,
            Children = { forms, stars, sound, recent }
        };
        Grid.SetRow(filters, 1);
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 10 };
        left.Children.Add(query);
        left.Children.Add(filters);
        Grid.SetRow(results, 2);
        left.Children.Add(results);
        Grid.SetRow(count, 3);
        left.Children.Add(count);
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto"), RowSpacing = 12 };
        Grid.SetColumn(right, 1);
        right.Children.Add(caption);
        Grid.SetRow(details, 1);
        right.Children.Add(details);
        var stage = new Border
        {
            Background = Brush.Parse("#253E36"), CornerRadius = new CornerRadius(9),
            Padding = new Thickness(14), Child = preview
        };
        Grid.SetRow(stage, 2);
        right.Children.Add(stage);
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 10, Children = { favorite, play }
        };
        Grid.SetRow(actions, 3);
        right.Children.Add(actions);
        var suggest = new Button { Content = "去 GitHub 提议新动画…", HorizontalAlignment = HorizontalAlignment.Center };
        suggest.Click += (_, _) =>
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("https://github.com/Ralkrusie/MyRalseiDesktopPet/issues/new") { UseShellExecute = true });
            }
            catch (Exception error) { count.Text = "无法打开浏览器。" + error.Message; }
        };
        Grid.SetRow(suggest, 4);
        right.Children.Add(suggest);
        Content = new Grid { ColumnDefinitions = new ColumnDefinitions("1.3*,*"), ColumnSpacing = 20,
            Margin = new Thickness(20), Children = { left, right } };
        query.TextChanged += (_, _) => Filter();
        forms.SelectionChanged += (_, _) => Filter();
        foreach (var box in new[] { stars, sound, recent }) box.IsCheckedChanged += (_, _) => Filter();
        results.SelectionChanged += (_, _) => Select((results.SelectedItem as ListBoxItem)?.Tag as Entry);
        favorite.Click += (_, _) => Star(selected);
        play.Click += (_, _) => Play();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Enter && e.Source is not Button) Play();
            else if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control) Star(selected);
            else return;
            e.Handled = true;
        };
        timer.Tick += (_, _) => Animate();
        Activated += (_, _) => Filter();
        Opened += (_, _) => { Filter(); query.Focus(); timer.Start(); };
        Closed += (_, _) =>
        {
            timer.Stop();
            ShowFrame(null);
            previewBuffer?.Dispose();
            posterBuffer?.Dispose();
            ClearPosters();
        };
    }

    void Play()
    {
        if (selected == null) return;
        request(selected.Scene.action);
        Close();
    }

    void Star(Entry entry)
    {
        if (entry == null) return;
        toggle(entry.Scene.action);
        Filter();
    }

    void ClearPosters()
    {
        results.ItemsSource = null;
        foreach (var poster in posters.Values) poster.Dispose();
        posters.Clear();
    }

    void Filter()
    {
        if (!IsVisible) return;
        var old = selected;
        // Take one color snapshot for all thumbnails. Rebuild only when a user
        // changes the choice while the modeless gallery is open.
        if (posterChoice != state.scarfColor)
        {
            ClearPosters();
            posterChoice = state.scarfColor;
            posterPaint = RainbowScarf.Paint(state, now());
        }
        var words = (query.Text ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        var matches = all.Where(e =>
            (forms.SelectedIndex <= 0 || (forms.SelectedIndex == 1) == (e.Scene.form == "white")) &&
            (stars.IsChecked != true || state.favoriteAnimations.Contains(e.Scene.action)) &&
            (sound.IsChecked != true || e.Sound) &&
            words.All(word => e.Search.Contains(word, StringComparison.OrdinalIgnoreCase)));
        if (recent.IsChecked == true) matches = matches.Where(e => history.Contains(e.Scene.action)).OrderBy(e => history.IndexOf(e.Scene.action));
        var rows = matches.Select(Row).ToArray();
        results.ItemsSource = rows;
        results.SelectedItem = rows.FirstOrDefault(r => ReferenceEquals(r.Tag, old)) ?? rows.FirstOrDefault();
        if (results.SelectedItem != null) results.ScrollIntoView(results.SelectedItem);
        else Select(null);
        count.Text = rows.Length == 0 ? "没有匹配的动作，试试换个关键词或关闭筛选。" :
            $"{rows.Length} 个动作  ·  双击点播，右键收藏，预览静音";
    }

    ListBoxItem Row(Entry entry)
    {
        string id = entry.Scene.action;
        if (!posters.TryGetValue(id, out var poster))
        {
            var source = Frame(entry, entry.Timeline.totalSeconds * .35, posterPaint, ref posterBuffer);
            var bounds = source.Ink;
            int w = Math.Max(1, bounds.Width), h = Math.Max(1, bounds.Height);
            var pixels = new SKColor[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = source.At(bounds.X + i % w, bounds.Y + i / w);
            poster = posters[id] = new SpriteFrame(w, h, pixels);
        }
        var thumb = new Image { Source = poster.Bitmap, Width = 48, Height = 48, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapInterpolationMode(thumb, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
        var label = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children =
            { Text((state.favoriteAnimations.Contains(id) ? "★  " : "") + entry.Title, 14, true), Text(entry.Details, 12) } };
        Grid.SetColumn(label, 1);
        var row = new ListBoxItem { Tag = entry, Content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 14, Children = { thumb, label } } };
        row.DoubleTapped += (_, e) => { e.Handled = true; results.SelectedItem = row; Play(); };
        row.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(row).Properties.IsRightButtonPressed) { e.Handled = true; Star(entry); }
        };
        return row;
    }

    void Select(Entry entry)
    {
        selected = entry;
        play.IsEnabled = favorite.IsEnabled = entry != null;
        favorite.Content = entry != null && state.favoriteAnimations.Contains(entry.Scene.action) ? "★ 取消收藏" : "☆ 收藏";
        caption.Text = entry?.Scene.label ?? "动画图鉴";
        details.Text = entry?.Details ?? "选择一个动作即可静音预览。";
        clock.Restart();
        ShowFrame(entry == null ? null : Frame(entry, 0, RainbowScarf.Paint(state, now()), ref previewBuffer));
    }

    SpriteFrame Frame(Entry entry, double seconds, int paint, ref SpriteFrame buffer)
    {
        var sample = entry.Timeline.Sample(seconds);
        if (sample.complete) sample = entry.Timeline.Sample(0);
        var clip = config.animations[sample.clip];
        var pose = new Pose(sample.clip, clip.ImageIndex(sample.sequenceIndex),
            entry.Timeline.SceneMix(config, sample, seconds), entry.Scene.action, sample.stage);
        return sprites.ForPet(pose, entry.Scene.form, false, paint, ref buffer);
    }

    void Animate()
    {
        if (WindowState == WindowState.Minimized) return;
        if (posterChoice != state.scarfColor) Filter();
        if (selected == null) return;
        ShowFrame(Frame(selected, clock.Elapsed.TotalSeconds % selected.Timeline.totalSeconds,
            RainbowScarf.Paint(state, now()), ref previewBuffer));
    }

    void ShowFrame(SpriteFrame next)
    {
        int id = next?.Id ?? 0;
        if (displayedId == id) return;
        displayedId = id;
        // Animated colors can update a WriteableBitmap in place.
        if (displayed == next) { preview.InvalidateVisual(); return; }
        if (displayed != null) displayed.Viewers--;
        if (next != null) next.Viewers++;
        displayed = next;
        preview.Source = next?.Bitmap;
    }
}
