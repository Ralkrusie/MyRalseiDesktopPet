using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // The primary window owns one exchange for the entire desktop. Participants
        // sample it on their existing timers without changing their own action clocks.
        SocialGreeting socialGreeting;
        double nextSocialGreeting = -1;

        sealed class SocialGreeting
        {
            internal readonly PetWindow first, second;
            readonly bool automatic;
            readonly Point firstFeet, secondFeet;
            readonly ActionPlayback hello, answer;
            readonly string firstLook, secondLook;
            readonly double end;

            internal SocialGreeting(PetWindow from, PetWindow to, bool automatic, double now)
            {
                first = from; second = to; this.automatic = automatic;
                firstFeet = from.Feet; secondFeet = to.Feet;
                firstLook = from.LookAtPartner(firstFeet, secondFeet);
                secondLook = to.LookAtPartner(secondFeet, firstFeet);
                hello = from.GreetingGesture(now + .4);
                answer = to.GreetingGesture(now + 1.05);
                end = Math.Max(hello.startedAt + hello.totalSeconds, answer.startedAt + answer.totalSeconds) + .35;
                // A custom animation profile may stretch a wave to several minutes.
                end = Math.Min(end, now + 3.5);
                from.attention.Reset(); to.attention.Reset();
            }

            internal bool Active(double now)
            {
                return now < end && first.CanGreet(automatic) && second.CanGreet(automatic) &&
                    first.Feet == firstFeet && second.Feet == secondFeet;
            }

            internal void Draw(PetWindow participant, double now)
            {
                var gesture = participant == first ? hello : answer;
                if (now >= gesture.startedAt)
                {
                    var frame = gesture.Sample(now);
                    if (!frame.complete)
                    {
                        participant.PresentIdleFrame(frame.clip, frame.sourceFrame, false);
                        return;
                    }
                }
                participant.ShowPose(participant == first ? firstLook : secondLook);
            }
        }

        string LookAtPartner(Point here, Point there)
        {
            if (Math.Abs(there.Y - here.Y) > Math.Abs(there.X - here.X))
                return LookPose(there.Y < here.Y ? Gaze.Up : Gaze.Front);
            return LookPose(there.X < here.X ? Gaze.Left : Gaze.Right);
        }

        ActionPlayback GreetingGesture(double start)
        {
            string[] clips;
            if (saved.form == "black") clips = new[] { "blackBlush" };
            else if (!config.actions.TryGetValue("wave", out clips) || config.animations[clips[0]].sceneCanvas)
            {
                // Older profiles may only define the glasses action. Scene layouts
                // would resize the idle window, so fall back to a small head tilt.
                clips = config.actions["glasses"];
                if (config.animations[clips[0]].sceneCanvas) clips = new[] { "whiteLookUp" };
            }
            return new ActionPlayback(config, clips, random, start, singleCycle: true, holdFinalFrame: false);
        }

        bool CanGreet(bool automatic, bool ownMenu = false)
        {
            if (!loaded || closing || IsDisposed || !Visible || !Enabled || !config.multiplayerEnabled ||
                (action != "whiteIdle" && action != "blackIdle") || leg != null || landingFlight != null ||
                follow != null || FollowingMouse || windowSupport != null || saved.movementMode == Walking.Edge ||
                EffectiveGhostMode || clicks.Pressed || clicks.Pending || positionOnlyPress || (!ownMenu && MenuVisible))
                return false;
            if (saved.movementMode == Walking.Nearby && Now >= nextWalkAt) return false;
            if (!automatic) return true;
            if (!saved.autoGreetEnabled || PointerLocked) return false;
            // Leave room for hover, petting and clicks to take precedence.
            Point mouse = pointerPosition();
            return Math.Abs(mouse.X - Feet.X) > 46 * saved.scale ||
                mouse.Y < Top - 24 * saved.scale || mouse.Y > Feet.Y + 8 * saved.scale;
        }

        PetWindow NearestPartner(IList<PetWindow> candidates, bool automatic)
        {
            Point here = Feet;
            Rectangle work = WorkArea;
            long best = Int64.MaxValue;
            PetWindow nearest = null;
            foreach (PetWindow other in candidates)
            {
                // The automatic list was filtered once for the whole desktop.
                if (other == this || (!automatic && !other.CanGreet(false))) continue;
                Point there = other.Feet;
                if (!work.Contains(LastFootPixel(there))) continue;
                long dx = there.X - here.X, dy = there.Y - here.Y;
                long distance = dx * dx + dy * dy;
                int size = saved.scale + other.saved.scale;
                if (distance >= best || distance > 64 * size * 64 * size ||
                    (Math.Abs(dx) < 12 * size && Math.Abs(dy) < 18 * size)) continue;
                nearest = other;
                best = distance;
            }
            return nearest;
        }

        void Greet(PetWindow partner, bool automatic)
        {
            PetWindow owner = companionRoster.PrimaryCompanion;
            owner.socialGreeting = new SocialGreeting(this, partner, automatic, Now);
            owner.nextSocialGreeting = Now + 90 + owner.random.NextDouble() * 90;
            owner.Log("greeting", new { from = companionSlot, to = partner.companionSlot, automatic });
        }

        void TryAutomaticGreeting(double now)
        {
            nextSocialGreeting = now + 10 + random.NextDouble() * 10;
            if (MouseButtons != MouseButtons.None || (trayMenu != null && trayMenu.Visible)) return;
            var ready = new List<PetWindow>();
            foreach (PetWindow member in Companions)
            {
                if (member.MenuVisible) return;
                if (!member.CanGreet(true)) continue;
                if (member.saved.movementMode == Walking.Nearby && member.nextWalkAt <= now + 3.5) continue;
                if (member.scheduler.NextAmbientAt <= now + 3.5 && member.AutoPlaysFavorites(member.CurrentFavoriteRole) &&
                    SharedFavorites.Exists(id => config.CanPlay(id, member.saved.form))) continue;
                ready.Add(member);
            }
            if (ready.Count < 2) return;
            int start = random.Next(ready.Count);
            for (int i = 0; i < ready.Count; i++)
            {
                PetWindow from = ready[(start + i) % ready.Count];
                PetWindow to = from.NearestPartner(ready, true);
                if (to == null) continue;
                from.Greet(to, true);
                break;
            }
        }

        bool TickSocialGreeting()
        {
            PetWindow owner = companionRoster.PrimaryCompanion;
            if (owner == this && socialGreeting == null)
            {
                if (!config.multiplayerEnabled || Companions.Count < 2) nextSocialGreeting = -1;
                else if (nextSocialGreeting < 0) nextSocialGreeting = Now + 30 + random.NextDouble() * 30;
                else if (Now >= nextSocialGreeting) TryAutomaticGreeting(Now);
            }
            var pair = owner.socialGreeting;
            if (pair == null || (pair.first != this && pair.second != this)) return false;
            double now = Now;
            if (!pair.Active(now)) { owner.socialGreeting = null; return false; }
            pair.Draw(this, now);
            return true;
        }

        void CancelSocialGreeting()
        {
            PetWindow owner = companionRoster.PrimaryCompanion;
            var pair = owner.socialGreeting;
            if (pair != null && (pair.first == this || pair.second == this)) owner.socialGreeting = null;
        }

        void ToggleAutoGreet()
        {
            saved.autoGreetEnabled = !saved.autoGreetEnabled;
            try { WriteState(); }
            catch (Exception ex)
            {
                saved.autoGreetEnabled = !saved.autoGreetEnabled;
                MessageBox.Show(this, "无法保存问候设置。\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void AddSocialMenuItems(ToolStripMenuItem group)
        {
            group.DropDownItems.Add(new ToolStripSeparator { Name = "greetingSeparator" });
            group.DropDownItems.Add(new ToolStripMenuItem("和附近伙伴打招呼(&H)", null, delegate {
                if (companionRoster.PrimaryCompanion.socialGreeting != null || !CanGreet(false, true)) return;
                PetWindow partner = NearestPartner(Companions, false);
                if (partner != null) Greet(partner, false);
            }) { Name = "greetNearby", ToolTipText = "让两只伙伴在同一屏幕上靠近站好，再向最近的空闲伙伴打招呼。" });
            group.DropDownItems.Add(new ToolStripMenuItem("自动问候附近伙伴(&G)", null, delegate { ToggleAutoGreet(); }) {
                Name = "autoGreet", ToolTipText = "双方都开启时，空闲的伙伴偶尔会互相问候。关闭后仍可手动打招呼。"
            });
        }

        void RefreshSocialMenuItems(ToolStripMenuItem group)
        {
            var greet = (ToolStripMenuItem)group.DropDownItems["greetNearby"];
            var auto = (ToolStripMenuItem)group.DropDownItems["autoGreet"];
            group.DropDownItems["greetingSeparator"].Available = greet.Available = auto.Available = config.multiplayerEnabled;
            if (!config.multiplayerEnabled) return;
            auto.Checked = saved.autoGreetEnabled;
            bool busy = companionRoster.PrimaryCompanion.socialGreeting != null;
            bool ready = CanGreet(false, true);
            var partner = ready && !busy ? NearestPartner(Companions, false) : null;
            greet.Enabled = partner != null;
            greet.ShortcutKeyDisplayString = busy ? "正在问候" : !ready ? "请先停下" :
                partner == null ? "附近没有空闲伙伴" : partner.CompanionName;
        }
    }
}
