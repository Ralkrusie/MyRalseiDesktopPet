using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
#if NET
using System.Text.Json;
#else
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
#endif

namespace RalseiPet
{
    public sealed class Clip
    {
        public string sprite { get; set; }
        public int[] frames { get; set; }
        public double[] frameTicks { get; set; }
        public double speed { get; set; }
        public int minLoops { get; set; }
        public int maxLoops { get; set; }
        public bool? holdFinalFrame { get; set; }
        internal bool HoldsFinalFrameByDefault { get { return holdFinalFrame ?? (maxLoops == 1); } }
        public int offsetX { get; set; }
        public int offsetY { get; set; }
        public bool mirrorX { get; set; }
        public double fadeInTicks { get; set; }
        public double fadeOutTicks { get; set; }
        public string sound { get; set; }
        public Prop[] props { get; set; }
        public bool sceneCanvas { get; set; }
        public int sceneBelow { get; set; }
        public int ImageIndex(int sequence)
        {
            if (props != null)
                foreach (Prop prop in props)
                    if (prop.frames != null) return sequence;
            return frames[sequence];
        }
        public double CycleSeconds(double fps)
        {
            double total = 0;
            foreach (double ticks in frameTicks) total += ticks;
            return total / fps / speed;
        }
    }

    public sealed class Prop
    {
        internal int repeatRows = 1;
        public Prop() { opacity = 255; tint = 0xffffff; }
        public int opacity { get; set; }
        public int tint { get; set; }
        public string sprite { get; set; }
        public int frame { get; set; }
        public int[] frames { get; set; }
        public bool mirrorX { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public bool behind { get; set; }
    }

    public sealed class PetEvent
    {
        // Chapter menu location for actions defined in the base profile.
        public int menuChapter { get; set; }
        public bool appendToMenu { get; set; }
        public string action { get; set; }
        public string form { get; set; }
        public string label { get; set; }
        public int chapter { get; set; }
    }

    public sealed class AmbientConfig
    {
        public bool? playSolo { get; set; }
        public bool? playForFleetHead { get; set; }
        public bool? playForFleetMembers { get; set; }
        public bool? playForDispersedFleet { get; set; }
        public bool? playOutsideFleet { get; set; }
        public double intervalSecondsMin { get; set; }
        public double intervalSecondsMax { get; set; }
        public int avoidRecentCount { get; set; }
    }

    public sealed class ScenePack
    {
        public Dictionary<string, Clip> animations { get; set; }
        public Dictionary<string, string[]> actions { get; set; }
        public PetEvent[] events { get; set; }

    }

