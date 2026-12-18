using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    static void TriggerSocialTimer(PetWindow primary)
    {
        // Advance only the next eligibility check, leaving the real animation clock running.
        typeof(PetWindow).GetField("nextSocialGreeting", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(primary, 0d);
        Until(() => Field<double>(primary, "nextSocialGreeting") > 0, "The primary timer checks nearby companions");
    }

    internal static void TestSocial(string report)
    {
        work = Screen.PrimaryScreen.WorkingArea;
        pointer = work.Location;
        int x = work.Left + work.Width / 2 - 70, y = work.Top + work.Height / 2;
        var settings = PetConfig.Load(root);
        settings.multiplayerEnabled = true;
        settings.ambient.playOutsideFleet = false;
        Json.WriteAtomic(Path.Combine(root, "pet.config.json"), settings);
        // Old profiles omit the new setting. The third pet is farther away and opts out.
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), new {
            form = "white", scale = 1, positioned = true, x, y, windEnabled = false,
            favoriteAnimations = new[] { "wave" }
        });
        Json.WriteAtomic(Path.Combine(root, "data", "companions.json"), new object[] {
            new { form = "black", scale = 1, positioned = true, x = x + 55, y, windEnabled = false },
            new { form = "white", scale = 1, positioned = true, x = x + 115, y, windEnabled = false, autoGreetEnabled = false }
        });
        OpenTestCompanions();
        Check(new PetState().autoGreetEnabled && Profile(Member(0)).autoGreetEnabled &&
            Profile(Member(1)).autoGreetEnabled && !Profile(Member(2)).autoGreetEnabled,
            "New and legacy profiles default to greetings while an explicit opt-out survives");
        SelectPet(Member(1));
        CompanionCommand("autoGreet");
        CloseTestCompanions();
        OpenTestCompanions();
        var white = Member(0);
        var black = Member(1);
        var third = Member(2);
        Func<bool> active = () => Field<object>(white, "socialGreeting") != null;
        Func<double> delay = () => Field<double>(white, "nextSocialGreeting") - Field<Stopwatch>(white, "clock").Elapsed.TotalSeconds;
        Func<PetWindow, string> pose = p => Field<string>(p, "shownKey");
        Check(Profile(white).autoGreetEnabled && !Profile(black).autoGreetEnabled && delay() > 20 && delay() <= 60,
            "One companion's opt-out persists independently and automatic greetings wait after startup");
        TriggerSocialTimer(white);
        Check(!active() && delay() > 5 && delay() <= 20, "Both participants must opt in before an automatic greeting");
        var row = (ToolStripMenuItem)CompanionManagementMenu().DropDownItems["greetNearby"];
        Check(row.Enabled && row.ShortcutKeyDisplayString == "伙伴1", "The manual menu identifies the nearest eligible companion");
        var first = CompanionFeet(white);
        var second = CompanionFeet(black);
        CompanionCommand("greetNearby");
        Until(() => active() && pose(white).StartsWith("whiteWalkRight:") && pose(black).StartsWith("blackWalkLeft:"),
            "A manual greeting works with automatic greetings off and opens with mutual eye contact");
        Until(() => pose(white).StartsWith("wave") && pose(black).StartsWith("blackWalkLeft:"),
            "The initiator waves first");
        Until(() => pose(black).StartsWith("blackBlush:"), "The black companion answers after the wave starts");
        Check(Field<string>(white, "action") == "whiteIdle" && Field<string>(black, "action") == "blackIdle",
            "Temporary gestures preserve both idle timelines");
        Until(() => !active() && pose(white).StartsWith("whiteIdle:") && pose(black).StartsWith("blackIdle:"),
            "Both return to standing after the exchange");
        Check(CompanionFeet(white) == first && CompanionFeet(black) == second &&
            Profile(white).favoriteAnimations.SequenceEqual(new[] { "wave" }) && delay() > 80 && delay() <= 180,
            "A greeting preserves positions and favorites and sets a shared cooldown");

        SelectPet(black);
        CompanionCommand("autoGreet");
        TriggerSocialTimer(white);
        Check(active(), "Re-enabling the second companion permits a spontaneous exchange");
        SelectPet(third);
        row = (ToolStripMenuItem)CompanionManagementMenu().DropDownItems["greetNearby"];
        Check(!row.Enabled && active(), "A third pet cannot start a concurrent exchange");
        menu.Close();
        FleetAction(white, "PlayAction", "glasses");
        Check(!active() && Field<string>(white, "action") == "glasses", "A requested animation immediately takes priority");
        SelectPet(white);
        StopCurrentAnimation();
        CompanionCommand("greetNearby");
        Check(active(), "Manual greetings can be repeated without waiting for the automatic timer");
        DragBy(-100, 0);
        Check(!active(), "Dragging releases both participants immediately");
        row = (ToolStripMenuItem)CompanionManagementMenu().DropDownItems["greetNearby"];
        Check(!row.Enabled, "A distant companion cannot be selected");
        menu.Close();
        DragBy(100, 0);
        Until(() => Field<string>(white, "action") == "whiteIdle", "Dragging back restores a nearby idle pet");
        CompanionCommand("greetNearby");
        Check(active(), "A new exchange can start after dragging");
        FleetAction(white, "SelectMode", "nearby");
        Check(!active() && Profile(white).movementMode == "nearby", "Choosing a walking mode interrupts the greeting");
        FleetAction(white, "SelectMode", "still");
        CompanionCommand("greetNearby");
        Check(active(), "Returning to standing makes the companion available again");
        FleetAction(black, "SwitchForm", "white");
        Check(!active() && Field<string>(black, "action") == "remove-hat", "Changing form takes priority over a greeting");
        Until(() => Field<string>(black, "action") == "whiteIdle", "The form transition can finish normally");
        CompanionCommand("greetNearby");
        Check(active(), "Two companions in the same form may also greet each other");
        FleetAction(black, "JoinFleet");
        Check(!active() && Profile(black).isFollowingMouse, "Mouse following takes priority over a greeting");
        TriggerSocialTimer(white);
        Check(!active(), "A following companion cannot be recruited automatically");
        CloseTestCompanions();
        Json.WriteAtomic(report, new { passed = true, checks });
    }
}
