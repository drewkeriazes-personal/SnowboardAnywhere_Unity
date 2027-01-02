using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    public enum RowKind { toggle, seg, pick, slider, color, action, info, custom }

    /// <summary>one choice of a seg or pick row: the stored value (double, bool or string) and its label</summary>
    public struct Opt
    {
        public object v;
        public string label;
        public Opt(object v, string label) { this.v = v; this.label = label; }
    }

    /// <summary>one row of the settings screen (TS SettingsRows.ts Row)</summary>
    public sealed class Row
    {
        public string id, label, cost, what, button, action, mount;
        public RowKind kind;
        public Func<Settings, string> desc;
        /// <summary>a note when another setting overrides this one</summary>
        public Func<Settings, string> note;
        /// <summary>why the row can't be changed right now, or null when it can</summary>
        public Func<Settings, string> off;
        public Func<bool> hidden;
        /// <summary>FEAT-285: a heavy graphics option, held as pending until Apply</summary>
        public bool held;
        /// <summary>the value lives outside the settings (the display, the launcher)</summary>
        public bool external;
        public Func<Settings, object> get;
        public Action<Settings, object> set;
        public Func<Settings, Opt[]> opts;
        public double min, max, step;
        public Func<double, string> fmt;
        /// <summary>also listed on the Feature flags page (<see cref="SettingsRows.Flag"/>)</summary>
        public bool flag;
        /// <summary>the command-line option that wins over this row right now, or null</summary>
        public Func<GameOptions, string> over;

        /// <summary>the `what` passed to onChange</summary>
        public string What => what ?? id;
        public bool valued => get != null;
    }

    public sealed class Section
    {
        public string cat, title;
        public Row[] rows;
    }

    /// <summary>
    /// FEAT-455 (U-72): every row of the settings screen as data, TS game/src/ui/SettingsRows.ts (FEAT-128): category,
    /// section, label, description, control and how it reads and writes the settings. The screen draws them, and the
    /// presets and the per-category reset read the same rows. Differences from TS (the tests list them): the WebHID
    /// rows are gone (U-79 does the DualSense natively, so its toggles stay), the launcher category is hidden as TS hides
    /// it away from the exe, and Gameplay > Saves has Import beside Export. Plain C#, no UnityEngine.
    /// </summary>
    public static partial class SettingsRows
    {
        public static readonly (string id, string label)[] CATEGORIES =
        {
            ("gameplay", "Gameplay"), ("controls", "Controls"), ("camera", "Camera"), ("graphics", "Graphics"), ("conditions", "Conditions"), ("world", "Map and world"),
            ("audio", "Audio"), ("rider", "Rider"), ("access", "Accessibility"), ("launcher", "Launcher"), (Flags, "Feature flags"), ("credits", "Credits"),
        };
        /// <summary>
        /// the category with no rows of its own: it lists the rows marked <see cref="Flag"/>, each still in its own section, so
        /// a flag is one stored value shown twice
        /// </summary>
        public const string Flags = "flags";
        /// <summary>categories without a button or page (TS FEAT-318: Launcher only from the exe, which Unity has none of)</summary>
        public static bool CatHidden(string c) => c == "launcher";
        public static string CatLabel(string c) => CATEGORIES.First(x => x.id == c).label;

        public static readonly string[] PLAYLISTS = { "Ska-punk", "Melodic house", "Metal", "Lofi hip-hop" };
        public const string SHUFFLE_ALL = "all";
        /// <summary>TS world/Lens.ts: the lens order, labels, what each is best for, and its swatch</summary>
        public static readonly (string id, string label, string bestFor, string swatch)[] LENSES =
        {
            ("auto", "Auto", "", ""), ("rose", "Rose", "flat light, overcast", "#f0567e"), ("orange", "Orange / amber", "mixed light, shade", "#ff8a00"), ("yellow", "Yellow", "storm, fog, dusk", "#ffd23f"),
            ("green", "Green mirror", "variable, partly sunny", "#27b46a"), ("blue", "Blue mirror", "bright sun", "#2f7bff"), ("purple", "Purple mirror", "bluebird days", "#9b5cff"),
            ("clear", "Clear", "night", "#dfe7ea"), ("off", "Off", "no lens", "#ff8a00"),
        };

        /// <summary>the balaclava over the face, and the colour of a custom one</summary>
        public const string Face = "outfit.face", FaceColour = "outfit.faceColor";
        static readonly Opt[] FACES = O(("bare", "Bare"), ("black", "Black balaclava"), ("rainbow", "Rainbow balaclava"), ("custom", "Custom balaclava"));

        static readonly Opt[] BOARDS = O(("plain", "Plain"), ("mountainRepair", "Mountain repair 158W"), ("ridgeline", "Ridgeline 159W"),
            ("twinSuns", "Twin suns 158"),
            ("retroStripes", "Retro stripes 155"),
            ("nightMoon", "Night moon 158"), ("tealLeaves", "Teal leaves 148"));
        static readonly Opt[] BOOTS = O(("standard", "Lace-up"), ("strapless", "Strapless"));
        /// <summary>the whole outfit, a preset or one of the player's own</summary>
        public const string Outfit = "outfit.preset";
        /// <summary>the row that opens every outfit as tiles</summary>
        public const string MyOutfits = "outfit.own";

        /// <summary>the Time of day presets solved from the resort's sun (SkyClock.Preset)</summary>
        public const string GoldenHour = "golden", Night = "night";

        static readonly Dictionary<WindowMode, string> WINDOW_MODES = new Dictionary<WindowMode, string>
            { [WindowMode.Windowed] = "Windowed", [WindowMode.Borderless] = "Borderless", [WindowMode.Full] = "Full screen" };

        // ---------------------------------------------------------------- row makers
        static Func<Settings, string> D(string s) => _ => s;
        static Opt[] O(params (object v, string l)[] o) => o.Select(x => new Opt(x.v, x.l)).ToArray();
        /// <summary>the bodies the settings offer (Drew, Dec 20: Original and v4)</summary>
        static readonly Opt[] RIDER_MODELS = O(("original", "Original"), ("v4", "Rider v4"));
        static Row K(RowKind kind, string k, string label, Func<Settings, string> desc) => new Row { kind = kind, id = k, label = label, desc = desc, get = s => s[k], set = (s, v) => s[k] = v };
        static Row Toggle(string k, string label, string desc) => K(RowKind.toggle, k, label, D(desc));
        static Row Toggle(string k, string label, Func<Settings, string> desc) => K(RowKind.toggle, k, label, desc);
        static Row Seg(string k, string label, Opt[] opts, string desc) => Seg(k, label, opts, D(desc));
        static Row Seg(string k, string label, Opt[] opts, Func<Settings, string> desc) { var r = K(RowKind.seg, k, label, desc); r.opts = _ => opts; return r; }
        static Row Pick(string k, string label, Opt[] opts, string desc) => Pick(k, label, opts, D(desc));
        static Row Pick(string k, string label, Opt[] opts, Func<Settings, string> desc) { var r = K(RowKind.pick, k, label, desc); r.opts = _ => opts; return r; }
        static Row Slider(string k, string label, double min, double max, double step, Func<double, string> fmt, string desc)
        {
            var r = K(RowKind.slider, k, label, D(desc));
            r.min = min; r.max = max; r.step = step; r.fmt = fmt;
            return r;
        }
        static Row Action(string id, string label, string button, string action, string desc) => new Row { kind = RowKind.action, id = id, label = label, button = button, action = action, desc = D(desc) };
        static Row With(this Row r, Action<Row> f) { f(r); return r; }
        static Row Held(this Row r) { r.held = true; return r; }
        /// <summary>
        /// Lists the row on the Feature flags page too. A new flag is one row in its natural section with this on the end; the
        /// page, its default line, the search and the resets follow.
        /// </summary>
        static Row Flag(this Row r) { r.flag = true; return r; }
        static Row Over(this Row r, Func<GameOptions, string> over) { r.over = over; return r; }
        /// <summary>a seg of named numbers; a saved word this build does not know shows as the default, the first</summary>
        static Row Choice(string k, string label, FlagChoice[] choices, string desc) =>
            Seg(k, label, choices.Select(c => new Opt(c.Word, c.Label)).ToArray(), desc)
                .With(r => r.get = s => FlagOptions.Pick(choices, s.str(k)).Word);

        /// <summary>JS Math.round(v * 100) + "%"</summary>
        static string Pct(double v) => Math.Floor(v * 100 + 0.5) + "%";
        static string Times(double v) => Units.F(v, 2) + "x";
        static string Motion(Settings s) => s.on("reduceMotion") ? "Off while Reduce motion is on (Accessibility)." : null;
        /// <summary>Unity's own setting, so it is not in TS's defaults: on unless saved off</summary>
        public static bool GrindCam(Settings s) => !(s["grindCam"] is false);
        internal static SnowTriggers SnowTriggersOf(Settings s) => WireText.ParseOr(s.str("snowTriggers"), SnowTriggers.Dig);
        /// <summary>what each choice of <see cref="SnowTriggers"/> feels like under the finger</summary>
        static string SnowTriggersDesc(Settings s)
        {
            switch (SnowTriggersOf(s))
            {
                case SnowTriggers.Classic: return "L2 brakes and R2 tucks, as before. The stick's up and down tuck and brake too.";
                case SnowTriggers.Swing: return "L2 and R2 swing the board left and right, as far as you squeeze and at his own pace, both tuck; "
                    + "in the air they spin you. Stick forward goes downhill. The last fifth of the pull is how hard you brake. "
                    + "With the skate button held they spin it all the way round: pull the stick back to stay on your edge.";
                default: return "L2 and R2 swing the board left and right at his own pace, both tuck; "
                    + "in the air they spin you. Stick forward goes downhill. A light squeeze skims, "
                    + "the last fifth of the pull digs the edge in. "
                    + "With the skate button held they spin it all the way round: pull the stick back to stay on your edge.";
            }
        }
        internal static bool Arcade(Settings s) => WireText.ParseOr(s.str("jumpMode"), JumpMode.Real) == JumpMode.Arcade;
        /// <summary>a sentence naming an action's keys, when it has any</summary>
        static string KeysLine(Settings s, string action, string before, string after) { var k = s.KeysOf(action); return k.Length > 0 ? before + k + after : ""; }

        // ---------------------------------------------------------------- presets
        public static readonly string[] GFX_FIELDS = { "quality", "shadows", "treeDensity", "forestDensity", "pixelRatio", "csmExperimental" };
        /// <summary>FEAT-285: the fields the held rows write; they wait for Apply</summary>
        public static readonly string[] HELD_FIELDS = GFX_FIELDS.Concat(new[] { "snowDeform" }).ToArray();
        public static readonly Opt[] GFX_OPTS = O(("low", "Low"), ("medium", "Medium"), ("high", "High"), ("ultra", "Ultra"));
        /// <summary>the time trial ghost's styles (Sim.GhostStyle by name; the setting is new in Unity, not in TS's defaults)</summary>
        public static readonly Opt[] GHOST_STYLES = O(("ice", "Ice"), ("heavenly", "Heavenly"), ("fire", "Fire"), ("shadow", "Shadow"));
        public static readonly Opt[] FEEL_OPTS = O(("arcade", "Arcade"), ("realistic", "Realistic"));
        static double FullRes => Math.Min(2, Settings.DevicePixelRatio);

        /// <summary>the three quality levels, and Ultra = High plus cascaded shadows at full resolution</summary>
        public static void ApplyGfxPreset(Settings s, string p)
        {
            Settings.ApplyQuality(s, p == "ultra" ? "high" : p);
            s["csmExperimental"] = p == "ultra";
            if (p == "ultra") s["pixelRatio"] = FullRes;
        }
        public static string GfxPresetOf(Settings s)
        {
            foreach (var p in new[] { "low", "medium", "high", "ultra" })
            {
                var t = s.Copy(); ApplyGfxPreset(t, p);
                if (GFX_FIELDS.All(f => Equals(t[f], s[f]))) return p;
            }
            return "custom";
        }
        static readonly Dictionary<string, (string k, string v)[]> FEEL = new Dictionary<string, (string, string)[]>
        {
            ["arcade"] = new[] { ("pressBalance", "easy"), ("fallLine", "off"), ("jumpMode", "arcade") },
            ["realistic"] = new[] { ("pressBalance", "on"), ("fallLine", "real"), ("jumpMode", "real") },
        };
        public static void ApplyFeelPreset(Settings s, string p) { foreach (var (k, v) in FEEL[p]) s[k] = v; }
        public static string FeelPresetOf(Settings s)
        {
            foreach (var p in FEEL) if (p.Value.All(f => s.str(f.k) == f.v)) return p.Key;
            return "custom";
        }

        /// <summary>a Preset value that is one of the player's own outfits: this, then its name</summary>
        const string Own = "own:";
        internal static string OwnValue(string name) => Own + name;
        /// <summary>your own outfit when you picked it, else the preset it looks like, else any of your own; "" for none</summary>
        static string WornOutfit(Settings s)
        {
            if (OwnOutfits.Picked(s) is OwnOutfit picked && OwnOutfits.IsWorn(s, picked)) return Own + picked.Name;
            string preset = OutfitPreset(s);
            return preset != "" ? preset : OwnOutfits.Worn(s) is OwnOutfit o ? Own + o.Name : "";
        }
        static string OutfitPreset(Settings s) => Settings.PresetOf(s.Outfit) ?? "";
        static Row Colour(string k, string label) => new Row
        {
            kind = RowKind.color, id = "outfit." + k, what = "outfit", label = label, desc = D($"The {label.ToLowerInvariant()} colour. Pick any colour; the preset shows Custom after."),
            get = s => s.Outfit[k], set = (s, v) => s.Outfit[k] = Str(v),
        };
        static Row Piece(string k, string label, Opt[] opts, string desc, RowKind kind = RowKind.pick) => new Row
        {
            kind = kind, id = "outfit." + k, what = "outfit", label = label, desc = D(desc), opts = opts == null ? (Func<Settings, Opt[]>)null : _ => opts,
            get = s => s.Outfit[k] ?? Settings.OUTFIT_LOOK[k], set = (s, v) => s.Outfit[k] = v,
        };
        /// <summary>a piece whose saved word may be one this build does not know, which is worn, and shown, as the default</summary>
        static Row Gear(string k, string label, Opt[] opts, string desc) => Piece(k, label, opts, desc).With(r =>
            r.get = s => s.Outfit[k] is object v && IndexOf(opts, v) >= 0 ? v : Settings.OUTFIT_LOOK[k]);

        /// <summary>what the outfit has over the face; a word this build does not know is a bare one</summary>
        public static string FaceOf(Outfit outfit) =>
            outfit.Str("face") is string face && IndexOf(FACES, face) >= 0 ? face : "bare";
        static string FaceOff(Settings s) =>
            Str(ById("outfit.model").get(s)) == "original" ? "Rider v4 only: pick it under Rider model." : null;

        /// <summary>the body the outfit rides (a saved v1 to v3 rides as v4)</summary>
        static RiderModel ModelOf(Settings s) => RiderLook.FromOutfit(s.Outfit).Model;

        /// <summary>
        /// A piece row offering only what the picked body can wear (<see cref="RiderPieces"/>). A saved piece the body
        /// cannot wear shows as the one the rig falls back to, and stays saved for a body that can. With one choice the row is off.
        /// </summary>
        static Row Worn<T>(string k, string label, (T piece, string label)[] all, Func<RiderPieces, IReadOnlyList<T>> offered,
            Func<RiderLook, T> worn, string desc) where T : struct, Enum
        {
            IReadOnlyList<T> Can(Settings s) => offered(RiderPieces.Of(ModelOf(s)));
            return new Row
            {
                kind = RowKind.pick, id = "outfit." + k, what = "outfit", label = label, desc = D(desc),
                opts = s =>
                {
                    var can = Can(s);
                    return all.Where(p => can.Contains(p.piece)).Select(p => new Opt(RiderLook.Key(p.piece), p.label)).ToArray();
                },
                get = s =>
                {
                    var can = Can(s);
                    var p = worn(RiderLook.FromOutfit(s.Outfit));
                    return RiderLook.Key(can.Contains(p) ? p : can[0]);
                },
                set = (s, v) => s.Outfit[k] = v,
                off = s => Can(s).Count > 1 ? null : "One choice on this rider: pick Original under Rider model for the others.",
            };
        }

        static Row Outrun(RowKind kind, string k, string label, Opt[] opts, string desc) => new Row
        {
            kind = kind, id = "outrun." + k, label = label, what = "outrun", desc = D(desc), opts = opts == null ? (Func<Settings, Opt[]>)null : _ => opts,
            get = s => s.Outrun[k], set = (s, v) => s.Outrun[k] = v,
        };
        static string LensDesc(Settings s)
        {
            string g = s.str("goggleLens");
            if (g == "auto") return "Auto picks by the weather and the sun: yellow in a storm, rose when overcast, amber in low sun, a mirror in sunshine, clear at night. First person only; the rider wears it too.";
            if (g == "off") return "No lens in first person.";
            return $"Best for {LENSES.FirstOrDefault(l => l.id == g).bestFor ?? ""}. First person only; the rider wears it too.";
        }

        // ---------------------------------------------------------------- the rows
        public static readonly Section[] SECTIONS =
        {
            new Section { cat = "gameplay", title = "Feel", rows = new[] {
                new Row { kind = RowKind.seg, id = "feel", label = "Feel", opts = _ => FEEL_OPTS, what = "pressBalance", get = s => FeelPresetOf(s), set = (s, v) => ApplyFeelPreset(s, (string)v),
                    desc = D("Sets the feel options together. Arcade forgives more, Realistic asks more of you. Changing an option below shows Custom.") },
                Pick("pressBalance", "Press balance", O(("easy", "Easy"), ("on", "Normal"), ("hard", "Hard"), ("off", "Off")), "Holding a nose or tail press is a balancing act: steer to keep the balance point centred. Easy drifts slowly, Hard fast, Off holds the press as long as the key."),
                Seg("fallLine", "Fall line", O(("real", "Realistic"), ("assist", "Assisted"), ("off", "Off")), "How hard the hill works on a flat board. Realistic: it drifts down and comes round toward the fall line unless you hold the uphill edge, a board let go across the hill side-slips, and sliding sideways onto the edge you are sliding toward catches it. Assisted: half the pull and no edge catches. Off: a flat board holds a traverse on rails."),
                Seg("jumpMode", "Jump height", O(("real", "Realistic"), ("arcade", "Arcade")), "How high a jump pops you off flat snow. Realistic: a full charge clears about knee height, a tap is a small hop. Arcade: big air, a full charge about 2.5 m. Kickers, lips and rollers launch you from your speed either way. Rocks: on Realistic, with the speed and a line not too steep, you ride up and over them scraping, never launched; Arcade launches you off them."),
                Seg("snowTriggers", "L2 / R2 on snow", O(("dig", "Swing + dig"), ("swing", "Swing"), ("classic", "Classic")), SnowTriggersDesc)
                    .Flag().With(r =>
                    {
                        r.get = s => WireText.Of(SnowTriggersOf(s));
                        r.note = s => Arcade(s) ? "Realistic only: Arcade rides its own way." : null;
                    }),
                Seg("spinBite", "Spin bite", O(("quick", "Quick"), ("soft", "Soft")), "How soon your edge grabs while the skate button and L2 or R2 spin the board on the snow. Quick: as soon as you pull back across, mid-spin too. Soft: it builds up over a third of a second, so a quick spin smears past it.")
                    .Flag().With(r =>
                    {
                        r.get = s => WireText.Of(WireText.ParseOr(s.str("spinBite"), SpinBite.Quick));
                        r.note = s => Arcade(s) || SnowTriggersOf(s) == SnowTriggers.Classic ? "Only where L2 and R2 swing the board, in Realistic." : null;
                    }),
                Choice("grindSlow", "Grind slow motion", FlagOptions.GrindSlow, "The game slows for as long as you are on a rail or box, so you have time to balance and turn. Light takes a fifth off the speed, Strong half. Realistic only.")
                    .Flag().Over(FlagOptions.GrindOver).With(r => r.note = s => Arcade(s) ? "Realistic only: Arcade rides its own way."
                        : s.str("pressBalance") == "off" ? "Off while Press balance is Off: nothing tips on a rail then." : null),
                Toggle("lineAssist", "Line assist", "The small moves you make in real glades, done for you: your rider holds the good line through the trees and checks speed before a tight turn. Steer against it and it lets go. Off leaves all of it to you. Changing it ends a running time trial, and bests ridden with it are kept apart.")
                    .Flag().Over(FlagOptions.LineAssistOver).With(r => { r.get = s => s.on("lineAssist"); r.note = s => Arcade(s) ? "Arcade always has it." : null; }),
                BodySwayRow(), BodySwayTimeRow(),
            } },
            new Section { cat = "gameplay", title = "Rider", rows = new[] {
                Seg("discipline", "Ride", O(("board", "Snowboard"), ("ski", "Skis")), _ => $"Snowboard or skis. {Settings.KeyName("KeyB")} on the main menu switches too.").Flag(),
                Seg("stance", "Stance", O(("regular", "Regular"), ("goofy", "Goofy")), "Your normal stance on the board: regular rides left foot forward, goofy right foot forward."),
                Toggle("invertSteer", "Invert steer", "Swaps left and right steering."),
            } },
            new Section { cat = "gameplay", title = "Time trial", rows = new[] {
                Toggle("timeTrials", "Time trials", s => $"Start and finish gates on real runs, a timer, and a ghost of your best run. Off by default{KeysLine(s, "trial", "; ", " takes you to the nearest course")}.").Flag(),
                Pick("ghostStyle", "Ghost style", GHOST_STYLES, "The look of your best run's ghost and the trail it leaves, fanning out behind it. Ice glazes an icy path, Heavenly leaves a gold line under a pillar of light, Fire burns a path to bare ground, Shadow trails darkness and smoke.")
                    .With(r => r.get = s => s.str("ghostStyle") ?? "ice"),
                Seg("ghostAbilities", "Time trial mode", O((false, "Speed"), (true, "Challenge")), "Speed races the plain mountain: the ghost's trail is looks only. "
                    + "Challenge lets it change your ride: Ice's path is fast and slippery between banks of snow you can ride like a luge run, Heavenly's gold line pushes you along, "
                    + "Fire burns its path to bare ground that slows you; Shadow has no ability. Each style keeps its own Challenge bests, apart from Speed's. Changing it ends a running time trial.")
                    .Flag().With(r => r.get = s => s.on("ghostAbilities")),
            } },
            new Section { cat = "gameplay", title = "Modes", rows = new[] {
                Outrun(RowKind.pick, "difficulty", "Outrun difficulty", O(("chill", "Chill"), ("normal", "Normal"), ("skifree", "SkiFree")), "A snow monster chases you down the mountain. Chill gives a 10 s head start, Normal 7 s, SkiFree 5 s and only the boost saves you."),
                Outrun(RowKind.seg, "escape", "Outrun escape", O(("base", "Reach the base"), ("endless", "Endless")), "Reach the base to escape, or ride endless: a second monster joins at 3 minutes."),
                Outrun(RowKind.toggle, "gentle", "Outrun gentle", null, "When it catches you, you are swallowed whole: no rip."),
            } },
            new Section { cat = "gameplay", title = "Tips", rows = new[] {
                Toggle("liftTips", "Lift tips", "On your first lift ride and every third after it, one line over the keys names something on the What's new page you have not tried. Never while you ride.").Flag().With(r => r.get = s => s.LiftTips),
            } },
            new Section { cat = "gameplay", title = "Saves", rows = new[] {
                Action("saves-export", "Export saves", "Export", "saves-export", "Writes one JSON file with every time trial best and ghost, Outrun and press best, run record, the totals for today, favorite resort and saved start in this game, in the browser version's save export format."),
                Action("saves-import", "Import saves", "Import", "saves-import", "Reads a save export from the browser version (Settings > Gameplay > Saves > Export there): its time trial bests and ghosts, Outrun and press bests, run records, today's totals, favorite resorts and saved starts. Where this game already has a better best, that one stays."),
            } },

            new Section { cat = "controls", title = "Keyboard", rows = new[] {
                new Row { kind = RowKind.info, id = "keys-help", label = "Rebinding", desc = D("Select a slot, then press a key (or the right mouse button). Esc cancels, Delete clears the slot. A slot in red shares its key with another action.") },
                new Row { kind = RowKind.custom, id = "keys", mount = "keys", label = "Keys", desc = D("Two keys per action. Select a slot, then press the new key.") },
                Action("keys-reset", "Reset keys", "Reset keys to defaults", "keys-reset", "Puts every key back to the default layout."),
            } },
            new Section { cat = "controls", title = "Controller", rows = new[] {
                new Row { kind = RowKind.custom, id = "pad-help", mount = "pad-help", label = "Fixed buttons", desc = D("The sticks and the pause button are fixed; everything else can be rebound below.") },
                Toggle("rumble", "Vibration", "Rumble on landings, carves and crashes.").With(r => r.what = "rumble"),
                Slider("vibration", "Vibration strength", 0.05, 1, 0.05, Pct, "How strong the rumble is."),
                Action("rumble-test", "Test vibration", "Test vibration", "rumble-test", "Plays a short rumble on the controller in use and says whether it could."),
                Slider("padDead", "Stick dead zone", 0.05, 0.4, 0.01, Pct, "How far the stick moves before it counts. Raise it if the rider drifts with the stick at rest."),
                Slider("padTrigDead", "Trigger dead zone", 0.05, 0.7, 0.05, Pct, "How far a trigger goes down before it counts."),
                Slider("lookSens", "Look speed", 0.25, 3, 0.05, Times, "How fast the right stick turns the camera."),
                Toggle("invertLookY", "Invert look Y", "Pushing the right stick up looks down."),
                new Row { kind = RowKind.custom, id = "padkeys", mount = "padkeys", label = "Buttons", desc = D("Two controller buttons per action. Select a slot, then press the button (Esc or 6 s cancels, Delete clears).") },
                Action("pad-reset", "Reset buttons", "Reset controller buttons", "pad-reset", "Puts every controller button back to the default layout."),
            } },
            new Section { cat = "controls", title = "Input display", rows = new[] {
                Toggle("inputView", "Input display", "Shows your input in the top left corner while riding: the sticks (the dashed ring is the dead zone), the triggers (the tick is the trigger dead zone), the buttons, and the steer the rider gets. On the keyboard the left stick shows the steer and W / S keys, so you can compare the two.").Flag().Over(o => o.InputView ? "inputView" : null),
            } },
            new Section { cat = "controls", title = "DualSense extras", rows = new[] {
                Toggle("padTriggers", "Adaptive triggers", "The triggers push back as you tuck and brake.").Flag(),
                Toggle("padLightbar", "Lightbar", "The lightbar shows speed and Outrun danger."),
                Toggle("padGyro", "Gyro look", "Tilt the controller to look around.").Flag(),
                Slider("gyroSens", "Gyro speed", 0.25, 3, 0.05, Times, "How fast tilting turns the camera."),
            } },

            new Section { cat = "camera", title = "View", rows = new[] {
                Pick("camera", "Default camera", O(("chase", "Chase"), ("close", "Close"), ("far", "Far (angled)"), ("cine", "Cinematic"), ("fp", "First person"), ("helmet", "Helmet cam")), s => $"The camera you start with.{KeysLine(s, "camera", " ", " cycles them while riding.")}"),
                Slider("fov", "Field of view", 50, 100, 1, v => GameJson.Number(v) + "°", "How wide the chase camera sees. Wider shows more of the slope and feels faster. First person has its own, below."),
                FpFovRow(),
                Toggle("speedFov", "Widen view with speed", "The view widens as you go faster.").Flag(),
                Toggle("seeThroughTrees", "See-through trees", "A tree that hides you or your line ahead turns see-through, so you can see where you are going in the glades. Trees off to the side stay solid, and so does a tree you are about to hit. Not in first person or the helmet cam."),
            } },
            new Section { cat = "camera", title = "Motion", rows = new[] {
                Toggle("camShake", "Camera shake", "Rumble at speed and a jolt on landings.").Flag().With(r => r.note = Motion),
                Toggle("speedLines", "Speed lines", "Streaks at the edge of the screen at high speed.").Flag().With(r => r.note = Motion),
                Toggle("grindCam", "Grind camera", "Drops low behind you as you come onto a rail or box, and slows time by about a third on the way in. In Realistic, in the chase cameras.")
                    .Flag().With(r => { r.get = s => GrindCam(s); r.note = Motion; }),
                Slider("fpShake", "First person shake", 0, 1, 0.05, Pct, "How much the first person and helmet cameras shake. 0 is smooth.").With(r => r.note = Motion),
            } },
            new Section { cat = "camera", title = "Goggles", rows = new[] {
                Toggle("fpVignette", "FP goggles", "A goggle frame and lens tint in first person."),
                Slider("goggleStrength", "Goggle frame", 0, 1, 0.05, Pct, "How much of the goggle frame shows."),
                Pick("goggleLens", "Goggle lens", LENSES.Select(l => new Opt(l.id, l.label)).ToArray(), LensDesc),
                Slider("lensStrength", "Lens strength", 0, 1, 0.05, Pct, "How strongly the lens tints and sharpens the first person view."),
            } },

            new Section { cat = "graphics", title = "Display", rows = new[] {
                new Row { kind = RowKind.seg, id = "displayMode", label = "Display mode", external = true,
                    opts = s => s.Display.Modes.Select(m => new Opt(WireText.Of(m), WINDOW_MODES[m])).ToArray(), get = s => WireText.Of(s.Display.Now.Mode),
                    set = (s, v) => { if (WireText.TryParse(Str(v), out WindowMode m)) s.Display.Pick(m); },
                    desc = D("Windowed is a window you can move, and resize by its edges. Borderless fills the screen and lets you switch to other apps at once. Full screen takes the monitor over, and asks you to keep it: it goes back by itself after 10 seconds. It applies at once and is kept on this PC. Alt+Enter switches too.") },
                new Row { kind = RowKind.pick, id = "screenSize", label = "Screen resolution", external = true,
                    opts = s => s.Display.Sizes.Select(z => new Opt(GameDisplay.SizeText(z), $"{z.wide} x {z.high}")).ToArray(), get = s => GameDisplay.SizeText(s.Display.Now.Size),
                    set = (s, v) => { if (GameDisplay.TrySize(Str(v), out var z)) s.Display.Pick(z); },
                    desc = s => s.Display.Now.Mode == WindowMode.Windowed ? "The size of the window. Dragging its edges changes it too."
                        : "The size of the picture on the screen. Below your monitor's own size it is stretched to fill it: softer, and faster." },
            } },
            new Section { cat = "graphics", title = "Preset", rows = new[] {
                new Row { kind = RowKind.seg, id = "gfx", label = "Preset", opts = _ => GFX_OPTS, what = "quality", get = s => GfxPresetOf(s), set = (s, v) => ApplyGfxPreset(s, (string)v), held = true,
                    desc = D("Sets the options under Advanced together. Ultra is High plus cascaded shadows at full resolution. Changing an advanced option shows Custom.") },
            } },
            new Section { cat = "graphics", title = "Frame rate", rows = new[] {
                Seg("targetFps", "Frame cap", O((30.0, "30"), (60.0, "60"), (0.0, "Uncapped")), "The most frames drawn each second. 30 saves battery; Uncapped draws as fast as the display refreshes. Nothing else changes with it: what you set is what is drawn. It applies at once."),
                Toggle("showFps", "Show frame rate", "The frames drawn each second, in the top left corner while you ride.").With(r => r.get = s => s.on("showFps")),
            } },
            new Section { cat = "graphics", title = "Loading", rows = new[] {
                Toggle("cachePacks", "Cache resort files", "Keeps the files of the resort in the browser, so loading it again only checks they are current instead of downloading them. A new version of the resort still loads fresh. Off downloads every file each time. It applies on the next load."),
                Toggle("keepBuiltData", "Keep built resort data", "Keeps what loading a resort builds (its terrain, the stems between the trees, the cloud noise) in the browser, so loading it again from the same start skips that work. Anything a newer game or a newer build of the resort would build differently is built again, never reused. Off builds everything each load."),
                Action("built-clear", "Built resort data", "Clear", "built-clear", "Deletes the kept built data (the size shows beside the button). The next load builds it all again."),
            } },
            new Section { cat = "graphics", title = "Advanced", rows = new[] {
                Seg("quality", "Detail", O(("low", "Low"), ("medium", "Medium"), ("high", "High")), "The base detail level: shadow map size, snowflake count and the tree budget. Changing it moves Shadows, Trees, Forest and Render scale with it.").Held().With(r => r.set = (s, v) => Settings.ApplyQuality(s, (string)v)),
                Toggle("shadows", "Shadows", "Sun shadows from the rider, trees and terrain.").Held(),
                Toggle("csmExperimental", "Cascaded shadows (beta)", "Sharper shadows near you and shadows far away, in several layers. Experimental: it has turned the terrain black on some GPUs.").Held(),
                Slider("treeDensity", "Trees", 0.25, 1, 0.05, Pct, "How far out trees are drawn.").Held(),
                Slider("forestDensity", "Forest", 0, 1, 0.05, Pct, "How closed the forest near you is: the stems drawn between the trees the lidar found. The mapped trees always stay.").Held().With(r => r.cost = "Tree instances near you scale with it."),
                Slider("pixelRatio", "Render scale", 0.5, 2, 0.25, v => GameJson.Number(v) + "x", "Render resolution against the screen resolution. Lower is softer and faster; the device caps the top.").Held().With(r => r.cost = "The biggest single cost: pixels drawn scale with its square."),
                Toggle("snowDeform", "Snow dents", "The snow near you takes real trenches and lips.").Held().With(r => r.note = s => s.str("quality") == "low" ? "Off while Detail is Low." : null),
            } },
            new Section { cat = "graphics", title = "Apply", rows = new[] {
                Action("gfx-apply", "Apply", "Apply", "gfx-apply", "The preset and the advanced options wait here until you apply them, so trying one costs nothing. Apply rebuilds the renderer behind a short loading screen. Leaving with changes waiting asks whether to apply or discard them."),
            } },

            new Section { cat = "conditions", title = "Weather", rows = new[] {
                Pick("clouds", "Weather", O(("off", "Bluebird"), ("cirrus", "Thin high cloud"), ("few", "Few clouds"), ("scattered", "Scattered clouds"), ("broken", "Broken clouds"), ("overcast", "Overcast"),
                        ("sunnysnow", "Sunny snow"), ("flurries", "Light snow"), ("storm", "Snowstorm")),
                    "The sky. Sunny snow is light flakes out of a blue sky. Overcast flattens the light on the snow; a snowstorm cuts the view and fills old tracks."),
                Toggle("valleyFog", "Valley fog", "Low morning fog in the valleys that burns off as the sun climbs.").Flag().Over(o => o.ValleyFog ? "valleyfog" : null),
            } },
            new Section { cat = "conditions", title = "Snow", rows = new[] {
                Seg("snowDay", "Snow conditions", O(("fresh", "Fresh"), ("mid", "Mid-season"), ("spring", "Spring")), "Fresh morning corduroy, mid-season snow that skis out as the day goes on, or spring snow."),
                Pick("newSnow", "New snow", O(("none", "None"), ("dusting", "Dusting"), ("6in", "6 in"), ("powder", "Powder day")), "How much new snow covers the rock at the start. A storm adds more as it falls."),
                Choice("treeSnow", "Snow falling off trees", FlagOptions.TreeSnow, "How often a loaded tree near you lets go of its snow. It happens in the trees, on a gust or in the midday sun, while they hold new snow. Often is 3 times as much, Very often 10 times.")
                    .Flag().Over(o => o.Unload != null ? "unload" : null).With(r => r.note = s =>
                        s.str("newSnow") == "none" && Weather.FallingSnow(Weather.Parse(s.str("clouds")) ?? Cover.Scattered) == 0 ? "Needs new snow on the trees: pick New snow, or a Weather that snows." : null),
            } },
            new Section { cat = "conditions", title = "Time", rows = new[] {
                Pick("timeOfDay", "Time of day", O(("pack", "Resort default"), ("now", "Now (real time)"), (7.0, "7 am"), (8.5, "First chair, 8:30 am"), (9.0, "9 am"), (9.5, "9:30 am"),
                        (11.0, "11 am"), (12.5, "Midday, 12:30 pm"), (13.0, "1 pm"), (15.0, "3 pm"), (16.5, "4:30 pm"), (17.5, "5:30 pm"), (GoldenHour, "Golden hour"), (Night, "Night")),
                    "Where the sun is, or where the day starts when the clock runs. Golden hour and Night follow the resort's sunset in the month. Now uses the real clock at the resort.").With(r => r.what = "timeOfDay"),
                Pick("dayClock", "Clock", O((0.0, "Stopped"), (1.0, "Real time"), (12.0, "1 hour per 5 min"), (60.0, "1 hour per minute")),
                    "How fast the day passes while you ride: the sun, the shadows, the sky and the snow move with it. Stopped holds the sun where Time of day puts it. Now (real time) always follows the real clock.")
                    .Flag().With(r => r.get = s => s["dayClock"] is double v ? v : 0.0), // not in TS's defaults: a save without it is Stopped
                Pick("month", "Month", O((12.0, "December"), (1.0, "January"), (2.0, "February"), (3.0, "March"), (4.0, "April"), (7.0, "July")), "The season: how deep the snow lies over the rocks, and the height of the sun at a fixed hour."),
            } },

            new Section { cat = "world", title = "Map", rows = new[] {
                Seg("units", "Units", O(("imperial", "mph, ft"), ("metric", "km/h, m")), "Speed, height, distance and snow depth units on the HUD and the map."),
                Seg("hud", "HUD", O(("quiet", "Quiet"), ("full", "Full")), "The words round the edge of the screen; your speed has its own row below. Quiet: run name and stats show when the run changes and when you stop, then fade, and the key hints fade after your first minute of riding and come back when you stop, on foot and by a lift. Full keeps all of it up.")
                    .With(r => r.get = s => WireText.Of(s.Words)),
                Seg("riderHud", "Rider HUD", O(("full", "Full"), ("speed", "Speed only"), ("off", "Off")), "What stands round your speed. Full: an arc and a small board show how much of your edge's grip you use, and when it matters an edge about to catch, the jump ahead, your landing, or the nose in deep snow. Green is good, yellow is close to failing, red has failed. Speed only keeps the number. The balance meter over your head, for presses and rails, is always on.")
                    .With(r => r.get = s => WireText.Of(WireText.ParseOr(s.str("riderHud"), RiderHud.Full))),
                Toggle("rideInfo", "Snow, slope and altitude", "The bottom left corner: the snow under you, how deep it lies loose and what it is doing, how steep the ground is and how high you are.")
                    .With(r => r.get = s => s.RideInfo),
                Toggle("showMarkers", "Lift markers", "Markers over the lift stations."),
                Toggle("showLabels", "Peak names", "Peak and town names on the mountain. Hidden in a storm."),
            } },
            new Section { cat = "world", title = "On the mountain", rows = new[] {
                Toggle("roadsOnSnow", "Roads and trails on snow", "Catwalks and roads drawn on the mountain. Off shows plain snow.").Flag().Over(o => o.RoadsOnSnow ? "roadsOnSnow" : null),
                Toggle("liftLines", "Lift-line mazes", "Lift-line mazes at the chairlift bases; you board only from inside them."),
                Toggle("otherRiders", "Other riders", "Skiers and snowboarders riding the runs around you: few on the blacks, more on the blues, and crowds on the greens at the base. They give way to you. Brush one and you ride on; ride into one fast and you both go down. They ride the lifts too.")
                    .Flag().With(r => r.get = s => s.on("otherRiders")),
                Seg("riderDensity", "Rider density", O(("few", "Few"), ("normal", "Normal"), ("busy", "Busy")), "How many other riders there are, when they are on. Few is half as many, Busy twice as many, up to 80 around you.")
                    .With(r => { r.get = s => s.str("riderDensity") ?? "normal"; r.cost = "Busy draws up to twice the riders: more instanced meshes and shadows near you."; }),
                Choice("yeti", "Yeti", FlagOptions.Yeti, "How often something notices when you duck the boundary rope. Rare is 1 time in 30, Often 1 in 5. After it wakes it leaves you alone for 2 minutes.")
                    .Flag().Over(o => o.YetiOdds != null ? "yetiodds" : null),
            } },

            new Section { cat = "audio", title = "Volume", rows = new[] {
                Slider("sfx", "Effects", 0, 1, 0.05, Pct, "Snow, wind, lifts and the Outrun monster."),
                Slider("ambience", "Ambience", 0, 1, 0.05, Pct, "The mountain around you: the lifts as you ride near them. Part of Effects.")
                    .With(r => r.get = s => s.AmbienceVolume),
                Slider("music", "Music", 0, 1, 0.05, Pct, "The music volume."),
                Toggle("mute", "Mute", "Silences everything."),
                Toggle("riderVoice", "Rider voice", "Your rider now and then: a grunt on a hard landing, a breath, a laugh. Quiet, and never often.")
                    .With(r => r.get = s => s.RiderVoice),
            } },
            new Section { cat = "audio", title = "Music", rows = new[] {
                Pick("musicSource", "Music source", O(("files", "Playlist"), ("builtin", "Built-in jukebox"), ("off", "Off")), "Playlist plays the stations' tracks once the music is downloaded (the built-in jukebox until then, and where a playlist has none). The jukebox makes procedural music in each playlist's style."),
                Pick("playlist", "Station", PLAYLISTS.Select(p => new Opt(p, p)).Concat(new[] { new Opt(SHUFFLE_ALL, "Shuffle all") }).ToArray(), s => $"The station.{KeysLine(s, "track", " ", " skips to the next track while riding.")}"),
                Action("music-download", "Music download", "Download", "music-download", "The stations' tracks are a download of their own (about 166 MB, once), so game updates stay small. Your own music folder, when it has music, plays instead."),
            } },

            new Section { cat = "rider", title = "Outfit", rows = new[] {
                new Row { kind = RowKind.pick, id = Outfit, what = "outfit", label = "Preset",
                    opts = s => (WornOutfit(s) == "" ? new[] { new Opt("", "Custom") } : new Opt[0])
                        .Concat(Settings.OUTFIT_PRESETS.Keys.Select(n => new Opt(n, n)))
                        .Concat(OwnOutfits.All(s).Select(o => new Opt(OwnValue(o.Name), o.Name))).ToArray(),
                    get = WornOutfit, set = (s, v) =>
                    {
                        if (v is string own && own.StartsWith(Own, StringComparison.Ordinal))
                        {
                            OwnOutfits.Wear(s, own.Substring(Own.Length));
                            return;
                        }
                        if (!(v is string n) || !Settings.OUTFIT_PRESETS.TryGetValue(n, out var o)) return;
                        var next = Settings.OutfitOf(o);
                        foreach (var k in Settings.OUTFIT_LOOK.Names) if (s.Outfit[k] is object piece) next[k] = piece;
                        s.Outfit = next;
                        OwnOutfits.Unpick(s);
                        if (Settings.OUTFIT_LENS.TryGetValue(n, out var lens)) s["goggleLens"] = lens;
                    },
                    desc = D("A full outfit. Each preset comes with its own goggle lens.") },
                Action(MyOutfits, "My outfits", "Open", "outfits",
                    "Every outfit as a tile, the presets and yours: move onto one to try it on. Keep what you wear now, with its colours, pieces and lens, and it joins them. Change, rename or delete yours here."),
                Colour("jacket", "Jacket"), Colour("pants", "Pants"), Colour("helmet", "Helmet"), Colour("gloves", "Gloves"),
                Colour("board", "Board").With(r => r.off = s => Str(s["discipline"]) == "ski" || RiderLook.BoardOf(s.Outfit) == BoardArt.Plain
                    ? null : "This board has its own colours: pick Plain under Board design."),
                Gear("boardArt", "Board design", BOARDS, "").With(r => r.desc = BoardLine),
                Gear("boots", "Boots", BOOTS, "Lace-up boots, or strapless ones with a dial, with the bindings they step into. Worn on a snowboard."),
                new Row
                {
                    kind = RowKind.pick, id = "outfit.model", what = "outfit", label = "Rider model", opts = _ => RIDER_MODELS,
                    get = s => RiderLook.Key(ModelOf(s)), set = (s, v) => s.Outfit["model"] = v,
                    desc = D("The rider's body. Original is the simple built-in rider and the lightest to draw; Rider v4 is the modelled snowboarder: real cloth folds, stitching and zips, swinging cloth and modelled bindings, in your outfit's colours. Each shows only the pieces and fits it can wear."),
                },
                Worn("head", "Head",
                    new[] { (HeadPiece.Helmet, "Helmet"), (HeadPiece.Beanie, "Beanie"), (HeadPiece.Hood, "Hood"), (HeadPiece.Bare, "Bare") },
                    p => p.Heads, l => l.Head, "What's on your head. The goggles stay on with each."),
                Worn("hands", "Hands", new[] { (HandPiece.Gloves, "Gloves"), (HandPiece.Mitts, "Mitts") },
                    p => p.Hands, l => l.Hands, "Gloves or mitts."),
                Piece("face", "Face", FACES, "A balaclava over your face, under the goggles: black, rainbow, or custom in a colour of your own.").With(r =>
                {
                    r.get = s => FaceOf(s.Outfit);
                    r.off = FaceOff;
                }),
                Colour("faceColor", "Balaclava").With(r =>
                {
                    r.desc = D("The custom balaclava's colour. Pick any colour.");
                    r.get = s => Hsv.TryHex(s.Outfit.Str("faceColor"), out var hex)
                        ? hex : Settings.OUTFIT_LOOK["faceColor"];
                    r.off = s => FaceOff(s) ?? (FaceOf(s.Outfit) == "custom" ? null : "For a custom balaclava: pick Custom under Face.");
                }),
                Worn("top", "Top",
                    new[] { (TopFit.Shell, "Shell"), (TopFit.Puffy, "Puffy"), (TopFit.Hoodie, "Hoodie"), (TopFit.TallTee, "Tall tee") },
                    p => p.Tops, l => l.Top,
                    "The jacket's fit: a shell, a puffy, a hoodie (longer, with a hood on the back), or a tall tee past the hips."),
                Worn("bottom", "Bottom", new[] { (BottomFit.Baggy, "Baggy"), (BottomFit.Shell, "Shell"), (BottomFit.Slim, "Slim") },
                    p => p.Bottoms, l => l.Bottom, "The pants' fit: baggy, a shell, or slim."),
                Piece("onePiece", "One-piece", null, "The pants in the jacket's colour, as one suit.", RowKind.toggle),
            } },

            new Section { cat = "access", title = "Display", rows = new[] {
                Slider("uiScale", "UI scale", 0.8, 1.5, 0.05, Pct, "Scales the menus, the HUD, prompts and the touch controls."),
            } },
            new Section { cat = "access", title = "Motion", rows = new[] {
                Toggle("reduceMotion", "Reduce motion", "Turns camera shake, first person shake, speed lines and the grind camera off together, and the menus stop animating."),
            } },

            new Section { cat = "launcher", title = "Browser", rows = new[] {
                new Row { kind = RowKind.pick, id = "launcherBrowser", label = "Browser", external = true, opts = _ => new Opt[0], get = _ => "default", set = (_, __) => { },
                    desc = D("Which browser SnowboardAnywhere.exe opens the game in, from the next launch. Settings and best times are kept by each browser, so a different browser starts fresh (the old one keeps its own). Controllers and graphics work best in Chrome or Edge.") },
                Action("launcherOther", "Other browser", "Pick an .exe...", "launcher-other", "Opens a file picker on this PC for any browser .exe, like a portable browser or Chrome Canary. It may open behind the game window."),
            } },

            new Section { cat = "credits", title = "Credits", rows = new[] {
                new Row { kind = RowKind.custom, id = "credits", mount = "credits", label = "Credits", desc = D("The music and textures in the game and their licences.") },
            } },
        };

        public static IEnumerable<Row> All => SECTIONS.SelectMany(s => s.rows);
        /// <summary>one row by its id (the pause menu's quick toggles and Outrun options reuse them)</summary>
        public static Row ById(string id) => All.FirstOrDefault(r => r.id == id);
        static Section SectionOf(Row r) => SECTIONS.First(s => s.rows.Contains(r));
        /// <summary>the category a row lives in, never Feature flags</summary>
        public static string CatOf(Row r) => SectionOf(r).cat;
        /// <summary>where a row lives, as its category and section: "Gameplay > Feel"</summary>
        public static string HomeOf(Row r) { var s = SectionOf(r); return $"{CatLabel(s.cat)} > {s.title}"; }
        /// <summary>a page's sections; Feature flags has one per category that has a flag</summary>
        public static IEnumerable<Section> SectionsOf(string cat) => cat != Flags ? SECTIONS.Where(s => s.cat == cat)
            : CATEGORIES.Where(c => c.id != Flags)
                .Select(c => new Section { cat = Flags, title = c.label, rows = RowsOf(c.id).Where(r => r.flag).ToArray() })
                .Where(s => s.rows.Length > 0);
        public static IEnumerable<Row> RowsOf(string cat) => SectionsOf(cat).SelectMany(s => s.rows);

        /// <summary>String(v) in JS: how values compare and show</summary>
        public static string Str(object v) => v is bool b ? (b ? "true" : "false") : v is double d ? GameJson.Number(d) : v as string ?? "";
        public static int IndexOf(Opt[] opts, object v) { string s = Str(v); return Array.FindIndex(opts, o => Str(o.v) == s); }

        /// <summary>a row's value as the row words it: "On", "68°", "Snow day"</summary>
        public static string ValueText(Row r, Settings s, object v)
        {
            if (r.kind == RowKind.toggle) return v is bool b && b ? "On" : "Off";
            if (r.kind == RowKind.slider) return r.fmt(v is double d ? d : 0);
            var opts = r.opts?.Invoke(s) ?? new Opt[0];
            int i = IndexOf(opts, v);
            return i >= 0 ? opts[i].label : Str(v);
        }

        /// <summary>"Low: off · Medium: on · ..." for a Graphics advanced row or a feel row, by applying each preset to a copy</summary>
        public static string PresetLine(Row r, Settings s)
        {
            if (!r.valued || r.id == "gfx" || r.id == "feel") return null;
            bool gfx = GFX_FIELDS.Contains(r.id), feel = FEEL.Values.Any(p => p.Any(f => f.k == r.id));
            if (!gfx && !feel) return null;
            return string.Join(" · ", (gfx ? GFX_OPTS : FEEL_OPTS).Select(p =>
            {
                var t = s.Copy();
                if (gfx) ApplyGfxPreset(t, (string)p.v); else ApplyFeelPreset(t, (string)p.v);
                return $"{p.label}: {ValueText(r, s, r.get(t)).ToLowerInvariant()}";
            }));
        }
    }
}
