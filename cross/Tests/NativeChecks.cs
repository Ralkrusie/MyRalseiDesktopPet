using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace RalseiPet;

// Explicit interactive Windows test. Both the control patch and the sprite above
// it are our own windows. Never move the user's pointer or send key presses.
internal sealed class NativeChecks : Application
{
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        string root = AppContext.BaseDirectory;
        var config = PetConfig.Load(root);
        config.defaultScale = 3;
        config.multiplayerEnabled = false;
        config.opacityPercent = 100;
        config.windCalmProbability = 1;
        var patch = new Window
        {
            Topmost = true, ShowActivated = false, ShowInTaskbar = false,
            SystemDecorations = SystemDecorations.None, Background = Brushes.Teal,
            Width = 260, Height = 200
        };
        var input = DesktopPointer.Open();
        var pet = new PetView(root, config, null, input);
        desktop.MainWindow = patch;
        patch.Opened += (_, _) =>
        {
            patch.Position = new PixelPoint(pet.Position.X - 8, pet.Position.Y - 8);
            pet.Show();
            bool movedPair = false;
            var target = new PixelPoint(pet.Position.X - 27, pet.Position.Y - 21);
            var behind = new PixelPoint(target.X - 8, target.Y - 8);
            // Move both surfaces after they have been drawn. Check positions,
            // actual composited pixels and input routing after the next repaint.
            DispatcherTimer.RunOnce(() =>
            {
                pet.Session.Place(Walking.Feet(new System.Drawing.Point(target.X, target.Y), pet.State.scale), 0);
                var moves = new WindowMoves();
                moves.Add(patch, behind);
                moves.Add(pet, target);
                movedPair = moves.Flush() && patch.Position == behind && pet.Position == target;
            }, TimeSpan.FromMilliseconds(400));
            DispatcherTimer.RunOnce(() =>
            {
                int code = 0;
                try
                {
                    if (!movedPair || patch.Position != behind || pet.Position != target)
                        throw new InvalidOperationException("Batched move did not place both windows correctly");
                    var clear = new System.Drawing.Point(pet.Position.X + 2, pet.Position.Y + 2);
                    var body = new System.Drawing.Point(pet.Position.X + 48, pet.Position.Y + 68);
                    var back = patch.TryGetPlatformHandle().Handle;
                    var front = pet.TryGetPlatformHandle().Handle;
                    foreach (var display in pet.Screens.All)
                    {
                        string id = WindowsInput.DisplayNumber(display.Bounds);
                        if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("Cannot resolve Windows screen");
                        using var json = JsonDocument.Parse(pet.CaptureObs(id, new HashSet<int>(), true));
                        if (json.RootElement.GetProperty("width").GetInt32() != display.Bounds.Width ||
                            json.RootElement.GetProperty("height").GetInt32() != display.Bounds.Height)
                            throw new InvalidOperationException("OBS display mapping failed");
                        Console.WriteLine($"DISPLAY{id} · {display.Bounds}");
                    }
                    pet.CheckPlatform();
                    var recipient = WindowFromPoint(body);
                    bool catches = recipient == front;
                    bool enabled = WindowsInput.TrySetClickThrough(front, true);
                    var below = WindowFromPoint(body);
                    var margin = WindowFromPoint(clear);
                    bool pass = enabled && below == back && margin == back;
                    if (!catches || !pass)
                        throw new InvalidOperationException($"Hit routing failed · pet {front} at {pet.Position}, patch {back} at {patch.Position}, got {recipient}/{below}/{margin}, through {enabled}");
                    IntPtr dc = GetDC(IntPtr.Zero);
                    try
                    {
                        uint a = GetPixel(dc, clear.X, clear.Y);
                        uint b = GetPixel(dc, body.X, body.Y);
                        uint c = GetPixel(dc, clear.X - 5, clear.Y);
                        if (a == b || a != c) throw new InvalidOperationException($"Composited pixels disagree · {a:X}, {b:X}, {c:X}");
                    }
                    finally { ReleaseDC(IntPtr.Zero, dc); }
                    if (!WindowsInput.TrySetClickThrough(front, false) || WindowFromPoint(body) != front)
                        throw new InvalidOperationException("Failed to restore native input");
                    var warning = input.SetHotkeys("Ctrl+Alt+Shift+F9", "Ctrl+Alt+Shift+F10", () => {}, () => {});
                    if (warning != null) throw new InvalidOperationException(warning);
                    input.SetHotkeys(null, null, null, null);
                    pet.State.ghostMode = true;
                    pet.Party.Start(pet, FollowStyle.Spring, false);
                    pet.Party.Tick();
                    pet.ShowAccessMenu();
                    if (!pet.ContextMenu.IsOpen || pet.ContextMenu.Items[0] is not MenuItem { Header: "什么也不做" } cancel)
                        throw new InvalidOperationException("Missing dismiss action on Windows");
                    cancel.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                    pet.Party.Tick();
                    if (pet.ContextMenu.IsOpen || !pet.State.ghostMode || !pet.Session.Following)
                        throw new InvalidOperationException("Dismiss changed the active ghost or follow state");
                    Console.WriteLine("Windows passed · batched placement, visible body, transparent margin, input routing, shortcut registration, ghost menu dismissal");
                }
                catch (Exception error) { Console.Error.WriteLine(error); code = 1; }
                finally { pet.Close(); desktop.Shutdown(code); }
            }, TimeSpan.FromMilliseconds(1100));
        };
        base.OnFrameworkInitializationCompleted();
    }
}
