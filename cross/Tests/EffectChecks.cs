using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using SkiaSharp;

namespace RalseiPet;

internal static class EffectChecks
{
    internal static void Run(string root)
    {
        var config = PetConfig.Load(root);
        CheckAudio(root, config);
        CheckFlight(root, config);
        Console.WriteLine("Effects passed · cue timing, interruption, ghost mute, hat trajectory and OBS pixels");
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void CheckAudio(string root, PetConfig config)
    {
        // Use a recording callback so the checks never open an audio device.
        var log = new List<string>();
        using var audio = new SceneAudio(root, path => { log.Add(Path.GetFileNameWithoutExtension(path)); return true; });
        var clips = config.actions["e5LovelyBoy"];
        Pose At(string name, double start = 1) => new(name, 0, Action: "e5LovelyBoy",
            Stage: Array.IndexOf(clips, name), StartedAt: start);
        config.sceneSoundsEnabled = true;
        config.muteGhostSounds = true;
        audio.Update(config, At("e5LovelyBoyAt0"), false);
        audio.Update(config, At("e5LovelyBoyAt0"), false);
        audio.Update(config, At("e5LovelyBoyAt27"), false);
        Check(log.SequenceEqual(["snd_drumroll", null, "snd_audience_aww"]), "Repeated or dropped audio cue");
        audio.Update(config, At("e5LovelyBoyAt99"), true);
        audio.Update(config, At("e5LovelyBoyAt101"), false);
        Check(log.Count == 4 && log[^1] == null, "Muted cue replayed");
        audio.Update(config, At("e5LovelyBoyAt101", 2), false);
        Check(log.Count == 5 && log[^1] == "snd_wing", "Delayed frame should play only the latest cue");
        audio.Update(config, new Pose("whiteIdle", 0), false);
        config.sceneSoundsEnabled = false;
        audio.Update(config, At("e5LovelyBoyAt0", 3), false);
        Check(log.Count == 6 && log[^1] == null, "Interrupted audio not stopped or settings ignored");
    }

    static void CheckFlight(string root, PetConfig config)
    {
        using var effects = new PetEffects(root);
        using var bank = new SpriteBank(root, config);
        using var hat = SKBitmap.Decode(Path.Combine(root, "assets", "sprites", "spr_ralsei_hat", "00.png"));
        Check(hat != null && hat.Pixels.All(c => c.Alpha is 0 or 255), "Flying hat requires binary alpha");
        var body = bank.Get("watchHat", 0);
        var pose = new Pose("watchHat", 0, StartedAt: 2);
        double duration = config.animations[pose.Clip].CycleSeconds(config.gameFramesPerSecond);
        var work = new Rectangle(-1920, 0, 1920, 1080);
        foreach (int scale in new[] { 1, 4, 8 })
        foreach (int direction in new[] { -1, 1 })
        {
            var origin = new Point(direction == 1 ? work.Left : work.Right - AssetBank.BodyWidth * scale, 80 * scale);
            var (start, offset) = effects.Update(config, pose, 2, false, body, Point.Empty, origin, work, scale);
            CheckHat(start, 7 + direction * 58 - offset.X / scale, 7 - 42 - offset.Y / scale);
            Check(start.ObsPng().StartsWith("iVBORw0KGgo"), "OBS hat PNG");
            for (int i = 1; i <= 36; ++i)
            {
                var (frame, delta) = effects.Update(config, pose, 2 + duration * i / 36,
                    false, body, Point.Empty, origin, work, scale);
                Check(delta == offset && frame.Width == start.Width && frame.Height == start.Height, "Moving hat canvas");
                if (i == 36) CheckHat(frame, 7 - delta.X / scale, 7 - delta.Y / scale);
            }
            var end = effects.Update(config, new Pose("hatLands", 2), 2 + duration, false, body, Point.Empty, origin, work, scale);
            Check(end.Frame == body && end.Offset == Point.Empty, "Hat must disappear at the handoff");
        }
        void CheckHat(SpriteFrame frame, int left, int top)
        {
            for (int y = 0; y < hat.Height; y++)
                for (int x = 0; x < hat.Width; x++)
                    if (hat.GetPixel(x, y).Alpha != 0)
                        Check(frame.At(left + x, top + y) == hat.GetPixel(x, y), "Flying hat pixel mismatch");
        }
    }
}
