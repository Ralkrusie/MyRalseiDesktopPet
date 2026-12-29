using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace RalseiPet;

internal sealed partial class PetSession
{
    double recoverUntil;
    internal bool ReadyToGreet(double now) => !Following && !Airborne && !Dragging && !positionOnly &&
        !Switching && playback == null && walk == null && halt == null && now >= recoverUntil;

    internal void Greet(double now)
    {
        Interrupt(now);
        var clips = State.form == "black" ? new[] { "blackBlush" } :
            config.actions.TryGetValue("wave", out var hello) ? hello : config.actions["glasses"];
        playback = new ActionPlayback(config, clips, random, now, singleCycle: true, holdFinalFrame: false);
    }

    internal void RecallTo(Point feet, double now)
    {
        Interrupt(now);
        Dragging = positionOnly = false;
        center = Feet = feet;
        if (Following)
        {
            formation = null;
            follow = new MouseFollow(feet, facing, State.scale, config, now, true, State.fleetFollowStyle);
        }
        recoverUntil = now + 3;
        ScheduleWalk(recoverUntil);
    }
}

internal sealed partial class PetView
{
    double revealUntil;
    bool Revealed => revealUntil > 0 && (Now < revealUntil || clicks.Pressed);

    void RecoverEveryone()
    {
        var p = menuPointer ?? (Main.pointer.TryGetPosition(out int x, out int y) ? new Point(x, y) : pet.Feet);
        group.RecoverAll(WorkAt(p));
    }

    void SetMultiplayer(bool enabled, bool invite)
    {
        if (Main.stateFile == null || group.Closing) return;
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(Main.stateFile), "pet.config.json");
            var profile = new SettingsProfile(root, path);
            if (profile.Recovered) throw new InvalidDataException("请先在全局设置中恢复配置。");
            var draft = profile.Fields.DeepClone().AsObject();
            draft["multiplayerEnabled"] = enabled;
            profile.Apply(draft, Main.ApplyConfig);
            if (config.multiplayerEnabled && invite) group.Invite(Main, false);
        }
        catch (Exception e) { group.Warning = "切换模式失败。" + e.Message; }
    }

    internal sealed partial class Roster
    {
        double nextGreeting = 25;
        public int Stored => profiles.Count(p => p != null);

        internal void RecoverAll(Rectangle work)
        {
            var members = Windows.OrderBy(v => v.slot).ToArray();
            var points = RecoveryLayout.Positions(work, members.Select(v => v.Zoom).ToArray());
            double now = Now;
            for (int i = 0; i < members.Length; ++i)
            {
                var v = members[i];
                v.CancelGesture();
                v.ResetWindowPose();
                v.revealUntil = now + 3;
                v.pet.RecallTo(points[i], now);
                v.SetThrough(v.PassingGame);
                v.Draw(v.pet.Tick(now, null));
                v.image.Opacity = 1;
            }
            Save();
        }

        internal PetView Nearest(PetView first, bool automatic)
        {
            double now = Now;
            bool Ready(PetView v) => v.IsVisible && !v.Ghost && !v.PassingGame && !v.clicks.Pressed && !v.PendingClick &&
                !v.WindowBound && v.pet.ReadyToGreet(now) && (!v.pet.MenuOpen || (v == first && !automatic)) &&
                (!automatic || v.State.autoGreetEnabled);
            if (!Config.multiplayerEnabled || !Ready(first)) return null;
            long best = long.MaxValue;
            PetView nearest = null;
            Point here = first.pet.Feet;
            var work = first.pet.Work;
            foreach (var other in Windows)
            {
                if (other == first || !Ready(other)) continue;
                var there = other.pet.Feet;
                if (!work.Contains(there.X, there.Y - 1)) continue;
                long dx = there.X - here.X, dy = there.Y - here.Y;
                int size = first.Zoom + other.Zoom;
                long distance = dx * dx + dy * dy;
                if (distance >= best || distance > 64 * size * 64 * size ||
                    (Math.Abs(dx) < 12 * size && Math.Abs(dy) < 18 * size)) continue;
                best = distance;
                nearest = other;
            }
            return nearest;
        }

        internal bool Greet(PetView from, bool automatic = false)
        {
            var to = Nearest(from, automatic);
            if (to == null) return false;
            double now = Now;
            from.pet.Greet(now);
            to.pet.Greet(now + .35);
            nextGreeting = now + 90 + Random.Shared.NextDouble() * 90;
            return true;
        }

        void AutomaticGreeting(double now)
        {
            nextGreeting = now + 10 + Random.Shared.NextDouble() * 10;
            if (Windows.Any(v => v.clicks.Pressed || v.pet.MenuOpen)) return;
            int first = Random.Shared.Next(Windows.Count);
            for (int i = 0; i < Windows.Count; i++)
                if (Greet(Windows[(first + i) % Windows.Count], true)) return;
        }
    }
}
