using System;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace RalseiPet;

internal sealed partial class PetView : Window
{
    readonly string stateFile;
    readonly string root;
    readonly bool injected;
    PetConfig config;
    PetSession pet;
    SpriteBank sprites;
    SpriteFrame rainbowBody;
    readonly PetEffects effects;
    double opacityFrom = 1, opacityTarget = 1, fadeAt;
    bool rightMenu;
    readonly DesktopPointer pointer;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly FrameClock timer;
    Screen lastScreen;
    Point? menuPointer;
    bool cursorOnInk;
    readonly ClickTracker clicks = new();
    internal bool PendingClick => clicks.Pending;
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

    Screen ScreenAt(Point p)
    {
        var point = new PixelPoint(p.X, p.Y);
        if (lastScreen == null || !lastScreen.Bounds.Contains(point))
            lastScreen = Screens.ScreenFromPoint(point);
        return lastScreen;
    }

    Rectangle WorkAt(Point p) => Area(ScreenAt(p) ?? Screens.Primary);

    public PetView(string root, PetConfig config, string stateFile, DesktopPointer input = null,
        PetView main = null, int slot = 0, PetState profile = null)
    {
        this.root = root;
        this.slot = slot;
        this.config = config;
        this.stateFile = stateFile;
        injected = input != null;
        var state = profile ?? (stateFile == null ? new PetState(config)
            : PetState.Load(stateFile, config));
        group = main?.group ?? new Roster(this);
        pet = new PetSession(config, state, Primary, WorkAt, new Random(), main?.pet.Weather);
        pet.OnManualScene = RememberScene;
        sprites = main?.sprites ?? new SpriteBank(root, config);
        effects = new PetEffects(root);
        windowSound = new SceneAudio(root);
        pointer = input ?? DesktopPointer.Open();

        Title = slot == 0 ? "Ralsei 桌宠" : "Ralsei 桌宠 · " + Label;
        SystemDecorations = SystemDecorations.None;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        CanResize = false;
        Topmost = !OnDesktop;
        ShowActivated = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = image;
        ContextMenu = new ContextMenu();
        ContextMenu.Opening += (_, e) =>
        {
            if (clicks.Pressed || group.Closing || pet.Switching || positionOnlyPress) e.Cancel = true;
            else if (!openingFromCommand) PrepareMenu();
        };
        ContextMenu.AddHandler(KeyDownEvent, MenuKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ContextMenu.Opened += (_, _) =>
        {
            pet.MenuOpen = true;
            menuPointer = Main.pointer.TryGetPosition(out int x, out int y) ? new Point(x, y) : null;
        };
        ContextMenu.Closed += (_, _) =>
        {
            menuPointer = null;
            pet.MenuOpen = false;
            // Finish routing the selection first. A closed popup must not hold
            // command closures that reference former companions.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ContextMenu.IsOpen) return;
                ContextMenu.Items.Clear();
                timerMenu = null;
                sceneMarks.Clear();
                favorites = null;
            });
            ContextMenu.Placement = PlacementMode.Pointer;
            ContextMenu.PlacementRect = null;
        };
        if (slot == 0) timer = new FrameClock(Refresh);
        Opened += (_, _) =>
        {
            pointer.Attach(this, CanRouteRightClick, OpenMenu);
            StartLayer();
            if (slot != 0) return;
            group.Restore();
            Screens.Changed += OnScreensChanged;
            Refresh();
            timer.Start(this);
        };
        PointerPressed += Pressed;
        PointerMoved += Moved;
        // The source control requests a context menu before release bubbles to the window.
        AddHandler(PointerReleasedEvent, Released, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerExited += (_, _) => localCursor = null;
        PointerCaptureLost += (_, e) =>
        {
            if (e.Pointer == grabbedPointer && clicks.Pressed) Drop();
        };
        KeyDown += (_, e) =>
        {
            if (!e.Handled && e.Key == Key.Escape && !ContextMenu.IsOpen)
            {
                if (scarf.Pulling) { CancelGesture(); e.Handled = true; }
                else if (e.Source == this) Stop();
            }
        };
        Closing += (_, _) =>
        {
            ResetWindowPose();
            EndLayer();
            windowSound.Dispose();
            noticeFrame?.Dispose();
            if (slot == 0)
            {
                group.Close();
                editor?.Close();
            }
            gallery?.Close();
            CancelGesture();
            timer?.Dispose();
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
            rainbowBody?.Dispose();
            rainbowKnot?.Dispose();
            if (slot == 0) sprites.Dispose();
            else group.Remove(this);
        };
        Draw(pet.Tick(0, null));
    }

