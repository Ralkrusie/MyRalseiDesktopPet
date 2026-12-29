using System;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

namespace RalseiPet;

internal sealed partial class PetView
{
    bool positionOnlyPress => pet.PositionOnly;
    MouseButton grabButton;
    IPointer grabbedPointer;
    bool menuOnlyPress, allowSlide, slideOnly, sliding, shiftHeld;
    Point pressAt;
    bool hasSessionPress => grabButton == MouseButton.Left || pet.Dragging;

    void ReleaseGrab()
    {
        var gesture = grabbedPointer;
        grabButton = MouseButton.None;
        grabbedPointer = null;
        menuOnlyPress = allowSlide = slideOnly = sliding = false;
        ClearPreview();
        if (gesture?.Captured == this) gesture.Capture(null);
    }

    // A game can gain the pointer between a press and its release. Cancel
    // before releasing capture so PointerCaptureLost cannot commit a drop.
    void CancelGesture()
    {
        scarf.Release(Now, false);
        if (hasSessionPress) pet.EndPress(false, Now);
        clicks.Clear();
        ReleaseGrab();
    }

    internal bool CanRouteRightClick(int x, int y) =>
        !PassingGame && !Ghost && !clicks.Pressed && !pet.Switching && !positionOnlyPress && Hit(x, y);
    Size dragSize;

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);

    Size DoubleTapSize()
    {
        var tolerance = PlatformSettings?.GetDoubleTapSize(PointerType.Mouse) ?? new Avalonia.Size(4, 4);
        return new Size((int)Math.Ceiling(tolerance.Width * DesktopScaling),
                        (int)Math.Ceiling(tolerance.Height * DesktopScaling));
    }

    // Hit() already excludes transparent gaps, outlines and the timer ribbon.
    // The knot stays at the grip while the first ear (row 20) moves with the body.
    bool OnUpperScarf(Point p)
    {
        var top = Walking.Window(grip, Zoom);
        int x = p.X - top.X;
        if (p.Y < top.Y + 15 * Zoom) return x >= 9 * Zoom && x < 26 * Zoom;
        return p.Y < pet.Origin.Y + 20 * Zoom && x >= 13 * Zoom && x < 20 * Zoom;
    }

    void Pressed(object sender, PointerPressedEventArgs e)
    {
        if (clicks.Pressed || Ghost || through || PassingGame) return;
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        bool right = kind == PointerUpdateKind.RightButtonPressed;
        if (right ? pet.Switching || positionOnlyPress : kind != PointerUpdateKind.LeftButtonPressed) return;
        Point p = ScreenPoint(e);
        bool onBody = Hit(p.X, p.Y);
        if (!onBody && !right) return;
        // A platform without pixel pass-through can deliver a right click on a
        // transparent gap. Keep the menu accessible, but don't drag from that gap.
        menuOnlyPress = !onBody;
        // Match SystemInformation.DragSize on Windows. ClickTracker expects
        // the full rectangle in desktop pixels, not the distance to one side.
        const int smCxDrag = 68, smCyDrag = 69;
        dragSize = OperatingSystem.IsWindows()
            ? new Size(GetSystemMetrics(smCxDrag), GetSystemMetrics(smCyDrag)) : DoubleTapSize();
        double now = Now;
        grabButton = right ? MouseButton.Right : MouseButton.Left;
        pressAt = p;
        shiftHeld = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        allowSlide = Hanging && !right && !shiftHeld;
        slideOnly = allowSlide && OnUpperScarf(p);
        if (Hanging && onBody)
            scarf.Begin(State.scarfMode, p, now, !LongAt(now) && (right || shiftHeld));
        if (right)
        {
            // Opening the menu must not interrupt a walk, flight or scarf timer.
            clicks.Clear();
            pet.ResetAttention();
        }
        else
        {
            if (Hanging)
            {
                pressedUntil = now + .4;
                skipSingle = LongAt(now);
            }
            pet.BeginPress(now);
        }
        clicks.Begin(p, now);
        grab = new Point(p.X - pet.Feet.X, p.Y - pet.Feet.Y);
        grabbedPointer = e.Pointer;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    void Moved(object sender, PointerEventArgs e)
    {
        var p = ScreenPoint(e);
        localCursor = p;
        if (!clicks.Pressed || e.Pointer != grabbedPointer) return;
        // Avalonia reports a button release as a move if another button is still down.
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if ((grabButton == MouseButton.Right && kind == PointerUpdateKind.RightButtonReleased) ||
            (grabButton == MouseButton.Left && kind == PointerUpdateKind.LeftButtonReleased))
        {
            Drop();
            return;
        }
        MoveGrab(p, Now, e.KeyModifiers);
    }

    bool SlideGrip(Point p, double now)
    {
        int dy = Math.Abs(p.Y - pressAt.Y);
        if (!allowSlide) return false;
        if (!slideOnly && (shiftHeld || dy > Math.Max(12, 6 * Zoom) ||
            (!sliding && Math.Abs(p.X - pressAt.X) < dy))) return false;
        // Never turn a scarf drag into a drop, even over an occluded part of the ledge.
        if (group.Edges.TrySlide(edge, p.X - grab.X, Zoom, now, out Point next, slideOnly)) grip = next;
        else if (!slideOnly) return false;
        sliding = true;
        pressedUntil = 0;
        return true;
    }

    void MoveGrab(Point p, double now, KeyModifiers modifiers)
    {
        bool wasDragged = clicks.Dragged;
        clicks.Move(p, dragSize);
        if (!clicks.Dragged || menuOnlyPress) return;
        shiftHeld = modifiers.HasFlag(KeyModifiers.Shift);
        if (Hanging && (scarf.Move(p, Room, GripArea.Bottom, Zoom, config.ScarfStepHundredths) || SlideGrip(p, now)))
        {
            DrawHanging(now, p);
            return;
        }
        sliding = false;
        if (grabButton == MouseButton.Right && !wasDragged) pet.BeginPress(now);
        if (WindowBound) ResetWindowPose();
        pet.Drag(new Point(p.X - grab.X, p.Y - grab.Y), now);
        Draw(pet.Tick(now, null));
    }

    void Drop()
    {
        bool dragged = clicks.Pressed && clicks.Dragged && !menuOnlyPress;
        if (scarf.Pulling) { CancelGesture(); return; }
        // A slide updates the original binding in place. A normal drop would
        // clamp the feet, play landing reactions and release the original pin.
        if (hasSessionPress) pet.EndPress(dragged && !sliding, Now);
        scarf.Release(Now, false);
        clicks.Clear();
        ReleaseGrab();
        if (dragged) Save();
    }

    void Released(object sender, PointerReleasedEventArgs e)
    {
        bool right = e.InitialPressMouseButton == MouseButton.Right;
        if (!clicks.Pressed || e.Pointer != grabbedPointer || e.InitialPressMouseButton != grabButton)
        {
            if (right) e.Handled = true; // Ignore a cancelled press or a release after capture loss.
            return;
        }
        Point p = ScreenPoint(e);
        double now = Now;
        // A quick drag can reach mouse-up without an intervening move.
        MoveGrab(p, now, e.KeyModifiers);
        if (right && !scarf.Pulling)
        {
            // Let Avalonia open its normal context menu only for a stationary right click.
            e.Handled = clicks.Dragged || pet.Switching || positionOnlyPress;
            Drop();
            if (e.Handled) Refresh();
            return;
        }
        if (scarf.Pulling)
        {
            scarf.Release(now, true);
            if (!right) pet.EndPress(false, now);
            clicks.Clear();
            Main.RequestTrayRefresh();
        }
        else if (positionOnlyPress || clicks.Dragged)
        {
            bool trySnap = clicks.Dragged && !positionOnlyPress && !sliding && !shiftHeld;
            Drop();
            if (trySnap) TryHang(p, now);
        }
        else
        {
            scarf.Release(now, false);
            bool toggle = clicks.End(p, now, DoubleClickMs, DoubleTapSize());
            pet.EndPress(false, now);
            if (toggle)
            {
                if (Hanging || falling || splat) ResetWindowPose();
                pet.SwitchForm(now);
                Save();
            }
        }
        ReleaseGrab();
        e.Handled = true;
        Refresh();
    }
}
