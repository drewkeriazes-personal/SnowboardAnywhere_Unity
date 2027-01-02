using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the words round the screen's edge: all of them all the time, or only when they have news</summary>
    public enum HudWords { Full, Quiet }

    /// <summary>
    /// The player settings, TS game/src/ui/Settings.ts: one JSON object under the save key `settings`, with TS's fields,
    /// defaults and migrations, so a TS `settings` value loads here and saves back as the same text
    /// (fixtures/settings/settings-ts.json). Settings.Fields.cs has the fields; a row reaches one by its saved name, and a
    /// field this build does not know rides along. Plain C#, no UnityEngine.
    /// </summary>
    public sealed partial class Settings : SavedFields
    {
        public const string KEY = "settings";
        /// <summary>window.devicePixelRatio for the High and Ultra presets: Unity renders at the screen's own pixels</summary>
        public const double DevicePixelRatio = 1;

        /// <summary>the game's window, which the Display rows read and change; never in the saved object</summary>
        public GameDisplay Display { get; set; } = new GameDisplay();

        public double num(string k) => Num(k);
        public bool on(string k) => On(k);
        public string str(string k) => Str(k);

        public bool metric => Units == "metric";
        /// <summary>Quiet unless the player picked Full; TS's defaults have no word saved, which is the full one</summary>
        public HudWords Words => WireText.ParseOr(str("hud"), HudWords.Full);
        public bool QuietHud => Words == HudWords.Quiet;
        /// <summary>the snow, slope and altitude in the corner: on until switched off, in a save from before it too</summary>
        public bool RideInfo => !Has("rideInfo") || on("rideInfo");
        /// <summary>Settings > Audio > Ambience, 0..1 under the effects: full until moved, and not in the saved settings until then</summary>
        public double AmbienceVolume => this["ambience"] is double d ? Math.Max(0, Math.Min(1, d)) : 1;
        /// <summary>Settings > Audio > Rider voice: on until switched off, and not in the saved settings until then</summary>
        /// <summary>the three fast locals are out on the mountain: on until switched off</summary>
        public bool Mates => !(this["mates"] is false);
        public bool RiderVoice => !(this["riderVoice"] is false);
        /// <summary>Settings > Gameplay > Lift tips: on until switched off, and not in the saved settings until then</summary>
        public bool LiftTips => !(this["liftTips"] is false);
        /// <summary>TS applyUiScale: the UI scale, clamped to 0.8 .. 1.5</summary>
        public float uiScale => (float)Math.Max(0.8, Math.Min(1.5, UiScale == 0 ? 1 : UiScale));
        /// <summary>an action's key codes (KeyboardEvent.code), at most two</summary>
        public List<string> keys(string action) => KeyMap.TryGetValue(action, out var codes) ? codes.ToList()
            : OWN_ACTIONS.Where(a => a.action == action).Select(a => a.code).ToList();
        /// <summary>an action's controller buttons (standard-mapping indices)</summary>
        public List<int> padKeys(string action) => PadMap.TryGetValue(action, out var buttons) ? buttons.ToList()
            : OWN_ACTIONS.Where(a => a.action == action).Select(a => a.button).ToList();

        /// <summary>JSON.stringify(settings)</summary>
        public string json => GameJson.Write(this);
        /// <summary>TS saveSettings</summary>
        public void Save(ISaveStore store) => store?.setItem(KEY, json);

        // ---------------------------------------------------------------- the tables

        public static readonly Dictionary<string, Dictionary<string, string>> OUTFIT_PRESETS = new Dictionary<string, Dictionary<string, string>>
        {
            ["Classic red"] = Colours("#ef4444", "#1f2937", "#111111", "#1d4ed8", "#111111"),
            ["All black"] = Colours("#15171c", "#0f1114", "#0a0a0a", "#2a2a2a", "#111111"),
            ["Neon 90s"] = Colours("#d6ff00", "#ff2d95", "#00e5ff", "#ff6a00", "#d6ff00"),
            ["Powder blue"] = Colours("#7dd3fc", "#1e3a8a", "#f8fafc", "#0ea5e9", "#1e3a8a"),
            ["Forest"] = Colours("#2f6b3a", "#3b2f2f", "#20382a", "#8b5a2b", "#3b2f2f"),
            ["Safety orange"] = Colours("#ff7a00", "#111827", "#ffffff", "#111827", "#ff7a00"),
            ["Snow day"] = Colours("#eef1f4", "#b8a27a", "#1a1a1a", "#2b2b2b", "#1a1a1a"),
        };
        /// <summary>the helmet Forest came with before, a tan that read as a bare head</summary>
        const string OldForestHelmet = "#d9b08c";

        /// <summary>a saved Forest gets Forest's helmet; any other outfit in that tan keeps it, as the player's own pick</summary>
        static void MigrateForest(Outfit outfit)
        {
            var forest = OUTFIT_PRESETS["Forest"];
            if (forest.All(c => outfit.Str(c.Key) == (c.Key == "helmet" ? OldForestHelmet : c.Value))) outfit.Helmet = forest["helmet"];
        }

        /// <summary>
        /// the preset <paramref name="outfit"/> is, matched on the preset's own colours (an outfit carries more, its model
        /// among them), else Classic red: the name a saved menu take wears (TS devSaves.saveTake)
        /// </summary>
        public static string PresetName(Outfit outfit) => PresetOf(outfit) ?? "Classic red";
        /// <summary>the same, null for an outfit that is no preset</summary>
        public static string PresetOf(Outfit outfit) =>
            OUTFIT_PRESETS.FirstOrDefault(p => outfit != null && p.Value.All(c => outfit.Str(c.Key) == c.Value)).Key;
        static Dictionary<string, string> Colours(string jacket, string pants, string helmet, string board, string gloves) =>
            new Dictionary<string, string>
            {
                ["jacket"] = jacket, ["pants"] = pants, ["helmet"] = helmet, ["board"] = board, ["gloves"] = gloves,
            };
        /// <summary>an outfit in the preset's colours, with no piece picked</summary>
        public static Outfit OutfitOf(Dictionary<string, string> preset)
        {
            var o = new Outfit();
            foreach (var c in preset) o[c.Key] = c.Value;
            return o;
        }
        /// <summary>
        /// the pieces and the fit the rider wears and their defaults, kept in the outfit beside the colours once picked
        /// (RiderLook reads them, the default for a missing one). Not in Defaults(), so a save with none is TS's; a preset
        /// is colours only and keeps them.
        /// </summary>
        public static readonly Outfit OUTFIT_LOOK = new Outfit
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

        /// <summary>
        /// a fresh copy of what a new player starts on: TS's defaults with a bluebird winter day in place of its plain one, light
        /// snow falling in the sun on 6 in of new snow and fresh corduroy, under a mid-morning sun with long shadows, the quiet HUD
        /// and the line assist
        /// </summary>
        public static Settings Defaults()
        {
            var s = new Settings { Month = 2, Clouds = "sunnysnow", NewSnow = "6in", SnowDay = "fresh", TimeOfDay = 9.5 };
            s["hud"] = WireText.Of(HudWords.Quiet); s["lineAssist"] = true;
            s[RiderModelDefault] = 2.0;
            MigrateStick(s);
            return s;
        }

        /// <summary>TS defaultSettings: every field as it starts (Settings.Fields.cs)</summary>
        public static Settings TsDefaults() => new Settings();

        /// <summary>A saved keymap from any version, as two-binding lists. `custom` is true when the player had rebound a key (TS migrateKeys).</summary>
        public static (Dictionary<string, List<string>> keys, bool custom) MigrateKeys(JObject raw)
        {
            var keys = DEFAULT_KEYS.ToDictionary(k => k.action, k => k.codes.ToList());
            if (raw == null) return (keys, false);
            var saved = raw.Properties().ToList();
            if (saved.Count > 0 && saved.All(a => a.Value is JArray))
            {
                foreach (var a in saved) keys[a.Name] = a.Value.Take(2).Select(GameJson.Str).Where(c => c != null).ToList();
                return (keys, false);
            }
            // the old one-code-per-action format
            var codes = saved.Where(a => GameJson.Str(a.Value) != null).ToDictionary(a => a.Name, a => GameJson.Str(a.Value));
            if (!codes.Any(a => OLD_DEFAULT_KEYS.TryGetValue(a.Key, out var old) && old != a.Value)) return (keys, false);
            foreach (var a in codes) keys[a.Key] = new List<string> { a.Value };
            // the old hidden aliases become real second bindings
            foreach (var (a, alias) in new[] { ("left", "KeyA"), ("right", "KeyD"), ("tuck", "KeyW"), ("brake", "KeyS") })
                if (keys[a].Count < 2 && !keys[a].Contains(alias)) keys[a].Add(alias);
            return (keys, true);
        }

        /// <summary>A saved controller map with any action it lacks filled from the defaults (TS migratePadKeys).</summary>
        public static Dictionary<string, List<int>> MigratePadKeys(JObject raw)
        {
            var map = DEFAULT_PAD.ToDictionary(p => p.action, p => p.buttons.ToList());
            if (raw == null) return map;
            foreach (var a in raw)
                if (a.Value is JArray saved)
                    map[a.Key] = saved.Select(GameJson.Num)
                        .Where(b => b is double x && x == Math.Floor(x) && x >= 0 && x < PAD.BUTTONS && !PAUSE_BUTTONS.Contains((int)x))
                        .Take(2).Select(b => (int)b.Value).ToList();
            return map;
        }

        /// <summary>the strap key's defaults (B, L3) into saved maps whose strap slots are empty, where nothing else uses them</summary>
        static void AddStrapDefaults(Dictionary<string, List<string>> keys, Dictionary<string, List<int>> padKeys)
        {
            const string strap = "board";
            bool keyUsed(string code) => keys.Any(a => a.Key != strap && a.Value.Contains(code));
            if (keys[strap].Count == 0) keys[strap] = DEFAULT_KEYS.First(k => k.action == strap).codes.Where(c => !keyUsed(c)).ToList();
            bool padUsed(int button) => padKeys.Any(a => a.Key != strap && a.Key != "boost" && a.Value.Contains(button));
            if (padKeys[strap].Count == 0) padKeys[strap] =
                DEFAULT_PAD.First(p => p.action == strap).buttons.Where(b => !padUsed(b)).ToList();
        }

        static readonly string[] MUSIC_SOURCES = { "files", "builtin", "off" };

        /// <summary>TS loadSettings: the saved settings with every migration, else the defaults (with the older `audio` and `gfx` keys)</summary>
        public static Settings Load(ISaveStore store)
        {
            string text = store?.getItem(KEY);
            var parsed = GameJson.Parse(text);
            if (text != null && parsed == null) return Defaults(); // JSON.parse threw
            if (parsed is JObject raw && GameJson.Num(raw["v"]) == 1) return Migrate(raw);
            // migrate the older separate keys
            string audioText = store?.getItem("audio"), gfx = store?.getItem("gfx");
            var d = text == null && audioText == null && gfx == null ? Defaults() : TsDefaults();
            var a = GameJson.Parse(audioText ?? "{}");
            if (audioText != null && a == null) return Defaults();
            if (a is JObject audio)
            {
                d.SfxVolume = GameJson.Num(audio["sfx"]) ?? d.SfxVolume;
                d.MusicVolume = GameJson.Num(audio["music"]) ?? d.MusicVolume;
            }
            if (gfx == "low") ApplyQuality(d, "low");
            MigrateLook(d);
            MigrateStick(d);
            return d;
        }

        /// <summary>a version 1 save over the defaults, its older values moved on (TS loadSettings)</summary>
        static Settings Migrate(JObject raw)
        {
            string playlist() => GameJson.Str(raw["playlist"]);
            // the Hip-hop playlist was renamed Lofi hip-hop
            if (playlist() == "Hip-hop") raw["playlist"] = "Lofi hip-hop";
            // saves from before the Lofi hip-hop default carry the old Ska-punk default: switch them once
            if (GameJson.Num(raw["playlistDefault"]) != 2 && playlist() == "Ska-punk") raw["playlist"] = "Lofi hip-hop";
            // the Classic ska station is gone
            if (playlist() == "Classic ska") raw["playlist"] = "Ska-punk";
            // a music source this build has no option for plays the playlist
            if (!MUSIC_SOURCES.Contains(GameJson.Str(raw["musicSource"]))) raw["musicSource"] = "files";
            var (keys, custom) = MigrateKeys(raw["keys"] as JObject);
            var padKeys = MigratePadKeys(raw["padKeys"] as JObject);
            // the strap key had no default before (E did both); give a saved map B and L3 once, where they are free
            if (GameJson.Num(raw["strapKeyDefault"]) != 2) AddStrapDefaults(keys, padKeys);
            if (raw["keysNote"] == null || raw["keysNote"].Type == JTokenType.Null)
            {
                if (custom) raw["keysNote"] = true;
                else raw.Remove("keysNote"); // undefined: JSON.stringify leaves it out
            }
            // the two migration marks are read above and stay the defaults' 2; autoQuality is gone
            foreach (var done in new[] { "keys", "padKeys", "strapKeyDefault", "playlistDefault", "autoQuality" }) raw.Remove(done);
            var s = TsDefaults();
            GameJson.Fill(raw, s);
            (s.KeyMap, s.PadMap) = (keys, padKeys);
            MigrateForest(s.Outfit);
            MigrateLook(s);
            MigrateStick(s);
            return s;
        }

        /// <summary>
        /// set once a save has moved to the stick's one dead zone. The old default was cut on top of the Input System's own, so the
        /// two came to 27% of the travel; a save still on it moves once, and a pick after that stays. Not in TS's defaults
        /// </summary>
        const string StickDeadDefault = "stickDeadDefault";

        static void MigrateStick(Settings s)
        {
            if (s[StickDeadDefault] is double d && d == 2) return;
            if (s.PadDead == 0.18) s.PadDead = 0.12;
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
            if (!s.Has("hud")) s["hud"] = WireText.Of(HudWords.Quiet);
            if (!s.Has("lineAssist")) s["lineAssist"] = true;
            if (s[RiderModelDefault] is double d && d == 2) return;
            if (s.Outfit.Str("model") == "original") s.Outfit["model"] = OUTFIT_LOOK["model"];
            s[RiderModelDefault] = 2.0;
        }

        // ---------------------------------------------------------------- presets and names

        /// <summary>TS applyQuality: a detail level and the fields that move with it</summary>
        public static void ApplyQuality(Settings s, string q)
        {
            s.Quality = q;
            s.Shadows = q == "high" || q == "medium";
            (s.TreeDensity, s.ForestDensity, s.PixelRatio) = q == "high" ? (1.0, 1.0, Math.Min(2, DevicePixelRatio))
                : q == "medium" ? (0.6, 0.6, 1.0) : (0.3, 0.35, 1.0);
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
