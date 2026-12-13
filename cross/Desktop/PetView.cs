using System;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Size = System.Drawing.Size;

namespace RalseiPet;

internal sealed partial class PetView : Window
{
    readonly string stateFile;
    readonly string root;
    readonly bool injected;
    PetConfig config;
    PetSession pet;
    SpriteBank sprites;
    readonly PetEffects effects;
    double opacityFrom = 1, opacityTarget = 1, fadeAt;
    bool rightMenu;
    readonly DesktopPointer pointer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1d / 30) };
    readonly ClickTracker clicks = new();
    readonly SpriteView image = new();
    Point grab;
    Point? localCursor;
    bool through;
    internal PetSession Session => pet;
    double cornerSince = double.NaN;
    double Now => Main.clock.Elapsed.TotalSeconds;
    int DoubleClickMs => (int)(PlatformSettings?.GetDoubleTapTime(PointerType.Mouse).TotalMilliseconds ?? 500);
    int Zoom => State.scale;
    Rectangle Primary => Area(Screens.Primary);
    static Rectangle Area(Screen screen)
    {
        if (screen == null) return new Rectangle(0, 0, 1024, 768);
        PixelRect area = screen.WorkingArea;
        if (area.Width < 1 || area.Height < 1) area = screen.Bounds;
        return new Rectangle(area.X, area.Y, area.Width, area.Height);
    }

    Rectangle WorkAt(Point p) => Area(Screens.ScreenFromPoint(new PixelPoint(p.X, p.Y)) ?? Screens.Primary);

    public PetView(string root, PetConfig config, string stateFile, DesktopPointer input = null,
        PetView main = null, int slot = 0, PetState profile = null)
    {
        this.root = root;
        this.slot = slot;
        this.config = config;
        this.stateFile = stateFile;
        injected = input != null;
        var state = profile ?? (stateFile == null ? new PetState { scale = config.defaultScale, form = "white" }
            : PetState.Load(stateFile, config.defaultScale));
        group = main?.group ?? new Roster(this);
        pet = new PetSession(config, state, Primary, WorkAt, new Random(), main?.pet.Weather);
        sprites = main?.sprites ?? new SpriteBank(root, config);
        effects = new PetEffects(root);
        pointer = input ?? DesktopPointer.Open();

        Title = slot == 0 ? "Ralsei 桌宠" : "Ralsei 桌宠 · " + Label;
        SystemDecorations = SystemDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        CanResize = false;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = image;
        ContextMenu = new ContextMenu();
        ContextMenu.Opening += (_, e) =>
        {
            if (clicks.Pressed || group.Closing) e.Cancel = true;
            else PrepareMenu();
        };
        ContextMenu.AddHandler(KeyDownEvent, MenuKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ContextMenu.Closed += (_, _) =>
        {
            ContextMenu.Placement = PlacementMode.Pointer;
            ContextMenu.PlacementRect = null;
        };
        Opened += (_, _) =>
        {
            pointer.Attach(this, Hit, OpenMenu);
            if (slot != 0) return;
            group.Restore();
            Screens.Changed += OnScreensChanged;
            Refresh();
            timer.Start();
        };
        timer.Tick += (_, _) => Refresh();
        PointerPressed += Pressed;
        PointerMoved += Moved;
        PointerReleased += Released;
        PointerExited += (_, _) => localCursor = null;
        PointerCaptureLost += (_, _) =>
        {
            if (clicks.Pressed) Drop();
        };
        KeyDown += (_, e) =>
        {
            if (!e.Handled && e.Key == Key.Escape && e.Source == this && !ContextMenu.IsOpen) Stop();
        };
        Closing += (_, _) =>
        {
            if (slot == 0)
            {
                group.Close();
                editor?.Close();
            }
            timer.Stop();
            obs?.Dispose();
            obs = null;
            Screens.Changed -= OnScreensChanged;
            SetThrough(false);
            pointer.Dispose();
        };
        Closed += (_, _) =>
        {
            image.Show(null, default);
            effects.Dispose();
            if (slot == 0) sprites.Dispose();
            else group.Remove(this);
        };
        Draw(pet.Tick(0, null));
    }

    void OnScreensChanged(object sender, EventArgs e)
    {
        displays = null;
        RequestTrayRefresh();
        foreach (var v in group.Windows) v.pet.Resize(v.Zoom, Now);
        Refresh();
    }

    void Save() => group.Save();

    internal void CheckPlatform()
    {
        if (TryGetPlatformHandle() == null || image.Frame == null || Bounds.Width <= 0 || Bounds.Height <= 0)
            throw new InvalidOperationException("桌宠窗口尚未就绪。");
        if (!pointer.IsWaylandSession)
        {
            if (!pointer.TryGetPosition(out _, out _))
                throw new InvalidOperationException("无法读取全局鼠标位置。");
            SetThrough(true);
            if (!through) throw new InvalidOperationException("无法启用鼠标穿透。");
            SetThrough(false);
            if (through) throw new InvalidOperationException("无法恢复鼠标交互。");
        }
        Console.WriteLine($"Desktop ready · {TryGetPlatformHandle().HandleDescriptor}, {Screens.ScreenCount} screen(s), {ActualTransparencyLevel}");
    }

    void Stop()
    {
        group.Recover();
        SetThrough(false);
        cornerSince = double.NaN;
    }

    internal void Recall()
    {
        Stop();
        Rectangle area = Primary;
        pet.Place(new Point(area.Left + area.Width / 2, area.Top + area.Height / 2), Now);
        Refresh();
        Save();
    }

    void SetThrough(bool enabled)
    {
        if (through == enabled || !pointer.SupportsClickThrough) return;
        var native = TryGetPlatformHandle();
        if (native != null && pointer.TrySetClickThrough(native.Handle, native.HandleDescriptor, enabled))
            through = enabled;
    }

    // Keep an escape gesture independent of desktop support for tray icons.
    void CheckCorner(Point p, double now)
    {
        var screen = Screens.ScreenFromPoint(new PixelPoint(p.X, p.Y));
        if (screen == null || p.X >= screen.Bounds.X + 12 || p.Y >= screen.Bounds.Y + 12)
        {
            cornerSince = double.NaN;
            return;
        }
        if (double.IsNaN(cornerSince)) cornerSince = now;
        if (now - cornerSince >= 1) Stop();
    }

    void Refresh() => group.Tick();

    void Advance(double now, Point? cursor, FleetTarget target)
    {
        if (clicks.TakeSingle(now, DoubleClickMs)) pet.Click(now);
        if ((clicks.Pressed && !clicks.Dragged) || clicks.Pending) return;
        Draw(pet.Tick(now, (Ghost && !pet.Following) || PassingGame ? null : cursor ?? localCursor, target));
    }

    void ApplyMouse(double now, Point? cursor, bool hover)
    {
        bool pass = pet.Following && Main.State.fleetClickThrough;
        bool ink = cursor.HasValue && Hit(cursor.Value.X, cursor.Value.Y);
        SetThrough(!clicks.Pressed && cursor.HasValue && (pass || Ghost || PassingGame || !ink));
        bool needsMenu = OperatingSystem.IsWindows() && pass && through && !Ghost && !PassingGame;
        if (rightMenu != needsMenu)
        {
            rightMenu = needsMenu;
            if (!pointer.SetRightMenu(needsMenu))
                group.Warning = "右键穿透菜单不可用，可从托盘打开菜单。";
        }
        bool dim = Ghost || (pet.Following && (hover ||
            Main.State.syncMouse && config.interaction.dimWhileSyncFollowing));
        double target = config.DisplayAlpha(dim ? config.interaction.followHoverOpacityPercent : 100) / 255d;
        if (target != opacityTarget)
        {
            opacityFrom = image.Opacity;
            opacityTarget = target;
            fadeAt = now;
        }
        var duration = config.interaction.followHoverFadeSeconds;
        double t = Ghost || duration == 0 ? 1 : Math.Clamp((now - fadeAt) / duration, 0, 1);
        double opacity = opacityFrom + (target - opacityFrom) * t * t * (3 - 2 * t);
        image.Opacity = !pointer.SupportsClickThrough ? Math.Max(.1, opacity) : opacity;
    }

    void Draw(Pose pose)
    {
        Point origin = pet.Origin;
        var layout = pose.Action == null ? (Offset: Point.Empty, Mirrored: false) :
            sprites.Layout(pose.Action, State.form, origin, pet.Work, Zoom);
        var frame = sprites.Get(pose.Clip, pose.Image, pose.Mix, State.form, layout.Mirrored);
        (frame, layout.Offset) = effects.Update(config, pose, Now, Ghost, frame, layout.Offset, origin,
            pose.Clip == "watchHat" ? pet.Work : default, Zoom);
        // Without a native input mask, keep the window tight around the visible pixels.
        var crop = !pointer.SupportsClickThrough && !frame.Ink.IsEmpty
            ? frame.Ink : new Rectangle(0, 0, frame.Width, frame.Height);
        image.Show(frame, crop);
        Width = crop.Width * Zoom / DesktopScaling;
        Height = crop.Height * Zoom / DesktopScaling;
        var target = new PixelPoint(origin.X + layout.Offset.X + crop.X * Zoom,
            origin.Y + layout.Offset.Y + crop.Y * Zoom);
        if (Position != target) Position = target;
    }

    bool Hit(int x, int y)
    {
        var pos = Position;
        return image.Frame != null && image.Frame.ContainsInk(
            image.Crop.Left + (int)Math.Floor((x - pos.X) / (double)Zoom),
            image.Crop.Top + (int)Math.Floor((y - pos.Y) / (double)Zoom));
    }

    Point ScreenPoint(PointerEventArgs e)
    {
        // A borderless window's client origin is Position. Use the same desktop
        // units as Draw and Hit, including on Retina where RenderScaling differs.
        var p = e.GetPosition(this);
        return new Point(Position.X + (int)Math.Floor(p.X * DesktopScaling),
                         Position.Y + (int)Math.Floor(p.Y * DesktopScaling));
    }

    void Pressed(object sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Point p = ScreenPoint(e);
        if (!Hit(p.X, p.Y)) return;
        clicks.Begin(p, Now);
        grab = new Point(p.X - pet.Feet.X, p.Y - pet.Feet.Y);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    void Moved(object sender, PointerEventArgs e)
    {
        var p = ScreenPoint(e);
        localCursor = p;
        if (!clicks.Pressed) return;
        clicks.Move(p, new Size(8, 8));
        if (!clicks.Dragged) return;
        if (!pet.Dragging)
        {
            if (Joined) group.Leave(this);
            else if (!config.multiplayerEnabled) group.Stop(false);
        }
        pet.Drag(new Point(p.X - grab.X, p.Y - grab.Y), Now);
        Draw(pet.Tick(Now, null));
    }

    void Drop()
    {
        clicks.Clear();
        if (pet.Dragging) { pet.SetMode(Walking.Still, Now); Save(); }
    }

    void Released(object sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || !clicks.Pressed) return;
        var tolerance = PlatformSettings?.GetDoubleTapSize(PointerType.Mouse) ?? new Avalonia.Size(4, 4);
        var size = new Size((int)Math.Ceiling(tolerance.Width * DesktopScaling),
                            (int)Math.Ceiling(tolerance.Height * DesktopScaling));
        if (clicks.Dragged) Drop();
        else if (clicks.End(ScreenPoint(e), Now, DoubleClickMs, size))
        {
            pet.SwitchForm(Now);
            Save();
        }
        e.Pointer.Capture(null);
        e.Handled = true;
        Refresh();
    }

    sealed class SpriteView : Control
    {
        public SpriteFrame Frame { get; private set; }
        public Rectangle Crop { get; private set; }

        public SpriteView() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

        public void Show(SpriteFrame frame, Rectangle crop)
        {
            if (Frame == frame && Crop == crop) return;
            if (Frame != null) Frame.Viewers--;
            Frame = frame;
            if (frame != null) frame.Viewers++;
            Crop = crop;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (Frame == null) return;
            context.DrawImage(Frame.Bitmap, new Rect(Crop.X, Crop.Y, Crop.Width, Crop.Height), new Rect(Bounds.Size));
        }
    }
}
