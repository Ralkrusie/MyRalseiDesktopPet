using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RalseiPet
{
    public sealed partial class PetWindow : Form
    {
        public const string WindowTitle = "Ralsei 桌宠";
        readonly string root, statePath;
        readonly Stopwatch clock;
        static int nextSeed = Environment.TickCount;
        readonly Random random = new Random(System.Threading.Interlocked.Increment(ref nextSeed));
        readonly Timer timer = new Timer();
        readonly ClickTracker clicks = new ClickTracker();
        readonly Dictionary<string, Surface> surfaces = new Dictionary<string, Surface>();
        readonly Queue<string> sceneSurfaces = new Queue<string>();
        PetConfig config;
        AssetBank assets;
        PetState saved;
        ActionPlayback animation;
        IdleScheduler scheduler;
        ContextMenuStrip menu;
        StreamWriter trace;
        string action, shownKey;
        int lastSequence = -1, lastLoop = -1, lastStage = -1;
        int lastSoundStage = -1;
        string[] currentClips;
        bool playingSound;
        bool playingAutomatic;
        void StopSceneSound()
        {
            if (companionRoster.SoundOwner == this)
            {
                assets.Sounds.Stop();
                companionRoster.SoundOwner = null;
            }
            playingSound = false;
        }
        bool CanHearScene
        {
            get { return config.sceneSoundsEnabled && config.sceneVolumePercent > 0 && !(EffectiveGhostMode && config.muteGhostSounds); }
        }
        void PlaySceneCue(string cue, string source, double elapsed)
        {
            if (companionRoster.SoundOwner != null) companionRoster.SoundOwner.playingSound = false;
            playingSound = assets.Sounds.Play(cue);
            companionRoster.SoundOwner = playingSound ? this : null;
            Log("scene-sound", new { action = source, cue, playingSound, elapsed });
        }
        void PresentSceneSound(int stage)
        {
            if (stage <= lastSoundStage) return;
            if (!CanHearScene)
            {
                lastSoundStage = stage;
                return;
            }
            // A late paint can cross a short stage. Keep the most recent due cue.
            string cue = null;
            for (int i = lastSoundStage + 1; i <= stage; i++)
                cue = config.animations[currentClips[i]].sound ?? cue;
            lastSoundStage = stage;
            if (cue == null) return;
            if (action == "window-splat" && !ClaimWindowSplatSound()) return;
            PlaySceneCue(cue, action, Now - animation.startedAt);
        }
        Point dragStartCursor, dragStartWindow;
        MouseButtons pressButton;
        bool positionOnlyPress;
        bool SwitchingForm { get { return action == "put-on-hat" || action == "remove-hat"; } }
        bool loaded, closing, saveWarning;
        readonly bool inspectable;
        double Now { get { return clock.Elapsed.TotalSeconds; } }

        public PetWindow(string root, bool tracing, bool inspectable)
            : this(root, tracing, inspectable, () => Cursor.Position)
        {
            cursorLockDetector = new CursorLockDetector();
        }

        internal PetWindow(string root, bool tracing, bool inspectable, Func<Point> pointerPosition)
            : this(root, tracing, inspectable, pointerPosition, null, 0, null) { }

        PetWindow(string root, bool tracing, bool inspectable, Func<Point> pointerPosition,
            CompanionRoster existingRoster, int companionSlot, PetState initialState)
        {
            this.companionSlot = companionSlot;
            companionRoster = existingRoster ?? new CompanionRoster(this, root);
            clock = IsInvitedCompanion ? companionRoster.PrimaryCompanion.clock : Stopwatch.StartNew();
            this.pointerPosition = pointerPosition;
            this.root = root;
            this.inspectable = inspectable;
            statePath = Path.Combine(root, "data", "state.json");
            config = IsInvitedCompanion ? companionRoster.PrimaryCompanion.config : PetConfig.Load(root);
            fadeAlpha = fadeFrom = fadeTarget = shownAlpha = config.DisplayAlpha(100);
            assets = IsInvitedCompanion ? companionRoster.PrimaryCompanion.assets : new AssetBank(root, config);
            saved = initialState ?? PetState.Load(statePath, config);
            if (!IsInvitedCompanion) companionRoster.LoadProfiles();
            ResetScheduler();
            if (tracing)
            {
                Directory.CreateDirectory(Path.Combine(root, "verification"));
                string filename = IsInvitedCompanion ? "companion-" + companionSlot + "-trace.jsonl" : "runtime-trace.jsonl";
                trace = new StreamWriter(Path.Combine(root, "verification", filename), false, new System.Text.UTF8Encoding(false));
                trace.AutoFlush = true;
            }
            Text = IsInvitedCompanion ? WindowTitle + " · " + CompanionName : WindowTitle;
            AccessibleName = Text;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = inspectable;
            // Form.CreateHandle reapplies TopMost through an activating SetWindowPos.
            // Give companions the native style at creation so inviting one preserves the open menu.
            TopMost = !config.desktopOnly && !IsInvitedCompanion;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.StandardDoubleClick, false);
            ClientSize = new Size(AssetBank.Width * saved.scale, AssetBank.Height * saved.scale);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = saved.positioned ? new Point(saved.x, saved.y) : new Point(work.Right - Width - 100, work.Bottom - Height - 30);
            ClampToScreen();
            if (!IsInvitedCompanion) CreateTrayIcon();
            timer.Interval = 10;
            timer.Tick += delegate
            {
                if (!IsInvitedCompanion)
                {
                    PollPointerLock();
                    TickFollowOpacity();
                    UpdatePetWindowOrder();
                }
                TickAnimation();
                UpdateScarfNotice();
            };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000;
                if (config != null && config.desktopOnly) cp.ExStyle = (cp.ExStyle & ~0x8) | DesktopLayer.NoActivate;
                else cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST
                if (clickThrough) cp.ExStyle |= TransparentStyle;
                if (!inspectable) cp.ExStyle |= 0x80;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            loaded = true;
            UpdateClickThrough();
            if (!IsInvitedCompanion) trayIcon.Visible = true;
            UpdateMenuShortcut();
            if (!FollowingMouse) RestoreMovement();
            StartIdle();
            SaveState();
            Log("window", new { x = Left, y = Top, width = Width, height = Height, scale = saved.scale, form = saved.form,
                extendedStyle = Native.GetWindowLong(Handle, -20), style = Native.GetWindowLong(Handle, -16) });
            timer.Start();
            if (!IsInvitedCompanion)
            {
                companionRoster.Restore();
                if (config.obsEnabled || StartObsForSession) EnableObs();
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
        protected override void WndProc(ref Message m)
        {
            if (config != null && config.desktopOnly && DesktopLayer.HandleMessage(ref m)) return;
            if (m.Msg == 0x84 && scarfSurfaceKey != null && !Capture) // WM_NCHITTEST
            {
                int xy = unchecked((int)m.LParam.ToInt64());
                Surface active;
                if (surfaces.TryGetValue(scarfSurfaceKey, out active) &&
                    !active.ContainsInk((short)xy - Left, (short)(xy >> 16) - Top))
                {
                    m.Result = new IntPtr(-1); // HTTRANSPARENT for the glow and readout
                    return;
                }
            }
            if (m.Msg == RefreshHostWindows)
            {
                ApplyHostChanges();
                return;
            }
            if (m.Msg == 0x00FF && cursorLockDetector != null)
                cursorLockDetector.ObserveRawMouse(m.LParam); // WM_INPUT still needs default processing.
            if (m.Msg == EnableObsMessage && !IsInvitedCompanion && !closing)
            {
                BeginInvoke((Action)EnableObs);
                m.Result = new IntPtr(1);
                return;
            }
            if (m.Msg == OpenThroughMenu)
            {
                if (NeedsRightMenu) ShowPetMenu(rightRelease);
                return;
            }
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == MenuHotKeyId)
            {
                if (menuShortcut != null) TrayAccessTarget.ShowPetMenu(Cursor.Position);
                return;
            }
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == FleetHotKeyId)
            {
                if (fleetShortcut != null && CanToggleFollowGathering)
                {
                    CloseCompanionMenus();
                    ToggleFollowGathering();
                }
                return;
            }
            if (m.Msg == 0x8001 && loaded) { ClampToScreen(); if (leg == null) Present(true); return; }
            // OS DPI changes must never turn 4x source pixels into fractional-size blocks.
            if (m.Msg == 0x02E0 && loaded) { ClientSize = new Size(AssetBank.Width * saved.scale, AssetBank.Height * saved.scale); if (leg == null) Present(true); return; }
            base.WndProc(ref m);
        }

        string standingAfterWindyWalk;
        void StartIdle(string standingPose = null)
        {
            standingAfterWindyWalk = standingPose;
            string idle = saved.form == "white" ? "whiteIdle" : "blackIdle";
            StartAnimation(idle, new[] { idle });
            Log("idle-scheduled", new { nextWind = scheduler.NextWindAt, nextAmbient = scheduler.NextAmbientAt, form = saved.form });
        }
        void PlayAction(string name) { PlayAction(name, false); }
        void PlayAction(string name, bool automatic)
        {
            if (!config.CanPlay(name, saved.form)) return;
            if (HangingFromWindow) DetachFromWindow();
            if (leg != null || landingFlight != null) PauseWalking();
            StopAction(automatic ? "automatic" : "manual-action");
            BeginAction(name, automatic);
        }
        void BeginAction(string name, bool automatic)
        {
            playingAutomatic = automatic;
            scheduler.Started(name);
            Log("action-request", new { action = name, automatic });
            StartAnimation(name, config.actions[name], actionId: name);
        }
        void StopAction(string reason)
        {
            InterruptRecovery();
            temporaryForm = pendingScene = null;
            CloseFlyingHat();
            CancelSocialGreeting();
            StopSceneSound();
            if (animation == null || action.EndsWith("Idle")) return;
            scheduler.Finished(action, Now);
            Log("action-interrupted", new { action, reason, elapsed = Now - animation.startedAt });
        }
        void StartAnimation(string name, string[] clips, bool singleCycle = false, string actionId = null)
        {
            StopSceneSound();
            lastSoundStage = -1;
            currentClips = clips;
            PrepareEventLayout(name);
            action = name;
            animation = new ActionPlayback(config, clips, random, Now, singleCycle, name != "follow-halt", actionId);
            lastSequence = lastLoop = lastStage = -1;
            Log("action-start", new { action, loops = animation.FirstLoops, clips,
                cycleSeconds = config.animations[clips[0]].CycleSeconds(config.gameFramesPerSecond),
                totalSeconds = Double.IsInfinity(animation.totalSeconds) ? (double?)null : animation.totalSeconds, startedAt = animation.startedAt });
            Present(true);
        }
        void TickAnimation()
        {
            if (!loaded || closing) return;
            TickSnapPreview();
            TickScarfClock();
            if (TickRecovery()) return;
            FavoriteRole role = CurrentFavoriteRole;
            if (role != lastFavoriteRole)
            {
                scheduler.DeferAmbient(Now);
                lastFavoriteRole = role;
            }
            scheduler.AdvanceWind(Now);
            if (scheduler.WindDirection == 0) standingAfterWindyWalk = null;
            bool windowHandled = windowSupport != null && TickWindowSupport();
            // The primary still schedules greetings for other pets while hidden.
            if (TickSocialGreeting() || windowHandled) return;
            if (!SwitchingForm && !positionOnlyPress && TickInteractions()) return;
            if (leg != null) { UpdateWalking(); return; }
            AnimationSample sample = animation.Sample(Now);
            if (sample.complete)
            {
                FinishAction(sample);
            }
            else
            {
                // Buttons held to aim or mine belong to the game during a synchronized activity.
                var buttons = passingGameClicks ? MouseButtons.None : MouseButtons;
                bool canStart = action.EndsWith("Idle") && !clicks.Pressed && !clicks.Pending && (buttons & MouseButtons.Right) == 0 && !MenuVisible;
                string next = canStart && buttons == MouseButtons.None ? NextFavorite(saved.movementMode) : null;
                if (next != null) PlayAction(next, true);
                else if (canStart && windowSupport == null && saved.movementMode != Walking.Still && Now >= nextWalkAt)
                    BeginWalk();
                else Present(false);
            }
        }
        string NextFavorite(string context)
        {
            double now = Now;
            if (!AutoPlaysFavorites(CurrentFavoriteRole) || SharedFavorites.Count == 0) return null;
            string next = scheduler.Next(now, saved.form);
            if (trace != null && next != null)
                Log("ambient-draw", new { action = next, context });
            return next;
        }
        void FinishAction(AnimationSample sample)
        {
            if (action == "window-fall") { UpdateWindowFall(); return; }
            Log("action-complete", new { action, elapsed = Now - animation.startedAt, scheduled = sample.scheduledSeconds });
            scheduler.Finished(action, Now);
            if (action == "window-splat") { RecoverFromWindowFall(); return; }
            if (AdvanceManualAnimation()) return;
            StartIdle();
        }
        void Present(bool force)
        {
            if (!loaded || animation == null) return;
            if (HangingFromWindow) { PresentHangingPet(force); return; }
            double now = Now;
            AnimationSample sample = animation.Sample(now);
            if (sample.complete)
            {
                if (action == "window-fall") PresentFrame("windowFalling", 0, force);
                return;
            }
            PresentSceneSound(sample.stage);
            UpdateFlyingHat(sample.clip, now);
            if (config.EventFor(action) != null)
                PresentFrame(sample.clip, config.animations[sample.clip].ImageIndex(sample.sequenceIndex), force, animation.SceneMix(config, sample, now));
            else PresentIdleFrame(sample.clip == "whiteIdle" && standingAfterWindyWalk != null ? standingAfterWindyWalk : sample.clip, sample.sourceFrame, force);
            // Record actual present times for finite actions. Quiet idle does not grow a log.
            if (force || (!action.EndsWith("Idle") && (sample.sequenceIndex != lastSequence || sample.loop != lastLoop || sample.stage != lastStage)))
            {
                Log("frame", new { action, clip = sample.clip, stage = sample.stage, frame = sample.sourceFrame, sequence = sample.sequenceIndex, loop = sample.loop,
                    elapsed = Now - animation.startedAt, scheduled = sample.scheduledSeconds });
                lastSequence = sample.sequenceIndex; lastLoop = sample.loop; lastStage = sample.stage;
            }
        }
        void PresentIdleFrame(string clip, int frame, bool force)
        {
            if (scheduler.WindDirection != 0)
            {
                string windPose = null;
                bool platform = false;
                switch (clip)
                {
                    case "whiteIdle": windPose = "frontWind"; break;
                    case "whiteWalkDown": windPose = "frontWind"; break;
                    case "whiteWalkUp": windPose = "backWind"; break;
                    case "whiteWalkLeft": windPose = "leftWind"; break;
                    case "whiteWalkRight": windPose = "rightWind"; break;
                    case "whiteRestLeft": windPose = "restLeftWind"; platform = true; break;
                    case "whiteRestRight": windPose = "restRightWind"; platform = true; break;
                }
                if (windPose != null)
                {
                    clip = windPose + (scheduler.WindDirection < 0 ? "L" : "R") + ((platform || windPose == "backWind") && scheduler.StrongWind ? "Strong" : "");
                    int index = scheduler.WindFrame(Now, platform);
                    int[] frames = config.animations[clip].frames;
                    frame = frames[index % frames.Length];
                }
            }
            PresentFrame(clip, frame, force);
        }
        string blendSurfaceKey;
        Surface AcquireFrame(string key, Bitmap image)
        {
            string sharedKey = saved.scale + ":" + key;
            Surface surface;
            if (!companionRoster.Frames.TryGetValue(sharedKey, out surface))
            {
                surface = MakeEventSurface(image);
                surface.SharedKey = sharedKey;
                companionRoster.Frames.Add(sharedKey, surface);
            }
            surface.CacheOwners++;
            return surface;
        }

        void ReleaseFrame(Surface surface)
        {
            if (surface.SharedKey != null)
            {
                if (--surface.CacheOwners > 0) return;
                companionRoster.Frames.Remove(surface.SharedKey);
            }
            surface.Dispose();
        }

        Surface.RainbowLayer rainbowLayer;
        int shownRainbowColor = -1;

        void PresentFrame(string clip, int frame, bool force, int mix = 16)
        {
            string key = EventSurfaceKey(clip, frame);
            bool fall = clip == "windowFalling" || clip == "windowSplat";
            int rgb = RainbowScarf.Paint(saved, Now);
            bool tintFall = fall && rgb < 0 && fallScarfRgb != OriginalPink;
            if (tintFall) key += ":scarf" + fallScarfRgb;
            // Only the private, single-slot transition surface is precolored.
            // Full poses remain shared by every pet, regardless of its palette.
            if (mix < 16) key += ":mix" + mix + ":" + DisplayForm + ":" + rgb;
            Surface surface;
            if (blendSurfaceKey != null && blendSurfaceKey != key)
            {
                if (surfaces.TryGetValue(blendSurfaceKey, out surface)) surface.Dispose();
                surfaces.Remove(blendSurfaceKey);
                blendSurfaceKey = null;
            }
            if (!surfaces.TryGetValue(key, out surface))
            {
                Bitmap image = assets.Get(clip, frame);
                if (mix == 16)
                {
                    if (config.animations[clip].sceneCanvas)
                    {
                        int bytesPerFrame = image.Width * image.Height * saved.scale * saved.scale * 4;
                        int capacity = Math.Max(2, 24 * 1024 * 1024 / bytesPerFrame);
                        while (sceneSurfaces.Count >= capacity)
                        {
                            string oldest = sceneSurfaces.Dequeue();
                            ReleaseFrame(surfaces[oldest]);
                            surfaces.Remove(oldest);
                        }
                    }
                    if (tintFall)
                    {
                        using (Bitmap dyed = ScarfRenderer.Tint(image, fallScarfRgb))
                            surface = AcquireFrame(key, dyed);
                    }
                    else surface = AcquireFrame(key, image);
                    if (config.animations[clip].sceneCanvas) sceneSurfaces.Enqueue(key);
                }
                else
                {
                    string idle = DisplayForm + "Idle";
                    using (Bitmap blended = assets.BlendDyedScene(assets.Get(idle, config.animations[idle].frames[0]),
                        image, mix, config.animations[clip].sceneBelow, rgb))
                        surface = MakeEventSurface(blended);
                    blendSurfaceKey = key;
                }
                surfaces.Add(key, surface);
            }
            byte alpha = CurrentOpacity;
            ScarfPixel[] mask = rgb >= 0 && mix == 16 ? assets.ScarfOf(assets.Get(clip, frame)) : null;
            if (mask != null && mask.Length == 0) rgb = -1; // no redraw for a costume without a scarf
            if (!force && key == shownKey && alpha == shownAlpha && rgb == shownRainbowColor) return;
            if (rgb >= 0 && mask != null)
            {
                if (rainbowLayer == null) rainbowLayer = new Surface.RainbowLayer();
                surface = rainbowLayer.Render(surface, mask, eventMirrored, rgb);
            }
            PresentSurface(surface, alpha);
            shownRainbowColor = rgb;
            if (rgb < 0) ReleaseRainbowLayer();
            shownAlpha = alpha;
            shownKey = key;
        }
        void SwitchForm(string form)
        {
            if (form == saved.form && temporaryForm == null) return;
            bool alreadyWearing = form == DisplayForm;
            if (HangingFromWindow) DetachFromWindow();
            clicks.Clear();
            quickSingles = 0; clickReadyAt = petReadyAt = 0; attention.Reset();
            PauseWalking();
            StopAction("form-switch");
            saved.form = form;
            scheduler.DeferAmbient(Now);
            if (alreadyWearing) StartIdle();
            else PlayHatChange(form);
            SaveState();
            Log("form", new { form });
        }
        void ChangeScale(int scale)
        {
            CancelScarfPull();
            EndWindowLong();
            PauseWalking();
            Point feet = Feet;
            ClearSurfaces();
            saved.scale = scale;
            ClientSize = new Size(AssetBank.Width * scale, AssetBank.Height * scale);
            PlaceFeet(feet);
            ClampToScreen();
            RestoreMovement();
            if (HangingFromWindow) TickWindowSupport();
            Present(true);
            SaveState();
            Log("scale", new { scale, x = Left, y = Top });
        }
        void ReloadConfig()
        {
            try
            {
                PetConfig candidate = PetConfig.Load(root);
                CheckMenuShortcut(candidate);
                AssetBank replacement = new AssetBank(root, candidate);
                ApplyConfig(candidate, replacement);
            }
            catch (Exception ex) { MessageBox.Show(this, "配置未应用，继续使用原配置。\n\n" + ex.Message, WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        void ApplyConfig(PetConfig candidate, AssetBank replacement, Action persist = null)
        {
            bool modeChanged = config.multiplayerEnabled != candidate.multiplayerEnabled;
            ObsOverlay started = null;
            try
            {
                if (candidate.obsEnabled && obsOverlay == null) started = new ObsOverlay(this);
                if (persist != null) persist();
            }
            catch
            {
                if (started != null) started.Dispose();
                replacement.Dispose();
                throw;
            }
            if (started != null) obsOverlay = started;
            if (config.obsEnabled && !candidate.obsEnabled && obsOverlay != null)
            {
                obsOverlay.Dispose();
                obsOverlay = null;
            }
            AssetBank previous = companionRoster.PrimaryCompanion.assets;
            foreach (PetWindow member in Companions) member.PrepareConfigChange();
            foreach (PetWindow member in Companions)
            {
                member.config = candidate;
                member.assets = replacement;
            }
            foreach (PetWindow member in Companions) member.ApplyDisplayLayer();
            previous.Dispose();
            if (modeChanged)
            {
                if (!candidate.multiplayerEnabled) companionRoster.CloseCompanions();
                companionRoster.LoadProfiles();
            }
            foreach (PetWindow member in Companions) member.ResumeAfterConfigChange();
            if (modeChanged) companionRoster.Restore();
        }
        void PrepareConfigChange()
        {
            CancelScarfPull();
            CloseScarfNotice();
            EndWindowLong();
            EndFollow();
            PauseWalking();
            StopAction("config-reload");
            ClearSurfaces();
        }
        void ResumeAfterConfigChange()
        {
            RefreshGhostEffects();
            if (!IsInvitedCompanion) UpdateMenuShortcut(retryUnavailable: true);
            ResetScheduler();
            if (!FollowingMouse) RestoreMovement();
            StartIdle();
            SaveState();
            Log("config-reloaded", new { });
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if ((EffectiveGhostMode && !Recovering) || (clickThrough && e.Button == MouseButtons.Left)) return;
            CancelSocialGreeting();
            base.OnMouseDown(e);
            if (clicks.Pressed || (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)) return;
            if (e.Button == MouseButtons.Right)
            {
                if (SwitchingForm || positionOnlyPress) return;
                // An ordinary menu click must not interrupt walking or following.
                clicks.Clear();
            }
            else
            {
                EndFollow(false);
                positionOnlyPress = SwitchingForm && temporaryForm == null;
                PauseWalking();
            }
            attention.Reset();
            pressButton = e.Button;
            slidingOnWindow = false;
            dragStartCursor = PointToScreen(e.Location); dragStartWindow = LogicalLocation;
            slideGrab = BeginWindowSlide();
            BeginScarfPress();
            facingReferenceX = dragStartCursor.X;
            clicks.Begin(dragStartCursor, Now); Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!clicks.Pressed) return;
            UpdatePetDrag(PointToScreen(e.Location));
        }
        void UpdatePetDrag(Point cursor, bool releasing = false)
        {
            bool alreadyDragged = clicks.Dragged;
            clicks.Move(cursor, SystemInformation.DragSize);
            if (clicks.Dragged)
            {
                if (UpdateScarfPull(cursor) || TrySlideOnWindow(cursor)) return;
                bool lifting = !alreadyDragged || slidingOnWindow;
                if (!alreadyDragged && pressButton == MouseButtons.Right)
                {
                    EndFollow(false);
                    PauseWalking();
                }
                DetachFromWindow();
                LogicalLocation = new Point(dragStartWindow.X + cursor.X - dragStartCursor.X, dragStartWindow.Y + cursor.Y - dragStartCursor.Y);
                if (positionOnlyPress) { if (SwitchingForm) Present(false); return; }
                if (Math.Abs(cursor.X - facingReferenceX) >= Math.Max(2, saved.scale))
                {
                    facing = Math.Sign(cursor.X - facingReferenceX);
                    facingReferenceX = cursor.X;
                }
                if (lifting)
                {
                    StopAction("drag");
                    StartIdle();
                    Log("lift", new { form = saved.form });
                }
                ShowPose(HeldPose);
                if (!releasing && pressButton == MouseButtons.Left) UpdateSnapPreview(cursor);
            }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (EffectiveGhostMode && !Recovering) return;
            base.OnMouseUp(e);
            if (!clicks.Pressed || e.Button != pressButton) return;
            Point release = PointToScreen(e.Location);
            // A quick release can be the first event beyond the drag threshold.
            // Cancel temporary playback before landing in that case as well.
            bool right = pressButton == MouseButtons.Right;
            ClearSnapPreview();
            if (right || !clicks.Dragged || PullingScarf || slidingOnWindow) UpdatePetDrag(release, true);
            if (slidingOnWindow)
            {
                FinishWindowSlide();
                return;
            }
            if (PullingScarf)
            {
                FinishScarfPull(true);
                return;
            }
            scarfCandidate = false;
            bool dragged = clicks.Dragged;
            if (positionOnlyPress)
            {
                FinishPositionOnlyPress();
                Capture = false;
                return;
            }
            bool toggle = false;
            if (right) clicks.Clear();
            else toggle = clicks.End(release, Now, SystemInformation.DoubleClickTime, SystemInformation.DoubleClickSize);
            Capture = false;
            if (dragged)
            {
                // Only an ordinary left drop may search for a window edge.
                Land(right ? (Point?)null : release);
                Log("drag-end", new { x = Left, y = Top, form = saved.form });
            }
            else if (right) ShowPetMenu(release);
            else if (HangingFromWindow && clicks.Pending && !clickThrough)
            {
                skipWindowSingle = PlayingWindowLong;
                windowPressedUntil = Now + .4;
                PresentHangingPet(false);
            }
            if (toggle) SwitchForm(DisplayForm == "white" ? "black" : "white");
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) ClearSnapPreview();
            if (!Capture && clicks.Pressed)
            {
                if (PullingScarf) { CancelScarfPull(); return; }
                if (slidingOnWindow) { FinishWindowSlide(); return; }
                if (positionOnlyPress) { FinishPositionOnlyPress(); return; }
                bool wasDragged = clicks.Dragged;
                clicks.Clear();
                if (wasDragged && !closing) Land();
            }
        }
        void FinishPositionOnlyPress()
        {
            bool dragged = clicks.Dragged;
            clicks.Clear();
            positionOnlyPress = false;
            if (dragged && !closing) Dropped();
        }
        void ClampToScreen()
        {
            PlaceFeet(Walking.Fit(Feet, WorkArea, saved.scale));
            PrepareEventLayout(action);
        }
        void DisplayChanged(object sender, EventArgs e)
        {
            if (!IsHandleCreated || closing) return;
            try { BeginInvoke((Action)delegate { if (closing) return; EndFollow(false); PauseWalking(); ClampToScreen(); RestoreMovement(); Present(true); SaveState(); }); }
            catch (InvalidOperationException) { }
        }
        void WriteState()
        {
            Point location = LogicalLocation;
            saved.x = location.X; saved.y = location.Y; saved.positioned = true;
            if (IsInvitedCompanion) companionRoster.WriteRoster();
            else Json.WriteAtomic(statePath, saved);
        }
        void SaveState()
        {
            if (companionRoster.UpdatingPointerLock) return;
            try { WriteState(); }
            catch (Exception ex)
            {
                if (!saveWarning) { saveWarning = true; MessageBox.Show(this, "无法保存位置设置，请将项目放在可写目录。\n" + ex.Message, WindowTitle); }
            }
        }
        void Log(string kind, object data)
        {
            if (trace != null) trace.WriteLine(Json.Encode(new { type = kind, at = Now, data }));
        }
        void DeleteCompanionTrace()
        {
            try
            {
                if (trace != null) { var writer = trace; trace = null; writer.Dispose(); }
                string path = Path.Combine(root, "verification", "companion-" + companionSlot + "-trace.jsonl");
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(companionRoster.PrimaryCompanion, CompanionName + "的存档已删除，诊断日志未能清除。\n" + ex.Message,
                    WindowTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        void ReleaseRainbowLayer()
        {
            if (rainbowLayer == null) return;
            rainbowLayer.Dispose();
            rainbowLayer = null;
            shownRainbowColor = -1;
        }
        void ClearSurfaces()
        {
            displayedSurface = null;
            ReleaseRainbowLayer();
            ReleaseScarfFrame();
            foreach (Surface surface in surfaces.Values) ReleaseFrame(surface);
            surfaces.Clear(); sceneSurfaces.Clear(); blendSurfaceKey = shownKey = null;
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel) return;
            if (IsInvitedCompanion && config.multiplayerEnabled && !companionRoster.PrimaryCompanion.closing && e.CloseReason == CloseReason.UserClosing && !companionRoster.RemoveProfile(this))
            {
                e.Cancel = true;
                return;
            }
            closing = true; timer.Stop();
            DetachFromWindow();
            if (!IsInvitedCompanion) companionRoster.CloseCompanions();
            if (config.EventFor(action) != null) StopAction("exit");
            if (!IsInvitedCompanion || companionRoster.HasProfile(companionSlot)) SaveState();
            Log("exit", new { form = saved.form });
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                closing = true;
                ClearSnapPreview();
                CloseScarfNotice();
                DetachFromWindow();
                CancelSocialGreeting();
                if (obsOverlay != null) { obsOverlay.Dispose(); obsOverlay = null; }
                if (!IsInvitedCompanion) companionRoster.CloseCompanions();
                StopSceneSound();
                ReleaseMouseHook();
                DisposeTrayIcon();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                timer.Dispose(); if (menu != null) menu.Dispose(); ClearSurfaces(); CloseFlyingHat();
                if (IsInvitedCompanion) companionRoster.ForgetWindow(this);
                else if (assets != null) { assets.Dispose(); assets = null; }
                if (trace != null) { trace.Dispose(); trace = null; }
            }
            base.Dispose(disposing);
        }
    }
}
