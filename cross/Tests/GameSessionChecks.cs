using System;
using System.Drawing;
using System.Linq;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace RalseiPet;

// Only the samples and headless pointer events are synthetic. Feed the same
// lock evidence, roster, click tracker and sessions used by the desktop app.
internal static class GameSessionChecks
{
    static readonly Rectangle desktop = new(-1040, 0, 2080, 740);
    static readonly Rectangle client = new(120, 70, 800, 600);
    static readonly Point center = new(520, 370);
    static readonly Rectangle pin = new(center, new Size(1, 1));

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    sealed class Input
    {
        readonly CursorLockEvidence detector = new();
        bool locked;
        public Point? Position = center;
        public DesktopPointer Pointer() => new(() => Position, () => locked);

        // Poll repeatedly with evidence from the same foreground window until
        // an explicit new sample arrives. No native cursor or focus changes.
        public void Sample(PetView view, double time, Rectangle clip, bool hidden = false,
            bool moved = false, int foreground = 1)
        {
            locked = detector.Sample(time, foreground, clip, desktop, client, hidden, center, moved);
            view.Party.Tick();
        }
    }

    public static void Run(string root)
    {
        var config = PetConfig.Load(root);
        config.multiplayerEnabled = config.obsEnabled = config.sceneSoundsEnabled = false;
        config.defaultScale = 3;
        var input = new Input { Position = null };
        var origin = Walking.Window(new Point(center.X, center.Y + 20 * config.defaultScale), config.defaultScale);
        var state = new PetState { scale = config.defaultScale, positioned = true, x = origin.X, y = origin.Y,
            form = "white", automaticIdle = false, windEnabled = false, movementMode = Walking.Still,
            soloFollowEnabled = true, syncMouse = true };
        var view = new PetView(root, config, null, input.Pointer(), profile: state);
        try
        {
            view.Show();
            var party = view.Party;
            Check(party.Enabled && view.Session.Following && state.soloFollowEnabled,
                "Missing cursor at startup disabled the saved follow mode");
            input.Position = center;
            party.Start(view, FollowStyle.Direct, false);
            input.Sample(view, 0, pin);
            Check(!party.Locked && view.Session.Following && !view.PassingGame, "Continuous mode obeyed a game lock");

            party.Start(view, FollowStyle.Direct, true);
            Check(party.Locked && view.PassingGame && !view.Session.Following, "Already locked at sync start");
            input.Sample(view, .1, desktop, foreground: 2);
            Check(!party.Locked && !view.PassingGame && view.Session.Following, "Focus switch did not resume follow");
            view.Session.Play("wave", 0);
            input.Sample(view, .2, client, hidden: true);
            Check(!party.Locked && view.Session.Following, "A single hidden cursor sample locked immediately");
            input.Sample(view, .5, client, hidden: true);
            Check(party.Locked && view.PassingGame && !view.Session.Following && view.Session.CurrentAction == null,
                "Gliding into a game did not interrupt the previous scene");

            // Switching foreground windows invalidates the previous motion
            // even when a fullscreen game and an overlay share the same clip.
            input.Sample(view, .6, desktop, hidden: true, moved: true, foreground: 2);
            input.Sample(view, .7, desktop, hidden: true, moved: true, foreground: 2);
            input.Sample(view, .8, desktop, hidden: true, moved: true);
            input.Sample(view, .9, desktop, hidden: true, moved: true);
            Check(!party.Locked && view.Session.Following, "Relative motion leaked across foreground windows");
            input.Sample(view, 1, desktop, hidden: true, moved: true);
            Check(party.Locked && !view.Session.Following && view.PassingGame, "Fullscreen recapture failed");
            input.Sample(view, 1.1, desktop);
            Check(!party.Locked && view.Session.Following && !view.PassingGame, "Visible inventory did not release the pet");
            CheckGestureHandoff(view, input);
        }
        finally { view.Close(); }

        config.multiplayerEnabled = true;
        CheckFleet(root, config);
        Console.WriteLine("Game sessions passed · focus, capture, toggles, interrupted gestures, roster and tracking recovery");
    }

