using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

// Real menu commands and animation timers, with the isolated desktop and
// disposable profile supplied by verify_movement.ps1 -Suite performance.
internal static partial class MovementCheck
{
    static void RequestScene(string id, bool favorite = false)
    {
        var group = MenuRow(favorite ? "favorites" : "events");
        group.ShowDropDown();
        if (!favorite)
        {
            group = group.DropDownItems.OfType<ToolStripMenuItem>().Single(chapter =>
                chapter.DropDownItems.OfType<ToolStripMenuItem>().Any(item => (string)item.Tag == id));
            group.ShowDropDown();
        }
        var row = group.DropDownItems.OfType<ToolStripMenuItem>().Single(item => (string)item.Tag == id);
        if (!row.Enabled) throw new Exception("Manual animation is disabled: " + id);
        if (Read<PetConfig>("config").MenuAnimationFor(id).form != Profile(pet).form)
            Check(row.ToolTipText.Contains("临时") && row.ToolTipText.Contains("恢复"),
                (favorite ? "Favorite " : "Chapter entry ") + id + " explains the temporary switch");
        row.PerformClick();
        menu.Close();
    }

    static void CheckRecent(string reason, params string[] expected)
    {
        // Read the raw JSON too. Loading through PetState.Normalize would mask
        // duplicates or extra rows saved by the runtime.
        var stored = Json.Read<PetState>(Path.Combine(root, "data", "state.json"));
        var live = Preference<List<string>>(pet, "SharedRecent");
        Check(live.SequenceEqual(expected) && (stored.recentAnimations ?? new List<string>()).SequenceEqual(expected),
            reason + " (expected " + String.Join(", ", expected) + ", found " + String.Join(", ", live) + ")");
    }

    static void CheckRestored(string form, string reason)
    {
        Until(() => Read<string>("action") == form + "Idle", reason + " finishes in " + form + " idle", 6000);
        Check(Read<string>("temporaryForm") == null && Read<string>("pendingScene") == null &&
            Read<object>("flyingHat") == null && Profile(pet).form == form && State.form == form,
            reason + " clears the temporary state and preserves the saved form");
    }

    static void CheckRoundTrip(string scene, string original, bool fromFavorites, params string[] history)
    {
        string temporary = original == "white" ? "black" : "white";
        string start = original == "white" ? "put-on-hat" : "remove-hat";
        string end = original == "white" ? "remove-hat" : "put-on-hat";
        Point feet = Feet;
        RequestScene(scene, fromFavorites);
        Check(Read<string>("action") == start && Read<string>("pendingScene") == scene && State.form == original,
            scene + " begins with " + start + " without changing the save");
        CheckRecent("The opening hat change does not count as playback", history);
        Until(() => Read<string>("action") == scene, scene + " starts after the hat change", 6000);
        Check(Preference<string>(pet, "DisplayForm") == temporary && Profile(pet).form == original &&
            State.form == original && !Read<bool>("playingAutomatic"), scene + " uses the other form only on screen");
        string[] updated = new[] { scene }.Concat(history).ToArray();
        CheckRecent("Only the requested scene is recorded", updated);
        Until(() => Read<string>("action") == end, scene + " ends with " + end, 8000);
        CheckRestored(original, "Natural completion of " + scene);
        Check(Feet == feet, "The temporary scene returns to the same feet position");
        CheckRecent("The closing hat change leaves history untouched", updated);
    }

