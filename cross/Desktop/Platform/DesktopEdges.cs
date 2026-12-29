using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using static RalseiPet.WindowSupport;

namespace RalseiPet;

// Native window snapshots are ordered front to back and shared across the roster.
// Only geometry and identity are needed. No screenshots or window titles are read.
internal readonly record struct HostFrame(nint Id, int Owner, Rectangle Bounds, bool Hidden = false,
    bool Above = false, bool CanAttach = true);

internal interface IEdgeSource : IDisposable
{
    bool SupportsPin { get; }
    bool SupportsLayer => true;
    IReadOnlyList<HostFrame> Read();
    bool Above(HostFrame host, bool enabled);
    void Desktop(nint window, bool enabled);
}

internal sealed class DesktopEdges : IDisposable
{
    internal sealed class Binding
    {
        internal WindowSupport Win;
        internal HostFrame Host;
        internal bool Standing, Pinned, Original;
        internal double Fraction;
        internal bool Lit => Win != null ? Win.PinsWindow && Win.IsTopmost : Pinned && Host.Above;
        internal bool Matches(Binding other) => other != null && (Win != null ? Win.SameHost(other.Win) :
            other.Win == null && Host.Id == other.Host.Id && Host.Owner == other.Host.Owner);
        internal static Binding For(WindowSupport win) => win == null ? null : new() { Win = win, Standing = win.Standing };
    }

    readonly Func<Point, Rectangle> area;
    readonly Predicate<nint> ignore;
    readonly bool win;
    IEdgeSource source;
    IReadOnlyList<HostFrame> frames;
    double nextRead;
    internal bool Available => win || source != null;
    internal bool CanPin => win || source?.SupportsPin == true;
    internal bool CanLayer => win || source?.SupportsLayer == true;
    internal DesktopEdges(Func<Point, Rectangle> workAt, Predicate<nint> ignore, bool native, IEdgeSource test = null)
    {
        area = workAt;
        this.ignore = ignore;
        win = native && OperatingSystem.IsWindows();
        source = test;
        if (!native || win) return;
        try
        {
            if (OperatingSystem.IsMacOS()) source = new MacEdges();
            else if (OperatingSystem.IsLinux() && !DesktopPointer.WaylandSession &&
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) source = X11Edges.Open();
        }
        catch (Exception ex) when (Missing(ex)) { source = null; }
    }

    static bool Missing(Exception e) => e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;
    public void Dispose()
    {
        source?.Dispose();
        source = null;
        frames = null;
    }

    IReadOnlyList<HostFrame> Snapshot(double now)
    {
        if (source == null) return null;
        if (frames == null || now >= nextRead)
        {
            try { frames = source.Read(); }
            catch (Exception e) when (Missing(e)) { Dispose(); return null; }
            nextRead = now + .035;
        }
        return frames;
    }

    internal void Lower(nint handle, bool enabled)
    {
        if (source == null || handle == 0) return;
        try { source.Desktop(handle, enabled); }
        catch (Exception e) when (Missing(e)) { Dispose(); }
    }

    internal void Pin(Binding edge, bool enabled, Binding other)
    {
        if (edge == null || edge.Standing || edge.Pinned == enabled) return;
        if (edge.Win != null)
        {
            edge.Win.SetPinned(enabled, other?.Win);
            edge.Pinned = edge.Win.PinsWindow;
            return;
        }
        if (source == null) return;
        if (enabled)
        {
            edge.Original = other?.Original ?? edge.Host.Above;
            edge.Pinned = source.Above(edge.Host, true);
        }
        else
        {
            if (!edge.Original && other == null) source.Above(edge.Host, false);
            edge.Pinned = false;
        }
        nextRead = 0;
    }

    internal Binding Find(Point feet, Point release, int scale, double now)
    {
        if (win) return Binding.For(WindowSupport.Find(feet, release, scale, Drop(scale), ignore));
        return Search(feet, release, scale, false, now);
    }

    internal Binding Land(Point feet, int nextY, int scale, double now, out int landing)
    {
        if (win) return Binding.For(FindLanding(feet, nextY, scale, ignore, out landing));
        var hit = Search(feet, new Point(feet.X, nextY), scale, true, now);
        landing = hit?.Host.Bounds.Top ?? nextY;
        return hit;
    }

    static int Drop(int scale) => (AssetBank.Ground - 7) * scale;

