using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using RalseiPet;

// FleetCheck runs this suite on a private desktop with a temporary profile.
// Exercise the actual settings dialog without starting any audible action.
internal static partial class MovementCheck
{
    static T VolumeControl<T>(Form dialog, string name) where T : Control
    {
        return dialog.Controls.Find(name, true).OfType<T>().Single();
    }

    static void CheckVolumeSettings(int percent, bool enabled, bool muteGhosts, string reason)
    {
        Func<PetConfig, bool> matches = c => c.sceneVolumePercent == percent &&
            c.sceneSoundsEnabled == enabled && c.muteGhostSounds == muteGhosts;
        Check(matches(PetConfig.Load(root)), reason + " persists the three independent sound settings");
        var members = Pets();
        Check(members.Length == 2 && members.All(p => matches(Field<PetConfig>(p, "config")) &&
            !Field<bool>(p, "playingSound")), reason + " applies to both pets without starting playback");
    }

    static void PrepareSilentBell()
    {
        // Only replace the WAV copied by verify_movement into this suite's temp directory.
        var folder = new DirectoryInfo(root);
        if (!folder.Name.StartsWith("ralsei-movement-") ||
            !String.Equals(folder.Parent.FullName, new DirectoryInfo(Path.GetTempPath()).FullName.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Volume tests require a private temporary profile.");
        using (var writer = new BinaryWriter(File.Create(Path.Combine(root, "assets", "sounds", "snd_bell.wav"))))
        {
            const int bytes = 44100 * 2;
            writer.Write(0x46464952); writer.Write(bytes + 36); writer.Write(0x45564157); // RIFF WAVE
            writer.Write(0x20746d66); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
            writer.Write(44100); writer.Write(bytes); writer.Write((short)2); writer.Write((short)16);
            writer.Write(0x61746164); writer.Write(bytes); writer.Write(new byte[bytes]);
        }
    }

    const BindingFlags VolumeFlags = BindingFlags.Instance | BindingFlags.NonPublic;
    static object VolumeSounds()
    {
        return typeof(AssetBank).GetField("Sounds", VolumeFlags).GetValue(Field<AssetBank>(pet, "assets"));
    }

    static byte[] PreviewBuffer()
    {
        object sounds = VolumeSounds();
        var handle = (GCHandle)sounds.GetType().GetField("playing", VolumeFlags).GetValue(sounds);
        return handle.IsAllocated ? (byte[])handle.Target : null;
    }

    static void CheckPreview(Form dialog)
    {
        var slider = VolumeControl<TrackBar>(dialog, "sceneVolumePercent");
        var number = VolumeControl<NumericUpDown>(dialog, "sceneVolumeValue");
        var master = VolumeControl<CheckBox>(dialog, "sceneSoundsEnabled");
        var preview = VolumeControl<Button>(dialog, "previewVolume");
        var feedback = (Label)dialog.GetType().GetField("feedback", VolumeFlags).GetValue(dialog);
        Check(preview.Visible && preview.Enabled && preview.Left > number.Right &&
            preview.Right <= preview.Parent.ClientSize.Width, "The audition button fits beside the percentage");
        var originalAction = Field<string>(pet, "action");
        slider.Value = 20;
        Check(PreviewBuffer() == null, "Changing a draft volume is silent");
        Profile(pet).ghostMode = true;
        preview.PerformClick();
        byte[] first = PreviewBuffer();
        Check(Preference<bool>(pet, "EffectiveGhostMode") && first != null && feedback.Text.Contains("20%"),
            "Explicit preview uses the draft volume even in muted ghost mode");
        Profile(pet).ghostMode = false;
        preview.PerformClick();
        Check(PreviewBuffer() != null && !Object.ReferenceEquals(first, PreviewBuffer()) &&
            Field<string>(pet, "action") == originalAction, "Repeated preview restarts the sample without changing the pet action");
        number.Value = 0;
        preview.PerformClick();
        Check(PreviewBuffer() == null && feedback.Text.Contains("0%"), "Zero clears the voice and explains why playback is muted");
        number.Value = 100;
        preview.PerformClick();
        Check(PreviewBuffer() != null && feedback.Text.Contains("100%"), "Full volume starts a new preview");
        master.Checked = false;
        preview.PerformClick();
        Check(PreviewBuffer() == null && feedback.Text.Contains("播放动画音效"), "The draft master switch gates audition and explains how to enable it");
        master.Checked = true;
        slider.Value = 20;
        preview.PerformClick();
        VolumeControl<Button>(dialog, "nav快捷键").PerformClick();
        Check(PreviewBuffer() == null, "Switching settings pages releases the preview");
        VolumeControl<Button>(dialog, "nav外观与声音").PerformClick();
        VolumeControl<Button>(dialog, "previewVolume").PerformClick();
        Check(PreviewBuffer() != null, "Returning to sound settings can audition the retained draft");
    }

    static void CaptureVolumeGroup(Form dialog, string report)
    {
        var master = VolumeControl<CheckBox>(dialog, "sceneSoundsEnabled");
        Control card = VolumeControl<TrackBar>(dialog, "sceneVolumePercent");
        while (!card.Contains(master)) card = card.Parent;
        var list = (Panel)card.Parent;
        var heading = list.Controls.OfType<Label>().Single(l => l.Text == "声音");
        list.ScrollControlIntoView(card);
        Pump(40);
        var area = Rectangle.Union(heading.Bounds, card.Bounds);
        if (!list.ClientRectangle.Contains(area))
        {
            // Very short work areas may show only part of the last section.
            using (var panel = new Bitmap(card.Width, card.Height))
            {
                card.DrawToBitmap(panel, new Rectangle(Point.Empty, card.Size));
                panel.Save(Path.ChangeExtension(report, ".png"), ImageFormat.Png);
            }
            return;
        }
        using (var page = new Bitmap(list.Width, list.Height))
        {
            list.DrawToBitmap(page, new Rectangle(Point.Empty, list.Size));
            using (var image = page.Clone(area, page.PixelFormat))
                image.Save(Path.ChangeExtension(report, ".png"), ImageFormat.Png);
        }
    }

    internal static void TestVolume(string report)
    {
        PrepareSilentBell();
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        string file = Path.Combine(root, "pet.config.json");
        var profile = Json.Read<Dictionary<string, object>>(file);
        profile.Remove("sceneVolumePercent");
        profile["sceneSoundsEnabled"] = profile["muteGhostSounds"] = true;
        profile["multiplayerEnabled"] = true;
        Json.WriteAtomic(file, profile);
        string original = File.ReadAllText(file);
        int x = work.Left + work.Width / 3, y = work.Top + work.Height / 2;
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new {
            form = "white", scale = 1, positioned = true, x, y, movementMode = "still",
            automaticIdle = false, autoGreetEnabled = false, windEnabled = false, favoriteAnimations = new string[0]
        });
        Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), new[] {
            new { form = "black", scale = 1, positioned = true, x = x + 160, y, movementMode = "still",
                automaticIdle = false, autoGreetEnabled = false, windEnabled = false }
        });
        Action<Form> save = dialog => dialog.GetType().GetMethod("SaveDraft",
            BindingFlags.Instance | BindingFlags.NonPublic).Invoke(dialog, null);
        OpenTestCompanions();
        Check(new PetConfig().sceneVolumePercent == 100, "New configurations start at full volume");
        CheckVolumeSettings(100, true, true, "Loading a profile without a volume field");
        UseGlobalSettings(delegate(Form dialog) {
            var slider = VolumeControl<TrackBar>(dialog, "sceneVolumePercent");
            var number = VolumeControl<NumericUpDown>(dialog, "sceneVolumeValue");
            Check(slider.Visible && number.Visible && slider.Enabled && number.Enabled &&
                slider.Minimum == 0 && slider.Maximum == 100 && number.Minimum == 0 && number.Maximum == 100 &&
                number.DecimalPlaces == 0 && slider.Value == 100 && number.Value == 100,
                "The slider and integer editor offer 0 through 100 and show the legacy default");
            slider.Value = 42;
            Check(number.Value == 42, "Moving the slider updates the numeric percentage");
            number.UpButton();
            Check(slider.Value == 43 && number.Value == 43, "Fine tuning the percentage updates the slider");
            CaptureVolumeGroup(dialog, report);
            CheckPreview(dialog);
            CheckVolumeSettings(100, true, true, "Editing the unsaved draft");
        });
        Check(PreviewBuffer() == null, "Closing the settings window stops its preview");
        Check(File.ReadAllText(file) == original, "Closing without saving leaves the profile byte-for-byte unchanged");
        CheckVolumeSettings(100, true, true, "Cancelling volume edits");

