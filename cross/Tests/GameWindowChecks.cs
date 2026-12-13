using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;

namespace RalseiPet;

// Probe the OS hit target using two windows we own. Only the lock evidence
// is simulated. Never move, clip, hide or send events to the system cursor.
internal sealed class GameWindowChecks : Application
{
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var app = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        string root = AppContext.BaseDirectory;
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.sceneSoundsEnabled = config.obsEnabled = false;
        config.defaultScale = 3;
        config.opacityPercent = 100;
        var back = new Window
        {
            Topmost = true, ShowActivated = false, ShowInTaskbar = false,
            SystemDecorations = SystemDecorations.None, Background = Brushes.Teal,
            Width = 240, Height = 200, WindowStartupLocation = WindowStartupLocation.Manual
        };
        app.MainWindow = back;
        var area = back.Screens.Primary.WorkingArea;
        var origin = new Point(area.X + area.Width / 4, area.Y + area.Height / 3);
        back.Position = new PixelPoint(origin.X - 8, origin.Y - 8);
        var feet = Walking.Feet(origin, config.defaultScale);
        var body = new Point(feet.X, feet.Y - 20 * config.defaultScale);
        var state = new PetState { scale = config.defaultScale, form = "white", windEnabled = false,
            automaticIdle = false, positioned = true, x = origin.X, y = origin.Y, movementMode = Walking.Still,
            soloFollowEnabled = true, syncMouse = true, fleetFollowStyle = FollowStyle.Direct,
            fleetClickThrough = false, ghostMode = false };
        var evidence = new CursorLockEvidence();
        var bounds = new Rectangle(area.X, area.Y, area.Width, area.Height);
        var pin = new Rectangle(body.X, body.Y, 1, 1);
        bool locked = false;
        Point? cursor = body;
        var input = DesktopPointer.Open(() => cursor, () => locked);
        var pet = new PetView(root, config, null, input, profile: state);
        int step = 0;
        var sample = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        void Finish(int code)
        {
            sample.Stop();
            pet.Close();
            app.Shutdown(code);
        }
        sample.Tick += (_, _) =>
        {
            try
            {
                // Give the compositor time to draw before sampling the first pixel.
                if (++step < 8) return;
                int phase = (step - 8) % 6;
                bool active = phase is >= 1 and <= 4;
                cursor = phase is 2 or 4 ? null : body;
                // In phase 4 both samples disappear during a toggle. Keep
                // routing input to the backdrop until a valid sample returns.
                bool captured = active && phase != 4;
                locked = evidence.Sample(step * .1, captured ? 1 : 2,
                    captured ? pin : bounds, bounds, bounds, false, body, false);
                pet.Party.Tick();
                if (phase == 3 && (step - 8) / 6 % 2 == 0)
                {
                    pet.Party.Recover();
                    if (WindowFromPoint(body) != back.TryGetPlatformHandle().Handle)
                        throw new InvalidOperationException("Recovery interrupted game input between ticks");
                }
                else if (phase is 3 or 4) pet.Party.Toggle();
                pet.Party.Tick();
                var target = WindowFromPoint(body);
                var expected = (active ? back : pet).TryGetPlatformHandle().Handle;
                if (target != expected || pet.PassingGame != active || pet.Session.Following == active ||
                    pet.Party.Enabled != (phase != 3))
                    throw new InvalidOperationException($"Game input mismatch in phase {phase}: hit {target}, expected {expected}, lock={pet.PassingGame}, follow={pet.Session.Following}");
                if (step == 8 + 6 * 10 - 1)
                {
                    Console.WriteLine("Windows game routing passed · 10 capture cycles, 65 native hit checks, missing cursor, toggles and recovery");
                    Finish(0);
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); Finish(1); }
        };
        back.Opened += (_, _) => { pet.Show(); sample.Start(); };
        base.OnFrameworkInitializationCompleted();
    }
}
