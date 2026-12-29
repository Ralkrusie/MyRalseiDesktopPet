using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    // Exercise the release editor on the private desktop. Only the in-memory
    // delegates below can be called by the startup switch in this suite.
    internal static void TestStartupSettings(string report)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        const string executable = @"C:\桌宠 新版\Ralsei.exe";
        var assembly = typeof(PetWindow).Assembly;
        var startupType = assembly.GetType("RalseiPet.LoginStartup", true);
        var editorType = assembly.GetType("RalseiPet.ConfigEditor", true);
        string command = null, profile = Path.Combine(root, "pet.config.json");
        object approval = null;
        bool denyRequest = false;
        int writes = 0;
        Func<string,object> read = name => command;
        Func<string,object> readApproval = name => approval;
        Action<string,string> write = (name, value) => {
            writes++;
            command = value;
            if (denyRequest) approval = BitConverter.GetBytes(3);
        };
        Action<string> save = text => File.WriteAllText(profile, text);
        Func<Form> openEditor = delegate {
            var login = Activator.CreateInstance(startupType, flags, null,
                new object[] { executable, read, write, readApproval }, null);
            var form = (Form)Activator.CreateInstance(editorType, flags, null,
                new object[] { profile, File.ReadAllText(profile), save, PetConfig.Load(root), true, null, true, login }, null);
            form.Show();
            Pump(50);
            return form;
        };
        Func<Form, Control> startup = form => form.Controls.Find("loginStartup", true).Single();
        Func<Form, Button> help = form => form.Controls.Find("openStartupApps", true).OfType<Button>().SingleOrDefault();
        Action<Form, string> snapshot = (form, suffix) => {
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(Path.ChangeExtension(report, suffix), System.Drawing.Imaging.ImageFormat.Png);
            }
        };
        Func<Form, ComboBox> layer = form => (ComboBox)form.Controls.Find("desktopOnly", true).Single();
        Action<Form> apply = form => editorType.GetMethod("SaveDraft", flags).Invoke(form, null);
        // Simulate returning from Windows Settings without opening it on the real desktop.
        Action<Form> reactivate = form => typeof(Form).GetMethod("OnActivated", flags).Invoke(form, new object[] { EventArgs.Empty });
        Open();
        using (var form = openEditor())
        {
            var toggle = (CheckBox)startup(form);
            Check(toggle.Visible && toggle.Enabled && !toggle.Checked && help(form) == null && layer(form).SelectedIndex == 0,
                "New installations offer the ordinary startup switch without a trip to Windows Settings");
            snapshot(form, "first.png");
            toggle.Checked = true;
            layer(form).SelectedIndex = 1;
            form.Close();
        }
        Check(writes == 0 && !PetConfig.Load(root).desktopOnly, "Cancel discards both choices");
        using (var form = openEditor())
        {
            ((CheckBox)startup(form)).Checked = true;
            layer(form).SelectedIndex = 1;
            ((Button)form.Controls.Find("nav快捷键", true).Single()).PerformClick();
            Check(writes == 0, "Tab navigation does not register startup");
            apply(form);
            apply(form);
            Check(command == "\"" + executable + "\"" && writes == 1, "Saving twice registers the quoted path once");
            Check(PetConfig.Load(root).desktopOnly && !File.ReadAllText(profile).Contains("loginStartup"),
                "Only display preferences enter the portable profile");
        }
        using (var form = openEditor())
        {
            Check(((CheckBox)startup(form)).Checked && layer(form).SelectedIndex == 1, "Reopening reads each preference");
            snapshot(form, "png");
            ((CheckBox)startup(form)).Checked = false;
            apply(form);
            Check(command == null && writes == 2, "Disabling startup removes the entry");
        }
        const string old = @"""D:\旧目录\Ralsei.exe""";
        command = old;
        using (var form = openEditor())
        {
            var choice = (ComboBox)startup(form);
            layer(form).SelectedIndex = 0;
            apply(form);
            Check(choice.SelectedIndex == 0 && command == old && writes == 2, "Other edits leave the old directory alone");
            choice.SelectedIndex = 1;
            apply(form);
            Check(command == "\"" + executable + "\"" && writes == 3 && ((CheckBox)startup(form)).Checked,
                "Explicit migration replaces the old path and restores the regular switch");
        }
        command = @"""D:\Other.exe""";
        using (var form = openEditor())
            Check(!startup(form).Enabled && writes == 3, "Conflicting entries stay read-only");
        command = "\"" + executable + "\"";
        approval = BitConverter.GetBytes(3);
        using (var form = openEditor())
        {
            var toggle = (CheckBox)startup(form);
            var open = help(form);
            Check(toggle.Visible && toggle.Enabled && !toggle.Checked && toggle.AccessibleDescription.Contains("已禁用") &&
                open != null && open.Visible && open.Enabled && open.Text.Contains("启动应用") && open.Right < toggle.Left,
                "Windows-disabled startup keeps the switch next to a separate system shortcut");
            snapshot(form, "disabled.png");
            toggle.Checked = true;
            reactivate(form);
            Check(toggle.Checked && writes == 3, "A manual retry waits for Save and survives focus changes");
            apply(form);
            Check(writes == 4 && command == "\"" + executable + "\"" && !((CheckBox)startup(form)).Checked && help(form) != null,
                "A denied retry makes exactly one request and reflects the real OS state");
            Check(((Label)editorType.GetField("feedback", flags).GetValue(form)).Text.Contains("仍被禁用"),
                "Saving a denied request shows inline feedback instead of claiming success");
            snapshot(form, "denied.png");
            apply(form);
            Check(writes == 4, "Saving again without another explicit request never retries");
            var opacity = (NumericUpDown)form.Controls.Find("opacityPercent", true).Single();
            opacity.Value = 73;
            layer(form).SelectedIndex = 1;
            approval = BitConverter.GetBytes(2);
            reactivate(form);
            Check(((CheckBox)startup(form)).Checked && help(form) == null && writes == 4,
                "Returning after OS approval refreshes only the status and never writes startup");
            Check(!opacity.IsDisposed && opacity.Value == 73 && layer(form).SelectedIndex == 1,
                "Refreshing startup preserves unrelated uncommitted controls");
            ((CheckBox)startup(form)).Checked = false;
            reactivate(form);
            Check(!((CheckBox)startup(form)).Checked && writes == 4,
                "An unsaved startup change survives reactivation");
            ((CheckBox)startup(form)).Checked = true;
            approval = BitConverter.GetBytes(7);
            reactivate(form);
            Check(!((CheckBox)startup(form)).Checked && help(form) != null && writes == 4,
                "A subsequent Windows denial brings back help without replacing the switch");
            apply(form);
            Check(PetConfig.Load(root).opacityPercent == 73 && writes == 4, "Other preferences save while Windows approval stays untouched");
            ((Button)form.Controls.Find("nav快捷键", true).Single()).PerformClick();
            approval = null;
            command = old;
            reactivate(form);
            ((Button)form.Controls.Find("nav外观与声音", true).Single()).PerformClick();
            Check(((ComboBox)startup(form)).SelectedIndex == 0 && writes == 4,
                "Reactivation on another page updates the old-path choice without migration");
            ((ComboBox)startup(form)).SelectedIndex = 1;
            reactivate(form);
            Check(((ComboBox)startup(form)).SelectedIndex == 1 && command == old && writes == 4,
                "A pending manual path repair stays pending");
        }
        command = null;
        denyRequest = true;
        using (var form = openEditor())
        {
            ((CheckBox)startup(form)).Checked = true;
            apply(form);
            Check(writes == 5 && !((CheckBox)startup(form)).Checked && help(form) != null,
                "An immediate denial on first save leaves the switch in place and reveals help");
            ((CheckBox)startup(form)).Checked = true;
            approval = BitConverter.GetBytes(2);
            reactivate(form);
            apply(form);
            Check(writes == 5 && ((CheckBox)startup(form)).Checked && help(form) == null,
                "External approval of a pending retry restores the ordinary switch without rewriting the entry");
        }
        command = old;
        approval = BitConverter.GetBytes(3);
        using (var form = openEditor())
        {
            var choice = (ComboBox)startup(form);
            Check(choice.SelectedIndex == 0 && help(form) != null && writes == 5,
                "A blocked older installation is kept until an explicit path choice");
            choice.SelectedIndex = 1;
            apply(form);
            Check(command == "\"" + executable + "\"" && writes == 6 && !((CheckBox)startup(form)).Checked && help(form) != null,
                "A confirmed migration preserves Windows denial and exposes the switch");
        }
        pet.Close();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