    [DllImport("user32.dll")] static extern bool GetKeyboardState([Out] byte[] state);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);

    static void CheckAutomaticScene(string[] history)
    {
        // Like the favorites suite, clear inherited buttons on this isolated
        // test thread so the timer observes an idle mouse after synthetic menus.
        byte[] keys = new byte[256];
        if (!GetKeyboardState(keys)) throw new Exception("Cannot read test input state");
        foreach (Keys button in new[] { Keys.LButton, Keys.RButton, Keys.MButton, Keys.XButton1, Keys.XButton2 })
            keys[(int)button] = 0;
        if (!SetKeyboardState(keys)) throw new Exception("Cannot reset test button state");
        var config = Read<PetConfig>("config");
        var scheduler = Read<IdleScheduler>("scheduler");
        config.ambient.playSolo = true;
        scheduler.SetFavorites(new[] { "lullaby" });
        scheduler.DeferAmbient(-100);
        Pump(250);
        Check(Read<string>("action") == "whiteIdle" && Read<string>("pendingScene") == null &&
            scheduler.Next(1000, "white") == null && scheduler.Next(1000, "black") == "lullaby",
            "A black-only automatic pool cannot trigger a temporary hat change on white");
        scheduler.SetFavorites(new[] { "wave", "lullaby" });
        Check(scheduler.Next(1000, "white") == "wave", "The saved form selects the only white action");
        Until(() => Read<string>("action") == "wave" && Read<bool>("playingAutomatic"),
            "Mixed automatic favorites select only the saved form");
        config.ambient.playSolo = false;
        CheckRecent("Automatic playback is excluded from manual history", history);
        Command("场景动画", "停止本次动画");
        CheckRestored("white", "Stopping an automatic favorite");
    }

    internal static void TestPerformance(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        string profile = Path.Combine(root, "pet.config.json");
        string saved = Path.Combine(root, "data", "state.json");
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = false;
        config.sceneSoundsEnabled = false;
        config.sceneVolumePercent = 0;
        config.gameFramesPerSecond = 60;
        config.finalFrameHoldEnabled = false;
        config.ambient.playSolo = config.ambient.playOutsideFleet = false;
        config.ambient.intervalSecondsMin = config.ambient.intervalSecondsMax = 1;
        Json.WriteAtomic(profile, config);
        int x = work.Left + work.Width / 2, y = work.Top + work.Height / 2;
        Json.WriteAtomic(saved, new PetState { form = "white", scale = 1, positioned = true, x = x, y = y,
            windEnabled = false, automaticIdle = false, autoGreetEnabled = false, windowSnapEnabled = false,
            favoriteAnimations = new List<string> { "wave", "lullaby", "pirouette" } });

        OpenTestCompanions();
        CheckRecent("A legacy profile has no recent actions");
        RequestScene("lullaby");
        Check(Read<string>("action") == "put-on-hat" && Read<object>("flyingHat") != null,
            "An opposite-form request starts the visible flying hat");
        DragBy(40, 7);
        CheckRestored("white", "Drag during the opening transition");
        CheckRecent("Dragging before playback cancels the request without recording it");
        RequestScene("lullaby");
        Mouse(0x201, 1, 18, 28);
        Mouse(0x202, 0, 38, 28);
        CheckRestored("white", "The release crosses the drag threshold without a mouse-move event");
        CheckRecent("A quick drag on release also cancels the pending scene");

        CheckRoundTrip("e1LiftRest", "white", false);
        Command("切换形态", "黑羊");
        CheckRestored("black", "Explicit form change");
        CheckRoundTrip("wave", "black", true, "e1LiftRest");
        RequestScene("dailyWhiteGiggle");
        Until(() => Read<string>("action") == "dailyWhiteGiggle", "Temporary white scene starts");
        Command("切换形态", "白羊");
        CheckRestored("white", "Explicitly choosing the temporary form");

        RequestScene("pirouette", true);
        Until(() => Read<string>("action") == "pirouette", "Temporary black favorite starts");
        RequestScene("lullaby");
        Check(Read<string>("action") == "lullaby" && Read<string>("pendingScene") == null &&
            Read<string>("temporaryForm") == "black", "A second black scene starts directly without an extra hat change");
        Command("场景动画", "停止本次动画");
        Check(Read<string>("action") == "remove-hat", "Stopping a temporary performance plays the return transition");
        CheckRestored("white", "Manual stop");
        CheckRecent("Chained actions are recorded separately", "lullaby", "pirouette", "dailyWhiteGiggle", "wave", "e1LiftRest");

        RequestScene("e1LiftRest");
        Until(() => Read<string>("action") == "e1LiftRest", "Scene begins before the drag");
        DragBy(-40, 10);
        CheckRestored("white", "Dragging an active scene");
        CheckRecent("An interrupted scene that started moves to the front once",
            "e1LiftRest", "lullaby", "pirouette", "dailyWhiteGiggle", "wave");
        string[] ids = Enumerable.Range(1, 5).SelectMany(config.MenuAnimations)
            .Where(e => e.form == "white" && e.action != "wave").Take(13).Select(e => e.action).ToArray();
        Check(ids.Length == 13, "There are enough distinct white scenes to overflow the history");
        foreach (string id in ids)
        {
            RequestScene(id);
            Check(Read<string>("action") == id && Read<string>("temporaryForm") == null, id + " starts directly in the saved form");
        }
        CheckRecent("Only the newest twelve entries survive", ids.Reverse().Take(12).ToArray());
        RequestScene(ids[4]);
        RequestScene(ids[4]);
        string[] recent = new[] { ids[4] }.Concat(ids.Reverse().Where(id => id != ids[4])).Take(12).ToArray();
        CheckRecent("Consecutive repeats and older duplicates keep just one record", recent);
        Command("场景动画", "停止本次动画");
        CheckAutomaticScene(recent);

        RequestScene("lullaby", true);
        Until(() => Read<string>("action") == "lullaby", "Exit happens during a temporary black action");
        recent = new[] { "lullaby" }.Concat(recent).Take(12).ToArray();
        pet.Close();
        pet.Dispose();
        Check(State.form == "white", "Closing during a black performance persists white");
        config.multiplayerEnabled = true;
        Json.WriteAtomic(profile, config);
        var guest = new PetState { form = "black", scale = 1, positioned = true, x = x + 120, y = y,
            windEnabled = false, automaticIdle = false, autoGreetEnabled = false };
        Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), new[] { guest });
        OpenTestCompanions();
        CheckRestored("white", "Restart");
        CheckRecent("The bounded history survives restarting in multi-pet mode", recent);
        SelectPet(Member(1));
        RequestScene("wave", true);
        Until(() => Read<string>("action") == "wave", "The invited black pet can play the shared white favorite");
        recent = new[] { "wave" }.Concat(recent).Take(12).ToArray();
        CheckRecent("Guest playback updates the primary save immediately", recent);
        Check(Profile(pet).form == "black" && Profile(Member(0)).form == "white",
            "Performing on a companion does not overwrite either pet's form");
        SelectPet(Member(0));
        CheckRecent("Both pets see the same recent actions", recent);
        CloseTestCompanions();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
