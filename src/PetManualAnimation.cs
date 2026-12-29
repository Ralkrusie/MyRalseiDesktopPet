using System.Collections.Generic;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        // Only the visible performance changes form. Even saves during the
        // transition must continue to use the user's persistent choice.
        string temporaryForm, pendingScene;
        string DisplayForm { get { return temporaryForm ?? saved.form; } }

        List<string> SharedRecent
        {
            get
            {
                var profile = companionRoster.PrimaryCompanion.saved;
                return profile.recentAnimations ?? (profile.recentAnimations = new List<string>());
            }
        }

        void PlayHatChange(string form)
        {
            if (form == "white") StartAnimation("remove-hat", new[] { "pullHat", "reveal" }, true);
            else StartAnimation("put-on-hat", new[] { "watchHat", "hatLands" }, true);
        }

        void PlayManualAnimation(string id)
        {
            var entry = config.MenuAnimationFor(id);
            if (entry == null || !config.CanPlay(id, entry.form)) return;
            string before = DisplayForm;
            if (HangingFromWindow) DetachFromWindow();
            PauseWalking();
            StopAction("manual-action");
            if (before != entry.form)
            {
                temporaryForm = entry.form;
                pendingScene = id;
                PlayHatChange(entry.form);
            }
            else
            {
                if (entry.form != saved.form) temporaryForm = entry.form;
                StartRequestedScene(id);
            }
        }

        void StartRequestedScene(string id)
        {
            pendingScene = null;
            BeginAction(id, false);
            var recent = SharedRecent;
            if (recent.Count > 0 && recent[0] == id) return;
            recent.Remove(id);
            recent.Insert(0, id);
            if (recent.Count > PetState.RecentLimit) recent.RemoveRange(PetState.RecentLimit, recent.Count - PetState.RecentLimit);
            companionRoster.PrimaryCompanion.SaveState();
        }

        bool AdvanceManualAnimation()
        {
            if (temporaryForm == null) return false;
            if (pendingScene != null)
            {
                StartRequestedScene(pendingScene);
                return true;
            }
            if (temporaryForm != saved.form)
            {
                temporaryForm = saved.form;
                PlayHatChange(saved.form);
                return true;
            }
            temporaryForm = null;
            return false;
        }

        void StopManualAnimation()
        {
            bool restore = DisplayForm != saved.form;
            StopAction("manual-rest");
            scheduler.DeferAmbient(Now);
            if (!restore) { StartIdle(); return; }
            temporaryForm = saved.form;
            PlayHatChange(saved.form);
        }
    }
}
