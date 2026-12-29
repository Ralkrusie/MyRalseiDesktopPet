using System;

namespace RalseiPet;

internal sealed partial class PetSession
{
    string temporaryForm, pendingScene;
    internal string DisplayForm => temporaryForm ?? State.form;
    internal Action<string> OnManualScene;

    public void RequestScene(string id, double now)
    {
        var entry = config.MenuAnimationFor(id);
        if (entry == null || !config.CanPlay(id, entry.form)) return;
        string before = DisplayForm;
        Interrupt(now);
        if (before != entry.form)
        {
            pendingScene = id;
            ChangeForScene(entry.form, now);
        }
        else StartScene(id, entry.form, now);
    }

    void ChangeForScene(string form, double now)
    {
        temporaryForm = form;
        Switching = true;
        CurrentAction = null;
        playback = new ActionPlayback(config, form == "white" ? ["pullHat", "reveal"] : ["watchHat", "hatLands"],
            random, now, singleCycle: true);
    }

    void StartScene(string id, string form, double now)
    {
        PlayClips(config.actions[id], now, id);
        if (State.form != form) temporaryForm = form;
        OnManualScene?.Invoke(id);
    }

    // Reuse the scheduled boundary so slow frames never lengthen the performance.
    bool AdvanceScene(double now)
    {
        if (pendingScene != null)
        {
            StartScene(pendingScene, temporaryForm, now);
            return true;
        }
        if (temporaryForm == null || temporaryForm == State.form) return false;
        if (CurrentAction != null) idle.Finished(CurrentAction, now);
        ChangeForScene(State.form, now);
        return true;
    }
}
