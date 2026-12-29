using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow
    {
        internal const int EnableObsMessage = 0x8103;
        internal bool StartObsForSession;
        ObsOverlay obsOverlay;

        internal void EnableObs()
        {
            if (obsOverlay != null) return;
            try { obsOverlay = new ObsOverlay(this); }
            catch (SocketException ex)
            {
                MessageBox.Show(this, "无法启动 OBS 浏览器源 " + ObsOverlay.Url + "\n" + ex.Message, WindowTitle);
            }
        }

        internal string ObsDisplayName { get { return saved.obsDisplayName ?? ""; } }

        internal static List<KeyValuePair<string,string>> ObsDisplayChoices(string selected)
        {
            var choices = new List<KeyValuePair<string,string>>();
            choices.Add(new KeyValuePair<string,string>("", "使用系统主屏（自动）"));
            bool found = string.IsNullOrEmpty(selected);
            foreach (Screen screen in Screen.AllScreens)
            {
                string name = screen.DeviceName;
                string label = name.StartsWith(@"\\.\", StringComparison.Ordinal) ? name.Substring(4) : name;
                Rectangle bounds = screen.Bounds;
                choices.Add(new KeyValuePair<string,string>(name, label + " · " + bounds.Width + " × " + bounds.Height +
                    (screen.Primary ? "（系统主屏）" : "")));
                found |= string.Equals(selected, name, StringComparison.OrdinalIgnoreCase);
            }
            if (!found) choices.Add(new KeyValuePair<string,string>(selected, selected + "（未连接）"));
            return choices;
        }

        ToolStripMenuItem BuildObsDisplayMenu()
        {
            PetWindow primary = companionRoster.PrimaryCompanion;
            var group = new ToolStripMenuItem("OBS 采集显示器") { Name = "obsDisplay" };
            // A placeholder makes the submenu openable before the first enumeration.
            group.DropDownItems.Add("使用系统主屏");
            group.DropDownOpening += delegate
            {
                ClearMenu(group);
                string selected = primary.ObsDisplayName;
                foreach (var choice in ObsDisplayChoices(selected))
                {
                    string name = choice.Key;
                    bool active = string.Equals(selected, name, StringComparison.OrdinalIgnoreCase);
                    group.DropDownItems.Add(new ToolStripMenuItem(choice.Value, null, delegate {
                        try { primary.SaveObsDisplay(name); }
                        catch (IOException ex) { MessageBox.Show(primary, ex.Message, "无法保存采集显示器"); }
                        catch (UnauthorizedAccessException ex) { MessageBox.Show(primary, ex.Message, "无法保存采集显示器"); }
                    }) { Checked = active });
                    if (name.Length == 0) group.DropDownItems.Add(new ToolStripSeparator());
                }
            };
            return group;
        }

        internal void SaveObsDisplay(string name)
        {
            if (name == ObsDisplayName) return;
            string previous = saved.obsDisplayName;
            saved.obsDisplayName = string.IsNullOrEmpty(name) ? null : name;
            try { WriteState(); }
            catch { saved.obsDisplayName = previous; throw; }
        }

        internal static Rectangle ObsDisplayBounds(string urlDisplay, string selected)
        {
            // An explicit URL stays pinned even when another source follows the menu.
            string name = string.IsNullOrEmpty(urlDisplay) ? selected : @"\\.\DISPLAY" + urlDisplay;
            if (string.IsNullOrEmpty(name)) return Screen.PrimaryScreen.Bounds;
            foreach (Screen screen in Screen.AllScreens)
                if (string.Equals(screen.DeviceName, name, StringComparison.OrdinalIgnoreCase)) return screen.Bounds;
            return Rectangle.Empty;
        }

        internal ObsSnapshot CaptureObs(string display, HashSet<int> known)
        {
            Rectangle monitor = ObsDisplayBounds(display, saved.obsDisplayName);
            var snapshot = new ObsSnapshot(monitor, known);
            foreach (PetWindow pet in Companions)
            {
                if (!pet.Visible || pet.closing || pet.WindowState == FormWindowState.Minimized) continue;
                Surface surface;
                if (pet.shownKey != null && pet.surfaces.TryGetValue(pet.shownKey, out surface))
                    snapshot.Add(pet.Handle, surface, pet.Location, pet.shownAlpha);
                if (pet.flyingHat != null) pet.flyingHat.AddObsSprite(snapshot);
                if (pet.scarfNotice != null) pet.scarfNotice.AddObsSprite(snapshot);
            }
            snapshot.OrderByDesktop();
            return snapshot;
        }
    }

    // Capture on the UI thread so each frame, position and effective alpha agree.
    internal sealed class ObsSnapshot
    {
        readonly Rectangle monitor;
        readonly HashSet<int> known;
        readonly Dictionary<IntPtr, object> windows = new Dictionary<IntPtr, object>();
        readonly List<object> sprites = new List<object>();
        readonly Dictionary<string, string> images = new Dictionary<string, string>();

        internal ObsSnapshot(Rectangle monitor, HashSet<int> known)
        {
            this.monitor = monitor;
            this.known = known;
        }

        internal void Add(IntPtr window, Surface surface, Point position, byte alpha)
        {
            Size size = surface.PixelSize;
            if (alpha == 0 || !monitor.IntersectsWith(new Rectangle(position, size))) return;
            int id = surface.FrameId;
            if (known.Add(id)) images.Add(id.ToString(), surface.ObsPng());
            var sprite = new { id, x = position.X - monitor.X, y = position.Y - monitor.Y,
                w = size.Width, h = size.Height, alpha };
            sprites.Add(sprite);
            windows.Add(window, sprite);
        }

        internal void OrderByDesktop()
        {
            if (sprites.Count < 2) return;
            var ordered = new List<object>(sprites.Count);
            Native.EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
            {
                object sprite;
                if (windows.TryGetValue(hwnd, out sprite)) ordered.Add(sprite);
                return ordered.Count < sprites.Count;
            }, IntPtr.Zero);
            if (ordered.Count != sprites.Count) return;
            ordered.Reverse();
            sprites.Clear();
            sprites.AddRange(ordered);
        }

        internal string Encode(bool reset)
        {
            return Json.Encode(new { reset, width = monitor.Width, height = monitor.Height, sprites, images });
        }
    }

    internal sealed class ObsOverlay : IDisposable
    {
        internal const string Url = ObsServer.Url;
        readonly ObsServer server;

        internal ObsOverlay(PetWindow pet)
        {
            server = new ObsServer((display, known, reset) =>
            {
                if (!pet.IsHandleCreated) return null;
                var snapshot = (ObsSnapshot)pet.Invoke(new Func<ObsSnapshot>(() => pet.CaptureObs(display, known)));
                return snapshot.Encode(reset);
            });
        }

        public void Dispose() { server.Dispose(); }
    }
}