    Binding Search(Point feet, Point target, int scale, bool landing, double now)
    {
        var windows = Snapshot(now);
        if (windows == null) return null;
        var body = new Rectangle(feet.X - AssetBank.Center * scale, feet.Y - AssetBank.Ground * scale,
            AssetBank.BodyWidth * scale, AssetBank.Ground * scale);
        int margin = Math.Max(20, 6 * scale), best = int.MaxValue;
        Binding result = null;
        for (int i = 0; i < windows.Count; i++)
        {
            var host = windows[i];
            var box = host.Bounds;
            if (host.Hidden || !host.CanAttach || box.Width < 1 || box.Height < 1 || ignore(host.Id)) continue;
            int score, x;
            if (landing)
            {
                if (box.Top < feet.Y || box.Top > target.Y || feet.X < box.Left || feet.X >= box.Right) continue;
                x = feet.X;
                score = box.Top - feet.Y;
            }
            else
            {
                score = Math.Abs(box.Top - target.Y);
                bool pointer = score <= margin && target.X >= box.Left && target.X < box.Right;
                bool near = box.Top >= body.Top - margin && box.Top <= feet.Y + margin &&
                    box.Left < body.Right && box.Right > body.Left;
                if (!pointer && !near) continue;
                x = Math.Clamp(near ? feet.X : target.X, box.Left, box.Right - 1);
                if (!pointer) score = margin + 1 + Math.Abs(feet.Y - Drop(scale) - box.Top) + Math.Abs(x - feet.X);
                if (!Exposed(windows, i, pointer ? target.X : x)) continue;
            }
            if (score >= best) continue;
            var candidate = new Binding { Host = host, Standing = landing, Fraction = (x - box.Left) / (double)box.Width };
            if (!Place(candidate, scale, out var location) || !Exposed(windows, i, location.X)) continue;
            best = score;
            result = candidate;
        }
        return result;
    }

    internal bool TrySlide(Binding edge, int x, int scale, double now, out Point feet, bool clamp = false)
    {
        if (edge.Win != null) return edge.Win.TrySlide(x, scale, Drop(scale), ignore, out feet, clamp);
        feet = default;
        if (edge.Standing) return false;
        var windows = Snapshot(now);
        if (windows == null) return false;
        for (int i = 0; i < windows.Count; i++)
        {
            var host = windows[i];
            if (host.Id != edge.Host.Id || host.Owner != edge.Host.Owner) continue;
            var box = host.Bounds;
            if (host.Hidden || !host.CanAttach || box.Width <= 0) return false;
            if (clamp) x = Math.Clamp(x, box.Left, box.Right - 1);
            else if (x < box.Left || x >= box.Right || !Exposed(windows, i, x)) return false;
            edge.Host = host;
            if (!PlaceAt(edge, x, scale, out feet) || !Exposed(windows, i, feet.X)) return false;
            // Keep the original pin and remember the clamped position on resize.
            edge.Fraction = (feet.X - box.Left) / (double)box.Width;
            return true;
        }
        return false;
    }

    internal AnchorState Track(Binding edge, int scale, double now, bool exposure, out Point feet)
    {
        if (edge.Win != null) return edge.Win.GetAnchor(scale, Drop(scale), exposure, ignore, out feet);
        feet = default;
        var windows = Snapshot(now);
        if (windows == null) return source == null ? AnchorState.Closed : AnchorState.Unavailable;
        for (int i = 0; i < windows.Count; i++)
        {
            var host = windows[i];
            if (host.Id != edge.Host.Id || host.Owner != edge.Host.Owner) continue;
            edge.Host = host;
            if (host.Hidden) return AnchorState.Hidden;
            return Place(edge, scale, out feet) && (!exposure || Exposed(windows, i, feet.X)) ?
                AnchorState.Visible : AnchorState.Unavailable;
        }
        return AnchorState.Closed;
    }

    bool Exposed(IReadOnlyList<HostFrame> windows, int index, int x)
    {
        var box = windows[index].Bounds;
        int y = Math.Min(box.Bottom - 1, box.Top + 1);
        for (int i = 0; i < index; ++i)
            if (!windows[i].Hidden && windows[i].Bounds.Contains(x, y) && !ignore(windows[i].Id)) return false;
        return true;
    }

    bool Place(Binding edge, int scale, out Point feet)
    {
        var r = edge.Host.Bounds;
        feet = default;
        if (r.Width <= 0 || r.Height <= 0) return false;
        int x = Math.Min(r.Right - 1, r.Left + (int)Math.Round(r.Width * edge.Fraction));
        return PlaceAt(edge, x, scale, out feet);
    }

    bool PlaceAt(Binding edge, int x, int scale, out Point feet)
    {
        var r = edge.Host.Bounds;
        feet = default;
        if (r.Height <= 0) return false;
        var contact = new Point(x, r.Top);
        var work = area(contact);
        if (!work.Contains(contact)) return false;
        if (edge.Standing)
        {
            feet = contact;
            return Walking.Fit(contact, work, scale) == contact;
        }
        int y = Math.Max(r.Top + Drop(scale), work.Top + AssetBank.Ground * scale);
        if (y + scale > work.Bottom) return false;
        int left = AssetBank.Center * scale, right = 22 * scale;
        int min = Math.Max(work.Left + left, r.Left), max = Math.Min(work.Right - right, r.Right - 1);
        if (min > max) return false;
        if (Math.Max(min, r.Left + left) <= Math.Min(max, r.Right - right))
        {
            min = Math.Max(min, r.Left + left);
            max = Math.Min(max, r.Right - right);
        }
        feet = new Point(Math.Clamp(x, min, max), y);
        return true;
    }
}
