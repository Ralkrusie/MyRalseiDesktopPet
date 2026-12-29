using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Point = System.Drawing.Point;

namespace RalseiPet;

// Only the two windows created here are eligible. Do not pin, move, close,
// or send input to any window belonging to another application.
internal sealed class WindowChecksApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static async Task Until(Func<bool> done, string error, int timeout = 3000)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.ElapsedMilliseconds > timeout) throw new TimeoutException(error);
            await Task.Delay(20);
        }
    }

    static Window Host(string label) => new Window
    {
        Title = label, ShowActivated = false, Width = 280, Height = 110, Background = Brushes.Teal,
        SystemDecorations = SystemDecorations.None, ShowInTaskbar = true,
        WindowStartupLocation = WindowStartupLocation.Manual
    };

    public override void OnFrameworkInitializationCompleted()
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        var root = AppContext.BaseDirectory;
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.sceneSoundsEnabled = false;
        config.defaultScale = 2;
        config.desktopOnly = false;
        var lower = Host("Ralsei · landing test");
        var upper = Host("Ralsei · hanging test");
        var pet = new PetView(root, config, null, new DesktopPointer());
        pet.State.automaticIdle = false;
        pet.State.windowPinEnabled = true;
        pet.State.windowSnapEnabled = true;
        pet.State.scarfMode = "timer";
        lifetime.MainWindow = pet;
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        pet.Opened += (_, _) => Dispatcher.UIThread.Post(async () =>
        {
            int code = 1;
            try
            {
                var work = pet.Session.Work;
                int x = work.Left + work.Width / 2;
                int y = work.Top + 80;
                upper.Position = new PixelPoint(x - 120, y);
                lower.Position = new PixelPoint(x - 120, y + 210);
                lower.Show();
                upper.Show();
                nint first = upper.TryGetPlatformHandle().Handle, second = lower.TryGetPlatformHandle().Handle;
                nint sprite = pet.TryGetPlatformHandle().Handle;
                var allowed = new HashSet<nint> { first, second };
                pet.Party.UseEdges(new DesktopEdges(_ => work, h => !allowed.Contains(h), true));
                await Task.Delay(180);
                pet.Session.Place(new Point(x, y + 76), 0);
                Check(pet.TryHang(new Point(x, y), 0), $"Win32 top edge not found, host {upper.Position} style {Native.GetWindowLong(first, -20):X}");
                await Until(() => pet.Outlined && (Native.GetWindowLong(first, -20) & 8) != 0, "No topmost highlight");
                int grip = pet.Session.Feet.Y;
                upper.Position = new PixelPoint(upper.Position.X + 30, upper.Position.Y + 20);
                await Until(() => pet.Session.Feet.Y == grip + 20 && pet.Session.Feet.X == x + 30, "Native move not tracked");
                pet.ResetWindowPose();
                await Until(() => (Native.GetWindowLong(first, -20) & 8) == 0, "Host not restored on release");
                Check(pet.TryHang(new Point(x + 30, y + 20), 0), "Second hang");
                await Until(() => pet.Outlined, "Repin failed");
                upper.WindowState = WindowState.Minimized;
                await Until(() => pet.HiddenGrip, "Minimized host not hidden");
                upper.WindowState = WindowState.Normal;
                await Until(() => pet.Hanging && !pet.HiddenGrip && pet.DisplayedFrame != null, "Host not restored");
                int start = pet.Session.Feet.Y;
                var fall = Stopwatch.StartNew();
                upper.Close();
                await Until(() => !pet.Hanging && pet.Session.Feet.Y > start, "Fall didn't start");
                long observed = fall.ElapsedMilliseconds;
                await Until(() => pet.OnEdge, "No second ledge");
                Check(pet.Session.Feet.Y == lower.Position.Y, "Wrong landing height");
                lower.Close();
                await Until(() => !pet.OnEdge && pet.Session.Feet.Y == work.Bottom, "No bottom landing");
                var below = PetConfig.Load(root);
                below.desktopOnly = true;
                pet.ApplyConfig(below, () => { });
                await Until(() => (Native.GetWindowLong(sprite, -20) & 8) == 0, "Desktop layer still topmost");
                Check(!pet.Topmost && !pet.WindowBound, "Desktop-only kept an attachment");
                pet.ApplyConfig(config, () => { });
                await Until(() => (Native.GetWindowLong(sprite, -20) & 8) != 0, "Failed to restore normal layer");
                Console.WriteLine($"Native windows passed · pin, move, release, minimize/restore, first falling motion at {observed} ms, two landings, desktop layer");
                code = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally
            {
                if (upper.IsVisible) upper.Close();
                if (lower.IsVisible) lower.Close();
                pet.Close();
                lifetime.Shutdown(code);
            }
        });
        base.OnFrameworkInitializationCompleted();
    }
}
