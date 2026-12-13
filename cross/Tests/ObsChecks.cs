using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RalseiPet;

internal static class ObsChecks
{
    static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }

    static string Capture(string display, HashSet<int> known, bool reset)
    {
        if (display == "live") return "{}";
        if (known.Add(7)) return $"{{\"display\":\"{display}\",\"reset\":{(reset ? "true" : "false")}}}";
        if (known.Add(8)) return reset ? "unexpected reset" : "{\"cached\":7}";
        return null;
    }

    static StreamReader Request(int port, string path)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)
        {
            ReceiveTimeout = 3000, SendTimeout = 3000
        };
        try
        {
            socket.Connect(IPAddress.Loopback, port);
            var stream = new NetworkStream(socket, ownsSocket: true);
            stream.Write(Encoding.ASCII.GetBytes($"GET {path} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\n\r\n"));
            return new StreamReader(stream, Encoding.UTF8);
        }
        catch { socket.Dispose(); throw; }
    }

    internal static void Run()
    {
        using var server = new ObsServer(Capture, port: 0);
        using (var page = Request(server.Port, "/"))
        {
            string response = page.ReadToEnd();
            Check(response.StartsWith("HTTP/1.1 200 OK") && response.Contains("Content-Type: text/html") &&
                response.Contains("new EventSource('/events' + location.search)"), "Missing embedded OBS page");
        }
        // Read through EOF. A null capture must end the stream and a new source must start with a fresh cache.
        foreach (string query in new[] { "?display=%32", "" })
        {
            using var stream = Request(server.Port, "/events" + query);
            string response = stream.ReadToEnd();
            string display = query.Length > 0 ? "2" : "";
            Check(response.StartsWith("HTTP/1.1 200 OK") && response.Contains("Content-Type: text/event-stream") &&
                response.Contains($"data: {{\"display\":\"{display}\",\"reset\":true}}\n") &&
                response.Contains("data: {\"cached\":7}\n"), "OBS display, initial reset or frame cache");
        }

        using var live = Request(server.Port, "/events?display=live");
        string line;
        do { line = live.ReadLine(); } while (line != null && !line.StartsWith("data: "));
        Check(line == "data: {}", "Missing live OBS frame");
        server.Dispose();
        try { live.ReadToEnd(); }
        catch (IOException ex) when (ex.InnerException is SocketException
            { SocketErrorCode: SocketError.ConnectionAborted or SocketError.ConnectionReset }) { }
        Console.WriteLine("OBS passed · embedded page, event stream, cache, reconnect and shutdown");
    }
}
