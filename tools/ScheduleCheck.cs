using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using RalseiPet;

internal static partial class MovementCheck
{
    static readonly string[] restContexts = { "still", "nearby", "edge", "parked" };

    static object TestScheduleWindow(PetConfig config, string context, string baseline, string[] selected)
    {
        string path = Path.Combine(root, "pet.config.json");
        File.WriteAllText(path, baseline);
        var settings = PetConfig.Load(root);
        string form = context == "edge" || context == "parked" ? "black" : "white";
        string name = settings.events.First(scene => scene.chapter > 0 && scene.form == form &&
            (selected.Length == 0 || selected.Contains(scene.action))).action;
        settings.ambient.intervalSecondsMin = settings.ambient.intervalSecondsMax = 1;
        settings.interaction.followFinishIdleAnimation = false;
        settings.movement.nearbyPauseMin = settings.movement.nearbyPauseMax = settings.movement.edgePause = 4;
        Json.WriteAtomic(path, settings);
        SeedEventState(form, context == "parked", context != "still", favorite: name);
        var state = State;
        if (context == "nearby" || context == "edge") state.movementMode = context;
        Json.WriteAtomic(Path.Combine(root, "data", "state.json"), state);
        Open(() => pointer);
        if (context == "still")
        {
            Pump(1600);
            Check(EventTrace(name,"action-request").Length == 0, "The live automatic switch suppresses a due chapter scene");
            var manual = config.events.First(e => e.chapter > 0 && e.form == form && e.action != name);
            PickScene(manual);
            Check(EventTrace(manual.action, "action-request").Any(r => !(bool)r.data["automatic"]),
                "Manual chapter previews work while automatic life actions are off");
            EventMenu();
            ChangeOutsidePlayback(true);
            EventMenu(); Pump(1450);
            Check(menu.Visible && EventTrace(name, "action-request").Length == 0, "An open menu blocks automatic chapter draws");
            menu.Close();
        }
        Until(() => FullPose(name), "An actual " + context + " rest starts " + name, 12000);
        var trace = EventTrace(name,"ambient-draw").Single();
        Check(EventTrace(name, "action-request").Any(r => (bool)r.data["automatic"]) &&
            (string)trace.data["context"] == context, "The " + context + " draw plays the saved favorite");
        if (context == "parked")
        {
            pointer.X += 160 * scale;
            Until(() => Pose.StartsWith(form + "Float"), "The pointer leaving an automatic chapter resumes pursuit", 1000);
            CheckInterrupt(name,"follow-resume");
            Until(() => Pose.StartsWith(form + "Rest"), "Continuous follow parks again after the interrupted chapter", 10000);
            Check(State.isFollowingMouse && State.fleetClickThrough, "Automatic chapter wake preserves both follow preferences");
        }
        else if (context == "still")
        {
            Point ink = EventInk();
            Mouse(0x201,1,ink.X,ink.Y); Mouse(0x200,1,ink.X + 24,ink.Y); Mouse(0x202,0,ink.X,ink.Y);
            CheckInterrupt(name,"drag");
            Until(() => Pose == form + "Idle:0", "Dragging clears an automatically drawn chapter");
            Until(() => FullPose(name), "The single favorite is eligible again after the configured interval");
        }
        else
        {
            Until(() => Read<string>("action") != name, "The " + context + " chapter naturally finishes", 14000);
            Until(() => Read<object>("leg") != null, "The " + context + " route continues after the chapter", 9000);
            Check(EventTrace(name, "action-complete").Length == 1 && State.movementMode == context,
                "The pause resumes its original mode without replaying " + name);
        }
        pet.Close(); pet.Dispose();
        return new { context, action = name, form };
    }

    static void TestSchedule(string report, string[] selected)
    {
        var settings = PetConfig.Load(root);
        string path = Path.Combine(root, "pet.config.json"), baseline = File.ReadAllText(path);
        work = Screen.PrimaryScreen.WorkingArea; scale = 2;
        var windows = new List<object>();
        foreach (string context in restContexts) windows.Add(TestScheduleWindow(settings, context, baseline, selected));
        Json.WriteAtomic(report, new { passed = true, checks, windows,
            input = "Four real layered windows with shortened delays, targeted mouse messages and isolated profiles." });
    }
}
