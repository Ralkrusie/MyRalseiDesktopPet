using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    [DllImport("user32.dll")] static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);

    static void ClickAnimation(ToolStripMenuItem item, MouseButtons button)
    {
        var list = (ToolStripDropDown)item.Owner;
        var area = item.Bounds;
        var point = new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        var coords = (IntPtr)((point.Y << 16) | (point.X & 65535));
        Check(item.Visible && list.GetItemAt(point) == item, "Visible animation row for " + item.Tag);
        bool right = button == MouseButtons.Right;
        PostMessage(list.Handle, right ? 0x204 : 0x201, (IntPtr)(right ? 2 : 1), coords);
        PostMessage(list.Handle, right ? 0x205 : 0x202, IntPtr.Zero, coords);
        Pump(50);
    }

    static ToolStripMenuItem OpenAnimationGroup(string name)
    {
        if (!menu.Visible) { Mouse(0x204, 2, 18, 28); Mouse(0x205, 0, 18, 28); }
        var group = (ToolStripMenuItem)menu.Items[name];
        group.ShowDropDown();
        return group;
    }

    static ToolStripMenuItem AnimationRow(ToolStripMenuItem group, string id)
    {
        return group.DropDownItems.OfType<ToolStripMenuItem>().Single(item => (string)item.Tag == id);
    }

    internal static void TestFavorites(string report)
    {
        var profile = Path.Combine(root, "data", "state.json");
        Json.WriteAtomic(profile, new { form = "white", scale = 1, automaticIdle = false, windEnabled = false });
        Open(); scale = State.scale;
        var favorites = OpenAnimationGroup("favorites");
        Check(favorites.Text == "收藏动画(&F)" && favorites.DropDownItems.Count == 1 && !favorites.DropDownItems[0].Enabled,
            "A legacy profile opens a separate empty favorites list with directions");
        menu.Close();
        var scenes = OpenAnimationGroup("events");
        Check(scenes.Text == "场景动画(&I)" && menu.Items[1].Text == "什么也不做" && menu.Items[0].Text.StartsWith("伙伴0") && !menu.Items.Cast<ToolStripItem>()
            .Any(x => x.Text.StartsWith("日常动作") || x.Text.StartsWith("小事件")), "One scene catalog replaces both old menus");
        var known = PetConfig.Load(root);
        string[] chapterNames = { "第一章", "第二章", "第三章", "第四章", "第五章" };
        var collected = new System.Collections.Generic.List<string>();
        string[][] requested = { new[] { "lullaby", "e1LiftRest" }, new[] { "soloPose", "e2BattleIntro", "wave" },
            new[] { "e3Curtsy", "glasses" }, new[] { "e5WhitePirouette", "ears" }, new[] { "e5CafeApplause" } };
        for (int chapter = 1; chapter <= 5; chapter++)
        {
            var group = Find(scenes.DropDownItems, chapterNames[chapter-1]);
            var ids = group.DropDownItems.OfType<ToolStripMenuItem>().Select(row => (string)row.Tag).ToArray();
            Check(requested[chapter-1].All(ids.Contains), "Requested animations in chapter " + chapter);
            collected.AddRange(ids);
        }
        Check(collected.Distinct().Count() == collected.Count && collected.Count == known.events.Length + 3 &&
            !scenes.DropDownItems.Cast<ToolStripItem>().Any(i => i.Tag is string), "Each animation occurs in exactly one chapter");
        var second = Find(scenes.DropDownItems, "第二章");
        second.ShowDropDown();
        var pose = AnimationRow(second, "soloPose");
        ClickAnimation(pose, MouseButtons.Right);
        Check(menu.Visible && State.favoriteAnimations.SequenceEqual(new[] { "soloPose" }) &&
            pose.ShortcutKeyDisplayString == "★" && Read<string>("action") == "whiteIdle",
            "The reassigned pose can be starred from chapter two");
        var first = Find(scenes.DropDownItems, "第一章");
        first.ShowDropDown();
        var black = AnimationRow(first, "lullaby");
        Check(!black.Enabled, "Wrong-form playback is disabled");
        ClickAnimation(black, MouseButtons.Right);
        Check(State.favoriteAnimations.Contains("lullaby"), "Wrong-form animation can still be favorited");
        var third = Find(scenes.DropDownItems, "第三章");
        third.ShowDropDown();
        var glasses = AnimationRow(third, "glasses");
        ClickAnimation(glasses, MouseButtons.Right);
        Check(State.favoriteAnimations.SequenceEqual(new[] { "soloPose", "lullaby", "glasses" }),
            "Chapter gestures join the favorites list in insertion order");
        menu.Close(); pet.Close(); pet.Dispose();

        var state = PetState.Load(profile, 1);
        state.favoriteAnimations.AddRange(new[] { "soloPose", null, "missing-animation" });
        Json.WriteAtomic(profile, state);
        Open();
        favorites = OpenAnimationGroup("favorites");
        Check(favorites.DropDownItems.Cast<ToolStripItem>().Select(i => (string)i.Tag)
            .SequenceEqual(new[] { "soloPose", "lullaby", "glasses" }) &&
            !AnimationRow(favorites, "lullaby").Enabled, "Reopening restores ordered unique favorites and skips missing actions");
        ClickAnimation(AnimationRow(favorites, "glasses"), MouseButtons.Left);
        Check(!menu.Visible && Read<string>("action") == "glasses", "Left click plays the original gesture from favorites");
        favorites = OpenAnimationGroup("favorites");
        var selected = AnimationRow(favorites, "soloPose");
        selected.Select();
        var originalKeys = new byte[256];
        if (!GetKeyboardState(originalKeys)) throw new Exception("Cannot read the test thread's keyboard state");
        try
        {
            var control = (byte[])originalKeys.Clone();
            control[(int)Keys.ControlKey] = 0x80;
            if (!SetKeyboardState(control)) throw new Exception("Cannot set the test thread's Ctrl modifier");
            PostMessage(pet.Handle, 0x100, (IntPtr)Keys.D, IntPtr.Zero);
            Pump(50);
        }
        finally { SetKeyboardState(originalKeys); }
        Check(!State.favoriteAnimations.Contains("soloPose"), "Ctrl+D removes a selected favorite through the menu message loop");
        menu.Close();
        Command("切换形态", "黑羊");
        Until(() => Read<string>("action") == "blackIdle", "Black form finishes its transition");
        favorites = OpenAnimationGroup("favorites");
        Check(!AnimationRow(favorites, "glasses").Enabled && AnimationRow(favorites, "lullaby").Enabled,
            "Favorites update playback availability after a form change");
        ClickAnimation(AnimationRow(favorites, "lullaby"), MouseButtons.Left);
        Check(Read<string>("action") == "lullaby", "A favorited chapter scene plays in its matching form");
        favorites = OpenAnimationGroup("favorites");
        ClickAnimation(AnimationRow(favorites, "glasses"), MouseButtons.Right);
        ClickAnimation(AnimationRow(favorites, "lullaby"), MouseButtons.Right);
        Check(menu.Visible && favorites.DropDownItems.Count == 1 && !favorites.DropDownItems[0].Enabled,
            "Removing the last available favorite restores the empty list");
        menu.Close();
        scenes = OpenAnimationGroup("events");
        Check(AnimationRow(Find(scenes.DropDownItems, "第二章"), "soloPose").ShortcutKeyDisplayString != "★" && State.favoriteAnimations.Contains("missing-animation"),
            "Removing from favorites clears the catalog star and preserves temporarily missing IDs");
        menu.Close(); pet.Close(); pet.Dispose();
        CheckFavoritePlayback(profile);
        CheckDesktopFavorites(profile);
        Json.WriteAtomic(report, new { passed = true, checks });
    }

    static void EditRoleOptions()
    {
        Exception failure = null;
        using (var timer = new Timer { Interval = 50 })
        {
            timer.Tick += delegate {
                var editor = Application.OpenForms.Cast<Form>().FirstOrDefault(window => window.GetType().Name == "ConfigEditor");
                if (editor == null) return;
                timer.Stop();
                const BindingFlags methods = BindingFlags.NonPublic | BindingFlags.Instance;
                try
                {
                    editor.GetType().GetMethod("OpenPage", methods).Invoke(editor, new object[] { "收藏播放" });
                    foreach (string key in new[] { "playForFleetHead", "playForFleetMembers", "playForDispersedFleet", "playOutsideFleet" })
                    {
                        var box = (CheckBox)editor.Controls.Find(key, true).Single();
                        Check(box.Checked, "The default playback preference initializes " + key);
                        box.Checked = key == "playForFleetMembers" || key == "playForDispersedFleet";
                    }
                    editor.GetType().GetMethod("SaveDraft", methods).Invoke(editor, null);
                }
                catch (Exception ex) { failure = ex; }
                finally { editor.Close(); }
            };
            timer.Start();
            NamedCommand("settings");
        }
        if (failure != null) throw failure;
    }

    static void CheckDesktopFavorites(string profile)
    {
        var config = PetConfig.Load(root);
        config.windCalmProbability = 0; config.windIntervalSeconds = .2;
        config.interaction.followFinishIdleAnimation = true;
        config.ambient.playForFleetHead = false;
        config.ambient.playForFleetMembers = true;
        config.ambient.playForDispersedFleet = true;
        config.ambient.playOutsideFleet = false;
        config.ambient.intervalSecondsMin = 1; config.ambient.intervalSecondsMax = 1.6;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
        var workArea = Screen.PrimaryScreen.WorkingArea;
        pointer = new Point(workArea.Left + workArea.Width / 2, workArea.Top + workArea.Height / 2);
        var main = new PetState { form = "white", scale = 1, windEnabled = true, fleetFollowStyle = FollowStyle.Path,
            fleetSlots = new System.Collections.Generic.List<int> { 0, 1 }, favoriteAnimations = new System.Collections.Generic.List<string> { "glasses", "wave" } };
        var guest = new PetState { form = "white", scale = 1, windEnabled = false };
        var free = new PetState { form = "white", scale = 1 };
        Json.WriteAtomic(profile, main);
        Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), new[] { guest, free });
        OpenTestCompanions();
        Check(State.favoriteAnimations.SequenceEqual(new[] { "glasses", "wave" }), "The shared favorites keep their saved order");
        var group = Pets();
        SelectPet(Member(1));
        var favorites = OpenAnimationGroup("favorites");
        ClickAnimation(AnimationRow(favorites, "wave"), MouseButtons.Right);
        menu.Close();
        SelectPet(Member(0));
        favorites = OpenAnimationGroup("favorites");
        Check(favorites.DropDownItems.Count == 1 && AnimationRow(favorites,"glasses").Enabled,
            "Removing a shared favorite from a companion updates the host menu");
        menu.Close();
        var weather = group.Select(p => Field<IdleScheduler>(p, "scheduler")).ToArray();
        bool seenWind = false, sameWeather = true;
        Pump(1400, delegate {
            sameWeather &= weather.All(s => s.WindDirection == weather[0].WindDirection && s.StrongWind == weather[0].StrongWind &&
                s.NextWindAt == weather[0].NextWindAt);
            seenWind |= weather[0].WindDirection != 0;
        });
        Check(sameWeather && seenWind, "Host and both companions share wind timing, direction and strength");
        var windSwitch = typeof(PetWindow).GetMethod("SetWindEnabled", BindingFlags.Instance | BindingFlags.NonPublic);
        windSwitch.Invoke(Member(1), new object[] { false });
        Pump(400);
        Check(!State.windEnabled && weather.All(s => s.WindDirection == 0 && !s.StrongWind),
            "Changing weather from a companion keeps the entire desktop calm and saves the host preference");
        windSwitch.Invoke(Member(2), new object[] { true });
        Check(State.windEnabled && weather.All(s => s.WindDirection == weather[0].WindDirection && s.WindDirection != 0),
            "Enabling weather on another companion starts a single shared gust");
        Until(() => Field<string>(Member(1),"action") == "glasses", "A settled path member plays a shared favorite independently", 6000);
        Check(Field<string>(Member(0),"action") != "glasses" && Field<string>(Member(2),"action") != "glasses",
            "The fleet head with playback disabled and free pet stay idle while the other follower plays");
        pointer = new Point(pointer.X + 190, pointer.Y + 15);
        Until(() => Field<string>(Member(1),"action") != "glasses", "A following member gives movement priority over automatic playback");
        var action = typeof(PetWindow).GetMethod("DisperseFleet", BindingFlags.Instance | BindingFlags.NonPublic);
        action.Invoke(Member(0), null);
        bool first = false, second = false, outsideQuiet = true;
        Pump(4800, delegate {
            first |= Field<string>(Member(0),"action") == "glasses";
            second |= Field<string>(Member(1),"action") == "glasses";
            outsideQuiet &= Field<string>(Member(2),"action") != "glasses";
        });
        Check(first && second && outsideQuiet && weather[0].NextAmbientAt != weather[1].NextAmbientAt,
            "Dispersed members use separate playback timers while the free pet keeps its own role");
        CloseTestCompanions();
        OpenTestCompanions();
        Check(State.favoriteAnimations.SequenceEqual(new[] { "glasses" }), "Restart preserves shared favorite removals");
        CloseTestCompanions();
    }

    static void CheckFavoritePlayback(string profile)
    {
        // Menu input is posted only to the test desktop. Reset its thread's button state
        // so an unrelated press on the interactive desktop cannot hold its idle scheduler.
        var input = new byte[256];
        if (!GetKeyboardState(input)) throw new Exception("Cannot read test input state");
        foreach (Keys button in new[] { Keys.LButton, Keys.RButton, Keys.MButton, Keys.XButton1, Keys.XButton2 })
            input[(int)button] = 0;
        if (!SetKeyboardState(input)) throw new Exception("Cannot reset test button state");
        var config = PetConfig.Load(root);
        config.ambient.intervalSecondsMin = config.ambient.intervalSecondsMax = 1;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
        var workArea = Screen.PrimaryScreen.WorkingArea;
        var initial = new PetState { form = "white", positioned = true, scale = 1, x = workArea.Left + 120,
            y = workArea.Top + 120, windEnabled = false, automaticIdle = true };
        Json.WriteAtomic(profile, initial);
        pointer = workArea.Location; Open(() => pointer);
        Pump(1300);
        Check(Read<string>("action") == "whiteIdle", "Empty favorites leave the automatic player idle");
        var scenes = OpenAnimationGroup("events");
        var first = Find(scenes.DropDownItems, "第一章"); first.ShowDropDown();
        ClickAnimation(AnimationRow(first, "lullaby"), MouseButtons.Right); menu.Close(); Pump(1300);
        Check(Read<string>("action") == "whiteIdle", "Wrong-form favorites do not trigger a fallback");
        scenes = OpenAnimationGroup("events");
        var fifth = Find(scenes.DropDownItems, "第五章"); fifth.ShowDropDown();
        ClickAnimation(AnimationRow(fifth, "e5CourtLawyer"), MouseButtons.Right); menu.Close();
        Until(() => Read<string>("action") == "e5CourtLawyer", "A newly starred, formerly manual-only scene plays automatically");
        var favorites = OpenAnimationGroup("favorites");
        ClickAnimation(AnimationRow(favorites, "e5CourtLawyer"), MouseButtons.Right); menu.Close();
        Until(() => Read<string>("action") == "whiteIdle", "The current animation can finish after it is unstarred");
        Pump(1300); Check(Read<string>("action") == "whiteIdle", "An unstarred scene is excluded from future draws");
        scenes = OpenAnimationGroup("events");
        var third = Find(scenes.DropDownItems, "第三章"); third.ShowDropDown();
        ClickAnimation(AnimationRow(third, "glasses"), MouseButtons.Right); menu.Close();
        pointer = new Point(Feet.X, Feet.Y - 20 * scale);
        NamedCommand("joinFleet");
        Until(() => Read<string>("action") == "glasses", "A parked follower automatically plays a favorited gesture");
        Until(() => Pose == "glasses:1", "The gesture advances through its actual frames while parked");
        EditRoleOptions();
        Pump(2200);
        var ambient = PetConfig.Load(root).ambient;
        Check(ambient.playForFleetHead == false && ambient.playForFleetMembers == true && ambient.playForDispersedFleet == true &&
            ambient.playOutsideFleet == false && Read<string>("action") != "glasses", "Four independent playback switches save and take effect");
        pet.Close(); pet.Dispose();

        initial.fleetSlots = new System.Collections.Generic.List<int> { 0 };
        initial.favoriteAnimations.Add("glasses");
        initial.x = workArea.Left + workArea.Width / 2 - AssetBank.Center;
        foreach (bool wait in new[] { true, false })
        {
            config.interaction.followFinishIdleAnimation = wait;
            Json.WriteAtomic(Path.Combine(root, "pet.config.json"), config);
            foreach (FollowStyle style in new[] { FollowStyle.Direct, FollowStyle.Spring })
            {
                initial.fleetFollowStyle = style;
                Json.WriteAtomic(profile, initial);
                Point origin = new Point(initial.x + AssetBank.Center, initial.y + AssetBank.Ground - 20);
                pointer = origin;
                Open(() => pointer);
                Until(() => Read<string>("action") == "glasses", style + " starts its parked favorite");
                var playback = Read<ActionPlayback>("animation");
                var clock = Read<System.Diagnostics.Stopwatch>("clock");
                double end = playback.startedAt + playback.totalSeconds;
                Point parked = Feet;
                pointer = new Point(origin.X + 200, origin.Y);
                if (wait)
                {
                    Until(() => Pose == "glasses:1" && Feet == parked, style + " advances the gesture in place");
                    pointer = new Point(origin.X - 200, origin.Y);
                    Until(() => Pose == "glasses:0" && Feet == parked, style + " reaches the final frame in place");
                    Until(() => Read<string>("action") != "glasses", style + " finishes the gesture");
                    Check(clock.Elapsed.TotalSeconds >= end, style + " honors the final-frame hold");
                    Until(() => Feet.X < parked.X, style + " resumes toward the latest pointer position");
                }
                else
                {
                    Until(() => Feet.X > parked.X && Read<string>("action") != "glasses",
                        style + " interrupts the gesture when the pointer leaves");
                    Check(clock.Elapsed.TotalSeconds < end, style + " can move before the gesture finishes");
                }
                pet.Close(); pet.Dispose();
            }
        }
    }
}
