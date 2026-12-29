using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace RalseiPet
{
    internal static class SelfTest
    {
        static readonly List<string> checks = new List<string>();
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception("FAILED: " + name);
            checks.Add(name);
        }
        static void TestCursorLock()
        {
            var detector = new CursorLockEvidence();
            var game = new IntPtr(1);
            var desktop = new Rectangle(-1920, 0, 3840, 1080);
            var client = new Rectangle(-1800, 50, 1200, 800);
            var center = new Point(-1200, 450);
            var pin = new Rectangle(-1500, 300, 1, 1);
            Check(detector.Sample(0, game, pin, desktop, client, false, pin.Location, false) &&
                !detector.NeedsMotion, "A point clip locks immediately, including off-center on a secondary monitor");
            Check(!detector.Sample(.1, game, desktop, desktop, client, false, center, false) &&
                !detector.Sample(10, game, desktop, desktop, client, false, center, false),
                "An ordinary pointer parked at the window center stays unlocked");
            Check(!detector.Sample(11, game, client, desktop, client, false, center, false),
                "Confining a visible pointer to a whole window alone is not a lock");
            Check(!detector.Sample(12, game, client, desktop, client, true, center, false) &&
                detector.Sample(12.3, game, client, desktop, client, true, center, false) && !detector.NeedsMotion,
                "A game hiding and centering its pointer in an explicit client clip locks while the mouse is idle");
            Check(!detector.Sample(13, game, desktop, desktop, client, true, center, false),
                "Releasing a client clip clears its evidence even while the pointer remains hidden");

            var fullscreen = new Rectangle(0, 0, 1920, 1080);
            center = new Point(960, 540);
            Check(!detector.Sample(14, game, fullscreen, fullscreen, fullscreen, true, center, false) &&
                !detector.Sample(20, game, fullscreen, fullscreen, fullscreen, true, center, false),
                "A fullscreen app hiding an idle cursor is not enough to pause follow");
            Check(!detector.Sample(20.1, game, fullscreen, fullscreen, fullscreen, true, center, true) &&
                detector.Sample(20.2, game, fullscreen, fullscreen, fullscreen, true, center, true) &&
                detector.Sample(45, game, fullscreen, fullscreen, fullscreen, true, center, false) &&
                !detector.NeedsMotion, "Repeated relative motion at a fixed cursor confirms a lock that survives idle time");
            Check(!detector.Sample(45.1, game, fullscreen, fullscreen, fullscreen, false, center, false),
                "Revealing the cursor for a game menu releases the lock at the same position");
            var anchor = new Point(640, 505);
            detector.Sample(46, game, fullscreen, fullscreen, fullscreen, true, anchor, false);
            detector.Sample(46.1, game, fullscreen, fullscreen, fullscreen, true, anchor, true);
            Check(detector.Sample(46.2, game, fullscreen, fullscreen, fullscreen, true, anchor, true) &&
                detector.Sample(46.3, game, fullscreen, fullscreen, fullscreen, true, center, true) &&
                !detector.Sample(47, game, fullscreen, fullscreen, fullscreen, true, center, true),
                "An off-center lock tolerates a brief cursor excursion and releases after ordinary movement resumes");
            detector.Sample(47.1, game, fullscreen, fullscreen, fullscreen, true, center, true);
            Check(!detector.Sample(47.2, new IntPtr(2), fullscreen, fullscreen, fullscreen, true, center, true),
                "Alt-Tab discards motion evidence belonging to the previous foreground window");
            Check(!detector.Sample(48, game, fullscreen, fullscreen, fullscreen, true, Point.Empty, true) &&
                !detector.Sample(48.1, game, fullscreen, fullscreen, fullscreen, true, Point.Empty, true) &&
                !detector.NeedsMotion, "Pushing a hidden pointer against a screen edge does not imply a lock");
            detector.Sample(49, game, fullscreen, fullscreen, fullscreen, false, center, false);
            detector.Sample(49.1, game, fullscreen, fullscreen, fullscreen, false, center, true);
            Check(!detector.Sample(49.2, game, fullscreen, fullscreen, fullscreen, false, anchor, true) &&
                detector.Sample(49.3, game, fullscreen, fullscreen, fullscreen, false, center, true) &&
                detector.Sample(49.4, game, fullscreen, fullscreen, fullscreen, true, center, false),
                "A visible cursor repeatedly warped back to center stays locked when the pet lets the game hide it");
            Check(detector.Sample(49.5, game, fullscreen, fullscreen, fullscreen, true, Point.Empty, true) &&
                !detector.Sample(50, game, fullscreen, fullscreen, fullscreen, true, Point.Empty, true),
                "One excursion to the edge is tolerated, while staying there clears the lock");
            anchor = new Point(-1400, 315);
            Check(!detector.Sample(51, game, client, desktop, client, false, anchor, false) && !detector.NeedsMotion &&
                !detector.Sample(51.2, game, client, desktop, client, false, anchor, false) && detector.NeedsMotion &&
                !detector.Sample(51.3, game, client, desktop, client, false, anchor, true) &&
                detector.Sample(51.4, game, client, desktop, client, false, anchor, true) &&
                !detector.Sample(51.5, game, desktop, desktop, client, false, anchor, false) && !detector.NeedsMotion,
                "A visible off-center warp can lock inside an explicit client clip and releases with the clip");
        }
        static void TestFollowShortcut(string root)
        {
            var profile = Json.Read<Dictionary<string, object>>(Path.Combine(root, "pet.config.json"));
            profile["multiplayerEnabled"] = false;
            profile["menuHotkey"] = profile["fleetHotkey"] = "Ctrl+Alt+G";
            string text = Json.Encode(profile);
            PetConfig migrated = PetConfig.LoadText(root, text, true);
            Check(migrated.menuHotkey == "Ctrl+Alt+G" && migrated.fleetHotkey == "Ctrl+Alt+Shift+G",
                "An old solo profile keeps its menu binding when its unused fleet shortcut conflicts");
            bool rejected = false;
            try { PetConfig.LoadText(root, text); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "New solo settings reject conflicting menu and follow shortcuts");
        }
        static void TestWindowDefaults(string root, string path)
        {
            var fields = Json.Read<Dictionary<string, object>>(Path.Combine(root, "pet.config.json"));
            fields.Remove("windowPinEnabled");
            fields.Remove("defaultWindowPinEnabled");
            fields.Remove("defaultWindowSnapEnabled");
            fields.Remove("desktopOnly");
            var defaults = PetConfig.LoadText(root, Json.Encode(fields), true);
            Check(!defaults.desktopOnly, "Older configurations keep pets above applications");
            fields["desktopOnly"] = true;
            Check(PetConfig.LoadText(root, Json.Encode(fields), true).desktopOnly,
                "Desktop-only display is a global preference");
            Check(!defaults.defaultWindowPinEnabled && !defaults.defaultWindowSnapEnabled,
                "Legacy configurations leave window snapping and pinning off");
            fields["windowPinEnabled"] = true;
            var migrated = PetConfig.LoadText(root, Json.Encode(fields), true);
            Check(migrated.defaultWindowPinEnabled && !migrated.defaultWindowSnapEnabled,
                "The old global pin switch becomes a new-pet default without enabling snapping");
            fields["defaultWindowPinEnabled"] = false;
            Check(PetConfig.MigrateWindowPin(fields) && !fields.ContainsKey("windowPinEnabled") &&
                !(bool)fields["defaultWindowPinEnabled"], "An explicit pin default wins and the old global key is removed");
            migrated.defaultWindowSnapEnabled = true;
            var primary = PetState.Load(path, migrated);
            var guest = new PetState(migrated);
            Check(primary.windowSnapEnabled && primary.windowPinEnabled && guest.windowSnapEnabled && guest.windowPinEnabled,
                "Fresh primary and invited pets share the configured window defaults");
        }
        static void TestScarfStep(string root)
        {
            const string key = "scarfSecondsPerStep";
            var fields = Json.Read<Dictionary<string, object>>(Path.Combine(root, "pet.config.json"));
            fields.Remove(key);
            Check(PetConfig.LoadText(root, Json.Encode(fields), true).scarfSecondsPerStep == 60,
                "Older profiles keep one minute per step");
            foreach (decimal value in new[] { .01m, .1m, .25m, .33m, 1m, 2.75m, 300m })
            {
                fields[key] = value;
                var config = PetConfig.LoadText(root, Json.Encode(fields), true);
                Check(config.scarfSecondsPerStep == value && config.ScarfStepHundredths == value * 100m,
                    "Preserve scarf step in hundredths: " + value);
            }
            foreach (object value in new object[] { null, true, "0.5", 0, -1, .001m, 1.234m, 300.01m })
            {
                fields[key] = value;
                bool rejected = false;
                try { PetConfig.LoadText(root, Json.Encode(fields), true); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "Reject invalid scarf step: " + value);
            }
            Check(ScarfRenderer.Clock(0) == "00:00" && ScarfRenderer.Clock(1) == "00:01" &&
                ScarfRenderer.Clock(100) == "00:01" && ScarfRenderer.Clock(125) == "00:02" &&
                ScarfRenderer.Clock(5999) == "01:00" && ScarfRenderer.Clock(359999) == "1:00:00" &&
                ScarfRenderer.Clock(9006125) == "25:01:02", "Fractional steps display whole seconds through minute and hour rollovers");
        }

        static void TestSceneVolume(string root, PetConfig config)
        {
            var fields = Json.Read<Dictionary<string, object>>(Path.Combine(root, "pet.config.json"));
            fields.Remove("sceneVolumePercent");
            Check(PetConfig.LoadText(root, Json.Encode(fields), true).sceneVolumePercent == 100,
                "Older profiles keep their original volume");
            foreach (int percent in new[] { -1, 101 })
            {
                fields["sceneVolumePercent"] = percent;
                bool rejected = false;
                try { PetConfig.LoadText(root, Json.Encode(fields)); }
                catch (InvalidDataException) { rejected = true; }
                Check(rejected, "Reject out-of-range volume " + percent);
            }

            // Two stereo frames and a one-byte JUNK chunk with RIFF padding.
            byte[] wave = {
                82,73,70,70,54,0,0,0,87,65,86,69, 74,85,78,75,1,0,0,0,11,0,
                102,109,116,32,16,0,0,0,1,0,2,0, 68,172,0,0,16,177,2,0,4,0,16,0,
                100,97,116,97,8,0,0,0,0,128,255,127, 0,0,0,32
            };
            byte[] copy = (byte[])wave.Clone();
            Check(SceneSounds.ScalePcm16(copy, 100) && copy.SequenceEqual(wave),
                "Full volume preserves every byte");
            Check(SceneSounds.ScalePcm16(copy, 50) && BitConverter.ToInt16(copy, 54) == -16384 &&
                BitConverter.ToInt16(copy, 56) == 16383 && BitConverter.ToInt16(copy, 58) == 0 &&
                BitConverter.ToInt16(copy, 60) == 4096 && copy.Take(54).SequenceEqual(wave.Take(54)),
                "Half volume scales both channels toward zero and leaves the RIFF header and padding intact");
            Check(SceneSounds.ScalePcm16(copy, 0) && BitConverter.ToInt64(copy, 54) == 0,
                "Zero volume silences both channels");
            copy[50] = 12;
            Check(!SceneSounds.ScalePcm16(copy, 50), "Reject a truncated audio chunk");

            foreach (string cue in config.animations.Values.Select(c => c.sound).Where(c => c != null)
                .Concat(new[] { "snd_your_long" }).Distinct())
                Check(SceneSounds.ScalePcm16(File.ReadAllBytes(Path.Combine(root, "assets", "sounds", cue + ".wav")), 37),
                    "Volume adjustment supports " + cue);
        }
        static void TestObsOverlay()
        {
            var primary = System.Windows.Forms.Screen.PrimaryScreen;
            Check(PetWindow.ObsDisplayBounds(null, null) == primary.Bounds, "An unconfigured OBS source follows the primary display");
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                Check(PetWindow.ObsDisplayBounds(null, screen.DeviceName) == screen.Bounds,
                    "OBS uses the selected desktop bounds for " + screen.DeviceName);
                const string prefix = @"\\.\DISPLAY";
                if (screen.DeviceName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    Check(PetWindow.ObsDisplayBounds(screen.DeviceName.Substring(prefix.Length), "disconnected") == screen.Bounds,
                        "A pinned OBS URL overrides the menu display for " + screen.DeviceName);
            }
            Check(PetWindow.ObsDisplayBounds(null, "disconnected").IsEmpty,
                "A disconnected selected display leaves the OBS source transparent");
            var monitor = new Rectangle(-1600, 120, 1600, 900);
            var known = new HashSet<int>();
            var reader = new System.Web.Script.Serialization.JavaScriptSerializer();
            using (var bitmap = new Bitmap(2, 1))
            {
                bitmap.SetPixel(1, 0, Color.FromArgb(128, 255, 0, 0));
                using (var surface = new Surface(bitmap, 2))
                {
                    var snapshot = new ObsSnapshot(monitor, known);
                    snapshot.Add(new IntPtr(1), surface, new Point(-1500, 220), 255);
                    var initial = reader.Deserialize<Dictionary<string, object>>(snapshot.Encode(true));
                    var images = (Dictionary<string, object>)initial["images"];
                    using (var stream = new MemoryStream(Convert.FromBase64String((string)images[surface.FrameId.ToString()])))
                    using (var png = new Bitmap(stream))
                        Check(png.Size == new Size(4, 2) && png.GetPixel(0, 0).A == 0 && png.GetPixel(2, 1).A == 128 &&
                            png.GetPixel(2, 1).R >= 254, "OBS exports scaled sprite pixels with their original alpha");

                    snapshot = new ObsSnapshot(monitor, known);
                    snapshot.Add(new IntPtr(1), surface, new Point(-1400, 320), 89);
                    snapshot.Add(new IntPtr(2), surface, new Point(-1300, 320), 0);
                    snapshot.Add(new IntPtr(3), surface, new Point(100, 320), 255);
                    var moved = reader.Deserialize<Dictionary<string, object>>(snapshot.Encode(false));
                    var sprites = (System.Collections.ArrayList)moved["sprites"];
                    var sprite = (Dictionary<string, object>)sprites[0];
                    Check(sprites.Count == 1 && (int)sprite["x"] == 200 && (int)sprite["y"] == 200 &&
                        (int)sprite["alpha"] == 89 && ((Dictionary<string, object>)moved["images"]).Count == 0,
                        "OBS updates position and opacity on a cached frame and omits invisible or off-monitor pets");
                }
            }
        }
        public static int Run(string root)
        {
            string report = Path.Combine(root, "verification", "self-test.json");
            string tempState = Path.Combine(Path.GetTempPath(), "ralsei-state-" + Guid.NewGuid().ToString("N") + ".json");
            checks.Clear();
            try
            {
                PetConfig config = PetConfig.Load(root);
                TestCursorLock();
                TestFollowShortcut(root);
                TestWindowDefaults(root, tempState);
                TestScarfStep(root);
                TestSceneVolume(root, config);
                TestWindClock(config);
                TestUpWindPoses();
                Clip varied = new Clip { frames = new[] { 1, 0, 1 }, frameTicks = new[] { 3.0, 9.0, 6.0 }, speed = 2 };
                AnimationClock custom = new AnimationClock(varied, 30, 2, 0);
                Check(custom.Sample(0.049).sourceFrame == 1 && custom.Sample(0.05).sourceFrame == 0 && custom.Sample(0.20).sourceFrame == 1 && custom.Sample(0.6).complete,
                    "Per-frame durations, repeated frames, speed multiplier and loop count work");
                AnimationClock idle = new AnimationClock(config.animations["whiteIdle"], config.gameFramesPerSecond, 0, 0);
                Check(!idle.Sample(100000).complete, "Idle continues indefinitely");
                TestBehaviors();
                TestFinalPose();
                TestEvents(config);
                TestWalking(config);
                TestInteraction(config);
                TestObsOverlay();

                ClickTracker clicks = new ClickTracker();
                Size tolerance = new Size(4, 4);
                clicks.Begin(new Point(10, 10), 0); clicks.Move(new Point(80, 60), tolerance);
                Check(!clicks.End(new Point(80, 60), 0.10, 500, tolerance), "Dragging does not toggle form");
                clicks.Begin(new Point(80, 60), 0.15);
                Check(!clicks.End(new Point(80, 60), 0.20, 500, tolerance), "Click immediately after drag is not a double-click");
                clicks.Begin(new Point(80, 60), 0.25);
                Check(clicks.End(new Point(80, 60), 0.30, 500, tolerance), "Two completed stationary clicks toggle immediately");
                clicks.Begin(new Point(80, 60), 1);
                Check(!clicks.End(new Point(80, 60), 2, 500, tolerance), "Long press does not count toward double-click");
                clicks.Begin(new Point(80, 60), 2.1);
                Check(!clicks.End(new Point(80, 60), 2.2, 500, tolerance), "Click after a long press is isolated");
                clicks.Begin(new Point(80, 60), 2.25); clicks.Move(new Point(120, 60), tolerance); clicks.Move(new Point(80, 60), tolerance);
                Check(!clicks.End(new Point(80, 60), 2.3, 500, tolerance), "Returning a drag to its start still suppresses double-click");

                using (AssetBank bank = new AssetBank(root, config))
                {
                    Bitmap rightHead = bank.Get("windowHangRight", 0), upHead = bank.Get("windowHangUp", 0);
                    Bitmap stepped = bank.Get("windowHangPressed", 2);
                    bool matchesHead = true;
                    int eyeChanges = 0;
                    var glasses = new Rectangle(28, 30, 10, 7);
                    for (int y = 0; y < upHead.Height; y++)
                        for (int x = 0; x < upHead.Width; x++)
                        {
                            int original = rightHead.GetPixel(x, y).ToArgb();
                            int actual = upHead.GetPixel(x, y).ToArgb();
                            matchesHead &= actual == (glasses.Contains(x, y) ? stepped.GetPixel(x, y + 2).ToArgb() : original);
                            if (original != actual) eyeChanges++;
                        }
                    Check(matchesHead && eyeChanges == 23, "Upward gaze uses only the stepped-on eyes and rims on the unpressed right pose");
                    Check(PetWindow.LongReach(20) == 0 && PetWindow.LongReach(21) == 11 &&
                        PetWindow.LongReach(27) == 35 && PetWindow.LongReach(32) == 32 &&
                        PetWindow.LongReach(56) == 32 && PetWindow.LongReach(65) == 0,
                        "The spoken cue leads into the twelve-tick overshoot, hold and desktop return");
                    foreach (int extent in new[] { 32, 64, 70 })
                    foreach (int left in new[] { 0, extent / 2, extent })
                    using (var extended = bank.LongPose(left, extent - left))
                    {
                        bool linked = true;
                        for (int x = 3; x < 38 + extent; x++)
                        {
                            bool opaque = false;
                            for (int y = 19; y < AssetBank.Ground; y++) opaque |= extended.GetPixel(x, y).A != 0;
                            linked &= opaque;
                        }
                        for (int y = 7; y <= 32; y++)
                            linked &= extended.GetPixel(AssetBank.Center + left, y).A != 0;
                        for (int x = 38 + extent; x < extended.Width; x++)
                            for (int y = 19; y < AssetBank.Ground; y++)
                                linked &= extended.GetPixel(x, y).A == 0;
                        Check(linked, "Hanging parts stay connected at left/right reach " + left + "/" + (extent - left));
                    }
                    foreach (KeyValuePair<string, Bitmap> frame in bank.Frames)
                    {
                        string[] parts = frame.Key.Split(':');
                        if (config.animations[parts[0]].sceneCanvas)
                        {
                            Bitmap picture = frame.Value;
                            Check(picture.Width == AssetBank.SceneWidth && picture.Height == AssetBank.SceneHeight &&
                                !bank.BoundsOf(parts[0]).IsEmpty, frame.Key + " preserves the full scene on its anchored canvas");
                            byte[] original = AssetBank.ScalePixels(picture, 1), doubled = AssetBank.ScalePixels(picture, 2);
                            bool matches = true;
                            for (int y = 0; y < picture.Height * 2; y++)
                                for (int x = 0; x < picture.Width * 2; x++)
                                {
                                    int p = ((y / 2) * picture.Width + x / 2) * 4;
                                    int q = (y * picture.Width * 2 + x) * 4;
                                    for (int k = 0; k < 4; k++) matches &= original[p + k] == doubled[q + k];
                                }
                            Check(matches, frame.Key + " preserves every composited pixel at 2x");
                            continue;
                        }
                        int bottom = 0, leftmost = frame.Value.Width, rightmost = -1;
                        for (int y = 0; y < frame.Value.Height; y++)
                            for (int x = 0; x < frame.Value.Width; x++)
                                if (frame.Value.GetPixel(x, y).A > 0)
                                {
                                    bottom = Math.Max(bottom, y + 1);
                                    leftmost = Math.Min(leftmost, x); rightmost = Math.Max(rightmost, x);
                                }
                        int index = Int32.Parse(parts[1]), expected = AssetBank.Ground;
                        if (parts[0].EndsWith("WalkUp") || parts[0].EndsWith("WalkDown")) expected = 44 + index % 2;
                        if (parts[0].StartsWith("whiteWalkUpWind") || parts[0].StartsWith("whiteWalkDownWind"))
                            expected = 44 + index % 2;
                        if (parts[0].StartsWith("whiteClimbSide"))
                        {
                            expected = (index == 1 || index == 4 || index == 5) ? 45 : 44;
                            Check(parts[0].EndsWith("Left") ? leftmost == 0 : rightmost == AssetBank.BodyWidth - 1,
                                frame.Key + " touches the wall at its outermost opaque pixel");
                        }
                        if (parts[0] == "whiteClimb") expected = 45 - 4 * (index % 2);
                        if (parts[0].StartsWith("windowHang"))
                        {
                            expected = index == 2 ? 46 : 45;
                            bool continuous = true;
                            for (int row = 7; row <= 32; row++)
                                continuous &= frame.Value.GetPixel(AssetBank.Center, row).A != 0;
                            Check(continuous, frame.Key + " keeps the scarf connected to the window edge");
                        }
                        if (parts[0].StartsWith("whiteLand")) expected = AssetBank.Ground - config.interaction.landingLiftPixels;
                        if (parts[0].Contains("Float")) expected = parts[0].StartsWith("white") ? 39 : (index == 4 ? 42 : 43);
                        Check(bottom == expected, frame.Key + " retains its original motion relative to the common anchor");
                        Check(frame.Value.GetPixel(0, 0).A == 0 && frame.Value.GetPixel(AssetBank.Width - 1, AssetBank.Height - 1).A == 0, frame.Key + " margins are alpha-transparent");
                        byte[] enlarged = AssetBank.ScalePixels(frame.Value, 4);
                        bool exact = true;
                        for (int y = 0; y < AssetBank.Height * 4; y++)
                            for (int x = 0; x < AssetBank.Width * 4; x++)
                            {
                                Color c = frame.Value.GetPixel(x / 4, y / 4);
                                int p = (y * AssetBank.Width * 4 + x) * 4;
                                exact &= enlarged[p] == c.B * c.A / 255 && enlarged[p + 1] == c.G * c.A / 255 && enlarged[p + 2] == c.R * c.A / 255 && enlarged[p + 3] == c.A;
                            }
                        Check(exact, frame.Key + " every pixel is an exact 4x4 block");
                    }
                    for (int i = 0; i < 4; i++)
                    {
                        Bitmap left = bank.Get("whiteFloatLeft", i), right = bank.Get("whiteFloatRight", i);
                        bool mirrored = true;
                        for (int y = 0; y < left.Height; y++) for (int x = 1; x <= 31; x++)
                            mirrored &= left.GetPixel(x, y) == right.GetPixel(32 - x, y);
                        Check(mirrored, "Hover frame " + i + " mirrors original pixels around a stable center");
                    }
                }
                TestInitialProfile(tempState);
                Json.WriteAtomic(tempState, new PetState { x = -300, y = 240, scale = 6, form = "black", positioned = true });
                PetState roundtrip = PetState.Load(tempState, 4);
                Check(roundtrip.x == -300 && roundtrip.y == 240 && roundtrip.scale == 6 && roundtrip.form == "black", "Position including negative monitor coordinates, scale and form round-trip");
                PetState defaults = new PetState();
                Check(defaults.automaticIdle, "New companions enable ambient actions by default");
                Check(defaults.fleetFollowStyle == FollowStyle.Spring, "New fleets default to spring follow");
                roundtrip.fleetSlots = new List<int> { 2, 0 };
                roundtrip.fleetGhostMode = true;
                roundtrip.fleetDispersed = true;
                roundtrip.fleetFollowStyle = FollowStyle.Path;
                Check(defaults.movementMode == Walking.Still && !defaults.hasHome, "New companions start still without a pinned spot");
                roundtrip.movementMode = Walking.Nearby;
                roundtrip.hasHome = roundtrip.hasCenter = true;
                roundtrip.homeX = -740; roundtrip.homeY = 241; roundtrip.centerX = -501; roundtrip.centerY = 320;
                roundtrip.automaticIdle = false; Json.WriteAtomic(tempState, roundtrip);
                Check(!PetState.Load(tempState, 4).automaticIdle, "Automatic ambient-action preference survives restart");
                PetState restored = PetState.Load(tempState, 4);
                Check(restored.fleetDispersed && restored.fleetGhostMode == true &&
                    restored.fleetSlots.Count == 2 && restored.fleetSlots[0] == 2 && restored.fleetSlots[1] == 0,
                    "Fleet order with a non-primary head, dispersal and ghost preference survive restart");
                Check(restored.fleetFollowStyle == FollowStyle.Path,
                    "The path preference survives restart");
                Check(restored.movementMode == Walking.Nearby && restored.hasHome && restored.hasCenter &&
                    restored.homeX == -740 && restored.homeY == 241 && restored.centerX == -501 && restored.centerY == 320,
                    "Mode, roaming center and independent pinned feet survive restart");
                Json.WriteAtomic(report, new { passed = true, count = checks.Count, checks }, false);
                return 0;
            }
            catch (Exception ex)
            {
                Json.WriteAtomic(report, new { passed = false, count = checks.Count, checks, error = ex.ToString() }, false);
                return 1;
            }
            finally
            {
                File.Delete(tempState);
                File.Delete(tempState + ".bak");
                File.Delete(tempState + ".tmp");
            }
        }

        static PetConfig Clone(PetConfig config)
        { return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<PetConfig>(Json.Encode(config)); }

        static void TestInitialProfile(string path)
        {
            var defaults = new PetConfig();
            var state = PetState.Load(path, defaults);
            Check(state.scale == 5 && new PetState(defaults).scale == 5,
                "Fresh primary and invited pets default to 5x");
            Check(state.favoriteAnimations.Count == 6 && new PetState().favoriteAnimations.Count == 0,
                "Only the first primary profile starts with shared favorites");
            Json.WriteAtomic(path, new { form = "black", scale = 4 });
            var legacy = PetState.Load(path, new PetConfig { defaultWindowPinEnabled = true, defaultWindowSnapEnabled = true });
            Check(legacy.scale == 4, "A saved scale takes precedence over the new default");
            Check(!legacy.windowPinEnabled && !legacy.windowSnapEnabled, "New defaults leave existing pets unchanged");
            Check(legacy.favoriteAnimations.Count == 0, "Legacy saves without favorites remain empty");
            state.windowPinEnabled = true;
            state.favoriteAnimations.Clear();
            state.favoriteAnimations.Add("wave");
            Json.WriteAtomic(path, state);
            state.favoriteAnimations.Clear();
            Json.WriteAtomic(path, state);
            Check(PetState.Load(path, 4).favoriteAnimations.Count == 0, "Cleared favorites stay empty across restarts");
            File.WriteAllText(path, "{");
            var recovered = PetState.Load(path, 4);
            Check(recovered.windowPinEnabled && !recovered.windowSnapEnabled, "Backup recovery preserves individual window preferences");
            Check(recovered.favoriteAnimations.Count == 1 && recovered.favoriteAnimations[0] == "wave",
                "Backup recovery keeps only the saved favorites");
        }

        static void TestUpWindPoses()
        {
            var clips = new Dictionary<string, Clip>();
            var interaction = new InteractionConfig();
            foreach (bool expanded in new[] { false, true })
            {
                if (expanded)
                    foreach (string side in new[] { "L", "R" })
                    {
                        clips["whiteWalkUpWind" + side + "Strong"] = new Clip { sprite = "spr_ralsei_block_up_wind" };
                        clips["backWind" + side + "Strong"] = new Clip { sprite = "spr_ralsei_walk_up_windy_simple" };
                    }
                interaction.SupplyPoses(clips, null);
                foreach (string side in new[] { "L", "R" })
                {
                    Clip walk = clips["whiteWalkUpWind" + side + "Strong"];
                    Check(walk.sprite == "spr_ralsei_walku_wind" + side.ToLowerInvariant() &&
                        String.Join(",", walk.frames) == "0,1,2,3" && !walk.mirrorX,
                        "Strong wind uses the directional upward walking frames, side=" + side + ", expanded=" + expanded);
                    Clip idle = clips["backWind" + side + "Strong"];
                    Check(idle.sprite == "spr_ralsei_idleu_wind" + side.ToLowerInvariant() &&
                        String.Join(",", idle.frames) == "0,1,2,3" && !idle.mirrorX,
                        "Stopping after an upward walk uses the directional back idle, side=" + side + ", expanded=" + expanded);
                }
            }
        }

        static void TestWindClock(PetConfig config)
        {
            Clip wind = config.animations["wind"];
            double rate = config.gameFramesPerSecond * wind.speed;
            var clock = new AnimationClock(wind, config.gameFramesPerSecond, 3, 0);
            double ticks = 0;
            for (int loop = 0; loop < 3; loop++)
                for (int i = 0; i < wind.frames.Length; i++)
                {
                    double frameTicks = wind.frameTicks[i];
                    AnimationSample start = clock.Sample(ticks / rate);
                    AnimationSample last = clock.Sample((ticks + frameTicks * .999) / rate);
                    Check(!start.complete && !last.complete && start.loop == loop && last.loop == loop &&
                        start.sequenceIndex == i && last.sequenceIndex == i && start.sourceFrame == wind.frames[i] &&
                        last.sourceFrame == wind.frames[i], "Configured wind loop " + loop + " preserves frame interval " + i);
                    ticks += frameTicks;
                }
            Check(clock.Sample(ticks / rate).complete, "Wind finishes after three configured cycles");
        }

        static void TestEvents(PetConfig config)
        {
            PetConfig legacy = Clone(config);
            legacy.events = null;
            legacy.animations["customIdle"] = legacy.animations["whiteIdle"];
            PetConfig.Validate(legacy);
            Check(legacy.events.Length == 0 && legacy.CanPlay("glasses", "white") && !legacy.CanPlay("glasses", "black"),
                "A profile without the event menu retains the original form restrictions");
            foreach (PetEvent scene in config.events)
            {
                string other = scene.form == "white" ? "black" : "white";
                Check(config.CanPlay(scene.action, scene.form) && !config.CanPlay(scene.action, other),
                    scene.action + " requires its original form");
                PetConfig test = Clone(config);
                test.ambient.intervalSecondsMin = test.ambient.intervalSecondsMax = 1;
                IdleScheduler scheduler = new IdleScheduler(test, new Random(5), 0, false, new[] {scene.action});
                Check(scheduler.Next(6, other) == null && scheduler.Next(6, scene.form) == scene.action,
                    scene.action + " follows the active form when favorited");
                scheduler.Started(scene.action); scheduler.Finished(scene.action, 7);
                Check(scheduler.Next(7.9, scene.form) == null && scheduler.Next(8, scene.form) == scene.action,
                    scene.action + " schedules the next favorite after completion");
                ActionPlayback playback = new ActionPlayback(config, config.actions[scene.action], new Random(1), 0, actionId: scene.action);
                AnimationSample opening = playback.Sample(0);
                bool fadesIn = config.animations[opening.clip].fadeInTicks > 0;
                Check(playback.SceneMix(config, opening, 0) == (fadesIn ? 0 : 16), scene.action + " opens at the configured pixel mix");
                double end = playback.totalSeconds - 0.000001;
                AnimationSample closing = playback.Sample(end);
                bool fadesOut = config.animations[closing.clip].fadeOutTicks > 0;
                Check(playback.SceneMix(config, closing, end) == (fadesOut ? 0 : 16) && playback.Sample(playback.totalSeconds).complete,
                    scene.action + " ends after its last frame and transition");
            }
        }

        static void TestSpringFleetTurns(PetConfig config)
        {
            int[] counts = { 2, 6, 12, 12, 64 };
            // Horizontal distance to the starting centroid in source pixels. The
            // second twelve-member fleet is folded, the 64-member fleet fully stretched.
            double[] centers = { 20.5, 102.5, 225.5, 11, 1291.5 };
            double[] expectedTravel = { 20.5, 102.5, 225.5, 68, 250 };
            foreach (int zoom in new[] { 1, 4 })
            foreach (int direction in new[] { -1, 1 })
            foreach (int fps in new[] { 30, 120 })
            for (int i = 0; i < counts.Length; i++)
            {
                int width = 1000 * zoom;
                Rectangle bounds = Rectangle.FromLTRB(-width / 2, -200, width / 2, 200);
                var head = new MouseFollow(Point.Empty, direction, zoom, config, 0, true, FollowStyle.Spring);
                // Park with the pointer on either side of the head, as after a slow
                // approach or a flick past the pointer. Neither may get a head start.
                int restX = (fps == 30 ? 30 : -30) * zoom * direction;
                Point pointer = new Point(restX, 0);
                int spacing = FollowFormation.SpringSpacing(zoom, 35);
                double center = -direction * centers[i] * zoom;
                head.SetSpringFleetGeometry(counts[i], center, spacing, width);
                head.Advance(.01, pointer, bounds);
                head.Advance(1, pointer, bounds);
                int boundary = (int)Math.Ceiling((35 + expectedTravel[i]) * zoom);
                bool held = head.HaltReady;
                int tick = 0;
                while (pointer.X != -direction * (boundary - 1))
                {
                    // The remaining links can settle while the cursor is reversing.
                    head.SetSpringFleetGeometry(counts[i], pointer.X == restX ? center : 0, spacing, width);
                    int pull = (int)Math.Round(80.0 * zoom * ++tick / fps);
                    pointer.X = direction * Math.Max(1 - boundary, direction * restX - pull);
                    head.Advance(1 + tick / (double)fps, pointer, bounds);
                    held &= head.HaltReady && !head.Moving && head.Position == Point.Empty && head.SpringTravelDirection == direction;
                }
                head.Advance(2 + tick / (double)fps, pointer, bounds);
                Check(held && head.HaltReady && !head.Moving && head.Position == Point.Empty,
                    "The parked head of a " + counts[i] + "-member fleet stays fixed through a pull to one pixel before " +
                    boundary + " and a pause at " + zoom + "x, direction " + direction + ", " + fps + " Hz");
                pointer.X -= direction;
                head.Advance(2 + (tick + 1) / (double)fps, pointer, bounds);
                Check(head.SpringTravelDirection == -direction && !head.HaltReady && head.Moving,
                    "The cursor crossing the boundary releases the " + counts[i] + "-member fleet on that tick");
            }

            foreach (Point pull in new[] { new Point(80, 0), new Point(0, -80), new Point(-2, 80) })
            {
                var head = new MouseFollow(Point.Empty, 1, 1, config, 0, true, FollowStyle.Spring);
                Rectangle bounds = Rectangle.FromLTRB(-500, -500, 500, 500);
                head.SetSpringFleetGeometry(12, -225, 41, 1000);
                head.Advance(.01, Point.Empty, bounds);
                head.Advance(1, Point.Empty, bounds);
                head.Advance(1.02, pull, bounds);
                Check(head.Moving && !head.HaltReady, "Forward and vertical pulls use the ordinary spring wake distance " + pull);
            }

            Rectangle work = new Rectangle(0, 0, 1600, 1000);
            int step = FollowFormation.SpringSpacing(4, 35);
            int edgeX = Walking.Bounds(work, 4).Left + 2 * step;
            foreach (int x in new[] { edgeX, edgeX - 1 })
                Check(FollowFormation.SpringLinkOffset(new Point(x, 400), work, 4, 1, 6, -1, 35) == new Point(-step, 0),
                    "Crossing a row boundary by one pixel keeps the first spring link on the same side");
        }

        static void TestFixedPathRings(InteractionConfig config, Rectangle work, Point pointer)
        {
            var ring = new HoverRing();
            Rectangle ink = new Rectangle(1, 14, 31, 25);
            for (int i = 0; i < PetWindow.MaxCompanions; i++) ring.SetMember(i, ink, 1);
            foreach (int count in new[] { 2, 8, 9, 12, 24, 25, 48, 49, 64 })
            {
                var motion = new RingHeading();
                motion.Track(pointer);
                Point[] slots = new Point[count];
                var bodies = new List<Rectangle>();
                double previousRadius = 0;
                for (int first = 0, capacity = 8; first < count; capacity += 8)
                {
                    int end = Math.Min(count, first + capacity);
                    double minRadius = Double.MaxValue, maxRadius = 0;
                    bool clear = true;
                    for (int i = first; i < end; i++)
                    {
                        slots[i] = ring.Slot(motion, work, i, count, config);
                        Rectangle body = ink;
                        body.Offset(Walking.Window(slots[i], 1));
                        clear &= work.Contains(body) && !bodies.Exists(other => body.IntersectsWith(other));
                        bodies.Add(body);
                        double dx = (body.Left + body.Width / 2.0 - pointer.X) / 1.35;
                        double dy = body.Top + body.Height / 2.0 - pointer.Y;
                        double radius = Math.Sqrt(dx * dx + dy * dy);
                        minRadius = Math.Min(minRadius, radius); maxRadius = Math.Max(maxRadius, radius);
                    }
                    Check(clear && maxRadius - minRadius < 2 && minRadius > previousRadius + 2,
                        "The next " + (end - first) + " seats share a separate, unobstructed ellipse in the " + count + "-member fleet");
                    previousRadius = maxRadius;
                    first = end;
                }
                int time = 0;
                // At this scale the compact guide fits one sprite on either side of its center.
                double rx = ink.Width / 2.0 + 2;
                double ry = rx / 1.35;
                double focus = Math.Sqrt(rx * rx - ry * ry);
                Point parkedSeat = Point.Empty;
                foreach (Point p in new[] { new Point(pointer.X + 100, pointer.Y), new Point(pointer.X + 97, pointer.Y),
                    new Point(pointer.X - 100, pointer.Y), new Point(pointer.X - 100, pointer.Y + 80),
                    work.Location, new Point(work.Right - 1, work.Bottom - 1) })
                {
                    time++;
                    motion.Track(p);
                    bodies.Clear();
                    Point firstSeat = ring.Slot(motion, work, 0, count, config);
                    bool clear = true;
                    for (int i = 0; i < count; i++)
                    {
                        Point seat = ring.Slot(motion, work, i, count, config);
                        clear &= seat.X - firstSeat.X == slots[i].X - slots[0].X &&
                            seat.Y - firstSeat.Y == slots[i].Y - slots[0].Y;
                        seat.Y += (int)Math.Round(ring.BobOffset(i, Math.PI / 2));
                        Rectangle body = ink;
                        body.Offset(Walking.Window(seat, 1));
                        clear &= work.Contains(body) && !bodies.Exists(other => body.IntersectsWith(other));
                        bodies.Add(body);
                    }
                    Check(clear, "All slots translate together and remain clear through turns and at screen edges");
                    if (time > 4) continue;
                    if (time == 1) parkedSeat = firstSeat;
                    if (time == 2)
                        Check(firstSeat == parkedSeat, "The ring waits while the pointer crosses between its foci");
                    else
                    {
                        int direction = time == 1 ? 1 : -1;
                        int centerX = pointer.X + firstSeat.X - slots[0].X;
                        Check(Math.Abs((p.X - centerX) * direction - focus) < 2 &&
                            firstSeat.Y - slots[0].Y == p.Y - pointer.Y && motion.TravelFacing == direction,
                            "The cursor reaches the leading focus and vertical travel preserves it");
                    }
                }
            }
        }

        static void TestLevelPathRings()
        {
            var work = new Rectangle(0, 0, 2560, 1440);
            var pointer = new Point(1280, 720);
            var config = new InteractionConfig { followPathHorizontalDistance = 35 };
            var ring = new HoverRing();
            var bounds = new Rectangle[26];
            var scales = new int[bounds.Length];
            for (int i = 0; i < bounds.Length; i++)
            {
                bounds[i] = i % 3 == 0 ? new Rectangle(1, 4, 31, 39) : new Rectangle(1, 14, 31, 25);
                scales[i] = i % 5 == 1 ? 3 : 2;
                ring.SetMember(i, bounds[i], scales[i]);
            }
            foreach (int count in new[] { 2, 7, 12, 13, 26 })
            foreach (double amplitude in new[] { 0.0, 2.0 })
            {
                config.followPathBobAmplitude = amplitude;
                var motion = new RingHeading();
                motion.Track(pointer);
                int initialX = ring.Slot(motion, work, 0, count, config).X;
                foreach (int dx in new[] { 0, 80, -80 })
                {
                    var cursor = new Point(pointer.X + dx, pointer.Y);
                    motion.Track(cursor);
                    int centerX = pointer.X + ring.Slot(motion, work, 0, count, config).X - initialX;
                    foreach (double phase in new[] { -Math.PI / 2, 0, Math.PI / 2 })
                    {
                        var centers = new PointF[count];
                        for (int i = 0; i < count; i++)
                        {
                            Point feet = ring.Slot(motion, work, i, count, config);
                            double bob = ring.BobOffset(i, phase);
                            Point origin = Walking.Window(feet, scales[i]);
                            centers[i] = new PointF(origin.X + (bounds[i].Left + bounds[i].Width / 2f) * scales[i],
                                origin.Y + (bounds[i].Top + bounds[i].Height / 2f) * scales[i]);
                            double side = centers[i].X - centerX;
                            if (Math.Abs(side) > 1 && amplitude > 0 && phase != 0)
                                Check(Math.Sign(bob) == Math.Sign(side * phase), "Opposing path seats alternate which side rises");
                        }
                        for (int first = 0, capacity = 8; first < count; capacity += 8)
                        {
                            int end = Math.Min(count, first + capacity);
                            bool level = true;
                            for (int i = first; i < end; i++)
                            {
                                PointF seat = centers[i];
                                level &= Array.FindIndex(centers, first, end - first, other =>
                                    Math.Abs(seat.X + other.X - 2 * centerX) <= 1 &&
                                    Math.Abs(seat.Y - other.Y) <= 1) >= 0;
                            }
                            Check(level, String.Format("Path seats {0}..{1} mirror across the ellipse center at travel {2}, bob {3} and phase {4:F2}",
                                first, end - 1, dx, amplitude, phase));
                            first = end;
                        }
                    }
                }
            }
        }

        static void TestInteraction(PetConfig config)
        {
            var hang = config.animations["windowHangRight"];
            var torso = Array.Find(hang.props, prop => prop.sprite == "spr_plat_ralsei_hanging_torso");
            Check(torso != null && torso.x == 6 + config.animations["windowFalling"].offsetX,
                "The PLAT fall starts on the hanging torso's horizontal origin");
            ClickTracker c = new ClickTracker();
            Point p = new Point(-513, 809);
            Size tolerance = new Size(4, 4);
            c.Begin(p, 0); c.End(p, 0.1, 500, tolerance);
            Check(!c.TakeSingle(0.59, 500) && c.TakeSingle(0.61, 500) && !c.TakeSingle(1, 500),
                "A single click fires once after the Windows double-click interval");
            c.Begin(p, 1); c.End(p, 1.1, 500, tolerance); c.Begin(p, 1.2);
            Check(!c.TakeSingle(1.3, 500) && c.End(p, 1.4, 500, tolerance) && !c.TakeSingle(3, 500),
                "A double-click cancels the pending single");
            c.Begin(p, 4); c.End(p, 6, 500, tolerance);
            Check(!c.TakeSingle(8, 500), "A long press emits neither click response");
            c.Begin(p, 9); c.End(p, 9.1, 500, tolerance); c.Begin(p, 9.2); c.Move(new Point(-460, 800), tolerance);
            c.End(p, 9.4, 500, tolerance);
            Check(!c.TakeSingle(10, 500), "Dragging away and back clears a pending click");
            Point other = new Point(p.X + 20, p.Y);
            c.Begin(p, 10); c.End(p, 10.1, 500, tolerance); c.Begin(other, 10.2);
            Check(!c.End(other, 10.3, 500, tolerance) && c.TakeSingle(10.31, 500) && c.TakeSingle(11, 500),
                "Two quick clicks outside the system double-click rectangle remain separate singles");
            PointerAttention attention = new PointerAttention();
            bool stroked;
            Point side = new Point(-8, 18);
            Check(attention.Observe(side, 0, 0.45, out stroked) == Gaze.None &&
                attention.Observe(side, 0.5, 0.45, out stroked) == Gaze.Left &&
                attention.Observe(side, 4, 0.45, out stroked) == Gaze.None &&
                attention.Observe(side, 8, 0.45, out stroked) == Gaze.None, "Hover waits, faces the pointer and releases a parked cursor");
            attention.Reset();
            foreach (int x in new[] { 9, 10, 8, 10, 9, 12 }) attention.Observe(new Point(x, 12), 9, .45, out stroked);
            Check(!stroked, "Small jitter on the head does not count as a stroke");
            attention.Reset();
            int events = 0;
            int[] path = { 8, 14, 20, 12, 8, 17 };
            for (int i = 0; i < path.Length; i++)
            { attention.Observe(new Point(path[i], 13), 10 + .08 * i, .45, out stroked); if (stroked) events++; }
            Check(events == 1, "Two substantial reversals at the head yield one stroke");
            attention.Reset();
            for (int i = 0; i < path.Length; i++)
            { attention.Observe(new Point(path[i], 34), 11 + .08 * i, .45, out stroked); if (stroked) events++; }
            Check(events == 1, "The same motion at the feet is ignored");

            PetConfig test = Clone(config);
            test.interaction = new InteractionConfig();
            test.movement = new MovementConfig();
            test.multiplayerEnabled = true;
            test.interaction.followSeconds = 2; test.interaction.followGap = 10;
            test.interaction.followHaltDelaySeconds = .2;
            test.interaction.followMinSpeedMultiplier = .65;
            test.interaction.followMaxSpeedMultiplier = 5;
            test.movement.pixelsPerSecond = 30;
            test.movement.hoverSpeedMultiplier = 2;
            Point start = new Point(-500, 100);
            Rectangle destination = Rectangle.FromLTRB(-600,0,-400,200);
            MouseFollow f = new MouseFollow(start, 1, 2, test, 0, false, FollowStyle.Direct);
            f.Advance(.5, new Point(-400,125), destination);
            Check(f.Position.X > start.X && f.Position.Y > start.Y && f.Facing == 1, "Shallow diagonal flight uses both axes");
            f.Advance(1, f.Position, destination); Point parked = f.Position;
            f.Advance(1.1, parked, destination); Check(!f.HaltReady, "A tenth of a second near the cursor does not halt");
            f.Advance(1.21, parked, destination); Check(f.Position == parked && f.HaltReady, "Continuous proximity for 0.2 seconds settles without jitter");
            f.Advance(1.8, new Point(-800,-200), destination); Check(f.Position.X < parked.X && f.Position.Y < parked.Y && f.Facing < 0, "Reversal changes direction on both axes");
            f.Advance(2, new Point(-800,-200), destination); Point ended = f.Position;
            f.Advance(6, start, destination); Check(f.Finished && f.Position == ended && ended != start, "Follow stays at its last position after expiration");
            destination = Rectangle.FromLTRB(-5000,-3000,5000,3000);
            f = new MouseFollow(start, 1, 2, test, 0, false, FollowStyle.Direct);
            int[] steps = new int[3];
            int[] remaining = { 4, 40, 400 };
            for (int i = 0; i < remaining.Length; i++)
            {
                f = new MouseFollow(start, 1, 2, test, 0, false, FollowStyle.Direct);
                f.Advance(.1, new Point(start.X + 48 + remaining[i] * 2, start.Y), destination);
                steps[i] = f.Position.X - start.X;
            }
            Check(steps[0] == 4 && steps[1] == 6 && steps[2] == 30, "Close pursuit eases toward 0.65 walking pace, then reaches walking pace and a fivefold distance cap");
            foreach (int fps in new[] { 30, 60, 120 })
            {
                f = new MouseFollow(start, 1, 1, test, 0, true, FollowStyle.Direct);
                MouseFollow fromBelow = new MouseFollow(start, 1, 1, test, 0, true, FollowStyle.Direct);
                Point target = new Point(start.X + 75, start.Y);
                f.Advance(0, new Point(target.X, target.Y - 50), destination);
                fromBelow.Advance(0, new Point(target.X, target.Y + 50), destination);
                bool direct = true;
                for (int tick = 1; tick <= fps / 2; tick++)
                {
                    f.Advance(tick / (double)fps, target, destination);
                    fromBelow.Advance(tick / (double)fps, target, destination);
                    direct &= f.Position == fromBelow.Position && f.Position.Y == start.Y;
                }
                Check(direct && f.Position.X > start.X, "Direct follow ignores opposing cursor velocities at " + fps + " Hz");
                Point resting = f.Position;
                f.Advance(.5 + 1.0 / fps, resting, destination);
                Check(f.Position == resting && !f.Moving, "Direct follow has no coasting inside the gap");
            }
            PetConfig pathTest = Clone(test);
            pathTest.interaction.followPathHorizontalDistance = 28;
            pathTest.interaction.followResumeMargin = 14;
            pathTest.interaction.followPathFastCursorSpeed = 400;
            pathTest.interaction.followPathSlowDelaySeconds = .06;
            TestPathArrival(pathTest);
            PetConfig solo = Clone(pathTest);
            solo.multiplayerEnabled = false;
            f = new MouseFollow(start, 1, 1, solo, 0, true, FollowStyle.Direct);
            Point soloAim = new Point(start.X + 20, start.Y);
            for (int tick = 1; tick <= 60; tick++) f.Advance(tick / 60.0, soloAim, destination);
            Check(f.HaltReady && f.Position.X == soloAim.X - solo.interaction.followGap,
                "Solo direct follow parks at the configured gap");
            f = new MouseFollow(start, 1, 2, solo, 0, true, FollowStyle.Path);
            f.Advance(0, soloAim, destination);
            Point soloSpot = f.Position;
            Check(soloSpot == new Point(soloAim.X - 2 * solo.interaction.followPathHorizontalDistance, soloAim.Y),
                "Solo path uses the scaled horizontal setting on the trailing side");
            f.Advance(.1, new Point(soloAim.X, soloAim.Y + 30), destination);
            Check(f.Position == new Point(soloSpot.X, soloSpot.Y + 30), "Vertical motion preserves the solo path side");
            f.Advance(.2, new Point(soloAim.X - 2, soloAim.Y), destination);
            Check(Math.Abs(f.Position.X - soloSpot.X) <= 2, "Small reversals do not jump between sides");
            Rectangle ringWork = new Rectangle(-1920, -120, 1920, 1080);
            Point ringCenter = new Point(-950, 380);
            TestFixedPathRings(pathTest.interaction, ringWork, ringCenter);
            TestLevelPathRings();
            var ring = new HoverRing();
            Rectangle whiteHover = new Rectangle(1, 14, 31, 25), blackHover = new Rectangle(1, 4, 31, 39);
            // A fleet with one active member uses the same side slots as single-pet mode.
            f = new MouseFollow(start, 1, 2, pathTest, 0, true, FollowStyle.Path);
            f.Advance(0, soloAim, destination);
            Check(f.Position == soloSpot, "A lone fleet member uses the original two-point path");
            Point leftAim = new Point(soloAim.X - 180, soloAim.Y + 70);
            f.Advance(.1, leftAim, destination);
            Check(f.Position == new Point(leftAim.X + 2 * pathTest.interaction.followPathHorizontalDistance, leftAim.Y),
                "A diagonal reversal selects the other horizontal slot at the same height");
            foreach (Point pointer in new[] { ringCenter, ringWork.Location, new Point(ringWork.Right - 1, ringWork.Bottom - 1) })
            {
                var atPointer = new RingHeading();
                atPointer.Track(pointer);
                foreach (int size in new[] { 6, 12 })
                {
                    var slots = new List<Rectangle>();
                    for (int i = 0; i < size; i++)
                    {
                        Rectangle bounds = Walking.Bounds(ringWork, 4);
                        Point aim = new Point(pointer.X, pointer.Y + 80);
                        int columns = FollowFormation.LooseSlot(pointer, ringWork, size, i, 4, ref aim, ref bounds);
                        Point foot = Walking.Clamp(aim, bounds);
                        Rectangle body = new Rectangle(Walking.Window(foot, 4), new Size(AssetBank.BodyWidth * 4, AssetBank.Ground * 4));
                        Check(columns == (size == 6 ? 3 : 4) && ringWork.Contains(body) && !slots.Exists(existing => existing.IntersectsWith(body)),
                            "Six or twelve fleet members form a compact two-dimensional cluster at 4x, including at monitor corners");
                        slots.Add(body);
                    }
                }
                var bodies = new List<Rectangle>();
                foreach (int groupScale in new[] { 4, 5, 1 })
                {
                    bodies.Clear();
                    for (int i = 0; i < 12; i++)
                        ring.SetMember(i, i % 2 == 0 ? whiteHover : blackHover, groupScale == 1 && i == 0 ? 8 : groupScale);
                    for (int i = 0; i < 12; i++)
                    {
                        int zoom = groupScale == 1 && i == 0 ? 8 : groupScale;
                        Point feet = ring.Slot(atPointer, ringWork, i, 12, pathTest.interaction);
                        Rectangle source = i % 2 == 0 ? whiteHover : blackHover;
                        Point origin = Walking.Window(feet, zoom);
                        Rectangle body = new Rectangle(origin.X + source.X * zoom, origin.Y + source.Y * zoom, source.Width * zoom, source.Height * zoom);
                        Check(ringWork.Contains(body) && !bodies.Exists(existing => existing.IntersectsWith(body)), "The twelve hovering silhouettes fit at ordinary and mixed scales");
                        if (pointer == ringCenter)
                            Check(Math.Abs((body.Left + body.Width / 2) - pointer.X) <= (groupScale == 1 ? 165 : 95 * groupScale),
                                "Hover spacing is sized to visible members, including one large pet among eleven small ones");
                        bodies.Add(body);
                    }
                }
                Point head = Walking.Fit(pointer, ringWork, 2), link = head;
                bodies.Clear();
                bodies.Add(new Rectangle(Walking.Window(head, 2), new Size(AssetBank.BodyWidth * 2, AssetBank.Ground * 2)));
                for (int i = 1; i < 12; i++)
                {
                    Point offset = FollowFormation.SpringLinkOffset(head, ringWork, 2, i, 12, -1, 35);
                    link.Offset(offset);
                    Rectangle body = new Rectangle(Walking.Window(link, 2), new Size(AssetBank.BodyWidth * 2, AssetBank.Ground * 2));
                    Check(ringWork.Contains(body) && !bodies.Exists(existing => existing.IntersectsWith(body)), "Each successive spring link fits without covering its neighbors");
                    bodies.Add(body);
                }
            }
            f = new MouseFollow(start, 1, 1, pathTest, 0, false, FollowStyle.Path);
            Point outside = new Point(ringWork.Right + 12, ringCenter.Y);
            for (int tick = 0; tick <= 100; tick++) f.Advance(tick / 50.0, outside, Walking.Bounds(ringWork, 1), true);
            Point pathStop = f.Position;
            Check(f.HaltReady && f.Finished && pathStop == Walking.Fit(outside, ringWork, 1), "A timed path parks at a reachable waypoint");
            f.Advance(3, start, Walking.Bounds(ringWork, 1), true);
            Check(f.Position == pathStop, "Expired path follow freezes at the endpoint");
            PetConfig springTest = Clone(test);
            springTest.interaction.followGap = 35;
            springTest.interaction.followSpringHz = 8;
            springTest.interaction.followSpringDamping = .9;
            springTest.interaction.followSpringMaxSpeed = 900;
            springTest.interaction.followSpringWakePixels = 24;
            springTest.interaction.followSpringPassSpeed = 650;
            TestSpringFleetTurns(springTest);
            foreach (int fps in new[] { 30, 60, 120 })
            {
                f = new MouseFollow(start, 1, 5, springTest, 0, true, FollowStyle.Spring);
                for (int i = 0; i <= fps; i++) f.Advance(i / (double)fps, start, destination);
                Check(f.HaltReady, "Spring rests before a gesture");
                f.Advance(1.01, new Point(start.X + 24, start.Y), destination);
                Check(f.HaltReady && f.Position == start, "Subthreshold motion stays parked");
                bool stayedParked = true;
                for (int tick = 1; tick <= fps; ++tick)
                {
                    double a = 4 * Math.PI * tick / fps;
                    Point near = new Point(start.X + (int)Math.Round(170 * Math.Cos(a)), start.Y + (int)Math.Round(170 * Math.Sin(a)));
                    f.Advance(1.01 + tick / (double)fps, near, destination);
                    stayedParked &= f.Position == start && f.HaltReady && !f.Moving;
                }
                Check(stayedParked, "Fast circles inside the parking gap never wake or move the pet at " + fps + " Hz");
                double radiusSum = 0, lagSum = 0;
                Point target = start;
                for (int tick = 1; tick <= 3 * fps; ++tick)
                {
                    double t = tick / (double)fps, a = t * 2 * Math.PI;
                    target = new Point(start.X + (int)Math.Round(250 * Math.Cos(a)), start.Y + (int)Math.Round(250 * Math.Sin(a)));
                    f.Advance(2.01 + t, target, destination);
                    if (tick <= fps) continue;
                    double rx = f.Position.X - start.X, ry = f.Position.Y - start.Y;
                    radiusSum += Math.Sqrt(rx * rx + ry * ry);
                    lagSum += Math.Abs(Math.Atan2(Math.Sin(a) * rx - Math.Cos(a) * ry, Math.Cos(a) * rx + Math.Sin(a) * ry));
                }
                double meanRadius = radiusSum / (2 * fps), meanLag = lagSum / (2 * fps);
                Check(meanRadius > 115 && meanRadius < 225 && meanLag > .55 && meanLag < 1.3,
                    "The pet follows a 250-pixel circle with a visible trailing arc at " + fps + " Hz");
                for (int i = 1; i <= fps; ++i) f.Advance(5.01 + i / (double)fps, target, destination);
                Check(f.HaltReady && !f.Moving, "Spring settles after the circle at " + fps + " Hz");
                Point stopped = f.Position;
                f.Advance(6.1, new Point(target.X + 24, target.Y), destination);
                Check(f.HaltReady && f.Position == stopped, "Wake distance is measured from the parked cursor");
                f.Advance(6.12, new Point(stopped.X + 200, target.Y), destination);
                Check(!f.HaltReady, "Moving beyond both the cursor wake threshold and the parking gap releases pursuit");
            }
            foreach (int fps in new[] { 30, 60, 120 })
            {
                f = new MouseFollow(start, 1, 2, springTest, 0, true, FollowStyle.Spring);
                int approachTicks = fps / 5;
                for (int tick = 1; tick <= approachTicks; ++tick)
                    f.Advance(tick / (double)fps, new Point(start.X + 1300 + tick * 600 / fps, start.Y), destination);
                Check(f.Position.X - start.X > 120, "Fast distant cursor still engages the spring at " + fps + " Hz");
                Point before = f.Position;
                f.Advance((approachTicks + 1) / (double)fps, before, destination);
                Check(f.Position.X > before.X && f.Moving && !f.HaltReady,
                    "A brief pass inside the gap carries the previous velocity at " + fps + " Hz");
                f.Advance((approachTicks + 2) / (double)fps, new Point(before.X + 180, before.Y), destination);
                Check(f.Moving && !f.HaltReady, "Leaving the gap continues flight");
                Point near = f.Position;
                double entered = (approachTicks + 3) / (double)fps;
                f.Advance(entered, near, destination);
                for (int tick = 1; tick / (double)fps < .18; ++tick)
                    f.Advance(entered + tick / (double)fps, near, destination);
                Check(!f.HaltReady, "A new entry gets its full proximity delay");
                for (int tick = fps / 5; tick <= 2 * fps; ++tick)
                    f.Advance(entered + tick / (double)fps, near, destination);
                Point stopped = f.Position;
                f.Advance(entered + 2.1, near, destination);
                Check(f.HaltReady && !f.Moving && f.Position == stopped && Math.Abs(near.X - stopped.X) >= 64,
                    "Sustained proximity settles beside the pointer and stays there");
            }
            springTest.interaction.followSpringMaxSpeed = 100;
            springTest.interaction.followSeconds = 1;
            springTest.interaction.followHaltDelaySeconds = 0;
            f = new MouseFollow(start, 1, 2, springTest, 0, false, FollowStyle.Spring);
            for (int i = 1; i <= 30; i++) f.Advance(i / 60.0, new Point(start.X + 500, start.Y), destination);
            int rightmost = f.Position.X;
            Check(rightmost > start.X && rightmost <= start.X + 100, "Configured spring speed limits travel in screen pixels");
            for (int i = 31; i <= 60; i++) f.Advance(i / 60.0, new Point(start.X - 500, start.Y), destination);
            Check(f.Facing < 0 && f.Position.X < rightmost && f.Finished, "Timed spring reverses and finishes at its deadline");
            Point expired = f.Position;
            f.Advance(1.5, start, destination);
            Check(expired == f.Position, "The timed spring stays at its endpoint during the final animation");
            f = new MouseFollow(start, 1, 2, springTest, 0, true, FollowStyle.Spring);
            f.Advance(.05, new Point(start.X + 100, start.Y), destination);
            Point moving = f.Position;
            f.Advance(.06, moving, destination);
            Check(f.Position.X > moving.X && !f.HaltReady && f.Moving,
                "Zero halt delay still lets a moving pet coast on a slack tether");
            for (int i = 1; i <= 120; ++i) f.Advance(.06 + i / 60.0, moving, destination);
            Check(f.HaltReady && !f.Moving, "Zero halt delay parks once momentum dissipates");

            springTest.interaction.followSpringHz = 1.5;
            springTest.interaction.followSpringDamping = .55;
            springTest.interaction.followSpringMaxSpeed = 1000;
            springTest.interaction.followHaltDelaySeconds = .2;
            foreach (int fps in new[] { 30, 60, 120 })
            {
                foreach (int direction in new[] { -1, 1 })
                {
                    f = new MouseFollow(start, direction, 4, springTest, 0, true, FollowStyle.Spring);
                    Point farAhead = new Point(start.X + direction * 600, start.Y);
                    for (int i = 0; i <= fps / 5; ++i) f.Advance(i / (double)fps, farAhead, destination);
                    Point near = new Point(f.Position.X + direction * 60, start.Y);
                    int retreat = 0;
                    bool keptFacing = true;
                    for (int i = fps / 5 + 1; i <= 3 * fps; ++i)
                    {
                        int before = f.Position.X;
                        f.Advance(i / (double)fps, near, destination);
                        int backward = direction * (before - f.Position.X);
                        if (backward > 0)
                        {
                            retreat += backward;
                            keptFacing &= f.Facing == direction;
                        }
                    }
                    Check(retreat >= 4 && keptFacing && f.HaltReady && !f.SpringPass,
                        "Landing backs up without turning the flight pose at " + fps + " Hz, direction " + direction);
                }
                foreach (int direction in new[] { -1, 1 })
                foreach (int speed in new[] { 200, 1200 })
                {
                    f = new MouseFollow(start, direction, 4, springTest, 0, true, FollowStyle.Spring);
                    Point end = new Point(start.X + direction * 600, start.Y);
                    for (int i = 0; i <= 6 * fps; ++i)
                    {
                        double t = i / (double)fps;
                        int travel = (int)Math.Round(Math.Min(600, speed * t));
                        f.Advance(t, new Point(start.X + direction * travel, start.Y), destination);
                    }
                    int offset = direction * (f.Position.X - end.X);
                    Check(f.HaltReady && f.Position.Y == end.Y && (speed == 200 ? offset <= -128 : offset >= 128),
                        "Same endpoint parks on the approach side after a slow drag and beyond a flick at " + fps + " Hz");
                    Check(f.SpringPass == (speed == 1200) && f.Facing == direction,
                        "Only a forward flick keeps travel facing into its halt at " + fps + " Hz");
                    Point feet = f.Position;
                    f.Advance(6.1, feet, destination);
                    Check(f.HaltReady && f.Position == feet, "Moving back over the pet after either landing keeps it clickable");
                }
                f = new MouseFollow(start, 1, 4, springTest, 0, true, FollowStyle.Spring);
                Rectangle limited = Rectangle.FromLTRB(start.X - 500, start.Y - 500, start.X + 600, start.Y + 500);
                for (int i = 0; i <= 4 * fps; ++i)
                    f.Advance(i / (double)fps, new Point(start.X + Math.Min(600, 1200 * i / fps), start.Y), limited);
                Check(f.HaltReady && !f.SpringPass && f.Position.X <= limited.Right - 128,
                    "A flick into a screen edge falls back to the available side at " + fps + " Hz");
                f = new MouseFollow(start, 1, 4, springTest, 0, true, FollowStyle.Spring);
                Point right = new Point(start.X + 500, start.Y);
                for (int i = 1; i <= fps / 6; ++i) f.Advance(i / (double)fps, right, destination);
                Point atTurn = f.Position;
                Point above = new Point(atTurn.X, atTurn.Y - 380);
                f.Advance((fps / 6 + 1) / (double)fps, above, destination);
                Check(atTurn.X > start.X && f.Position.X > atTurn.X && f.Position.Y < atTurn.Y,
                    "After an upward turn the taut tether bends existing rightward momentum at " + fps + " Hz");
                for (int i = fps / 6 + 2; i <= 3 * fps; ++i) f.Advance(i / (double)fps, above, destination);
                Point settled = f.Position;
                Check(f.HaltReady && !f.Moving && Math.Sqrt(Math.Pow(above.X - settled.X, 2) +
                    Math.Pow(above.Y - settled.Y, 2)) <= 140, "The released tether settles within reach at " + fps + " Hz");
                bool clickable = true;
                for (int i = 1; i <= fps; ++i)
                {
                    Point approach = new Point(above.X + (settled.X - above.X) * i / fps,
                        above.Y + (settled.Y - above.Y) * i / fps);
                    f.Advance(3 + i / (double)fps, approach, destination);
                    clickable &= f.Position == settled && f.HaltReady;
                }
                Check(clickable, "Approaching the parked pet leaves it available to click at " + fps + " Hz");
                Rectangle edgeBounds = Rectangle.FromLTRB(start.X - 50, start.Y - 20, start.X + 50, start.Y + 20);
                Point beyondEdge = new Point(edgeBounds.Right + 400, edgeBounds.Bottom + 400);
                for (int i = 1; i <= 4 * fps; ++i) f.Advance(4 + i / (double)fps, beyondEdge, edgeBounds);
                Check(f.HaltReady && f.Position == new Point(edgeBounds.Right, edgeBounds.Bottom),
                    "A tether pulled against the screen corner can settle at " + fps + " Hz");
            }
            foreach (int threshold in new[] { 100, 2000, 0 })
            {
                springTest.interaction.followSpringPassSpeed = threshold;
                f = new MouseFollow(start, 1, 4, springTest, 0, true, FollowStyle.Spring);
                for (int tick = 0; tick <= 360; ++tick)
                    f.Advance(tick / 60.0, new Point(start.X + Math.Min(600, tick * 20), start.Y), destination);
                Check(f.HaltReady && f.SpringPass == (threshold == 100),
                    "The same flick obeys the configured spring pass threshold " + threshold);
            }
            foreach (int zoom in new[] { 1, 5 })
            {
                f = new MouseFollow(start, 1, zoom, test, 0, false, FollowStyle.Direct);
                f.Advance(0, start, destination);
                f.Advance(.21, start, destination);
                int outer = (test.interaction.followGap + test.interaction.followResumeMargin + 30) * zoom;
                Point boundary = new Point(start.X, start.Y - outer);
                f.Advance(.4, boundary, destination);
                Check(f.HaltReady && !f.Moving && f.Position == start, "Hover stays parked at the restart boundary at scale " + zoom);
                Point beyond = new Point(boundary.X, boundary.Y - 1);
                f.Advance(.5, beyond, destination);
                Check(!f.HaltReady && f.Moving && f.Position.Y < start.Y, "Vertical pursuit restarts just outside the boundary at scale " + zoom);
                Point resumed = f.Position;
                f.Advance(.6, beyond, destination);
                Check(f.Position.Y < resumed.Y, "Resumed pursuit continues inside the outer radius at scale " + zoom);
            }
            test.interaction.followMinSpeedMultiplier = 1.5;
            test.interaction.Validate();
            foreach (int distance in new[] { 8, 40, 400 })
            {
                f = new MouseFollow(start, 1, 2, test, 0, false, FollowStyle.Direct);
                f.Advance(.1, new Point(start.X + 48 + distance * 2, start.Y), destination);
                Check(f.Position.X - start.X == (distance == 400 ? 30 : 9),
                    "A 1.5x minimum holds through approach and cruise at distance " + distance);
            }
            test.interaction.followMinSpeedMultiplier = 6;
            bool diagnosed = false;
            try { test.interaction.Validate(); }
            catch (InvalidDataException ex) { diagnosed = ex.Message.Contains("interaction.followMinSpeedMultiplier") &&
                ex.Message.Contains("6") && ex.Message.Contains("followMaxSpeedMultiplier") && ex.Message.Contains("5"); }
            Check(diagnosed, "Exceeding the configured cap names both speed settings and values");
            test.interaction.followMinSpeedMultiplier = test.interaction.followMaxSpeedMultiplier;
            test.interaction.Validate();
            destination = Rectangle.FromLTRB(-515,85,-485,115);
            f = new MouseFollow(start, 1, 2, test, 0, false, FollowStyle.Direct);
            f.Advance(1.5, new Point(10000,-10000), destination); Check(f.Position == new Point(-485,85), "Following respects both axes of the nearby bounds");
            test.interaction = null; PetConfig.Validate(test);
            Check(test.interaction.followSeconds == 10, "V3 configurations receive V4 defaults");
        }

        static void TestPathArrival(PetConfig config)
        {
            Rectangle bounds = Rectangle.FromLTRB(-1850, -150, -80, 850);
            Point pointer = new Point(-900, 380), start = new Point(-1350, 610);
            Point firstSlot = new Point(-850, 300), nextSlot = new Point(-1070, 450);
            foreach (int fps in new[] { 30, 60, 120 })
            {
                var follower = new MouseFollow(start, 1, 4, config, 0, true, FollowStyle.Path);
                follower.Advance(0, firstSlot, bounds, true, pointer);
                Check(follower.Position == start && follower.PathArrival == 0, "A new hover member starts at its actual feet");
                for (int tick = 1; tick <= fps / 10; tick++) follower.Advance(tick / (double)fps, firstSlot, bounds, true, pointer);
                Point intermediate = follower.Position;
                Check(intermediate.X > start.X && intermediate.X < firstSlot.X && intermediate.Y < start.Y &&
                    intermediate.Y > firstSlot.Y && !follower.FastPathCursor, "Entering the ring traverses both axes without reporting a cursor flick");
                follower.Advance(.6, firstSlot, bounds, true, pointer);
                Check(follower.Position == firstSlot && follower.PathArrival == 1, "The initial approach reaches the intended slot at " + fps + " Hz");
                Point visible = new Point(firstSlot.X, firstSlot.Y + 7);
                follower.ChangePathSlot(visible);
                follower.Advance(.6, nextSlot, bounds, true, pointer);
                Check(follower.Position == visible && follower.PathArrival == 0, "A roster change starts at the visible bobbed position");
                follower.Advance(.7, nextSlot, bounds, true, pointer);
                intermediate = follower.Position;
                Check(intermediate.X < visible.X && intermediate.X > nextSlot.X && intermediate.Y > visible.Y && intermediate.Y < nextSlot.Y,
                    "The existing pet eases to its replacement slot in both dimensions");
                follower.ChangePathSlot(intermediate);
                follower.Advance(.7, firstSlot, bounds, true, pointer);
                Check(follower.Position == intermediate, "Reversing a roster change in flight preserves the current position");
                follower.Advance(1.3, firstSlot, bounds, true, pointer);
                firstSlot.Offset(120, 0); pointer.Offset(120, 0);
                follower.Advance(1.31, firstSlot, bounds, true, pointer);
                Check(follower.Position == firstSlot && follower.FastPathCursor, "Normal pointer movement carries the settled ring immediately");
                firstSlot.Offset(-120, 0); pointer.Offset(-120, 0);
            }
        }

        static void TestWalking(PetConfig config)
        {
            Rectangle work = new Rectangle(-1920, -120, 1920, 1040);
            Point center = new Point(-800, 400);
            MovementConfig options = new MovementConfig();
            Random rng = new Random(42);
            foreach (int scale in new[] { 1, 4, 8 })
            {
                int frame;
                WalkLeg leg = new WalkLeg(center, new Point(center.X - 100 * scale, center.Y), "whiteWalkLeft", 10, scale, options, false, false);
                bool gait = true;
                for (int n = 0; n < 12; n++)
                {
                    double time = 10 + (4 * n + 0.01) / options.pixelsPerSecond;
                    gait &= leg.Advance(time, 4, out frame).X == center.X - 4 * n * scale && frame == n % 4;
                }
                Check(gait && leg.Advance(40, 4, out frame) == leg.target, "Distance clocks four original steps and clamps delayed ticks at " + scale + "x");
                foreach (bool hover in new[] { false, true })
                {
                    Point target = new Point(center.X + 60 * scale, center.Y);
                    var edge = new WalkLeg(center, target, "edge", 0, scale, options, hover, true);
                    double speed = options.pixelsPerSecond * scale * (hover ? options.hoverSpeedMultiplier : 1);
                    bool sameGait = true;
                    for (int tick = 1; tick <= 200; tick++)
                    {
                        double t = tick / 64d;
                        // Only one bounded step counts for the update delayed by three seconds.
                        double delayedTime = tick < 10 ? t : t + 3;
                        double activeTime = tick < 10 ? t : t - 1.0 / 64 + 1.0 / 30;
                        double distance = Math.Min(target.X - center.X, activeTime * speed);
                        Point actual = edge.Advance(delayedTime, 4, out frame);
                        sameGait &= actual == new Point(center.X + (int)distance, center.Y) &&
                            frame == (int)(distance * 4 / (options.pixelsPerCycle * scale)) % 4;
                    }
                    Check(sameGait && edge.Advance(10, 4, out frame) == target,
                        "Edge movement and gait discard stalled time and reach the corner at " + scale + "x, hover=" + hover);
                }
                Point current = center;
                Rectangle range = Walking.Range(Walking.Nearby, center, work, scale, options);
                bool bounded = true, vertical = false;
                for (int n = 0; n < 500; n++)
                {
                    Point next = Walking.NearbyTarget(current, range, scale, options, rng);
                    vertical |= next.Y != current.Y; current = next;
                    bounded &= Math.Abs(current.X-center.X) <= options.nearbyRadius * scale &&
                        Math.Abs(current.Y-center.Y) <= options.nearbyRadius * scale && Walking.Fit(current, work, scale) == current;
                }
                Check(bounded && vertical, "Nearby walks in two dimensions within the monitor at " + scale + "x");
                Rectangle r = Walking.Bounds(work,scale);
                Point br = new Point(r.Right,r.Bottom), tr = new Point(r.Right,r.Top), bl = new Point(r.Left,r.Bottom);
                Check(Walking.NextCorner(br,r) == tr && Walking.NextCorner(tr,r) == r.Location &&
                    Walking.NextCorner(r.Location,r) == bl && Walking.NextCorner(bl,r) == br, "Perimeter visits all four corners at " + scale + "x");
                Check(Walking.Feet(Walking.Window(center, scale), scale) == center, "Pinned feet have a scale-independent screen location at " + scale + "x");
            }
            PetConfig old = Clone(config); old.movement = null;
            PetConfig.Validate(old);
            Check(old.movement.nearbyRadius == 44, "Older animation configs gain safe movement defaults");
            old.movement.pixelsPerSecond = double.NaN;
            bool rejected = false;
            try { PetConfig.Validate(old); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Non-finite movement speeds are rejected before reloading");
        }

        static void TestFinalPose()
        {
            var loop = new Clip { frames = new[] { 2, 0 }, frameTicks = new[] { 3d, 1d },
                speed = 1, minLoops = 2, maxLoops = 2, fadeOutTicks = 1 };
            var pose = new Clip { frames = new[] { 2, 0 }, frameTicks = new[] { 3d, 1d },
                speed = 1, minLoops = 1, maxLoops = 1, fadeOutTicks = 1 };
            var config = new PetConfig { gameFramesPerSecond = 10, animations = new Dictionary<string, Clip> { { "loop", loop }, { "pose", pose } },
                actions = new Dictionary<string, string[]> { { "repeat", new[] { "loop" } }, { "finish", new[] { "loop", "pose" } },
                    { "otherFinish", new[] { "pose" } } } };
            var repeated = new ActionPlayback(config, new[] { "loop" }, new Random(0), 0);
            var closing = repeated.Sample(.75);
            Check(repeated.Sample(.4).loop == 1 && closing.sequenceIndex == 1 && repeated.SceneMix(config, closing, .75) == 8 &&
                repeated.Sample(.8).complete, "The last cycle plays and fades on its original beat");
            var chain = new ActionPlayback(config, new[] { "loop", "pose" }, new Random(0), 1);
            var held = chain.Sample(2.34);
            Check(chain.Sample(1.8).stage == 1 && held.stage == 1 && held.loop == 0 && held.sequenceIndex == 1 &&
                held.sourceFrame == 0 && !held.complete && Math.Abs(held.scheduledSeconds - 1.1) < 1e-8 &&
                chain.SceneMix(config, held, 2.34) == 16 && chain.Sample(2.45).complete,
                "A separate closing pose after a loop holds for 250 ms before fading");
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            var legacyFields = (Dictionary<string, object>)serializer.DeserializeObject(Json.Encode(config));
            legacyFields.Remove("finalFrameHoldEnabled");
            legacyFields.Remove("actionFinalFrameHolds");
            PetConfig legacy = serializer.ConvertToType<PetConfig>(legacyFields);
            Check(legacy.finalFrameHoldEnabled && legacy.actionFinalFrameHolds.Count == 0 &&
                legacy.DefaultFinalFrameHold("finish") && !legacy.DefaultFinalFrameHold("repeat"),
                "Older profiles inherit each action's authored ending");
            config.actionFinalFrameHolds["finish"] = false;
            config.actionFinalFrameHolds["repeat"] = true;
            config.actionFinalFrameHolds["retiredAnimation"] = true;
            var overrides = Clone(config);
            Func<string, ActionPlayback> play = id => new ActionPlayback(overrides, overrides.actions[id], new Random(0), 0, actionId: id);
            Check(play("finish").Sample(1.2).complete && !play("otherFinish").Sample(.4).complete,
                "A saved per-action opt-out leaves other actions sharing its closing clip alone");
            var extended = play("repeat");
            var end = extended.Sample(.9);
            Check(!end.complete && end.sequenceIndex == 1 && end.loop == 1 && extended.SceneMix(overrides, end, .9) == 16 &&
                extended.Sample(1.05).complete, "A saved opt-in holds the last repeated frame before its fade");
            overrides.finalFrameHoldEnabled = false;
            Check(play("repeat").Sample(.8).complete && play("otherFinish").Sample(.4).complete,
                "The master switch disables holds from both overrides and default poses");
            overrides.finalFrameHoldEnabled = true;
            overrides.finalFrameHoldSeconds = 0;
            Check(play("repeat").Sample(.8).complete, "Zero seconds also disables an explicit opt-in");
            overrides.finalFrameHoldSeconds = .25;
            overrides.actionFinalFrameHolds.Remove("repeat");
            Check(play("repeat").Sample(.8).complete, "Clearing an override restores the original looping rhythm");
            pose.holdFinalFrame = false;
            Check(new ActionPlayback(config, new[] { "pose" }, new Random(0), 0).Sample(.4).complete,
                "A continuous sequence encoded as one pass keeps its authored duration");
            loop.holdFinalFrame = true;
            Check(!new ActionPlayback(config, new[] { "loop" }, new Random(0), 0).Sample(.85).complete,
                "An explicitly posed ending can hold after a repeated clip");
            pose.holdFinalFrame = null;
            config.finalFrameHoldSeconds = 0;
            Check(new ActionPlayback(config, new[] { "pose" }, new Random(0), 0).Sample(.4).complete, "Zero hold preserves authored timing");
            loop.minLoops = loop.maxLoops = 0;
            config.finalFrameHoldSeconds = .25;
            var idle = new ActionPlayback(config, new[] { "loop" }, new Random(0), 0);
            Check(Double.IsInfinity(idle.totalSeconds) && idle.Sample(8).sequenceIndex == 0, "Continuous loops keep running without an end hold");
        }

        static Clip BehaviorClip(string sprite, int[] frames, double[] ticks, int loops)
        {
            return new Clip { sprite = sprite, frames = frames, frameTicks = ticks, speed = 1, minLoops = loops, maxLoops = loops };
        }

        static void TestBehaviors()
        {
            // These absolute timestamps and the four-hour simulation describe a fixed test performance.
            var config = new PetConfig { defaultScale = 4, gameFramesPerSecond = 30,
                animations = new Dictionary<string, Clip> {
                    { "whiteIdle", BehaviorClip("spr_ralsei_walk_down", new[] {0}, new[] {30d}, 0) },
                    { "blackIdle", BehaviorClip("spr_ralseid", new[] {0}, new[] {30d}, 0) },
                    { "wind", BehaviorClip("spr_ralsei_idled_windl", new[] {0,1,2,3}, new[] {8d,8,8,8}, 2) },
                    { "glasses", BehaviorClip("spr_ralsei_glasses_adjust", new[] {0,1,0}, new[] {5d,20,5}, 1) },
                    { "waveStart", BehaviorClip("spr_ralsei_wave_start", new[] {0,1,2}, new[] {5d,5,5}, 1) },
                    { "waveLoop", BehaviorClip("spr_ralsei_wave_down", new[] {0,1,2,3}, new[] {5d,5,5,5}, 2) },
                    { "waveEnd", BehaviorClip("spr_ralsei_wave_start", new[] {2,1,0}, new[] {5d,5,8}, 1) },
                    { "ears", BehaviorClip("spr_ralsei_down_playwithears", new[] {0}, new[] {88d}, 1) }
                },
                actions = new Dictionary<string, string[]> {
                    { "wind", new[] {"wind"} }, { "glasses", new[] {"glasses"} }, { "ears", new[] {"ears"} },
                    { "wave", new[] {"waveStart","waveLoop","waveEnd"} }
                }
            };
            PetConfig.Validate(config);
            ActionPlayback wave = new ActionPlayback(config, config.actions["wave"], new Random(1), 10, actionId: "wave");
            Check(wave.Sample(10).clip == "waveStart" && wave.Sample(10.5).clip == "waveLoop" && wave.Sample(10.5).sourceFrame == 0,
                "Wave enters its loop only after all three original raising-hand frames");
            Check(wave.Sample(11.84).clip == "waveEnd" && !wave.Sample(12.43332).complete && wave.Sample(12.43334).complete,
                "Wave completes two full loops, lowers its hand, then finishes");
            Check(wave.Sample(11.9).clip == "waveEnd", "A delayed timer skips across stages without stretching the action");
            PetConfig test = Clone(config);
            test.windIntervalSeconds = 17; test.windCalmProbability = 1.0 / 3;
            test.ambient.intervalSecondsMin = test.ambient.intervalSecondsMax = 1;
            test.ambient.avoidRecentCount = 1;
            IdleScheduler scheduler = new IdleScheduler(test, new Random(7), 0, false, new[] {"ears", "wave"});
            IdleScheduler weather = new IdleScheduler(test, new Random(42), 0, true, new string[0]);
            HashSet<string> gusts = new HashSet<string>();
            for (int i = 0; i < 32; i++)
            {
                double start = weather.NextWindAt;
                weather.AdvanceWind(start);
                gusts.Add(weather.WindDirection + "/" + weather.StrongWind);
                int direction = weather.WindDirection;
                bool strong = weather.StrongWind;
                Check(weather.NextWindAt == start + 17, "Weather respects the configured draw interval " + i);
                weather.AdvanceWind(weather.NextWindAt - .5);
                Check(weather.WindDirection == direction && weather.StrongWind == strong, "Weather holds its draw for the full interval " + i);
            }
            Check(gusts.Count == 5, "Random weather exercises calm and both directions at both strengths");
            weather.SetWindEnabled(false, 700); weather.AdvanceWind(5000);
            Check(weather.WindDirection == 0, "Disabling wind keeps the desktop calm across missed draws");
            Check(scheduler.Next(0.9, "white") == null, "Startup has a quiet interval before random actions");
            string first = scheduler.Next(1, "white");
            scheduler.Started(first); scheduler.Finished(first, 2);
            string second = scheduler.Next(3, "white");
            Check(first != second && (second == "ears" || second == "wave"), "Eligible ambient actions do not repeat consecutively");
            scheduler.Started(second); scheduler.Finished(second, 4);
            Check(scheduler.Next(4.9, "white") == null, "Playback ends before the next interval starts");
            Check(scheduler.Next(100, "black") == null, "White-only ambient and wind actions never run on black form");
            string resumed = scheduler.Next(100, "white");
            Check(resumed == first, "Favorite history and timing remain effective after an idle gap");
            scheduler.Started(resumed); scheduler.Finished(resumed, 101);
            Check(scheduler.Next(101.5, "white") == null, "Long gaps do not queue a burst of catch-up actions");

            scheduler.SetFavorites(new string[0]);
            Check(scheduler.Next(200, "white") == null, "An empty favorites list leaves the pet idle");
            scheduler.SetFavorites(new[] {"ears"});
            Check(scheduler.Next(200, "white") == "ears", "A single favorite remains eligible");

            test = Clone(config); test.actions["wave"] = new[] { "whiteIdle" };
            bool rejected = false;
            try { PetConfig.Validate(test); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Configuration rejects infinite idle clips inside finite action sequences");
            test = Clone(config); test.animations["waveStart"].frameTicks = new[] { 5.0 };
            rejected = false;
            try { PetConfig.Validate(test); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Configuration validates new clips as strictly as original clips");

            // Simulate the real caller: select only at rest and advance through the
            // whole action before scheduling the next quiet interval.
            scheduler = new IdleScheduler(config, new Random(2026), 0, false, new[] {"glasses", "ears", "wave"});
            Dictionary<string, int> counts = new Dictionary<string, int>();
            Random loopRandom = new Random(18);
            string lastAmbient = null;
            double nowSim = 0, busySeconds = 0;
            bool noRepeat = true;
            while (nowSim < 14400)
            {
                string chosen = scheduler.Next(nowSim, "white");
                if (chosen == null) { nowSim += 0.25; continue; }
                noRepeat &= chosen != lastAmbient;
                lastAmbient = chosen;
                counts[chosen] = counts.ContainsKey(chosen) ? counts[chosen] + 1 : 1;
                scheduler.Started(chosen);
                double duration = new ActionPlayback(config, config.actions[chosen], loopRandom, nowSim, actionId: chosen).totalSeconds;
                busySeconds += duration; nowSim += duration;
                scheduler.Finished(chosen, nowSim);
            }
            Check(noRepeat, "Four-hour schedule simulation avoids consecutive favorite repeats");
            Check(counts.ContainsKey("glasses") && counts.ContainsKey("ears") && counts.ContainsKey("wave") && !counts.ContainsKey("book"),
                "Four-hour schedule simulation reaches all retained ambient actions and excludes reading");
            Check(busySeconds / nowSim < 0.20, "Default schedule remains quietly standing for more than 80 percent of simulated time");
        }
    }
}
