using System;
using System.Runtime.InteropServices;
using Avalonia.Input;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

namespace RalseiPet;

internal sealed partial class PetView
{
    bool positionOnlyPress => pet.PositionOnly;
    bool ignoreRightRelease;
    IPointer grabbedPointer;

    // A game can gain the pointer between a press and its release. Cancel
    // before releasing capture so PointerCaptureLost cannot commit a drop.
    void CancelGesture()
    {
        scarf.Release(Now, false);
        if (clicks.Pressed) pet.EndPress(false, Now);
        clicks.Clear();
        var gesture = grabbedPointer;
        grabbedPointer = null;
        if (gesture?.Captured == this) gesture.Capture(null);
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

    void Pressed(object sender, PointerPressedEventArgs e)
    {
        var buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsRightButtonPressed)
        {
            ignoreRightRelease = pet.Switching || positionOnlyPress;
            if (ignoreRightRelease) e.Handled = true;
            else
            {
                pet.ResetAttention();
                if (!clicks.Pressed) clicks.Clear();
            }
            return;
        }
        if (!buttons.IsLeftButtonPressed || clicks.Pressed || Ghost || through || PassingGame) return;
        Point p = ScreenPoint(e);
        if (!Hit(p.X, p.Y)) return;
        // Match SystemInformation.DragSize on Windows. ClickTracker expects
        // the full rectangle in desktop pixels, not the distance to one side.
        const int smCxDrag = 68, smCyDrag = 69;
        dragSize = OperatingSystem.IsWindows()
            ? new Size(GetSystemMetrics(smCxDrag), GetSystemMetrics(smCyDrag)) : DoubleTapSize();
        double now = Now;
        if (Hanging)
        {
            pressedUntil = now + .4;
            skipSingle = LongAt(now);
            scarf.Begin(State.scarfMode, p, now, !skipSingle && e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
        pet.BeginPress(now);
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
        if (!clicks.Pressed) return;
        clicks.Move(p, dragSize);
        if (!clicks.Dragged) return;
        double now = Now;
        MoveGrab(p, now);
    }

    void MoveGrab(Point p, double now)
    {
        if (Hanging && scarf.Move(p, Room, GripArea.Bottom, Zoom, config.ScarfStepHundredths))
        {
            DrawHanging(now, p);
            return;
        }
        if (WindowBound) ResetWindowPose();
        pet.Drag(new Point(p.X - grab.X, p.Y - grab.Y), now);
        Draw(pet.Tick(now, null));
    }

    void Drop()
    {
        bool dragged = clicks.Pressed && clicks.Dragged;
        if (scarf.Pulling) { CancelGesture(); return; }
        if (clicks.Pressed) pet.EndPress(dragged, Now);
        clicks.Clear();
        if (dragged) Save();
    }

    void Released(object sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Right)
        {
            if (ignoreRightRelease || pet.Switching || positionOnlyPress) e.Handled = true;
            ignoreRightRelease = false;
            return;
        }
        if (e.InitialPressMouseButton != MouseButton.Left || !clicks.Pressed) return;
        Point p = ScreenPoint(e);
        double now = Now;
        // A quick drag can reach mouse-up without an intervening move.
        clicks.Move(p, dragSize);
        if (clicks.Dragged) MoveGrab(p, now);
        if (scarf.Pulling)
        {
            scarf.Release(now, true);
            pet.EndPress(false, now);
            clicks.Clear();
            Main.RequestTrayRefresh();
        }
        else if (positionOnlyPress || clicks.Dragged)
        {
            bool trySnap = clicks.Dragged && !positionOnlyPress && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);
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
        grabbedPointer = null;
        e.Pointer.Capture(null);
        e.Handled = true;
        Refresh();
    }
}
