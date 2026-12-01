using System;
using System.Collections.Generic;

namespace RalseiPet
{
    // Stages share one absolute clock; delayed messages cannot stretch transitions.
    public sealed class ActionPlayback
    {
        readonly string[] clips;
        readonly AnimationClock[] clocks;
        readonly double[] starts, durations;
        readonly double originalEnd;
        readonly AnimationSample finalFrame;
        public readonly double startedAt, totalSeconds;
        public int FirstLoops { get; private set; }
        public ActionPlayback(PetConfig config, string[] clips, Random random, double now, bool singleCycle = false, bool holdFinalFrame = true, string actionId = null)
        {
            this.clips = clips; startedAt = now;
            clocks = new AnimationClock[clips.Length]; starts = new double[clips.Length]; durations = new double[clips.Length];
            double total = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                Clip c = config.animations[clips[i]];
                int loops = singleCycle ? 1 : random.Next(c.minLoops, c.maxLoops + 1);
                if (i == 0) FirstLoops = loops;
                starts[i] = total;
                clocks[i] = new AnimationClock(c, config.gameFramesPerSecond, loops, now + total);
                durations[i] = loops == 0 ? Double.PositiveInfinity : c.CycleSeconds(config.gameFramesPerSecond) * loops;
                total += durations[i];
            }
            originalEnd = total;
            int last = clips.Length - 1;
            Clip ending = config.animations[clips[last]];
            bool endsWithPose;
            if (actionId == null || config.actionFinalFrameHolds == null || !config.actionFinalFrameHolds.TryGetValue(actionId, out endsWithPose))
                endsWithPose = ending.HoldsFinalFrameByDefault;
            if (holdFinalFrame && config.finalFrameHoldEnabled && endsWithPose && !Double.IsInfinity(total) && config.finalFrameHoldSeconds > 0)
            {
                double rate = config.gameFramesPerSecond * ending.speed;
                double frameSeconds = ending.frameTicks[ending.frames.Length - 1] / rate;
                finalFrame = clocks[last].Sample(now + total - frameSeconds / 2);
                double fullyVisibleAt = Math.Max(durations[last] - frameSeconds, ending.fadeInTicks / rate);
                durations[last] = Math.Max(durations[last], fullyVisibleAt + config.finalFrameHoldSeconds + ending.fadeOutTicks / rate);
                total = starts[last] + durations[last];
            }
            totalSeconds = total;
        }
        public AnimationSample Sample(double now)
        {
            double elapsed = Math.Max(0, now - startedAt);
            for (int i = 0; i < clips.Length; i++)
            {
                if (elapsed + 1e-10 >= starts[i] + durations[i]) continue;
                AnimationSample sample = elapsed + 1e-10 >= originalEnd ? finalFrame : clocks[i].Sample(now);
                sample.clip = clips[i]; sample.stage = i; sample.scheduledSeconds += starts[i];
                return sample;
            }
            return new AnimationSample { complete = true, scheduledSeconds = totalSeconds, stage = clips.Length };
        }
        // Opacity is sampled from the same stage clock as the hand and prop frames.
        public int SceneMix(PetConfig config, AnimationSample sample, double now)
        {
            Clip clip = config.animations[sample.clip];
            if (clip.fadeInTicks == 0 && clip.fadeOutTicks == 0) return 16;
            double ticksPerSecond = config.gameFramesPerSecond * clip.speed;
            double elapsed = now - startedAt - starts[sample.stage];
            double mix = 1;
            if (clip.fadeInTicks > 0) mix = Math.Min(mix, elapsed * ticksPerSecond / clip.fadeInTicks);
            if (clip.fadeOutTicks > 0) mix = Math.Min(mix, (durations[sample.stage] - elapsed) * ticksPerSecond / clip.fadeOutTicks);
            return (int)Math.Round(16 * Math.Max(0, mix));
        }
    }

    internal sealed class DesktopWind
    {
        readonly PetConfig config;
        readonly Random random;
        public double NextWindAt { get; private set; }
        public int WindDirection { get; private set; }
        public bool StrongWind { get; private set; }
        double windStart, windCycle;
        bool windEnabled;
        AnimationClock windClock;
        internal DesktopWind(PetConfig config, Random random, double now, bool enabled)
        {
            this.config = config; this.random = random;
            SetWindEnabled(enabled, now);
        }
        public void SetWindEnabled(bool enabled, double now)
        {
            windEnabled = enabled;
            NextWindAt = now;
            WindDirection = 0; StrongWind = false;
            AdvanceWind(now);
        }
        void DrawWind(double now)
        {
            if (random.NextDouble() < config.windCalmProbability)
            {
                WindDirection = 0; StrongWind = false; return;
            }
            Clip clip = config.animations["wind"];
            WindDirection = random.Next(2) == 0 ? -1 : 1;
            StrongWind = random.Next(2) == 0;
            double fps = config.gameFramesPerSecond * (StrongWind ? 1.5 : 1);
            windStart = now;
            windCycle = clip.CycleSeconds(fps);
            windClock = new AnimationClock(clip, fps, 0, now);
        }
        public void AdvanceWind(double now)
        {
            if (!windEnabled || now < NextWindAt) return;
            double interval = config.windIntervalSeconds;
            double start = now - ((now - NextWindAt) % interval);
            DrawWind(start);
            NextWindAt = start + interval;
        }
        public int WindFrame(double now, bool platform)
        {
            if (!platform) return windClock.Sample(now).sourceFrame;
            double cycles = Math.Max(0, now - windStart) / windCycle;
            return (int)((cycles - Math.Floor(cycles)) * 6);
        }
    }

    public sealed class IdleScheduler
    {
        readonly PetConfig config;
        readonly Random random;
        readonly List<string> recent = new List<string>();
        readonly List<string> whiteFavorites = new List<string>(), blackFavorites = new List<string>();
        string playingFavorite;
        internal readonly DesktopWind Weather;
        public double NextWindAt { get { return Weather.NextWindAt; } }
        public int WindDirection { get { return Weather.WindDirection; } }
        public bool StrongWind { get { return Weather.StrongWind; } }
        public double NextAmbientAt { get; private set; }

        public IdleScheduler(PetConfig config, Random random, double now, bool enableWind, IEnumerable<string> favorites)
            : this(config, random, now, new DesktopWind(config, random, now, enableWind), favorites) { }

        internal IdleScheduler(PetConfig config, Random random, double now, DesktopWind weather, IEnumerable<string> favorites)
        {
            this.config = config; this.random = random; Weather = weather;
            SetFavorites(favorites);
            DeferAmbient(now);
        }
        public void SetWindEnabled(bool enabled, double now) { Weather.SetWindEnabled(enabled, now); }
        public void AdvanceWind(double now) { Weather.AdvanceWind(now); }
        public int WindFrame(double now, bool platform) { return Weather.WindFrame(now, platform); }
        public void SetFavorites(IEnumerable<string> favorites)
        {
            whiteFavorites.Clear(); blackFavorites.Clear();
            foreach (string id in favorites)
            {
                PetEvent entry = config.MenuAnimationFor(id);
                if (entry == null) continue;
                var pool = entry.form == "white" ? whiteFavorites : blackFavorites;
                if (!pool.Contains(id)) pool.Add(id);
            }
        }
        public void DeferAmbient(double now)
        {
            double min = config.ambient.intervalSecondsMin;
            NextAmbientAt = now + min + random.NextDouble() * (config.ambient.intervalSecondsMax - min);
        }

        public void Started(string action)
        {
            if (!whiteFavorites.Contains(action) && !blackFavorites.Contains(action)) return;
            playingFavorite = action;
            recent.Remove(action); recent.Insert(0, action);
            if (recent.Count > 8) recent.RemoveAt(8);
        }

        public void Finished(string action, double now)
        {
            if (playingFavorite != action) return;
            playingFavorite = null;
            DeferAmbient(now);
        }

        public string Next(double now, string form)
        {
            if (now < NextAmbientAt) return null;
            var pool = form == "white" ? whiteFavorites : blackFavorites;
            if (pool.Count == 0) return null;
            int avoid = Math.Min(config.ambient.avoidRecentCount, pool.Count - 1);
            var eligible = pool.FindAll(id => {
                int index = recent.IndexOf(id);
                return index < 0 || index >= avoid;
            });
            return eligible[random.Next(eligible.Count)];
        }
    }
}