        SelectPet(Member(1));
        UseGlobalSettings(delegate(Form dialog) {
            var slider = VolumeControl<TrackBar>(dialog, "sceneVolumePercent");
            var number = VolumeControl<NumericUpDown>(dialog, "sceneVolumeValue");
            var master = VolumeControl<CheckBox>(dialog, "sceneSoundsEnabled");
            var ghosts = VolumeControl<CheckBox>(dialog, "muteGhostSounds");
            slider.Value = 0;
            Check(number.Value == 0 && master.Checked && ghosts.Checked, "Zero leaves both switches untouched");
            save(dialog);
            CheckVolumeSettings(0, true, true, "Saving zero from the companion menu");
            number.Value = 20;
            VolumeControl<Button>(dialog, "previewVolume").PerformClick();
            Check(PreviewBuffer() != null, "A muted saved profile can audition a nonzero draft");
            number.Value = 37;
            Check(slider.Value == 37 && master.Checked && ghosts.Checked, "Raising the volume restores a nonzero value");
            save(dialog);
            CheckVolumeSettings(37, true, true, "Raising the volume in the same dialog");
            master.Checked = false;
            save(dialog);
            CheckVolumeSettings(37, false, true, "Turning off scene sounds");
            ghosts.Checked = false;
            save(dialog);
            CheckVolumeSettings(37, false, false, "Turning off ghost muting");
            master.Checked = true;
            save(dialog);
            CheckVolumeSettings(37, true, false, "Turning scene sounds back on");
            var sounds = VolumeSounds();
            var play = sounds.GetType().GetMethod("Play", VolumeFlags);
            var roster = Field<object>(pet, "companionRoster");
            var owner = roster.GetType().GetField("SoundOwner", VolumeFlags);
            var playing = typeof(PetWindow).GetField("playingSound", VolumeFlags);
            play.Invoke(sounds, new object[] { "snd_bell" });
            owner.SetValue(roster, pet);
            playing.SetValue(pet, true);
            var scene = PreviewBuffer();
            VolumeControl<Button>(dialog, "previewVolume").PerformClick();
            Check(scene != null && PreviewBuffer() != null && !Object.ReferenceEquals(scene, PreviewBuffer()) &&
                owner.GetValue(roster) == null && !Field<bool>(pet, "playingSound"),
                "A preview displaces a companion's audio without retaining its ownership");
            play.Invoke(sounds, new object[] { "snd_bell" });
            Check(Object.ReferenceEquals(scene, PreviewBuffer()), "An ordinary scene reclaims its original cached volume after audition");
            VolumeControl<Button>(dialog, "nav快捷键").PerformClick();
            Check(Object.ReferenceEquals(scene, PreviewBuffer()), "Closing the audition page never stops a subsequent scene");
            sounds.GetType().GetMethod("Stop", VolumeFlags).Invoke(sounds, null);
        });
        CloseTestCompanions();
        OpenTestCompanions();
        CheckVolumeSettings(37, true, false, "Restarting the desktop pets");
        UseGlobalSettings(delegate(Form dialog) {
            Check(VolumeControl<TrackBar>(dialog, "sceneVolumePercent").Value == 37 &&
                VolumeControl<NumericUpDown>(dialog, "sceneVolumeValue").Value == 37 &&
                VolumeControl<CheckBox>(dialog, "sceneSoundsEnabled").Checked &&
                !VolumeControl<CheckBox>(dialog, "muteGhostSounds").Checked,
                "Reopened controls show the saved volume and switch positions");
        });
        CloseTestCompanions();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
