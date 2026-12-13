using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace RalseiPet;

internal static class CoreChecks
{
    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        var menu = Enumerable.Range(1, 5).SelectMany(config.MenuAnimations).ToArray();
        Check(menu.Length >= 62 && menu.Select(e => e.action).Distinct().Count() == menu.Length,
            "Chapter menu lost scenes or contains duplicate actions");
        foreach (var entry in menu)
        {
            var action = new ActionPlayback(config, config.actions[entry.action], new Random(23), 0,
                actionId: entry.action);
            Check(double.IsFinite(action.totalSeconds) && action.totalSeconds > 0, entry.action);
            var pose = action.Sample(action.totalSeconds / 2);
            Check(!pose.complete && config.animations.ContainsKey(pose.clip) &&
                action.Sample(action.totalSeconds).complete, "Playback timing for " + entry.action);
        }
        Check(MenuKey.Parse("Ctrl+F1").Key == 112 && MenuKey.Parse("Ctrl+Shift+F11").Key == 122 &&
            MenuKey.Parse("Alt+G").Key == 71, "Profile shortcut codes");
        CheckAssetNames(root, config);
        CheckState();
        CheckMovement(config);
        Console.WriteLine($"Core passed · {config.animations.Count} clips, {menu.Length} menu entries, " +
            $"{Enum.GetValues<FollowStyle>().Length} follow modes, {FollowFormation.MaxCompanions} formation slots");
    }

    static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    static void CheckAssetNames(string root, PetConfig config)
    {
        // File.Exists would miss case mismatches when running these checks on Windows.
        var entries = Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName).ToHashSet(StringComparer.Ordinal);
        Check(entries.Contains("pet.config.json") && entries.Contains("assets"), "Missing or mis-cased package layout");
        string assets = Path.Combine(root, "assets");
        var paths = Directory.EnumerateFiles(assets, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(assets, path).Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        void Require(string path) => Check(paths.Contains(path), "Missing or mis-cased asset: " + path);
        void Sprite(string sprite, int[] frames)
        {
            Require($"sprites/{sprite}/metadata.json");
            foreach (int frame in frames) Require($"sprites/{sprite}/{frame:00}.png");
        }
        Require("spr_headralsei_00.png");
        for (int chapter = 1; chapter <= 5; chapter++) Require($"scenes/chapter{chapter}.json");
        bool includesSounds = Directory.Exists(Path.Combine(assets, "sounds"));
        foreach (var clip in config.animations.Values)
        {
            Sprite(clip.sprite, clip.frames);
            if (includesSounds && clip.sound != null) Require($"sounds/{clip.sound}.wav");
            foreach (var prop in clip.props ?? []) Sprite(prop.sprite, prop.frames ?? [prop.frame]);
        }
    }

    static void CheckState()
    {
        var dir = Directory.CreateTempSubdirectory("ralsei-core-");
        try
        {
            string path = Path.Combine(dir.FullName, "state.json");
            var state = new PetState { scale = 5, form = "black", favoriteAnimations = ["wave", "wave", "ears"],
                fleetFollowStyle = FollowStyle.Path };
            Json.WriteAtomic(path, state);
            state.scale = 3;
            Json.WriteAtomic(path, state);
            Check(PetState.Load(path, 1).scale == 3, "State update");
            File.WriteAllText(path, "{");
            var recovered = PetState.Load(path, 1);
            Check(recovered.scale == 5 && recovered.form == "black" && recovered.fleetFollowStyle == FollowStyle.Path &&
                recovered.favoriteAnimations.SequenceEqual(["wave", "ears"]), "State backup and normalization");
        }
        finally { dir.Delete(recursive: true); }
    }

    static void CheckMovement(PetConfig config)
    {
        // Simulate a second display to the left of the primary one.
        var work = new Rectangle(-1920, 0, 1920, 1080);
        var bounds = Walking.Bounds(work, 3);
        var start = new Point(-1800, 500);
        var target = new Point(-500, 500);
        foreach (var style in Enum.GetValues<FollowStyle>())
        {
            var follower = new MouseFollow(start, 1, 3, config, 0, true, style);
            for (int tick = 0; tick < 300; tick++)
            {
                follower.Advance(tick / 60.0, target, bounds);
                Check(Walking.Clamp(follower.Position, bounds) == follower.Position, style + " left display");
            }
            Check(follower.Position.X > start.X && !follower.Finished, style + " did not follow");
        }

        var ring = new HoverRing();
        var heading = new RingHeading();
        heading.Track(start);
        const int count = FollowFormation.MaxCompanions;
        for (int i = 0; i < count; i++) ring.SetMember(i, new Rectangle(4, 3, 27, 42), 1);
        var slots = new HashSet<Point>();
        for (int i = 0; i < count; i++)
        {
            var slot = ring.Slot(heading, work, i, count, config.interaction);
            Check(Walking.Fit(slot, work, 1) == slot && slots.Add(slot), $"Invalid formation slot {i}");
        }
    }
}
