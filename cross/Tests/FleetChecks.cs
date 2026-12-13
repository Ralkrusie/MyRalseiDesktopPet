using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Threading;

namespace RalseiPet;

internal static class FleetChecks
{
    static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }

    public static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = true;
        config.defaultScale = 1;
        config.sceneSoundsEnabled = false;
        config.obsEnabled = false;
        var dir = Directory.CreateTempSubdirectory("ralsei-fleet-");
        string state = Path.Combine(dir.FullName, "user", "state.json");
        bool locked = false;
        Point? mouse = new Point(520, 370);
        PetView Open()
        {
            var view = new PetView(root, config, state, new DesktopPointer(() => mouse, () => locked));
            view.Show();
            Dispatcher.UIThread.RunJobs();
            return view;
        }
        try
        {
            string legacy = Path.Combine(dir.FullName, "data", "state.json");
            Json.WriteAtomic(legacy, new PetState { scale = 1, form = "black", hasHome = true, homeX = 260, homeY = 150,
                obsDisplayName = @"\\.\DISPLAY1", fleetSlots = [2, 0, 2, 65, -1], favoriteAnimations = ["wave"] });
            Json.WriteAtomic(Path.Combine(dir.FullName, "data", "companions.json"), new PetState[] {
                null, new PetState { form = "white", scale = 1, movementMode = Walking.Edge } });
            Program.ImportLegacy(dir.FullName, state, 1);
            var primary = Open();
            var group = primary.Party;
            var leader = group.Fleet[0];
            Check(group.Windows.Count == 2 && leader != primary && group.Fleet[1] == primary &&
                primary.State.obsDisplayName == "1" && primary.State.hasHome, "Legacy migration and membership");
            Check(leader.State.favoriteAnimations == primary.State.favoriteAnimations, "Shared favorites");
            group.Start(leader, FollowStyle.Spring, true);
            Check(group.Fleet.All(v => v.Session.Following), "Fleet start");
            locked = true;
            group.Tick();
            Check(group.Locked && group.Enabled && group.Fleet.All(v => !v.Session.Following) &&
                leader.State.movementMode == Walking.Edge, "Resume activities on lock");
            locked = false;
            group.Tick();
            Check(group.Fleet.All(v => v.Session.Following), "Regroup on unlock");
            locked = true;
            group.Tick();
            group.Toggle();
            group.Tick();
            Check(!group.Enabled && group.Locked && group.Fleet.All(v => v.PassingGame),
                "Dispersing while locked must not intercept the game's clicks");
            locked = false;
            group.Tick();
            Check(!group.Enabled && !group.Locked && group.Fleet.All(v => !v.PassingGame && !v.Session.Following),
                "Unlock should restore input without undoing manual dispersal");
            group.Toggle();
            group.Stop();
            locked = true;
            group.Tick();
            locked = false;
            group.Tick();
            Check(!group.Enabled && group.Fleet.Count == 2, "Manual dispersal survives lock/unlock");
            group.Toggle();
            leader.Session.Play("wave", 0);
            var third = group.Invite(primary, true);
            Check(leader.Session.CurrentAction == "wave", "Inviting a new member interrupted a scene");
            Check(group.Fleet.Count == 3 && group.Fleet[2] == third, "Join tail");
            group.Leave(primary);
            Check(!primary.Session.Following && group.Fleet.SequenceEqual([leader, third]), "Leave primary");
            Check(leader.Session.CurrentAction == "wave", "Leaving interrupted a different pet's scene");
            group.RandomHomes(leader.Session.Work);
            Check(group.Fleet.All(v => v.State.hasHome), "Set homes");
            group.Stop();
            primary.Close();

            Program.ImportLegacy(dir.FullName, state, 1);
            primary = Open();
            group = primary.Party;
            Check(group.Windows.Count == 3 && !group.Enabled && primary.State.fleetSlots.SequenceEqual([2, 1]), "Restart");
            group.Fleet[1].Close();
            Check(group.Windows.Count == 2 && primary.State.fleetSlots.SequenceEqual([2]), "Send home");
            group.Join(primary);
            var single = PetConfig.Load(root);
            single.multiplayerEnabled = single.obsEnabled = false;
            bool saved = false;
            primary.ApplyConfig(single, () => saved = true);
            Check(saved && group.Windows.Count == 1 && group.Fleet.Count == 0, "Apply single mode");
            primary.ApplyConfig(config, () => { });
            Check(group.Windows.Count == 2 && group.Fleet.Count == 2, "Restore multiplayer profiles");
            for (int i = 2; i < 64; ++i) Check(group.Invite(primary, true) != null, "Invite " + i);
            Check(group.Invite(primary, true) == null && group.Windows.Count == 64 && group.Fleet.Count == 64, "64 limit");
            // A follower whose slot changes should acquire a new target even when parked.
            group.Start(primary, FollowStyle.Direct, false);
            group.Tick();
            var follower = group.Fleet[1];
            var tracker = follower.Session.Tracker;
            group.Leave(group.Fleet[^1]);
            group.Tick();
            Check(follower.Session.Following && follower.Session.Tracker != tracker, "Unchanged stale fleet target");
            group.Join(group.Windows[^1]);
            foreach (var style in Enum.GetValues<FollowStyle>())
            {
                group.Start(primary, style, false);
                for (int i = 0; i < 5; i++)
                {
                    mouse = new Point(420 + 45 * i, 420 - 24 * i);
                    group.Tick();
                }
                Check(group.Windows.All(v => v.Session.Following), style + " fleet");
            }
            using var scene = JsonDocument.Parse(primary.CaptureObs(null, new HashSet<int>(), true));
            Check(scene.RootElement.GetProperty("sprites").GetArrayLength() == 64, "OBS 64 pets");
            group.End();
            Check(group.Fleet.Count == 0 && !group.Enabled, "End fleet");
            primary.Close();
            Check(group.Windows.Count == 1, "Companion cleanup");
            Check(PetState.Load(legacy, 1).fleetSlots.Count == 5, "Modified original data");
            Console.WriteLine("Fleet passed · migration, sync, persistence, settings, 64 windows, all formations, OBS, cleanup");
        }
        finally { dir.Delete(recursive: true); }
    }
}