    public sealed class PetConfig
    {
        public bool multiplayerEnabled { get; set; }
        public bool desktopOnly { get; set; }
        public bool defaultWindowSnapEnabled { get; set; }
        public bool defaultWindowPinEnabled { get; set; }
        public decimal scarfSecondsPerStep { get; set; }
        internal int ScarfStepHundredths { get { return (int)(scarfSecondsPerStep * 100m); } }
        internal const string ScarfStepError = "围巾每格时长须为 0.01–300 秒，最多两位小数。";
        internal static bool ValidScarfStep(decimal seconds)
        {
            return seconds >= .01m && seconds <= 300m && Decimal.Round(seconds, 2) == seconds;
        }
        public string scarfGradient { get; set; }
        public bool obsEnabled { get; set; }
        public bool showObsMenu { get; set; }
        public int defaultScale { get; set; }
        public int opacityPercent { get; set; }
        public bool sceneSoundsEnabled { get; set; }
        public int sceneVolumePercent { get; set; }
        public bool muteGhostSounds { get; set; }
        internal byte DisplayAlpha(int relativePercent)
        {
            return (byte)((255 * opacityPercent * relativePercent + 5000) / 10000);
        }
        public string menuHotkey { get; set; }
        string configuredFleetKey;
        public string fleetHotkey
        {
            get { return configuredFleetKey ?? (menuHotkey == "Ctrl+Alt+G" ? "Ctrl+Alt+Shift+G" : "Ctrl+Alt+G"); }
            set { configuredFleetKey = value; }
        }
        public bool menuHotkeyAllModes { get; set; }
        public double windIntervalSeconds { get; set; }
        public double windCalmProbability { get; set; }
        public bool finalFrameHoldEnabled { get; set; }
        public double finalFrameHoldSeconds { get; set; }
        public Dictionary<string, bool> actionFinalFrameHolds { get; set; }
        public PetConfig()
        {
            menuHotkey = MenuKey.Default;
            defaultScale = 5;
            scarfSecondsPerStep = 60;
            scarfGradient = "length";
            opacityPercent = 100; windIntervalSeconds = 60; windCalmProbability = 1.0 / 3;
            sceneSoundsEnabled = true; sceneVolumePercent = 100; muteGhostSounds = true;
            finalFrameHoldEnabled = true; finalFrameHoldSeconds = .25;
            actionFinalFrameHolds = new Dictionary<string, bool>();
        }
        public bool DefaultFinalFrameHold(string actionId)
        {
            string[] stages = actions[actionId];
            return animations[stages[stages.Length - 1]].HoldsFinalFrameByDefault;
        }
        public double gameFramesPerSecond { get; set; }
        public Dictionary<string, Clip> animations { get; set; }
        public Dictionary<string, string[]> actions { get; set; }
        public PetEvent[] events { get; set; }
        internal static readonly int[] MenuGroups = { 1, 2, 3, 4, 5, 0 };
        internal static readonly string[] MenuGroupNames = { "其他动画", "第一章", "第二章", "第三章", "第四章", "第五章" };
        internal static readonly string[] MenuGroupKeys = { "", "A", "B", "C", "D", "E" };
        internal const string MenuItemKeys = "1234567890ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        // Menu chapters can differ from the source scene pack. Keep the original
        // action IDs and packs so saved favorites and animation data remain valid.
        static readonly Dictionary<string, int> assignedChapters = new Dictionary<string, int> {
            { "lullaby", 1 }, { "soloPose", 2 }, { "e1LiftRest", 1 }, { "e2BattleIntro", 2 },
            { "e3Curtsy", 3 }, { "e5CafeApplause", 5 }, { "e5WhitePirouette", 4 }
        };
        public static int MenuChapterFor(PetEvent scene)
        {
            int assigned;
            return assignedChapters.TryGetValue(scene.action, out assigned) ? assigned :
                (scene.chapter == 0 ? scene.menuChapter : scene.chapter);
        }
        // These shortcuts use the normal gesture player, even when listed beside chapter scenes.
        static readonly PetEvent[] menuGestures = {
            new PetEvent { action = "wave", label = "挥挥手", form = "white", menuChapter = 2 },
            new PetEvent { action = "glasses", label = "推眼镜", form = "white", menuChapter = 3 },
            new PetEvent { action = "ears", label = "摆弄耳朵", form = "white", menuChapter = 4 }
        };
        public IEnumerable<PetEvent> MenuAnimations(int group)
        {
            if (group > 0) foreach (PetEvent scene in events)
                if (!scene.appendToMenu && scene.chapter == group && MenuChapterFor(scene) == group) yield return scene;
            foreach (PetEvent scene in events)
                if (!scene.appendToMenu && scene.chapter == 0 && scene.menuChapter == group && MenuChapterFor(scene) == group) yield return scene;
            foreach (PetEvent gesture in menuGestures)
                if (gesture.menuChapter == group && actions.ContainsKey(gesture.action) && EventFor(gesture.action) == null)
                    yield return gesture;
            // Relocated entries keep their shortcuts even if their source pack loads last.
            foreach (PetEvent scene in events)
                if (!scene.appendToMenu && scene.chapter != group && scene.menuChapter != group &&
                    MenuChapterFor(scene) == group) yield return scene;
            foreach (PetEvent scene in events)
                if (scene.appendToMenu && MenuChapterFor(scene) == group) yield return scene;
        }
        public PetEvent MenuAnimationFor(string id)
        {
            if (!actions.ContainsKey(id)) return null;
            return EventFor(id) ?? Array.Find(menuGestures, gesture => gesture.action == id);
        }
        public PetEvent EventFor(string action)
        {
            if (events != null)
                foreach (PetEvent scene in events)
                    if (scene.action == action) return scene;
            return null;
        }
        public bool CanPlay(string action, string form)
        {
            PetEvent scene = EventFor(action);
            return actions.ContainsKey(action) && form == (scene == null ? "white" : scene.form);
        }
        public AmbientConfig ambient { get; set; }
        public MovementConfig movement { get; set; }
        public InteractionConfig interaction { get; set; }
        public static PetConfig Load(string root)
        {
            return LoadText(root, File.ReadAllText(Path.Combine(root, "pet.config.json")), true);
        }
        internal static bool MigrateWindowPin(Dictionary<string,object> fields)
        {
            object oldGlobal;
            if (!fields.TryGetValue("windowPinEnabled", out oldGlobal)) return false;
            if (!fields.ContainsKey("defaultWindowPinEnabled")) fields["defaultWindowPinEnabled"] = oldGlobal;
            fields.Remove("windowPinEnabled");
            return true;
        }
        internal static PetConfig LoadText(string root, string text, bool readExisting = false)
        {
#if NET
            var fields = System.Text.Json.Nodes.JsonNode.Parse(text) as System.Text.Json.Nodes.JsonObject;
            Require(fields != null, "配置为空。");
            if (fields.Remove("windowPinEnabled", out var oldPin) && !fields.ContainsKey("defaultWindowPinEnabled"))
                fields["defaultWindowPinEnabled"] = oldPin;
            var c = Json.Decode<PetConfig>(fields.ToJsonString());
#else
            var serializer = new JavaScriptSerializer();
            var fields = serializer.DeserializeObject(text) as Dictionary<string,object>;
            Require(fields != null, "配置为空。");
            object seconds;
            Require(!fields.TryGetValue("scarfSecondsPerStep", out seconds) ||
                seconds is int || seconds is decimal || seconds is double, ScarfStepError);
            MigrateWindowPin(fields);
            PetConfig c = serializer.ConvertToType<PetConfig>(fields);
#endif
            // Older solo settings never validated the unused fleet shortcut. Keep the
            // existing menu binding and supply a usable follow shortcut on upgrade.
            MenuKey parsed;
            if (readExisting && !c.multiplayerEnabled &&
                (c.fleetHotkey == c.menuHotkey || !MenuKey.TryParse(c.fleetHotkey, out parsed)))
                c.fleetHotkey = null;
            if (c.interaction == null) c.interaction = new InteractionConfig();
            // Profiles saved before the scene review can contain their own chapter rules.
            var retired = new HashSet<string> { "e1Cloak", "e1CellRise", "e1RealHero", "e2TakeAlong",
                "e2HealingJoke", "e3Plea", "e4WipeAndSmile" };
            if (c.events != null) c.events = Array.FindAll(c.events, e => e == null || !retired.Contains(e.action));
            LoadChapterScenes(c, Path.Combine(root, "assets", "scenes"));
            Validate(c);
            return c;
        }
        static void LoadChapterScenes(PetConfig config, string directory)
        {
            if (!Directory.Exists(directory)) return;
            List<PetEvent> menu = new List<PetEvent>(config.events ?? new PetEvent[0]);
            HashSet<string> baseEvents = new HashSet<string>();
            foreach (PetEvent scene in menu) if (scene != null) baseEvents.Add(scene.action);
            if (config.animations == null) throw new InvalidDataException("缺少 animations。");
            if (config.actions == null) config.actions = new Dictionary<string, string[]> {
                { "wind", new[] { "wind" } }, { "glasses", new[] { "glasses" } }
            };
            // Preserve explicit settings in the profile, including expanded test profiles.
            for (int chapter = 1; chapter <= 5; chapter++)
            {
                string path = Path.Combine(directory, "chapter" + chapter + ".json");
                if (!File.Exists(path)) continue;
                ScenePack pack = Json.Read<ScenePack>(path);
                Require(pack != null && pack.events != null && pack.animations != null && pack.actions != null, "章节场景配置无效：" + path);
                foreach (var entry in pack.animations)
                    if (!config.animations.ContainsKey(entry.Key)) config.animations.Add(entry.Key, entry.Value);
                foreach (var entry in pack.actions)
                    if (!config.actions.ContainsKey(entry.Key)) config.actions.Add(entry.Key, entry.Value);
                foreach (PetEvent scene in pack.events)
                {
                    Require(scene != null && scene.chapter == chapter, "场景章节不匹配：" + path);
                    if (!baseEvents.Contains(scene.action)) menu.Add(scene);
                }
            }
            config.events = menu.ToArray();
        }
        public static void Validate(PetConfig c)
        {
            Require(c != null, "配置为空。");
            Require(c.opacityPercent >= 0 && c.opacityPercent <= 100, "opacityPercent 必须在 0–100 之间。");
            Require(c.sceneVolumePercent >= 0 && c.sceneVolumePercent <= 100, "桌宠音量必须在 0–100 之间。");
            Require(c.defaultScale >= 1 && c.defaultScale <= 8, "defaultScale 必须是 1–8 的整数。");
            Require(ValidScarfStep(c.scarfSecondsPerStep), ScarfStepError);
            Require(c.scarfGradient == "length" || c.scarfGradient == "ratio", "围巾变色依据须选择拉伸长度或剩余比例。");
            Require(Finite(c.finalFrameHoldSeconds) && c.finalFrameHoldSeconds >= 0, "finalFrameHoldSeconds 必须是非负的秒数。");
            MenuKey.Parse(c.menuHotkey);
            MenuKey.Parse(c.fleetHotkey);
            Require(c.fleetHotkey != c.menuHotkey, "打开菜单与切换跟随状态需要使用不同的快捷键。");
            Require(Finite(c.windIntervalSeconds) && c.windIntervalSeconds > 0, "windIntervalSeconds 必须是大于 0 的秒数，当前为 " + c.windIntervalSeconds);
            Require(c.windCalmProbability >= 0 && c.windCalmProbability <= 1, "windCalmProbability 必须在 0–1 之间，当前为 " + c.windCalmProbability);
            Require(Finite(c.gameFramesPerSecond) && c.gameFramesPerSecond > 0 && c.gameFramesPerSecond <= 240, "gameFramesPerSecond 必须在 0–240 之间。");
            Require(c.animations != null, "缺少 animations。");
            if (c.movement == null) c.movement = new MovementConfig();
            c.movement.Validate();
            if (c.interaction == null) c.interaction = new InteractionConfig();
            c.interaction.Validate();
            c.interaction.SupplyPoses(c.animations, c.actions);
            // Supply the original walk sheets even when reading a user's v1/v2 config.
            foreach (string form in new[] { "white", "black" })
                foreach (string side in new[] { "Left", "Right" })
                {
                    string key = form + "Walk" + side;
                    if (c.animations.ContainsKey(key)) continue;
                    c.animations[key] = new Clip {
                        sprite = form == "white" ? "spr_ralsei_walk_" + side.ToLowerInvariant() : (side == "Left" ? "spr_ralseil" : "spr_ralseir"),
                        frames = new[] { 0, 1, 2, 3 }, frameTicks = new[] { 1d, 1d, 1d, 1d },
                        minLoops = 1, maxLoops = 1, speed = 1, offsetX = form == "black" ? -1 : 0
                    };
                }
            foreach (string key in new[] { "whiteIdle", "blackIdle", "wind", "glasses" })
                Require(c.animations.ContainsKey(key), "缺少动作 " + key);
            foreach (KeyValuePair<string, Clip> pair in c.animations)
            {
                string key = pair.Key;
                Clip a = pair.Value;
                Require(a != null && ValidSprite(a.sprite), "无效素材名称：" + key);
                Require(a.sound == null || (a.sound.StartsWith("snd_", StringComparison.Ordinal) &&
                    Array.TrueForAll(a.sound.ToCharArray(), ch => Char.IsLetterOrDigit(ch) || ch == '_')), "音效名称无效：" + key);
                Require(a.frames != null && a.frameTicks != null && a.frames.Length > 0 && a.frames.Length == a.frameTicks.Length, "frames 和 frameTicks 长度必须相同：" + key);
                Require(Finite(a.speed) && a.speed >= 0.05 && a.speed <= 20, "speed 范围是 0.05–20：" + key);
                foreach (double t in a.frameTicks) Require(Finite(t) && t > 0 && t <= 36000, "帧时长必须为正数：" + key);
                Require(a.fadeInTicks >= 0 && a.fadeOutTicks >= 0 &&
                    a.fadeInTicks + a.fadeOutTicks <= a.CycleSeconds(1) * a.speed + 1e-9, "转场时间超出片段：" + key);
                foreach (int f in a.frames) Require(f >= 0 && f < 1000, "帧编号无效：" + key);
                bool idle = !a.sceneCanvas && key.EndsWith("Idle");
                Require(a.sceneBelow >= 0 && a.sceneBelow <= (a.sceneCanvas ? AssetBank.SceneTop : 0), "场景下方留白无效：" + key);
                Require(a.minLoops >= (idle ? 0 : 1) && a.maxLoops >= a.minLoops && a.maxLoops <= 100, "循环次数无效：" + key);
                Require(!idle || (a.minLoops == 0 && a.maxLoops == 0), "待机动作循环次数请保持 0（无限）。");
                Require(Math.Abs((long)a.offsetX) <= (a.sceneCanvas ? 512 : 32) && Math.Abs((long)a.offsetY) <= (a.sceneCanvas ? 512 : 48), "素材偏移超出画布：" + key);
                if (a.props != null) foreach (Prop p in a.props)
                {
                    Require(p != null && ValidSprite(p.sprite) && p.frame >= 0 && p.frame < 1000 &&
                        Math.Abs((long)p.x) <= 512 && Math.Abs((long)p.y) <= 512, "道具配置无效：" + key);
                    Require(p.opacity >= 0 && p.opacity <= 255 && p.tint >= 0 && p.tint <= 0xffffff, "道具色值无效：" + key);
                    Require(p.frames == null || (p.frames.Length == a.frames.Length &&
                        Array.TrueForAll(p.frames, f => f >= 0 && f < 1000)), "伙伴或道具帧须逐帧对应：" + key);
                }
            }
            // Migrate a v1 config without changing its original animation timings.
            if (c.actions == null) c.actions = new Dictionary<string, string[]> { { "wind", new[] { "wind" } }, { "glasses", new[] { "glasses" } } };
            c.actions.Remove("book");
            // A user may restore their original v5 config. Keep its tuned rule/key,
            // but retire the old cross-scene bow from the shipped pirouette preview.
            string[] oldTurn;
            if (c.actions.TryGetValue("twirlBow", out oldTurn) && oldTurn != null &&
                Array.IndexOf(oldTurn, "twirlTurn") >= 0 && Array.IndexOf(oldTurn, "twirlCurtsey") >= 0)
            {
                c.actions["twirlBow"] = new[] { "twirlTurn" };
                if (c.events != null) foreach (PetEvent scene in c.events)
                    if (scene != null && scene.action == "twirlBow" && scene.label == "转一圈，行个礼") scene.label = "原地旋转";
            }
            foreach (KeyValuePair<string, string[]> pair in c.actions)
            {
                Require(pair.Value != null && pair.Value.Length > 0 && pair.Value.Length <= 128, "动作阶段为空或过多：" + pair.Key);
                foreach (string clip in pair.Value)
                {
                    Require(clip != null && c.animations.ContainsKey(clip) && c.animations[clip].minLoops > 0, "动作必须引用有限循环片段：" + pair.Key);
                    Require(c.animations[clip].sceneBelow == c.animations[pair.Value[0]].sceneBelow && c.animations[clip].sceneCanvas == c.animations[pair.Value[0]].sceneCanvas, "同一段演出需使用相同的画布：" + pair.Key);
                }
            }
            Require(c.actions.ContainsKey("wind") && c.actions.ContainsKey("glasses"), "缺少吹风或推眼镜动作。");
            if (c.events == null) c.events = new PetEvent[0];
            HashSet<string> eventNames = new HashSet<string>();
            foreach (PetEvent scene in c.events)
            {
                Require(scene != null && !String.IsNullOrWhiteSpace(scene.action) && c.actions.ContainsKey(scene.action)
                    && eventNames.Add(scene.action) && !scene.action.EndsWith("Idle") &&
                    (scene.form == "white" || scene.form == "black") && !String.IsNullOrWhiteSpace(scene.label) && scene.chapter >= 0 && scene.chapter <= 5,
                    "小事件的动作、形态或菜单名称无效。");
                Require(scene.menuChapter >= 0 && scene.menuChapter <= 5 && (scene.menuChapter == 0 || scene.chapter == 0),
                    "基础事件的章节菜单编号无效：" + scene.action);
            }
            if (c.ambient == null) c.ambient = new AmbientConfig { intervalSecondsMin = 45, intervalSecondsMax = 120, avoidRecentCount = 1 };
            AmbientConfig ambient = c.ambient;
            Require(Finite(ambient.intervalSecondsMin) && Finite(ambient.intervalSecondsMax) && ambient.intervalSecondsMin >= 1 && ambient.intervalSecondsMax >= ambient.intervalSecondsMin && ambient.intervalSecondsMax <= 86400, "收藏动画播放间隔无效。");
            Require(ambient.avoidRecentCount >= 0 && ambient.avoidRecentCount <= 8, "避免近期重复的数量须在 0–8 之间。");
        }
        static bool ValidSprite(string name) { return !String.IsNullOrEmpty(name) && name.StartsWith("spr_") && name.IndexOfAny(new[] { '/', '\\', ':', '.' }) < 0; }
        public static bool Finite(double n) { return !Double.IsNaN(n) && !Double.IsInfinity(n); }
        public static void Require(bool ok, string error) { if (!ok) throw new InvalidDataException(error); }
    }

