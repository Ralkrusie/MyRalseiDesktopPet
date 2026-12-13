using System;
using System.Collections.Generic;
using System.IO;
#if !NET
using System.Windows.Forms;
#endif

namespace RalseiPet
{
    internal sealed class MenuKey
    {
        internal const string Default = "Ctrl+Alt+R";
        static readonly string[] modifiers = { "Ctrl", "Alt", "Ctrl+Alt", "Ctrl+Shift", "Alt+Shift", "Ctrl+Alt+Shift" };
        static readonly uint[] masks = { 2, 1, 3, 6, 5, 7 };
        static readonly List<string> keys = BuildKeys();
        internal uint Mask, Key;

        static List<string> BuildKeys()
        {
            var options = new List<string>();
            for (char c = 'A'; c <= 'Z'; c++) options.Add(c.ToString());
            for (char c = '0'; c <= '9'; c++) options.Add(c.ToString());
            for (int i = 1; i <= 11; i++) options.Add("F" + i);
            return options;
        }

        internal static MenuKey Parse(string value)
        {
            MenuKey result;
            if (TryParse(value, out result)) return result;
            throw new InvalidDataException("快捷键格式无效。请选择组合键，例如 Ctrl+Alt+R。");
        }

        internal static bool TryParse(string value, out MenuKey result)
        {
            int split = value == null ? -1 : value.LastIndexOf('+');
            if (split > 0)
            {
                int group = Array.IndexOf(modifiers, value.Substring(0, split));
                string key = value.Substring(split + 1);
                if (group >= 0 && keys.Contains(key))
                {
                    // VK_F1 through VK_F11 are contiguous. Profile validation also runs without WinForms.
                    uint code = key.Length == 1 ? key[0] : 0x70u + UInt32.Parse(key.Substring(1)) - 1;
                    result = new MenuKey { Mask = masks[group], Key = code };
                    return true;
                }
            }
            result = null;
            return false;
        }

#if !NET
        internal static Control Editor(string value, Func<int,int> scale, Action<string> change)
        {
            var panel = new Panel { Width = scale(178) };
            var mods = new ComboBox { AccessibleName = "修饰键", DropDownStyle = ComboBoxStyle.DropDownList, Width = scale(115) };
            var key = new ComboBox { AccessibleName = "按键", DropDownStyle = ComboBoxStyle.DropDownList,
                Left = mods.Right + scale(4), Width = scale(59) };
            mods.Items.AddRange(modifiers);
            key.Items.AddRange(keys.ToArray());
            int split = value == null ? -1 : value.LastIndexOf('+');
            if (split > 0) { mods.SelectedItem = value.Substring(0,split); key.SelectedItem = value.Substring(split+1); }
            EventHandler changed = delegate {
                if (mods.SelectedIndex >= 0 && key.SelectedIndex >= 0) change(mods.Text + "+" + key.Text);
            };
            mods.SelectedIndexChanged += changed; key.SelectedIndexChanged += changed;
            panel.Height = key.Height;
            panel.Controls.AddRange(new Control[] { mods, key });
            return panel;
        }
#endif
    }
}
