using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        List<string> SharedFavorites { get { return companionRoster.PrimaryCompanion.saved.favoriteAnimations; } }

        bool ToggleSharedFavorite(string id)
        {
            var favorites = SharedFavorites;
            int index = favorites.IndexOf(id);
            if (index >= 0) favorites.RemoveAt(index);
            else favorites.Add(id);
            try { companionRoster.PrimaryCompanion.WriteState(); }
            catch (Exception ex)
            {
                if (index >= 0) favorites.Insert(index, id);
                else favorites.Remove(id);
                MessageBox.Show(this, "收藏未能保存。\n" + ex.Message, WindowTitle);
                return index >= 0;
            }
            foreach (PetWindow member in Companions) member.scheduler.SetFavorites(favorites);
            return index < 0;
        }

        enum FavoriteRole { OutsideFleet, FleetHead, FleetMember, DispersedFleetMember }
        FavoriteRole lastFavoriteRole;

        FavoriteRole CurrentFavoriteRole
        {
            get
            {
                if (!IsFleetMember) return FavoriteRole.OutsideFleet;
                if (FleetDispersed) return FavoriteRole.DispersedFleetMember;
                return IsFleetHead ? FavoriteRole.FleetHead : FavoriteRole.FleetMember;
            }
        }

        bool AutoPlaysFavorites(FavoriteRole role)
        {
            if (!config.multiplayerEnabled) return config.ambient.playSolo ?? saved.automaticIdle;
            bool? enabled;
            switch (role)
            {
                case FavoriteRole.FleetHead: enabled = config.ambient.playForFleetHead; break;
                case FavoriteRole.FleetMember: enabled = config.ambient.playForFleetMembers; break;
                case FavoriteRole.DispersedFleetMember: enabled = config.ambient.playForDispersedFleet; break;
                default: enabled = config.ambient.playOutsideFleet; break;
            }
            return enabled ?? companionRoster.PrimaryCompanion.saved.automaticIdle;
        }

        void ResetScheduler()
        {
            // Members share the desktop weather and its timebase. Each owns its playback
            // history, timer and random draws, including when using the same favorite list.
            DesktopWind weather = IsInvitedCompanion ? companionRoster.PrimaryCompanion.scheduler.Weather :
                new DesktopWind(config, random, Now, saved.windEnabled);
            scheduler = new IdleScheduler(config, random, Now, weather, SharedFavorites);
        }
    }
}