    public static class Json
    {
        public static T Read<T>(string path) { return Decode<T>(File.ReadAllText(path)); }
#if NET
        static readonly JsonSerializerOptions options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        internal static T Decode<T>(string text) { return JsonSerializer.Deserialize<T>(text, options); }
        public static string Encode(object value) { return JsonSerializer.Serialize(value, options); }
#else
        internal static T Decode<T>(string text) { return new JavaScriptSerializer().Deserialize<T>(text); }
        public static string Encode(object value) { return new JavaScriptSerializer().Serialize(value); }
#endif
        public static void WriteAtomic(string path, object value)
        {
            WriteAtomic(path, value, true);
        }
        internal static void WriteAtomic(string path, object value, bool keepBackup)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, Encode(value), new System.Text.UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, keepBackup ? path + ".bak" : null);
            else File.Move(temp, path);
        }
    }

    public enum FollowStyle { Direct, Spring, Path }

    public sealed class PetState
    {
        internal const string AutoColor = "auto";
        internal const string LengthGradient = "length";
        internal const string RainbowColor = "rainbow";
        internal const string OmegaColor = "omega";
        internal const int SpringBlue = 0x5060eb;
        internal static readonly string[] ScarfColorNames = {
            "默认", "Blue", "Aqua", "Purple", "Green", "Orange", "Yellow", "Pink", "Gold", "按长度渐变", "炫彩", "Omega 炫彩"
        };
        internal static readonly string[] ScarfColors = {
            AutoColor, "#5060EB", "#55FFFF", "#BA47AE", "#A4F85F", "#F9784D", "#FFFF44", "#FF8A90", "#FEE502",
            LengthGradient, RainbowColor, OmegaColor
        };
        static string NormalizeScarfColor(string value)
        {
            // Map earlier palettes by hue rather than by their old menu positions.
            switch ((value ?? "").ToUpperInvariant())
            {
                case "#64B5FF": return "#5060EB";
                case "#BC91FF":
                case "#A349A4": return "#BA47AE";
                case "#FF647D": return "#FF8A90";
                case "#FFAD58": return "#F9784D";
                case "#4BE4C1": return "#55FFFF";
            }
            return Array.Find(ScarfColors, color => String.Equals(value, color, StringComparison.OrdinalIgnoreCase))
                ?? AutoColor;
        }
        public PetState()
        {
            automaticIdle = windEnabled = autoGreetEnabled = true;
            movementMode = Walking.Still;
            favoriteAnimations = new List<string>();
            scarfMode = "plain";
        }
        // Only brand-new profiles use these defaults. Deserialization keeps each pet's choices.
        internal PetState(PetConfig config) : this()
        {
            form = "white";
            scale = config.defaultScale;
            windowSnapEnabled = config.defaultWindowSnapEnabled;
            windowPinEnabled = config.defaultWindowPinEnabled;
        }
        FollowStyle selectedStyle = FollowStyle.Spring;
        public FollowStyle fleetFollowStyle
        {
            get { return selectedStyle; }
            set { selectedStyle = Enum.IsDefined(typeof(FollowStyle), value) ? value : FollowStyle.Spring; }
        }
        public bool windEnabled { get; set; }
        public bool edgeClockwise { get; set; }
        public bool windowSnapEnabled { get; set; }
        public bool windowPinEnabled { get; set; }
        public string scarfMode { get; set; }
        string selectedColor, legacyElasticColor;
        bool legacyRainbow;
        public string scarfColor
        {
            get { return selectedColor ?? AutoColor; }
            set { selectedColor = NormalizeScarfColor(value); }
        }
        // Read old profiles without writing two competing preferences back out.
        public string scarfElasticColor { set { legacyElasticColor = value; } }
        public bool rainbowScarf { set { legacyRainbow = value; } }
        public bool autoGreetEnabled { get; set; }
        public string movementMode { get; set; }
        public bool isFollowingMouse { get; set; }
        public bool soloFollowEnabled { get; set; }
        public bool syncMouse { get; set; }
        public bool fleetClickThrough { get; set; }
        public bool ghostMode { get; set; }
        public string obsDisplayName { get; set; }
        // The main profile records the order.
        public List<int> fleetSlots { get; set; }
        public bool fleetDispersed { get; set; }
        public bool? fleetGhostMode { get; set; }
        public List<string> favoriteAnimations { get; set; }
        public List<string> recentAnimations { get; set; }
        internal const int RecentLimit = 12;
        public bool hasCenter { get; set; }
        public int centerX { get; set; }
        public int centerY { get; set; }
        public bool hasHome { get; set; }
        public int homeX { get; set; }
        public int homeY { get; set; }
        public int x { get; set; }
        public int y { get; set; }
        public int scale { get; set; }
        public string form { get; set; }
        public bool positioned { get; set; }
        public bool automaticIdle { get; set; }
        public static PetState Load(string path, int defaultScale)
        {
            return Load(path, new PetConfig { defaultScale = defaultScale });
        }
        public static PetState Load(string path, PetConfig config)
        {
            bool firstRun = true;
            foreach (string candidate in new[] { path, path + ".bak" })
            {
                try
                {
                    if (!File.Exists(candidate)) continue;
                    firstRun = false;
                    PetState s = Json.Read<PetState>(candidate);
                    if (s == null) continue;
                    s.Normalize(config.defaultScale);
                    return s;
                }
                catch (Exception) { /* Recover from interrupted or hand-edited state files. */ }
            }
            if (!firstRun) return new PetState { form = "white", scale = config.defaultScale };
            var state = new PetState(config);
            // Only a new primary save gets favorites. Companions share this list.
            state.favoriteAnimations.AddRange(new[] { "glasses", "ears", "wave", "e1LiftRest", "lullaby", "pirouette" });
            return state;
        }
        internal void Normalize(int defaultScale)
        {
            favoriteAnimations = (favoriteAnimations ?? new List<string>())
                .Where(id => !String.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
            if (recentAnimations != null)
                recentAnimations = recentAnimations.Where(id => !String.IsNullOrWhiteSpace(id))
                    .Distinct(StringComparer.Ordinal).Take(RecentLimit).ToList();
            if (scale < 1 || scale > 8) scale = defaultScale;
            if (form != "white" && form != "black") form = "white";
            if (scarfMode != "spring" && scarfMode != "timer") scarfMode = "plain";
            if (selectedColor == null)
            {
                string old = NormalizeScarfColor(legacyElasticColor);
                // Blue was stored on every profile even if spring mode had never been used.
                selectedColor = legacyRainbow ? RainbowColor :
                    old == "#5060EB" && scarfMode != "spring" ? AutoColor : old;
            }
            if (!Walking.IsMode(movementMode)) movementMode = Walking.Still;
            if (Math.Abs((long)centerX) > 100000 || Math.Abs((long)centerY) > 100000) hasCenter = false;
            if (Math.Abs((long)homeX) > 100000 || Math.Abs((long)homeY) > 100000) hasHome = false;
            if (Math.Abs((long)x) > 100000 || Math.Abs((long)y) > 100000) positioned = false;
        }
    }

    public sealed class SpriteMetadata
    {
        public int width { get; set; }
        public int height { get; set; }
        public int[] origin { get; set; }
    }

#if NET
    public static class AssetBank
#else
    public sealed partial class AssetBank : IDisposable
#endif
    {
        // Extra transparent space to the right accommodates the original book pile.
        // The original character origin and saved position remain unchanged.
        public const int Width = 64, Height = 48, Ground = 45, Center = 16, BodyWidth = 33;
        public const int SceneWidth = 160, SceneHeight = 104, SceneLeft = 48, SceneTop = 56;
        public static string Key(string action, int frame) { return action + ":" + frame; }

        internal static Color Over(Color color, Color back)
        {
            if (color.A == 255 || back.A == 0) return color;
            int frontWeight = color.A * 255, backWeight = back.A * (255 - color.A), total = frontWeight + backWeight;
            return Color.FromArgb((total + 127) / 255,
                (color.R * frontWeight + back.R * backWeight + total / 2) / total,
                (color.G * frontWeight + back.G * backWeight + total / 2) / total,
                (color.B * frontWeight + back.B * backWeight + total / 2) / total);
        }

#if !NET
        static int WallOffset(Bitmap source, bool mirror, bool leftWall)
        {
            for (int inset = 0; inset < source.Width; inset++)
            {
                int renderedX = leftWall ? inset : source.Width - 1 - inset;
                int x = mirror ? source.Width - 1 - renderedX : renderedX;
                for (int y = 0; y < source.Height; y++)
                    if (source.GetPixel(x, y).A != 0)
                        return (leftWall ? 0 : BodyWidth - 1) - renderedX;
            }
            return 0;
        }
        readonly Dictionary<string, Bitmap> bitmaps = new Dictionary<string, Bitmap>();
        internal readonly SceneSounds Sounds;
        readonly Dictionary<string, Rectangle> clipBounds = new Dictionary<string, Rectangle>();
        public Rectangle BoundsOf(string clip) { return clipBounds[clip]; }
        static Rectangle InkBounds(Bitmap image)
        {
            int w = image.Width, h = image.Height;
            var data = image.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] bytes = new byte[data.Stride * h];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                int left = w, top = h, right = 0, bottom = 0;
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    if (bytes[y * data.Stride + x * 4 + 3] == 0) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x + 1);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1);
                }
                return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
            }
            finally { image.UnlockBits(data); }
        }
        public AssetBank(string root, PetConfig config)
        {
            Sounds = new SceneSounds(root, config.sceneVolumePercent);
            try
            {
                LoadLongPose(root, config.animations["windowHangRight"]);
                var scarf = new ScarfPixel.Builder();
                foreach (KeyValuePair<string, Clip> pair in config.animations)
                {
                    Clip clip = pair.Value;
                    if (clip.sound != null) Sounds.Load(clip.sound);
                    Rectangle bounds = Rectangle.Empty;
                    string directory = Path.Combine(root, "assets", "sprites", clip.sprite);
                    SpriteMetadata meta = Json.Read<SpriteMetadata>(Path.Combine(directory, "metadata.json"));
                    PetConfig.Require(meta.origin != null && meta.origin.Length == 2, "素材缺少原点：" + clip.sprite);
                    for (int sequence = 0; sequence < clip.frames.Length; sequence++)
                    {
                        int index = clip.frames[sequence];
                        string key = Key(pair.Key, clip.ImageIndex(sequence));
                        if (bitmaps.ContainsKey(key)) continue;
                        using (Bitmap source = pair.Key == "windowHangUp" ? HangingUpHead(directory)
                            : new Bitmap(Path.Combine(directory, index.ToString("00") + ".png")))
                        {
                            PetConfig.Require(source.Width == meta.width && source.Height == meta.height, "素材尺寸与原始元数据不符。");
                            int left = clip.sceneCanvas ? SceneLeft : 0, top = clip.sceneCanvas ? SceneTop - clip.sceneBelow : 0;
                            Bitmap canvas = new Bitmap(clip.sceneCanvas ? SceneWidth : Width, clip.sceneCanvas ? SceneHeight : Height, PixelFormat.Format32bppArgb);
                            // Side climbs anchor their wall-facing outline to the work-area edge.
                            int dx = left + 6 - meta.origin[0] + clip.offsetX;
                            if (pair.Key == "whiteClimbSideLeft" || pair.Key == "whiteClimbSideRight")
                                dx = WallOffset(source, clip.mirrorX, pair.Key.EndsWith("Left"));
                            int dy = top + 2 - meta.origin[1] + clip.offsetY;
                            try
                            {
                                scarf.Begin(left, top);
                                DrawProps(canvas, root, key, clip, sequence, true, left, top, scarf);
                                for (int y = 0; y < source.Height; y++)
                                    for (int x = 0; x < source.Width; x++)
                                    {
                                        Color pixel = source.GetPixel(x, y);
                                        if (pixel.A == 0) continue;
                                        int tx = dx + (clip.mirrorX ? source.Width - 1 - x : x);
                                        if (tx < 0 || dy + y < 0 || tx >= canvas.Width || dy + y >= canvas.Height)
                                            throw new InvalidDataException("素材超出画布：" + key);
                                        CompositePixel(canvas, tx, dy + y, pixel, scarf, clip.sprite, x, y);
                                    }
                                DrawProps(canvas, root, key, clip, sequence, false, left, top, scarf);
                                scarfMasks.Add(canvas, scarf.Finish());
                                Rectangle ink = InkBounds(canvas);
                                if (!ink.IsEmpty) bounds = bounds.IsEmpty ? ink : Rectangle.Union(bounds, ink);
                                bitmaps.Add(key, canvas);
                            }
                            catch { canvas.Dispose(); throw; }
                        }
                    }
                    clipBounds.Add(pair.Key, bounds);
                }
            }
            catch { Dispose(); throw; }
        }
        static Bitmap HangingUpHead(string directory)
        {
            // Only the eyes and rims move. Copy transparent pixels too so the
            // lowered green rim disappears without moving the ears or horns.
            using (var right = new Bitmap(Path.Combine(directory, "00.png")))
            using (var stepped = new Bitmap(Path.Combine(directory, "02.png")))
            {
                var head = new Bitmap(right);
                for (int y = 12; y < 19; y++)
                    for (int x = 12; x < 22; x++)
                        head.SetPixel(x, y, stepped.GetPixel(x, y));
                return head;
            }
        }
        static void CompositePixel(Bitmap canvas, int x, int y, Color color,
            ScarfPixel.Builder scarf = null, string sprite = null, int sourceX = 0, int sourceY = 0)
        {
            Color back = color.A == 255 ? Color.Empty : canvas.GetPixel(x, y);
            if (scarf != null) scarf.Draw(sprite, sourceX, sourceY, color, x, y, back);
            canvas.SetPixel(x, y, Over(color, back));
        }
        static void DrawProps(Bitmap canvas, string root, string key, Clip clip, int sequence, bool behind, int left, int top,
            ScarfPixel.Builder scarf = null)
        {
            if (clip.props == null) return;
            foreach (Prop prop in clip.props)
            {
                if (prop.behind != behind) continue;
                // Group hugs and hanging poses draw Ralsei's body in separate layers.
                string cloth = prop.sprite == "spr_ralsei_nuzzle" ||
                    prop.sprite.StartsWith("spr_plat_ralsei_hanging_", StringComparison.Ordinal) ? prop.sprite : null;
                string dir = Path.Combine(root, "assets", "sprites", prop.sprite);
                SpriteMetadata meta = Json.Read<SpriteMetadata>(Path.Combine(dir, "metadata.json"));
                PetConfig.Require(meta.origin != null && meta.origin.Length == 2, "道具缺少原点。");
                int index = prop.frames == null ? prop.frame : prop.frames[sequence];
                using (Bitmap image = new Bitmap(Path.Combine(dir, index.ToString("00") + ".png")))
                {
                    PetConfig.Require(image.Width == meta.width && image.Height == meta.height, "道具尺寸与元数据不符。");
                    for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++)
                    {
                        Color color = image.GetPixel(x, y);
                        if (prop.tint != 0xffffff || prop.opacity != 255)
                            color = Color.FromArgb((color.A * prop.opacity + 127) / 255, (color.R * (prop.tint >> 16) + 127) / 255,
                                (color.G * ((prop.tint >> 8) & 255) + 127) / 255, (color.B * (prop.tint & 255) + 127) / 255);
                        if (color.A == 0) continue;
                        int tx = left + prop.x - meta.origin[0] + (prop.mirrorX ? image.Width - 1 - x : x);
                        int ty = top + prop.y - meta.origin[1] + y;
                        PetConfig.Require(tx >= 0 && ty >= 0 && tx < canvas.Width && ty + prop.repeatRows <= canvas.Height, "道具超出画布：" + key);
                        for (int row = ty; row < ty + prop.repeatRows; row++)
                        {
                            PetConfig.Require(behind || clip.sceneCanvas || canvas.GetPixel(tx, row).A == 0, "道具遮挡角色：" + key);
                            CompositePixel(canvas, tx, row, color, scarf, cloth, x, y);
                        }
                    }
                }
            }
        }
        public static Bitmap BlendScene(Bitmap idle, Bitmap scene, int mix, int sceneBelow = 0)
        {
            int left = (scene.Width - idle.Width) / 2, top = scene.Height - idle.Height - sceneBelow;
            Bitmap result = new Bitmap(scene.Width, scene.Height, PixelFormat.Format32bppArgb);
            for (int y = 0; y < scene.Height; y++) for (int x = 0; x < scene.Width; x++)
            {
                Color a = x >= left && x < left + idle.Width && y >= top && y < top + idle.Height ? idle.GetPixel(x - left, y - top) : Color.Transparent;
                Color b = scene.GetPixel(x, y);
                int wa = a.A * (16 - mix), wb = b.A * mix, sum = wa + wb;
                if (sum > 0) result.SetPixel(x, y, Color.FromArgb((sum + 8) / 16,
                    (a.R * wa + b.R * wb) / sum, (a.G * wa + b.G * wb) / sum, (a.B * wa + b.B * wb) / sum));
            }
            return result;
        }
        public Bitmap Get(string action, int frame) { return bitmaps[Key(action, frame)]; }
        public IEnumerable<KeyValuePair<string, Bitmap>> Frames { get { return bitmaps; } }
        public static byte[] ScalePixels(Bitmap source, int scale)
        {
            // Exact nearest-neighbor integer replication, including alpha. No DPI resampling.
            int width = source.Width, height = source.Height;
            int stride = width * scale * 4;
            byte[] pixels = new byte[stride * height * scale];
            for (int y = 0; y < height; y++)
            {
                int row = y * scale * stride;
                int p = row;
                for (int x = 0; x < width; x++)
                {
                    Color c = source.GetPixel(x, y);
                    byte b = (byte)(c.B * c.A / 255), g = (byte)(c.G * c.A / 255), r = (byte)(c.R * c.A / 255);
                    for (int copy = 0; copy < scale; copy++)
                    {
                        pixels[p++] = b;
                        pixels[p++] = g;
                        pixels[p++] = r;
                        pixels[p++] = c.A;
                    }
                }
                for (int copy = 1; copy < scale; copy++)
                    Buffer.BlockCopy(pixels, row, pixels, row + copy * stride, stride);
            }
            return pixels;
        }
        public void Dispose()
        {
            Sounds.Stop();
            foreach (Bitmap part in longParts) if (part != null) part.Dispose();
            if (longKnot != null) longKnot.Dispose();
            foreach (Bitmap b in bitmaps.Values) b.Dispose();
            bitmaps.Clear();
            scarfMasks.Clear();
        }
