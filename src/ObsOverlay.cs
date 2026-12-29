using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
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

    // This read-only loopback source runs only when requested. A TCP listener
    // avoids requiring an administrator to reserve a Windows HTTP.sys URL.
    internal sealed class ObsOverlay : IDisposable
    {
        const int Port = 17645;
        internal const string Url = "http://127.0.0.1:17645/";
        readonly PetWindow pet;
        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, Port);
        readonly byte[] page;
        volatile bool stopped;
        readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();

        internal ObsOverlay(PetWindow pet)
        {
            this.pet = pet;
            using (Stream stream = typeof(ObsOverlay).Assembly.GetManifestResourceStream("RalseiPet.obs.html"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                page = Encoding.UTF8.GetBytes(reader.ReadToEnd());
            listener.ExclusiveAddressUse = true;
            listener.Start(8);
            new Thread(Accept) { IsBackground = true, Name = "OBS browser source" }.Start();
        }

        void Accept()
        {
            try
            {
                while (!stopped)
                {
                    TcpClient client = listener.AcceptTcpClient();
                    lock (clients)
                    {
                        if (stopped || clients.Count >= 8) { client.Close(); continue; }
                        clients.Add(client);
                    }
                    ThreadPool.QueueUserWorkItem(delegate { Serve(client); });
                }
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        void Serve(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = client.SendTimeout = 1500;
                    using (NetworkStream stream = client.GetStream())
                    {
                        var buffer = new byte[8192];
                        int count = 0;
                        string headers;
                        do
                        {
                            int read = stream.Read(buffer, count, buffer.Length - count);
                            if (read == 0) return;
                            count += read;
                            headers = Encoding.ASCII.GetString(buffer, 0, count);
                            if (headers.Contains("\r\n\r\n")) break;
                            if (count == buffer.Length) return;
                        } while (!stopped);
                        string[] lines = headers.Split(new[] { "\r\n" }, StringSplitOptions.None);
                        string[] request = lines[0].Split(' ');
                        // Accept only this origin, even after a DNS rebind.
                        if (request.Length != 3 || request[0] != "GET" ||
                            !Array.Exists(lines, line => string.Equals(line, "Host: 127.0.0.1:" + Port, StringComparison.OrdinalIgnoreCase))) return;
                        string[] route = request[1].Split(new[] { '?' }, 2);
                        byte[] body = page;
                        string type = "text/html; charset=utf-8";
                        string status = "200 OK";
                        if (route[0] == "/events")
                        {
                            var query = System.Web.HttpUtility.ParseQueryString(route.Length > 1 ? route[1] : "");
                            StreamFrames(stream, query["display"]);
                            return;
                        }
                        else if (route[0] != "/") { status = "404 Not Found"; body = new byte[0]; }
                        byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: " + type +
                            "\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\nCross-Origin-Resource-Policy: same-origin\r\nConnection: close\r\n\r\n");
                        stream.Write(head, 0, head.Length);
                        stream.Write(body, 0, body.Length);
                    }
                }
            }
            catch (IOException) { }
            catch (SocketException) { }
            catch (InvalidOperationException) { } // Window closed while a request was in flight.
            catch (System.ComponentModel.InvalidAsynchronousStateException) { }
            finally { lock (clients) clients.Remove(client); }
        }

        void StreamFrames(NetworkStream stream, string display)
        {
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.NewLine = "\r\n";
                writer.WriteLine("HTTP/1.1 200 OK");
                writer.WriteLine("Content-Type: text/event-stream");
                writer.WriteLine("Cache-Control: no-store");
                writer.WriteLine("Cross-Origin-Resource-Policy: same-origin");
                writer.WriteLine("Connection: close");
                writer.WriteLine();
                writer.WriteLine("retry: 500\n");
                writer.Flush();
                var known = new HashSet<int>();
                string previous = null;
                int quietFrames = 0;
                while (!stopped && pet.IsHandleCreated)
                {
                    bool reset = previous == null || known.Count > 256;
                    if (reset) known.Clear();
                    var snapshot = (ObsSnapshot)pet.Invoke(new Func<ObsSnapshot>(() => pet.CaptureObs(display, known)));
                    string state = snapshot.Encode(reset);
                    if (state != previous || ++quietFrames >= 60)
                    {
                        writer.WriteLine(state == previous ? ": heartbeat\n" : "data: " + state + "\n");
                        writer.Flush();
                        previous = state;
                        quietFrames = 0;
                    }
                    Thread.Sleep(16);
                }
            }
        }

        public void Dispose()
        {
            stopped = true;
            listener.Stop();
            lock (clients)
                foreach (var client in clients) client.Close();
        }
    }
}
