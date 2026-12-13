using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace RalseiPet
{
    // This read-only loopback source runs only when requested. A TCP listener
    // avoids requiring an administrator to reserve a Windows HTTP.sys URL.
    internal sealed class ObsServer : IDisposable
    {
        internal int Port { get; private set; }
        internal const string Url = "http://127.0.0.1:17645/";
        readonly Func<string, HashSet<int>, bool, string> capture;
        readonly TcpListener listener;
        readonly byte[] page;
        volatile bool stopped;
        readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();

        // Each connection owns its image cache. Return null when its UI is gone.
        internal ObsServer(Func<string, HashSet<int>, bool, string> capture, int port = 17645)
        {
            this.capture = capture;
            using (Stream stream = typeof(ObsServer).Assembly.GetManifestResourceStream("RalseiPet.obs.html"))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
                page = Encoding.UTF8.GetBytes(reader.ReadToEnd());
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.ExclusiveAddressUse = true;
            listener.Start(8);
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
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
            catch (OperationCanceledException) { } // Dispatcher shutdown.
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
                while (!stopped)
                {
                    bool reset = previous == null || known.Count > 256;
                    if (reset) known.Clear();
                    string state = capture(display, known, reset);
                    if (state == null) break;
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