#endif
    }

    public struct AnimationSample
    {
        public int sequenceIndex, sourceFrame, loop;
        public int stage;
        public string clip;
        public double scheduledSeconds;
        public bool complete;
    }

    public sealed class AnimationClock
    {
        readonly Clip clip;
        readonly double fps;
        readonly double cycle;
        readonly int loops;
        public readonly double startedAt;
        public AnimationClock(Clip clip, double fps, int loops, double now)
        {
            this.clip = clip; this.fps = fps; this.loops = loops; startedAt = now;
            cycle = clip.CycleSeconds(fps);
        }
        public AnimationSample Sample(double now)
        {
            double elapsed = Math.Max(0, now - startedAt);
            if (loops > 0 && elapsed + 1e-10 >= cycle * loops)
                return new AnimationSample { complete = true, scheduledSeconds = cycle * loops, loop = loops };
            int loop = (int)Math.Floor((elapsed + 1e-10) / cycle);
            double within = Math.Max(0, elapsed - loop * cycle), boundary = 0;
            for (int i = 0; i < clip.frames.Length; i++)
            {
                double duration = clip.frameTicks[i] / fps / clip.speed;
                if (within + 1e-10 < boundary + duration || i == clip.frames.Length - 1)
                    return new AnimationSample { sequenceIndex = i, sourceFrame = clip.frames[i], loop = loop,
                        scheduledSeconds = loop * cycle + boundary };
                boundary += duration;
            }
            throw new InvalidOperationException("Empty animation");
        }
    }

    // Mouse double-click is recognized only from two completed, short, non-drag gestures.
    public sealed class ClickTracker
    {
        Point down, lastClick;
        double downAt, lastClickAt = Double.NegativeInfinity;
        bool separateSingle;
        public bool Pressed { get; private set; }
        public bool Dragged { get; private set; }
        public bool Pending { get { return separateSingle || !Double.IsNegativeInfinity(lastClickAt); } }
        public bool TakeSingle(double now, int doubleClickMs)
        {
            if (Pressed) return false;
            if (separateSingle) { separateSingle = false; return true; }
            if (!Pending || now - lastClickAt <= doubleClickMs / 1000.0) return false;
            lastClickAt = Double.NegativeInfinity;
            return true;
        }
        public void Begin(Point p, double now) { down = p; downAt = now; Pressed = true; Dragged = false; }
        public void Move(Point p, Size threshold)
        {
            if (Pressed && (Math.Abs(p.X - down.X) >= Math.Max(2, threshold.Width / 2) || Math.Abs(p.Y - down.Y) >= Math.Max(2, threshold.Height / 2)))
            { Dragged = true; separateSingle = false; lastClickAt = Double.NegativeInfinity; }
        }
        public bool End(Point p, double now, int doubleClickMs, Size doubleClickSize)
        {
            if (!Pressed) return false;
            Pressed = false;
            double limit = doubleClickMs / 1000.0;
            if (Dragged || now - downAt > limit) { Clear(); return false; }
            bool toggle = now - lastClickAt <= limit && Math.Abs(p.X - lastClick.X) <= doubleClickSize.Width / 2 && Math.Abs(p.Y - lastClick.Y) <= doubleClickSize.Height / 2;
            if (!toggle && !Double.IsNegativeInfinity(lastClickAt)) separateSingle = true;
            lastClickAt = toggle ? Double.NegativeInfinity : now;
            lastClick = p;
            return toggle;
        }
        public void Clear() { Pressed = separateSingle = false; lastClickAt = Double.NegativeInfinity; }
    }
}