    static void CheckGestureHandoff(PetView view, Input input)
    {
        Dispatcher.UIThread.RunJobs();
        IPointer pointer = null;
        view.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Bubble, true);
        var body = new Avalonia.Point(view.Width / 2, view.Height / 2);
        view.MouseMove(body);
        view.MouseDown(body, MouseButton.Left);
        view.MouseUp(body, MouseButton.Left);
        Check(view.PendingClick, "Expected a pending click before game capture");
        input.Sample(view, 2, pin);
        Check(!view.PendingClick && view.PassingGame, "Game capture left a delayed click pending");

        input.Sample(view, 2.1, desktop);
        view.MouseDown(body, MouseButton.Left);
        Check(pointer?.Captured == view, "Pet did not capture the initial left press");
        view.MouseMove(new Avalonia.Point(body.X + 12, body.Y), RawInputModifiers.LeftMouseButton);
        Check(view.Session.Dragging, "Expected a drag before game capture");
        input.Sample(view, 2.2, pin);
        Check(pointer.Captured == null && view.PassingGame, "Game capture left the pet holding the pointer");
        view.MouseUp(body, MouseButton.Left);
        Check(!view.PendingClick && !view.Session.Dragging, "Late release triggered a pet gesture");
        input.Sample(view, 2.3, desktop);
        int x = view.Position.X + (int)(body.X * view.DesktopScaling);
        int y = view.Position.Y + (int)(body.Y * view.DesktopScaling);
        Check(view.CanRouteRightClick(x, y), "Right-click did not recover on unlock");
        view.Session.SwitchForm(0);
        Check(!view.CanRouteRightClick(x, y), "A costume change intercepted a right-click it could not handle");
    }

    static void CheckFleet(string root, PetConfig config)
    {
        var input = new Input();
        var main = new PetView(root, config, null, input.Pointer());
        var party = main.Party;
        try
        {
            main.Show();
            party.Start(main, FollowStyle.Spring, true);
            var first = party.Invite(main, true);
            var outside = party.Invite(main, false);
            input.Sample(main, 0, pin);
            Check(main.PassingGame && first.PassingGame && !outside.PassingGame, "Game pass-through leaked outside fleet");

            main.OpenMenu();
            Check(main.ContextMenu.IsOpen, "Access menu unavailable during game capture");
            var next = party.Invite(main, true);
            party.Leave(first);
            party.Tick();
            Check(!next.Session.Following && next.PassingGame && first.PassingGame && !outside.PassingGame,
                "Editing a locked roster intercepted input");
            party.Toggle();
            Check(!party.Enabled && !main.ContextMenu.IsOpen && party.Locked, "Locked toggle should dismiss the menu");
            main.Session.Play("wave", 0);
            input.Position = null;
            input.Sample(main, .05, desktop, foreground: 2);
            party.Toggle();
            Check(party.Enabled && party.Locked && !main.Session.Following && main.Session.CurrentAction == "wave",
                "Scheduling regroup on unlock interrupted a game activity");

            main.ApplyConfig(config, () => { });
            Check(party.Locked && main.PassingGame && next.PassingGame && !main.Session.Following,
                "Settings reload during a desktop switch released input early");
            input.Position = center;
            input.Sample(main, .1, desktop, foreground: 2);
            Check(party.Windows.All(v => !v.PassingGame) && main.Session.CurrentAction == null &&
                main.Session.Following && next.Session.Following && !first.Session.Following && !outside.Session.Following,
                "Unlock failed to regroup the current roster");
            input.Position = null;
            party.Tick();
            Check(party.Enabled && !main.State.fleetDispersed && party.Fleet.SequenceEqual([main, next]),
                "Short cursor outage changed the saved fleet preference");
            input.Position = new Point(580, 350);
            party.Tick();
            Check(party.Fleet.All(v => v.Session.Following) && main.State.fleetSlots.SequenceEqual([0, 3]),
                "Pointer recovery lost members or follow order");
            input.Sample(main, .2, pin);
            party.End();
            party.Tick();
            Check(party.Locked && main.PassingGame && next.PassingGame && !first.PassingGame,
                "Clearing the roster restored input while a game still held the cursor");
            input.Sample(main, .3, desktop, foreground: 2);
            Check(!party.Locked && party.Windows.All(v => !v.PassingGame) && !party.Enabled,
                "Ending a fleet left input stuck after unlock");
        }
        finally { main.Close(); }
    }
}