    void OnScreensChanged(object sender, EventArgs e)
    {
        displays = null;
        RequestTrayRefresh();
        foreach (var v in group.Windows)
        {
            v.lastScreen = null;
            v.pet.Resize(v.Zoom, Now);
        }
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
        cornerSince = double.NaN;
    }

    internal void Recall()
    {
        Stop();
        ResetWindowPose();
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
        var screen = ScreenAt(p);
        if (screen == null || p.X >= screen.Bounds.X + 12 || p.Y >= screen.Bounds.Y + 12)
        {
            cornerSince = double.NaN;
            return;
        }
        if (double.IsNaN(cornerSince)) cornerSince = now;
        if (now - cornerSince >= 1) Stop();
    }

    void Refresh() => group.Tick();

    void Advance(double now, Point? cursor, FleetTarget target, WindowMoves moves = null)
    {
        if (AdvanceWindow(now, cursor ?? localCursor)) return;
        if (clicks.TakeSingle(now, DoubleClickMs)) pet.Click(now);
        if (!positionOnlyPress && ((clicks.Pressed && !clicks.Dragged) || PendingClick)) return;
        Draw(pet.Tick(now, (Ghost && !pet.Following) || PassingGame ? null : cursor ?? localCursor, target), moves);
    }

    void ApplyMouse(double now, Point? cursor, bool hover)
    {
        if (hostHidden) { SetThrough(true); return; }
        bool pass = !Revealed && pet.Following && Main.State.fleetClickThrough;
        SetThrough(PassingGame || (!clicks.Pressed && (Ghost || pass || (cursor.HasValue && !cursorOnInk))));
        bool needsMenu = OperatingSystem.IsWindows() && pass && through && !Ghost && !PassingGame;
        if (rightMenu != needsMenu)
        {
            rightMenu = needsMenu;
            if (!pointer.SetRightMenu(needsMenu))
                group.Warning = "右键穿透菜单不可用，可从托盘打开菜单。";
        }
        bool dim = Ghost || (pet.Following && (hover ||
            Main.State.syncMouse && config.interaction.dimWhileSyncFollowing));
        double target = Revealed ? 1 : config.DisplayAlpha(dim ? config.interaction.followHoverOpacityPercent : 100) / 255d;
        if (target != opacityTarget)
        {
            opacityFrom = image.Opacity;
            opacityTarget = target;
            fadeAt = now;
        }
        var duration = config.interaction.followHoverFadeSeconds;
        double t = Ghost || Revealed || duration == 0 ? 1 : Math.Clamp((now - fadeAt) / duration, 0, 1);
        double opacity = opacityFrom + (target - opacityFrom) * t * t * (3 - 2 * t);
        if (!pointer.SupportsClickThrough) opacity = Math.Max(.1, opacity);
        if (image.Opacity != opacity) image.Opacity = opacity;
    }

    void Draw(Pose pose, WindowMoves moves = null)
    {
        Point origin = pet.Origin;
        var layout = pose.Action == null ? (Offset: Point.Empty, Mirrored: false) :
            sprites.Layout(pose.Action, pet.DisplayForm, origin, pet.Work, Zoom);
        double now = Now;
        var frame = sprites.ForPet(pose, pet.DisplayForm, layout.Mirrored, RainbowScarf.Paint(State, now), ref rainbowBody);
        (frame, layout.Offset) = effects.Update(config, pose, now, Ghost, frame, layout.Offset, origin,
            pose.Clip == "watchHat" ? pet.Work : default, Zoom);
        var crop = pointer.SupportsClickThrough ? default :
            sprites.StableCrop(pose, pet.DisplayForm, frame, layout.Mirrored);
        ShowArt(frame, new Point(origin.X + layout.Offset.X, origin.Y + layout.Offset.Y), Zoom, moves, crop);
    }

