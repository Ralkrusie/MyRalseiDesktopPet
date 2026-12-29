using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace RalseiPet;

// A separate XCB connection keeps window enumeration off Avalonia's event queue.
// BadWindow is a normal race when a client closes. Replies are checked and freed.
internal sealed class X11Edges : IEdgeSource
{
    const string Xcb = "libxcb.so.1";
    [StructLayout(LayoutKind.Sequential)]
    struct Iterator { public nint Data; public int Remaining, Index; }
    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public byte Type, Format;
        public ushort Sequence;
        public uint Window, Atom, Action, First, Second, Source, Reserved;
    }

    [DllImport(Xcb)] static extern nint xcb_connect(nint display, out int screen);
    [DllImport(Xcb)] static extern void xcb_disconnect(nint connection);
    [DllImport(Xcb)] static extern int xcb_connection_has_error(nint connection);
    [DllImport(Xcb)] static extern nint xcb_get_setup(nint connection);
    [DllImport(Xcb)] static extern Iterator xcb_setup_roots_iterator(nint setup);
    [DllImport(Xcb)] static extern void xcb_screen_next(ref Iterator screens);
    [DllImport(Xcb)] static extern uint xcb_intern_atom(nint c, byte existing, ushort length, string name);
    [DllImport(Xcb)] static extern uint xcb_get_property(nint c, byte delete, uint window, uint property,
        uint type, uint offset, uint length);
    [DllImport(Xcb)] static extern uint xcb_get_geometry(nint c, uint drawable);
    [DllImport(Xcb)] static extern uint xcb_get_window_attributes(nint c, uint window);
    [DllImport(Xcb)] static extern uint xcb_translate_coordinates(nint c, uint from, uint to, short x, short y);
    [DllImport(Xcb)] static extern nint xcb_wait_for_reply(nint c, uint sequence, out nint error);
    [DllImport(Xcb)] static extern uint xcb_send_event(nint c, byte propagate, uint target, uint mask, ref Message data);
    [DllImport(Xcb)] static extern int xcb_flush(nint c);
    [DllImport("libc")] static extern void free(nint memory);

    readonly nint connection;
    readonly uint root;
    readonly Dictionary<string, uint> atoms = new();
    readonly record struct Query(uint Window, uint Owner, uint Box, uint Origin, uint Attributes, uint Type, uint State, uint Margins);

    internal static X11Edges Open()
    {
        nint c = xcb_connect(0, out int screen);
        if (c == 0) return null;
        try
        {
            if (xcb_connection_has_error(c) == 0)
            {
                var screens = xcb_setup_roots_iterator(xcb_get_setup(c));
                while (screens.Remaining > 0 && screen-- > 0) xcb_screen_next(ref screens);
                if (screens.Remaining > 0 && screens.Data != 0)
                {
                    var edges = new X11Edges(c, (uint)Marshal.ReadInt32(screens.Data));
                    if (edges.canRead) return edges;
                }
            }
        }
        catch { xcb_disconnect(c); throw; }
        xcb_disconnect(c);
        return null;
    }

    X11Edges(nint connection, uint root)
    {
        this.connection = connection;
        this.root = root;
        foreach (string name in new[] { "SUPPORTED", "CLIENT_LIST_STACKING", "WM_PID", "WM_WINDOW_TYPE", "WM_WINDOW_TYPE_NORMAL",
            "WM_WINDOW_TYPE_DIALOG", "WM_STATE", "WM_STATE_ABOVE", "WM_STATE_BELOW", "WM_STATE_HIDDEN", "FRAME_EXTENTS" })
        {
            string key = "_NET_" + name;
            uint cookie = xcb_intern_atom(connection, 0, (ushort)key.Length, key);
            using var reply = Wait(cookie);
            atoms[name] = reply.Card(8);
        }
        using var supported = Wait(Property(root, "SUPPORTED", 4096));
        canRead = supported.Has(atoms["CLIENT_LIST_STACKING"]);
        SupportsPin = supported.Has(atoms["WM_STATE"]) && supported.Has(atoms["WM_STATE_ABOVE"]);
        SupportsLayer = supported.Has(atoms["WM_STATE"]) && supported.Has(atoms["WM_STATE_BELOW"]);
    }

    readonly struct Reply(nint data) : IDisposable
    {
        internal bool Valid => data != 0;
        internal uint Card(int offset) => data == 0 ? 0 : (uint)Marshal.ReadInt32(data, offset);
        internal int Short(int offset) => data == 0 ? 0 : Marshal.ReadInt16(data, offset);
        internal int Byte(int offset) => data == 0 ? 0 : Marshal.ReadByte(data, offset);
        internal int Count => Byte(1) == 32 ? (int)Math.Min(Card(4), Card(16)) : 0;
        internal uint Item(int index) => index < Count ? Card(32 + 4 * index) : 0;
        internal bool Has(uint value)
        {
            for (int i = 0; i < Count; ++i) if (Item(i) == value) return true;
            return false;
        }
        public void Dispose() { if (data != 0) free(data); }
    }

    Reply Wait(uint cookie)
    {
        var ptr = xcb_wait_for_reply(connection, cookie, out nint error);
        if (error != 0) free(error);
        return new Reply(ptr);
    }
    uint Property(uint window, string name, uint count = 32) =>
        xcb_get_property(connection, 0, window, atoms[name], 0, 0, count);

    readonly bool canRead;
    public bool SupportsPin { get; }
    public bool SupportsLayer { get; }
    public IReadOnlyList<HostFrame> Read()
    {
        if (xcb_connection_has_error(connection) != 0) return null;
        using var list = Wait(Property(root, "CLIENT_LIST_STACKING", 4096));
        if (!list.Valid || list.Byte(1) != 32) return null;
        var pending = new List<Query>(list.Count);
        // Batch the entire sample before reading replies, including closed clients.
        for (int i = list.Count - 1; i >= 0; i--)
        {
            uint id = list.Item(i);
            pending.Add(new(id, Property(id, "WM_PID", 1), xcb_get_geometry(connection, id),
                xcb_translate_coordinates(connection, id, root, 0, 0), xcb_get_window_attributes(connection, id),
                Property(id, "WM_WINDOW_TYPE"), Property(id, "WM_STATE"), Property(id, "FRAME_EXTENTS", 4)));
        }
        var result = new List<HostFrame>(pending.Count);
        foreach (var q in pending)
        {
            using var pid = Wait(q.Owner);
            using var box = Wait(q.Box);
            using var origin = Wait(q.Origin);
            using var attributes = Wait(q.Attributes);
            using var type = Wait(q.Type);
            using var state = Wait(q.State);
            using var margins = Wait(q.Margins);
            int owner = (int)pid.Item(0);
            if (owner == Environment.ProcessId || !box.Valid || !origin.Valid || !attributes.Valid) continue;
            bool normal = type.Count == 0 || type.Has(atoms["WM_WINDOW_TYPE_NORMAL"]) || type.Has(atoms["WM_WINDOW_TYPE_DIALOG"]);
            int Pad(int n) => (int)Math.Min(512u, margins.Item(n));
            var rect = new Rectangle(origin.Short(12) - Pad(0), origin.Short(14) - Pad(2),
                (ushort)box.Short(16) + Pad(0) + Pad(1), (ushort)box.Short(18) + Pad(2) + Pad(3));
            bool hidden = attributes.Byte(26) != 2 || state.Has(atoms["WM_STATE_HIDDEN"]);
            result.Add(new HostFrame((nint)q.Window, owner, rect, hidden, state.Has(atoms["WM_STATE_ABOVE"]), normal));
        }
        return result;
    }

    bool State(nint window, string name, bool enabled)
    {
        if (window == 0 || xcb_connection_has_error(connection) != 0) return false;
        var msg = new Message { Type = 33, Format = 32, Window = (uint)window, Atom = atoms["WM_STATE"],
            Action = enabled ? 1u : 0u, First = atoms[name], Source = 1 };
        xcb_send_event(connection, 0, root, (1u << 20) | (1u << 19), ref msg);
        return xcb_flush(connection) > 0;
    }

    public bool Above(HostFrame host, bool enabled)
    {
        if (!SupportsPin) return false;
        using var pid = Wait(Property((uint)host.Id, "WM_PID", 1));
        return pid.Valid && (int)pid.Item(0) == host.Owner && State(host.Id, "WM_STATE_ABOVE", enabled);
    }

    public void Desktop(nint window, bool enabled)
    {
        if (SupportsLayer) State(window, "WM_STATE_BELOW", enabled);
    }
    public void Dispose() => xcb_disconnect(connection);
}
