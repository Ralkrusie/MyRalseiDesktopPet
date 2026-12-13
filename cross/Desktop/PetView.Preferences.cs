namespace RalseiPet;

internal sealed partial class PetView
{
    internal bool CanTrack => Main.pointer.SupportsTracking;
    internal bool CanPassClicks => Main.pointer.SupportsClickThrough;

    // Changing a preference must not start following, invite a member, or
    // regroup a dispersed fleet. Only restart trackers already in use.
    internal void ApplyFleetPreferences(FollowStyle style, bool through)
    {
        var state = Main.State;
        bool changedStyle = state.fleetFollowStyle != style;
        if (!changedStyle && state.fleetClickThrough == through) return;
        state.fleetFollowStyle = style;
        state.fleetClickThrough = through;
        group.Reconcile(changedStyle);
        Save();
    }

    internal void ApplyWindPreference(bool enabled)
    {
        if (Main.State.windEnabled == enabled) return;
        Main.pet.SetWind(enabled, Now);
        foreach (var view in group.Windows) view.State.windEnabled = enabled;
        Save();
    }
}