    int artScale = 1;
    void ShowArt(SpriteFrame frame, Point origin, int scale, WindowMoves moves = null, Rectangle crop = default)
    {
        if (noticeFrame != null || arrivalUntil > Now || (scarf.Running && !Hanging))
        {
            AddNotice(ref frame, ref origin, ref scale, crop);
            if (frame == noticeFrame) crop = noticeCrop;
        }
        artScale = scale;
        if (crop.IsEmpty)
            crop = !pointer.SupportsClickThrough && !frame.Ink.IsEmpty
                ? frame.Ink : new Rectangle(0, 0, frame.Width, frame.Height);
        var knot = PreviewKnot(origin, scale, ref crop, out var knotRect);
        double scaling = DesktopScaling;
        double width = crop.Width * scale / scaling, height = crop.Height * scale / scaling;
        image.Show(frame, crop, new Size(width, height), knot, knotRect);
        pointer.SetInputBounds(frame == noticeFrame ? noticeInput : frame.Ink, crop, scale);
        if (Width != width) Width = width;
        if (Height != height) Height = height;
        var target = new PixelPoint(origin.X + crop.X * scale,
            origin.Y + crop.Y * scale);
        if (Position == target) return;
        if (moves != null) moves.Add(this, target);
        else Position = target;
    }

    bool Hit(int x, int y)
    {
        var pos = Position;
        return image.Frame != null && image.Frame.ContainsInk(
            image.Crop.Left + (int)Math.Floor((x - pos.X) / (double)artScale),
            image.Crop.Top + (int)Math.Floor((y - pos.Y) / (double)artScale));
    }

    Point ScreenPoint(PointerEventArgs e)
    {
        // A borderless window's client origin is Position. Use the same desktop
        // units as Draw and Hit, including on Retina where RenderScaling differs.
        var p = e.GetPosition(this);
        var pos = Position;
        return new Point(pos.X + (int)Math.Floor(p.X * DesktopScaling),
                         pos.Y + (int)Math.Floor(p.Y * DesktopScaling));
    }

    internal sealed class SpriteView : Control
    {
        Size drawSize;
        int frameId, knotId;
        SpriteFrame knot;
        Rect knotBounds;
        public SpriteFrame Frame { get; private set; }
        public Rectangle Crop { get; private set; }

        public SpriteView() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

        public void Show(SpriteFrame frame, Rectangle crop, Size size = default, SpriteFrame preview = null, Rect previewBounds = default)
        {
            int id = frame?.Id ?? 0;
            int previewId = preview?.Id ?? 0;
            if (frameId == id && Crop == crop && drawSize == size && knotId == previewId && knotBounds == previewBounds) return;
            knotId = previewId;
            frameId = id;
            knot = preview;
            knotBounds = previewBounds;
            if (Frame != null) Frame.Viewers--;
            Frame = frame;
            if (frame != null) frame.Viewers++;
            Crop = crop;
            drawSize = size;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (Frame == null) return;
            // Native resize acknowledgements can lag by a frame. Drawing into
            // the previous Bounds would squeeze or stretch the new pixels.
            // Preview padding can extend beyond the sprite's source bitmap.
            // Clip the source without shifting the body, hit mask or OBS frame.
            var src = knot == null ? Crop : Rectangle.Intersect(Crop, new Rectangle(0, 0, Frame.Width, Frame.Height));
            double sx = drawSize.Width / Crop.Width, sy = drawSize.Height / Crop.Height;
            context.DrawImage(Frame.Bitmap, new Rect(src.X, src.Y, src.Width, src.Height),
                new Rect((src.X - Crop.X) * sx, (src.Y - Crop.Y) * sy, src.Width * sx, src.Height * sy));
            if (knot != null) context.DrawImage(knot.Bitmap, knotBounds);
        }
    }
}
