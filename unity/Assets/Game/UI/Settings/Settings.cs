using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the words round the screen's edge: all of them all the time, or only when they have news</summary>
    public enum HudWords { Full, Quiet }

    /// <summary>
    /// FEAT-455 (U-72): the player settings, TS game/src/ui/Settings.ts. One JSON object under the save key `settings`
    /// (through U-28's ISaveStore), the same fields, defaults and migrations as TS, so a TS `settings` value loads here
    /// and saves back as the same text (fixtures/settings/settings-ts.json). The object is kept as Pack.Json parses it
    /// (doubles, bools, strings, lists, dictionaries), so fields this build does not know ride along as TS's spread
    /// keeps them. Plain C#, no UnityEngine (dotnet/SnowboardAnywhere.Settings.Tests compiles it).
    /// </summary>
    public sealed class Settings
    {
        public const string KEY = "settings";
        /// <summary>window.devicePixelRatio for the High and Ultra presets: Unity renders at the screen's own pixels</summary>
        public const double DevicePixelRatio = 1;

        /// <summary>the settings object, in TS field order</summary>
        public readonly Dictionary<string, object> v;
        /// <summary>the game's window, which the Display rows read and change; never in the saved object</summary>
        public GameDisplay Display { get; set; } = new GameDisplay();

        Settings(Dictionary<string, object> v) { this.v = v; }

        public object this[string k] { get => v.TryGetValue(k, out var x) ? x : null; set => v[k] = value; }
        public double num(string k) => this[k] is double d ? d : 0;
        public bool on(string k) => this[k] is bool b && b;
        public string str(string k) => this[k] as string;
        public Dictionary<string, object> obj(string k) => this[k] as Dictionary<string, object>;

        public bool metric => str("units") == "metric";
        public bool inputView => on("inputView");
        /// <summary>Quiet unless the player picked Full; TS's defaults have no word saved, which is the full one</summary>
        public HudWords Words => WireText.ParseOr(str("hud"), HudWords.Full);
        public bool QuietHud => Words == HudWords.Quiet;
        /// <summary>Settings > Audio > Effects, 0..1 (the saved field `sfx`)</summary>
        public double SfxVolume { get => num("sfx"); set => this["sfx"] = value; }
        /// <summary>Settings > Audio > Music, 0..1 (the saved field `music`)</summary>
        public double MusicVolume { get => num("music"); set => this["music"] = value; }
        /// <summary>Settings > Audio > Mute: both volumes count as 0 (the saved field `mute`)</summary>
        public bool Muted { get => on("mute"); set => this["mute"] = value; }
        /// <summary>Settings > Audio > Ambience, 0..1 under the effects: full until moved, and not in the saved settings until then</summary>
        public double AmbienceVolume => this["ambience"] is double d ? Math.Max(0, Math.Min(1, d)) : 1;
        /// <summary>Settings > Audio > Rider voice: on until switched off, and not in the saved settings until then</summary>
        public bool RiderVoice => !(this["riderVoice"] is false);
        /// <summary>Settings > Gameplay > Lift tips: on until switched off, and not in the saved settings until then</summary>
        public bool LiftTips => !(this["liftTips"] is false);
        /// <summary>TS applyUiScale: the UI scale, clamped to 0.8 .. 1.5</summary>
        public float uiScale { get { double s = num("uiScale"); return (float)Math.Max(0.8, Math.Min(1.5, s == 0 ? 1 : s)); } }
        /// <summary>an action's key codes (KeyboardEvent.code), at most two</summary>
        public List<string> keys(string action) => (obj("keys")?.TryGetValue(action, out var l) == true ? l as List<object> : null)?.OfType<string>().ToList()
            ?? OWN_ACTIONS.Where(a => a.action == action).Select(a => a.code).ToList();
        /// <summary>an action's controller buttons (standard-mapping indices)</summary>
        public List<int> padKeys(string action) => (obj("padKeys")?.TryGetValue(action, out var l) == true ? l as List<object> : null)?.OfType<double>().Select(d => (int)d).ToList()
            ?? OWN_ACTIONS.Where(a => a.action == action).Select(a => a.button).ToList();

        /// <summary>JSON.stringify(settings)</summary>
        public string json => JsonOut.value(v);
        public Settings Copy() => new Settings((Dictionary<string, object>)Clone(v)) { Display = Display };
        /// <summary>TS saveSettings</summary>
        public void Save(ISaveStore store) => store?.setItem(KEY, json);

        static object Clone(object o) => o is Dictionary<string, object> d ? d.ToDictionary(kv => kv.Key, kv => Clone(kv.Value))
            : o is List<object> l ? l.Select(Clone).ToList() : o;

        // ---------------------------------------------------------------- the tables

        public static readonly Dictionary<string, Dictionary<string, string>> OUTFIT_PRESETS = new Dictionary<string, Dictionary<string, string>>
        {
            ["Classic red"] = Outfit("#ef4444", "#1f2937", "#111111", "#1d4ed8", "#111111"),
            ["All black"] = Outfit("#15171c", "#0f1114", "#0a0a0a", "#2a2a2a", "#111111"),
            ["Neon 90s"] = Outfit("#d6ff00", "#ff2d95", "#00e5ff", "#ff6a00", "#d6ff00"),
            ["Powder blue"] = Outfit("#7dd3fc", "#1e3a8a", "#f8fafc", "#0ea5e9", "#1e3a8a"),
            ["Forest"] = Outfit("#2f6b3a", "#3b2f2f", "#20382a", "#8b5a2b", "#3b2f2f"),
            ["Safety orange"] = Outfit("#ff7a00", "#111827", "#ffffff", "#111827", "#ff7a00"),
            ["Snow day"] = Outfit("#eef1f4", "#b8a27a", "#1a1a1a", "#2b2b2b", "#1a1a1a"),
        };
        /// <summary>the helmet Forest came with before, a tan that read as a bare head</summary>
        const string OldForestHelmet = "#d9b08c";

        /// <summary>a saved Forest gets Forest's helmet; any other outfit in that tan keeps it, as the player's own pick</summary>
        static void MigrateForest(Dictionary<string, object> outfit)
        {
            var forest = OUTFIT_PRESETS["Forest"];
            if (forest.All(kv => outfit.TryGetValue(kv.Key, out var v)
                && v as string == (kv.Key == "helmet" ? OldForestHelmet : kv.Value))) outfit["helmet"] = forest["helmet"];
        }

        /// <summary>
        /// the preset <paramref name="outfit"/> is, matched on the preset's own colours (an outfit carries more, its model
        /// among them), else Classic red: the name a saved menu take wears (TS devSaves.saveTake)
        /// </summary>
        public static string PresetName(Dictionary<string, object> outfit) =>
            OUTFIT_PRESETS.FirstOrDefault(p => outfit != null
                && p.Value.All(kv => outfit.TryGetValue(kv.Key, out var v) && v as string == kv.Value)).Key ?? "Classic red";
        static Dictionary<string, string> Outfit(string jacket, string pants, string helmet, string board, string gloves) =>
            new Dictionary<string, string> { ["jacket"] = jacket, ["pants"] = pants, ["helmet"] = helmet, ["board"] = board, ["gloves"] = gloves };
        /// <summary>
        /// FEAT-595 / FEAT-596: the pieces and the fit the rider wears and their defaults, kept in the outfit beside the colours once picked
        /// (RiderLook reads them, the default for a missing one). Not in Defaults(), so a save with none is TS's; a preset
        /// is colours only and keeps them.
        /// </summary>
        public static readonly Dictionary<string, object> OUTFIT_LOOK = new Dictionary<string, object>
        {
            ["head"] = "helmet", ["hands"] = "gloves", ["top"] = "shell", ["bottom"] = "baggy", ["onePiece"] = false, ["model"] = "v4",
            ["face"] = "bare", ["faceColor"] = "#ef4444", ["boardArt"] = "plain", ["boots"] = "standard",
        };
        /// <summary>FEAT-130: the goggle lens that comes with each outfit preset</summary>
        public static readonly Dictionary<string, string> OUTFIT_LENS = new Dictionary<string, string>
        {
            ["Classic red"] = "rose", ["All black"] = "purple", ["Neon 90s"] = "yellow", ["Powder blue"] = "blue", ["Forest"] = "green", ["Safety orange"] = "orange", ["Snow day"] = "rose",
        };

        /// <summary>FEAT-124 default layout: up to two KeyboardEvent.code bindings per action (Mouse2 is the right button)</summary>
        public static readonly (string action, string[] codes)[] DEFAULT_KEYS =
        {
            ("left", new[] { "KeyA", "ArrowLeft" }), ("right", new[] { "KeyD", "ArrowRight" }), ("tuck", new[] { "KeyW", "ArrowUp" }), ("brake", new[] { "KeyS", "ArrowDown" }), ("jump", new[] { "Space" }),
            ("grab", new[] { "ShiftLeft", "ShiftRight" }), ("squat", new string[0]), ("pressNose", new[] { "KeyQ" }), ("pressTail", new[] { "KeyZ" }), ("skate", new[] { "KeyX" }),
            ("lift", new[] { "KeyE" }), ("board", new[] { "KeyB" }), ("glance", new[] { "KeyG" }), ("look", new[] { "AltLeft", "Mouse2" }),
            ("camera", new[] { "KeyC" }), ("map", new[] { "KeyM" }), ("piste", new[] { "KeyP" }), ("track", new[] { "KeyN" }), ("trial", new[] { "KeyT" }), ("restart", new[] { "KeyR" }), ("replay", new[] { "KeyK" }), ("rewind", new[] { "Backspace" }),
            ("boost", new[] { "KeyF" }), ("fly", new[] { "Backquote" }),
        };
        /// <summary>the layout before FEAT-124: a saved keymap equal to this never changed a key</summary>
        static readonly Dictionary<string, string> OLD_DEFAULT_KEYS = new Dictionary<string, string>
        {
            ["left"] = "ArrowLeft", ["right"] = "ArrowRight", ["tuck"] = "ArrowUp", ["brake"] = "ArrowDown", ["jump"] = "Space", ["grab"] = "ShiftLeft", ["squat"] = "ControlLeft", ["skate"] = "KeyX", ["pressNose"] = "KeyV", ["pressTail"] = "KeyZ",
            ["lift"] = "KeyE", ["board"] = "KeyB", ["trial"] = "KeyT", ["map"] = "KeyM", ["camera"] = "KeyC", ["restart"] = "KeyR", ["piste"] = "KeyP", ["fly"] = "KeyF", ["track"] = "KeyN", ["look"] = "AltLeft", ["boost"] = "KeyQ", ["glance"] = "KeyG", ["replay"] = "KeyK", ["rewind"] = "Backspace",
        };
        /// <summary>the Controls rows, grouped by when each action applies</summary>
        public static readonly (string group, (string action, string label)[] list)[] KEY_GROUPS =
        {
            ("Board", new[] { ("left", "Steer left"), ("right", "Steer right"), ("tuck", "Tuck (front flip in the air)"), ("brake", "Brake (backflip in the air)"), ("jump", "Jump (hold, release)"), ("grab", "Squat on the snow / grab in the air / sprint on foot"), ("squat", "Squat only (optional)"), ("pressNose", "Nose press (hold)"), ("pressTail", "Tail press (hold)"), ("skate", "Skate on the flat: unclip the back foot and push (hold)") }),
            ("Everywhere", new[] { ("lift", "Interact: ride lift, skip, strap in or out away from lifts"), ("board", "Strap in or out (anywhere, by a lift too)"), ("glance", "Look behind (hold)"), ("look", "Free look (hold, move mouse)") }),
            ("Camera and UI", new[] { ("camera", "Camera"), ("map", "Map"), ("piste", "Piste lines"), ("track", "Next track"), ("trial", "Go to nearest time trial"), ("restart", "Restart (hold)"), ("replay", "Replay viewer"), ("rewind", "Rewind (hold)"), ("fly", "Free fly") }),
            ("Outrun", new[] { ("boost", "Boost") }),
        };

        /// <summary>TS sim/Pad.ts PAD: the standard-mapping button indices</summary>
        public static class PAD
        {
            public const int A = 0, B = 1, X = 2, Y = 3, LB = 4, RB = 5, LT = 6, RT = 7, SELECT = 8, START = 9, L3 = 10, R3 = 11, UP = 12, DOWN = 13, LEFT = 14, RIGHT = 15, HOME = 16, TOUCH = 17;
            public const int BUTTONS = 18;
        }
        /// <summary>buttons that always pause (not rebindable)</summary>
        public static readonly int[] PAUSE_BUTTONS = { PAD.START, PAD.HOME };
        public static readonly (string action, int[] buttons)[] DEFAULT_PAD =
        {
            ("jump", new[] { PAD.A }), ("grab", new[] { PAD.X }), ("squat", new int[0]), ("pressNose", new[] { PAD.RB }), ("pressTail", new[] { PAD.LB }), ("skate", new[] { PAD.B }), ("tuck", new[] { PAD.RT }), ("brake", new[] { PAD.LT }),
            ("lift", new[] { PAD.Y }), ("board", new[] { PAD.L3 }), ("glance", new[] { PAD.R3 }),
            ("camera", new[] { PAD.UP }), ("map", new[] { PAD.RIGHT, PAD.TOUCH }), ("piste", new[] { PAD.LEFT }), ("track", new[] { PAD.DOWN }), ("trial", new int[0]), ("restart", new int[0]), ("replay", new[] { PAD.SELECT }), ("rewind", new int[0]), ("fly", new int[0]),
            ("boost", new[] { PAD.L3 }),
        };
        /// <summary>FEAT-137: the actions a controller button can be bound to (KEY_GROUPS' actions in DEFAULT_PAD)</summary>
        public static readonly (string group, (string action, string label)[] list)[] PAD_GROUPS = KEY_GROUPS
            .Select(g => (g.group, g.list.Where(a => DEFAULT_PAD.Any(p => p.action == a.action)).ToArray())).Where(g => g.Item2.Length > 0).ToArray();

        /// <summary>
        /// the actions TS has none of, with the key and the button each has until it is rebound: they are saved only then, so the
        /// defaults stay TS's. The buttons are the tuck's and the brake's, which a rail takes over.
        /// </summary>
        public static readonly (string action, string label, string code, int button)[] OWN_ACTIONS =
        {
            ("acrossLeft", "Board across to the left (hold; how deep is how far)", "Digit1", PAD.LT),
            ("acrossRight", "Board across to the right (hold; how deep is how far)", "Digit3", PAD.RT),
        };
        /// <summary>their rows on the Controls page, after the TS groups</summary>
        public static readonly (string group, (string action, string label)[] list)[] OWN_GROUPS =
        {
            ("Swing the board, spin in the air (Realistic)", OWN_ACTIONS.Select(a => (a.action, a.label)).ToArray()),
        };

        // ---------------------------------------------------------------- defaults and loading

        static List<object> L(IEnumerable<string> a) => a.Cast<object>().ToList();
        static List<object> L(IEnumerable<int> a) => a.Select(b => (object)(double)b).ToList();
        static Dictionary<string, object> Obj(params (string k, object v)[] f) => f.ToDictionary(x => x.k, x => x.v);

        /// <summary>
        /// a fresh copy of what a new player starts on: TS's defaults with a bluebird winter day in place of its plain one, light
        /// snow falling in the sun on 6 in of new snow and fresh corduroy, under a mid-morning sun with long shadows, the quiet HUD
        /// and the line assist
        /// </summary>
        public static Settings Defaults()
        {
            var s = TsDefaults();
            s["month"] = 2.0; s["clouds"] = "sunnysnow"; s["newSnow"] = "6in"; s["snowDay"] = "fresh";
            s["timeOfDay"] = 9.5; s["hud"] = WireText.Of(HudWords.Quiet); s["lineAssist"] = true;
            s[RiderModelDefault] = 2.0;
            MigrateStick(s);
            return s;
        }

        /// <summary>
        /// TS defaultSettings, in its DEFAULTS' field order: what an old save's missing fields meant, and the day that tests,
        /// stills and measured runs hold still
        /// </summary>
        public static Settings TsDefaults() => new Settings(Obj(
            ("v", 1.0), ("strapKeyDefault", 2.0), ("sfx", 0.8), ("music", 0.5), ("mute", false), ("musicSource", "files"), ("playlist", "Lofi hip-hop"), ("playlistDefault", 2.0),
            ("quality", "medium"), ("shadows", true), ("csmExperimental", false), ("clouds", "scattered"), ("valleyFog", false), ("newSnow", "none"), ("snowDay", "mid"), ("snowDeform", true),
            ("treeDensity", 0.6), ("forestDensity", 0.6), ("pixelRatio", 1.0),
            ("fov", 68.0), ("targetFps", 60.0), ("cachePacks", true), ("speedFov", false), ("camShake", false), ("speedLines", false), ("invertSteer", false), ("camera", "chase"), ("seeThroughTrees", true), ("keepBuiltData", true),
            ("fpVignette", true), ("goggleStrength", 0.05), ("goggleLens", "rose"), ("lensStrength", 1.0), ("fpShake", 0.0), ("showMarkers", true), ("showLabels", true), ("roadsOnSnow", false), ("liftLines", true), ("timeTrials", false),
            ("pressBalance", "on"), ("outfit", OUTFIT_PRESETS["Snow day"].ToDictionary(kv => kv.Key, kv => (object)kv.Value)), ("discipline", "board"), ("stance", "regular"), ("fallLine", "real"), ("jumpMode", "real"),
            ("timeOfDay", "pack"), ("month", 2.0), ("units", "imperial"), ("keys", MigrateKeys(null).keys),
            ("outrun", Obj(("difficulty", "normal"), ("escape", "base"), ("gentle", false))),
            ("padKeys", MigratePadKeys(null)), ("inputView", false), ("rumble", true), ("vibration", 0.8), ("padDead", 0.18), ("padTrigDead", 0.3), ("lookSens", 1.0), ("invertLookY", false),
            ("padTriggers", false), ("padLightbar", true), ("padGyro", false), ("gyroSens", 1.0),
            ("reduceMotion", false), ("uiScale", 1.0)));

        /// <summary>A saved keymap from any version, as two-binding lists. `custom` is true when the player had rebound a key (TS migrateKeys).</summary>
        public static (Dictionary<string, object> keys, bool custom) MigrateKeys(Dictionary<string, object> raw)
        {
            var keys = DEFAULT_KEYS.ToDictionary(k => k.action, k => (object)L(k.codes));
            if (raw == null) return (keys, false);
            if (raw.Count > 0 && raw.Values.All(x => x is List<object>))
            {
                foreach (var kv in raw) keys[kv.Key] = ((List<object>)kv.Value).Take(2).ToList();
                return (keys, false);
            }
            // the old one-code-per-action format
            bool changed = raw.Any(kv => kv.Value is string s && OLD_DEFAULT_KEYS.TryGetValue(kv.Key, out var old) && old != s);
            if (!changed) return (keys, false);
            foreach (var kv in raw) if (kv.Value is string s) keys[kv.Key] = L(new[] { s });
            // the old hidden aliases become real second bindings
            foreach (var (a, alias) in new[] { ("left", "KeyA"), ("right", "KeyD"), ("tuck", "KeyW"), ("brake", "KeyS") })
            {
                var l = (List<object>)keys[a];
                if (l.Count < 2 && !l.Contains(alias)) l.Add(alias);
            }
            return (keys, true);
        }

        /// <summary>A saved controller map with any action it lacks filled from the defaults (TS migratePadKeys).</summary>
        public static Dictionary<string, object> MigratePadKeys(object raw)
        {
            var o = DEFAULT_PAD.ToDictionary(p => p.action, p => (object)L(p.buttons));
            if (!(raw is Dictionary<string, object> d)) return o;
            foreach (var kv in d)
                if (kv.Value is List<object> l)
                    o[kv.Key] = l.Where(b => b is double x && x == Math.Floor(x) && x >= 0 && x < PAD.BUTTONS && !PAUSE_BUTTONS.Contains((int)x)).Take(2).ToList();
            return o;
        }

        /// <summary>FEAT-323: the strap key's defaults (B, L3) into saved maps whose strap slots are empty, where nothing else uses them</summary>
        static void AddStrapDefaults(Dictionary<string, object> keys, Dictionary<string, object> padKeys)
        {
            bool keyUsed(string c) => keys.Any(kv => kv.Key != "board" && kv.Value is List<object> l && l.Contains(c));
            if (!(keys.TryGetValue("board", out var kb) && kb is List<object> kl && kl.Count > 0)) keys["board"] = L(DEFAULT_KEYS.First(k => k.action == "board").codes.Where(c => !keyUsed(c)));
            bool padUsed(int b) => padKeys.Any(kv => kv.Key != "board" && kv.Key != "boost" && kv.Value is List<object> l && l.Contains((double)b));
            if (!(padKeys.TryGetValue("board", out var pb) && pb is List<object> pl && pl.Count > 0)) padKeys["board"] = L(DEFAULT_PAD.First(p => p.action == "board").buttons.Where(b => !padUsed(b)));
        }

        static readonly string[] MUSIC_SOURCES = { "files", "builtin", "off" };

        /// <summary>TS loadSettings: the saved settings with every migration, else the defaults (with the older `audio` and `gfx` keys)</summary>
        public static Settings Load(ISaveStore store)
        {
            string text = store?.getItem(KEY);
            object parsed = JsonOut.parse(text);
            if (text != null && parsed == null) return Defaults(); // JSON.parse threw
            if (parsed is Dictionary<string, object> raw && raw.TryGetValue("v", out var ver) && ver is double vd && vd == 1)
            {
                raw = new Dictionary<string, object>(raw);
                string playlist() => raw.TryGetValue("playlist", out var p) ? p as string : null;
                // the Hip-hop playlist was renamed Lofi hip-hop
                if (playlist() == "Hip-hop") raw["playlist"] = "Lofi hip-hop";
                // saves from before the Lofi hip-hop default carry the old Ska-punk default: switch them once
                if (!(raw.TryGetValue("playlistDefault", out var pd) && pd is double pdv && pdv == 2)) { if (playlist() == "Ska-punk") raw["playlist"] = "Lofi hip-hop"; raw["playlistDefault"] = 2.0; }
                // BUG-133: the Classic ska station is gone
                if (playlist() == "Classic ska") raw["playlist"] = "Ska-punk";
                // a music source this build has no option for plays the playlist
                if (!(raw.TryGetValue("musicSource", out var ms) && ms is string mss && MUSIC_SOURCES.Contains(mss))) raw["musicSource"] = "files";
                var mk = MigrateKeys(raw.TryGetValue("keys", out var rk) ? rk as Dictionary<string, object> : null);
                var padKeys = MigratePadKeys(raw.TryGetValue("padKeys", out var rp) ? rp : null);
                // FEAT-323: the strap key had no default before (E did both); give a saved map B and L3 once, where they are free
                if (!(raw.TryGetValue("strapKeyDefault", out var sk) && sk is double skv && skv == 2)) { AddStrapDefaults(mk.keys, padKeys); raw["strapKeyDefault"] = 2.0; }
                // { ...DEFAULTS, ...raw, keys, keysNote, padKeys, outfit, outrun } (FEAT-284: autoQuality is dropped)
                var s = TsDefaults();
                var o = s.v;
                foreach (var kv in raw) if (kv.Key != "autoQuality") o[kv.Key] = kv.Value;
                o["keys"] = mk.keys;
                object note = raw.TryGetValue("keysNote", out var kn) && kn != null ? kn : mk.custom ? (object)true : null;
                if (note != null) o["keysNote"] = note; else o.Remove("keysNote"); // undefined: JSON.stringify leaves it out
                o["padKeys"] = padKeys;
                o["outfit"] = Merge(Defaults().obj("outfit"), raw, "outfit");
                MigrateForest(s.obj("outfit"));
                MigrateLook(s);
                MigrateStick(s);
                o["outrun"] = Merge(Defaults().obj("outrun"), raw, "outrun");
                return s;
            }
            // migrate the older separate keys
            string audioText = store?.getItem("audio"), gfx = store?.getItem("gfx");
            var d = text == null && audioText == null && gfx == null ? Defaults() : TsDefaults();
            var a = JsonOut.parse(audioText ?? "{}");
            if (audioText != null && a == null) return Defaults();
            if (a is Dictionary<string, object> ad)
            {
                if (ad.TryGetValue("sfx", out var sfx) && sfx is double) d["sfx"] = sfx;
                if (ad.TryGetValue("music", out var mu) && mu is double) d["music"] = mu;
            }
            if (gfx == "low") { d["quality"] = "low"; d["shadows"] = false; d["treeDensity"] = 0.3; d["forestDensity"] = 0.35; d["pixelRatio"] = 1.0; }
            MigrateLook(d);
            MigrateStick(d);
            return d;
        }

        /// <summary>
        /// set once a save has moved to the stick's one dead zone. The old default was cut on top of the Input System's own, so the
        /// two came to 27% of the travel; a save still on it moves once, and a pick after that stays. Not in TS's defaults
        /// </summary>
        const string StickDeadDefault = "stickDeadDefault";

        static void MigrateStick(Settings s)
        {
            if (s[StickDeadDefault] is double d && d == 2) return;
            if (s["padDead"] is double dead && dead == 0.18) s["padDead"] = 0.12;
            s[StickDeadDefault] = 2.0;
        }

        /// <summary>
        /// set once a save has moved to the modelled rider, the second default: a save from before it can't tell a picked Original
        /// from an untouched one, so it moves once, and a pick after that stays. Not in TS's defaults, which are compared with TS's
        /// </summary>
        const string RiderModelDefault = "riderModelDefault";

        /// <summary>
        /// a save from before the quiet HUD, the line assist's default or the modelled rider gets them; with no word saved it never
        /// chose the full HUD or no assist, so it has no pick to keep
        /// </summary>
        static void MigrateLook(Settings s)
        {
            s.v.TryAdd("hud", WireText.Of(HudWords.Quiet));
            s.v.TryAdd("lineAssist", true);
            if (s[RiderModelDefault] is double d && d == 2) return;
            var outfit = s.obj("outfit");
            if (outfit.TryGetValue("model", out var m) && m as string == "original") outfit["model"] = OUTFIT_LOOK["model"];
            s[RiderModelDefault] = 2.0;
        }

        static Dictionary<string, object> Merge(Dictionary<string, object> defaults, Dictionary<string, object> raw, string k)
        {
            if (raw.TryGetValue(k, out var r) && r is Dictionary<string, object> rd) foreach (var kv in rd) defaults[kv.Key] = kv.Value;
            return defaults;
        }

        // ---------------------------------------------------------------- presets and names

        /// <summary>TS applyQuality: a detail level and the fields that move with it</summary>
        public static void ApplyQuality(Settings s, string q)
        {
            s["quality"] = q;
            if (q == "high") { s["shadows"] = true; s["treeDensity"] = 1.0; s["forestDensity"] = 1.0; s["pixelRatio"] = Math.Min(2, DevicePixelRatio); }
            else if (q == "medium") { s["shadows"] = true; s["treeDensity"] = 0.6; s["forestDensity"] = 0.6; s["pixelRatio"] = 1.0; }
            else { s["shadows"] = false; s["treeDensity"] = 0.3; s["forestDensity"] = 0.35; s["pixelRatio"] = 1.0; }
        }

        static readonly Dictionary<string, string> NAMED = new Dictionary<string, string>
        {
            ["ShiftLeft"] = "Shift", ["ShiftRight"] = "R Shift", ["AltLeft"] = "Alt", ["AltRight"] = "R Alt", ["ControlLeft"] = "Ctrl", ["ControlRight"] = "R Ctrl", ["Mouse2"] = "Right mouse",
            ["Backquote"] = "`", ["Backspace"] = "Backspace", ["ArrowLeft"] = "←", ["ArrowRight"] = "→", ["ArrowUp"] = "↑", ["ArrowDown"] = "↓",
        };
        /// <summary>TS keyName: "A" for KeyA, "1" for Digit1, arrows as arrows</summary>
        public static string KeyName(string code)
        {
            if (string.IsNullOrEmpty(code)) return "-";
            if (NAMED.TryGetValue(code, out var n)) return n;
            return code.StartsWith("Key") ? code.Substring(3) : code.StartsWith("Digit") ? code.Substring(5) : code;
        }

        /// <summary>every binding of an action as text ("A / ←")</summary>
        public string KeysOf(string action) => string.Join(" / ", keys(action).Select(KeyName));
    }
}
