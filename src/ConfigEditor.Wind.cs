using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        void SetWindEnabled(bool enabled)
        {
            PetWindow primaryCompanion = companionRoster.PrimaryCompanion;
            bool previous = primaryCompanion.saved.windEnabled;
            if (enabled == previous) return;
            primaryCompanion.saved.windEnabled = enabled;
            try { primaryCompanion.WriteState(); }
            catch { primaryCompanion.saved.windEnabled = previous; throw; }

            scheduler.SetWindEnabled(enabled, Now);
            if (!enabled)
                foreach (PetWindow pet in Companions) pet.standingAfterWindyWalk = null;
        }

        void ToggleWind()
        {
            try { SetWindEnabled(!companionRoster.PrimaryCompanion.saved.windEnabled); }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "风向开关未保存", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed partial class ConfigEditor
    {
        readonly Dictionary<string,object> windDraft = new Dictionary<string,object>();
        readonly Action<bool> saveWind;
        bool lastSavedWind;

        void BuildWindSettings()
        {
            Panel card = GroupCard("风向与风力");
            AddRow(card, windDraft, "windEnabled");
            if (saveWind == null) card.Controls.Find("windEnabled", true).Single().Enabled = false;
            AddRow(card, data, "windIntervalSeconds");
            AddRow(card, data, "windCalmProbability");
            FitCardToRows(card);
        }
    }
}
