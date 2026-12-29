using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    // Run the release gallery on FleetCheck's isolated desktop. The gallery can
    // read the pet's actual assets but all favorite and history edits are local.
    internal static void TestGallery(string report)
    {
        Open();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var config = Read<PetConfig>("config");
        var assets = Read<AssetBank>("assets");
        var favorites = new List<string> { "wave", "e4Splat" };
        var recent = new List<string> { "lullaby", "wave", "e4Splat" };
        Func<string, bool> toggle = id => {
            if (favorites.Remove(id)) return false;
            favorites.Add(id);
            return true;
        };
        var type = typeof(PetWindow).Assembly.GetType("RalseiPet.AnimationFinder", true);
        var settings = new object[] { config, "white", favorites, toggle, assets, recent, "伙伴7" };
        string statePath = Path.Combine(root, "data", "state.json");
        string original = File.ReadAllText(statePath);
        Point feet = Feet;
        string action = Read<string>("action");
        double next = Read<IdleScheduler>("scheduler").NextAmbientAt;
        using (var form = (Form)Activator.CreateInstance(type, flags, null, settings, null))
        {
            form.Show();
            Pump(450);
            Func<string,Control> control = name => form.Controls.Find(name, true).Single();
            var query = (TextBox)control("query");
            var list = (ListView)control("results");
            var filter = (ComboBox)control("formFilter");
            var starred = (CheckBox)control("favoritesOnly");
            var audio = (CheckBox)control("soundOnly");
            var history = (CheckBox)control("recentOnly");
            var play = (Button)control("play");
            var favorite = (Button)control("favorite");
            var preview = control("preview");
            Func<string[]> ids = () => list.Items.Cast<ListViewItem>().Select(item => ((PetEvent)item.Tag).action).ToArray();
            Func<string, object> field = name => preview.GetType().GetField(name, flags).GetValue(preview);
            var clock = (Stopwatch)field("clock");
            var timer = (Timer)field("timer");
            Check(ids().Distinct().Count() == 68 && new[] { "wave", "glasses", "ears" }.All(ids().Contains),
                "All five chapters and ordinary gestures share one catalog");
            Check(play.Text.Contains("伙伴7") && form.AcceptButton == play && control("suggest").Visible,
                "The gallery identifies the playback target and keeps Enter and suggestions");
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(Path.ChangeExtension(report, ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            Check(list.Height == list.ClientSize.Height, "All results fit the list horizontally");
            var entries = (System.Collections.IDictionary)type.GetField("entries", flags).GetValue(form);
            int posters = entries.Values.Cast<object>().Count(e => e.GetType().GetField("poster", flags).GetValue(e) != null);
            Check(posters > 0 && posters < entries.Count, "Only visible rows request thumbnails");
            filter.SelectedIndex = 2;
            Check(ids().Length == 11 && ids().All(id => config.MenuAnimationFor(id).form == "black"),
                "Black form filter includes all hat scenes");
            audio.Checked = true;
            Check(ids().Length == 0 && !timer.Enabled && !favorite.Enabled && !play.Enabled,
                "Empty intersections stop preview and disable both commands");
            filter.SelectedIndex = 1;
            Check(ids().Length == 11 && ids().All(id => config.actions[id].Any(c => config.animations[c].sound != null)),
                "Sound filtering checks every stage independently of current volume");
            starred.Checked = true;
            Check(ids().SequenceEqual(new[] { "e4Splat" }) && control("sceneDetails").Text.Contains("有音效"),
                "Favorites, form and sound filters combine");
            favorite.PerformClick();
            Check(ids().Length == 0 && !favorites.Contains("e4Splat"), "Removing a favorite updates filtered results");
            starred.Checked = audio.Checked = false;
            filter.SelectedIndex = 0;
            history.Checked = true;
            Check(ids().SequenceEqual(recent), "Recent manual requests retain their order across both forms");
            history.Checked = false;
            query.Text = "蹭鼻子";
            Check(ids().Length == 2, "Search keeps existing aliases");
            query.Text = "b9";
            Check(ids().Single() == "wave" && clock.IsRunning && timer.Enabled, "Menu codes start only the selected preview");
            var first = field("frame");
            Pump(310);
            Check(field("frame") != first && clock.ElapsedMilliseconds >= 300, "The preview advances through actual frames");
            preview.GetType().GetMethod("OnClick", flags).Invoke(preview, new object[] { EventArgs.Empty });
            Check(clock.ElapsedMilliseconds < 150 && field("frame") == first, "Clicking the preview restarts from the first pose");
            query.Text = "黑羊 摇篮曲";
            var timeline = new ActionPlayback(config, config.actions["lullaby"], new Random(0), 0, actionId: "lullaby");
            Check(ids().Single() == "lullaby" && play.Enabled && control("transition").Text.Contains("恢复白羊") &&
                control("sceneDetails").Text.Contains(timeline.totalSeconds.ToString("0.##") + " 秒") &&
                control("sceneDetails").Text.Contains("无音效"), "Cross-form playback explains the return, duration and silence");
            favorite.PerformClick();
            Check(favorites.Contains("lullaby") && list.Items[0].Text.StartsWith("★"), "A cross-form result can be starred");
            form.Size = form.MinimumSize;
            Pump(300);
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(Path.ChangeExtension(report, "compact.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            Check(preview.Height > 3 * preview.Font.Height && play.Right <= play.Parent.ClientSize.Width &&
                list.Height == list.ClientSize.Height && list.Columns[0].Width <= list.ClientSize.Width,
                "The minimum layout still leaves space for preview and playback");
            query.Text = "B5";
            Pump(250);
            Check(!Read<bool>("playingSound") && Read<string>("action") == action && Profile(pet).form == "white" &&
                Feet == feet && Read<IdleScheduler>("scheduler").NextAmbientAt == next && File.ReadAllText(statePath) == original &&
                recent.SequenceEqual(new[] { "lullaby", "wave", "e4Splat" }),
                "A scene with cues previews silently without changing the desktop, scheduler, history or save");
            play.PerformClick();
            Check((string)type.GetProperty("ActionId", flags).GetValue(form) == ids().Single() && form.DialogResult == DialogResult.OK,
                "Explicit playback returns only the intended action to the pet");
            form.Close();
            Check(!timer.Enabled && !clock.IsRunning, "Closing the gallery stops its private clock");
        }
        pet.Close();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
