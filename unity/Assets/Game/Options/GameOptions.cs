using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SnowboardAnywhere.Game.Options
{
    public enum OptionKind
    {
        /// <summary>bare: `-nomoguls`</summary>
        Flag,
        /// <summary>takes the next word: `-weather cirrus`</summary>
        Text,
        /// <summary>takes the next word as a number, a negative one too: `-pitch -9.6`</summary>
        Number,
        /// <summary>bare or with a word that does not start with '-': `-debug`, `-debug moguls`</summary>
        FlagOrText,
    }

    /// <summary>-cam: the eye camera held at -x -y -h -pitch -fov -eye, or the ride camera in first person</summary>
    public enum CamOption { Eye, FirstPerson }

    /// <summary>-shadowtype: the sun shadow filter (TS three.js BasicShadowMap, PCFShadowMap, PCFSoftShadowMap), or none</summary>
    public enum ShadowFilter { Basic, Pcf, Soft, Off }

    /// <summary>One command-line option: its TS URL parameter's name and meaning, its kind and the values it takes.</summary>
    public sealed class OptionSpec
    {
        public readonly string Name;
        public readonly OptionKind Kind;
        /// <summary>the dev console may set it mid-game; the rest are read once at boot or when the world is built</summary>
        public readonly bool Live;
        /// <summary>the words a Text option takes (null: any)</summary>
        public readonly string[] Choices;
        public readonly double Min, Max;
        /// <summary>a number outside [Min, Max] is clamped (TS clamps it) instead of dropped</summary>
        public readonly bool Clamp;
        public readonly string Help;

        public OptionSpec(string name, OptionKind kind, bool live, string help, string[] choices = null,
            double min = double.NegativeInfinity, double max = double.PositiveInfinity, bool clamp = false)
        {
            Name = name; Kind = kind; Live = live; Help = help; Choices = choices; Min = min; Max = max; Clamp = clamp;
        }
    }

    /// <summary>
    /// FEAT-463 (U-80): the port of TS game/src/core/params.ts. Every URL parameter is a command-line option with the same
    /// name and meaning (`?pack=vail&amp;spot=china-bowl-north-rim/southwest&amp;weather=cirrus&amp;time=16&amp;debug=moguls` is
    /// `-pack vail -spot china-bowl-north-rim/southwest -weather cirrus -time 16 -debug moguls`), parsed once into the typed
    /// options the rest of the game reads (<see cref="Current"/>). `-name value`, `--name value` and `-name=value` all work,
    /// names in any case. As in TS, a value that does not parse (a word not in the list, a number out of range) is left out,
    /// here with a warning; so is an option nobody knows. Unity's own flags and the other tools' flags pass through quietly.
    /// The table is <see cref="Specs"/>; docs/dev/command-line.md lists it.
    /// </summary>
    public sealed class GameOptions
    {
        static readonly string[] Lenses = { "auto", "rose", "orange", "yellow", "green", "blue", "purple", "clear", "off" };
        /// <summary>TS Clouds CLOUD_COVERS, plus `clear` (TS parseWeather's alias for `off`) and Unity's own sunnysnow</summary>
        static readonly string[] Covers =
            { "clear", "off", "cirrus", "few", "scattered", "broken", "overcast", "sunnysnow", "flurries", "storm" };

        /// <summary>in TS params.ts order; spawn x, y, h (TS spawn.ts) and the Unity-only ones after</summary>
        public static readonly OptionSpec[] Specs =
        {
            new OptionSpec("pack", OptionKind.Text, false, "resort pack to load (vail, breckenridge, bigsky, synth); none: the last played"),
            new OptionSpec("debug", OptionKind.FlagOrText, true, "bare: the HUD's tuning lines (not on a release build); moguls: tint the terrain by mogul amplitude (BUG-062); pad: the controller overlay (FEAT-137)",
                new[] { "", "moguls", "pad" }),
            new OptionSpec("rider", OptionKind.Text, false, "ski or board", new[] { "ski", "board" }),
            new OptionSpec("lens", OptionKind.Text, true, "goggle lens, over Settings > Camera (FEAT-130)", Lenses),
            new OptionSpec("nogoggleglare", OptionKind.Flag, true, "no glare in the goggles with the sun in view, for the A/B"),
            new OptionSpec("stance", OptionKind.Text, false, "over Settings > Gameplay > Stance (FEAT-139)", new[] { "regular", "goofy" }),
            new OptionSpec("lowgfx", OptionKind.Flag, false, "the low preset, no shadows, sparse trees"),
            new OptionSpec("cam", OptionKind.Text, true, "fp: start in first person; eye: the still camera at eye height over x, y (DATA-008)", new[] { "eye", "fp" }),
            new OptionSpec("pitch", OptionKind.Number, true, "eye camera degrees up (negative is down); default 0", min: -90, max: 90),
            new OptionSpec("fov", OptionKind.Number, true, "eye camera vertical degrees; default 75", min: 1, max: 179),
            new OptionSpec("eye", OptionKind.Number, true, "eye camera metres above the ground; default 1.7 (no cap, BUG-126)", min: 0),
            new OptionSpec("spot", OptionKind.Text, true, "the compare spot <spot>/<view> under docs/compare/<pack>/ (TS: where P saves); StillCapture shoots that view's pose. <pack>/<spot>[/<view>] works too (StillCapture's form), or a comma list of them for StillCapture"),
            new OptionSpec("time", OptionKind.Text, true, "now, or the hour 0 to 24 (16.5 is 4:30 pm): the sun and the snow take it (BUG-084); none: the setting"),
            new OptionSpec("weather", OptionKind.Text, true, "the cloud cover, over the setting (FEAT-078)", Covers),
            new OptionSpec("bridgeguess", OptionKind.Flag, false, "add the segment-chord bridge detector"),
            new OptionSpec("parkTest", OptionKind.FlagOrText, false,
                "lay a test line of park jumps (S, M, L) down the part of this run inside the pack's bounds, and start the ride "
                + "above them; bare: the run with the most room"),
            new OptionSpec("pipeTest", OptionKind.FlagOrText, false,
                "build a test superpipe where a run is nearest a real one's pitch and start the ride above it; knobs change its size or "
                + "feel, e.g. wall=5,width=18,drag=0.5 (any subset of wall, width, flat, lip, length, drag, follow, load, "
                + "mu, pump, roll; Sim.PipeSpec)"),
            new OptionSpec("pipeStills", OptionKind.Text, false,
                "with -pipeTest: ride the pipe by script in the chase camera and in first person, save two whole hits and a "
                + "row per frame into this folder, and quit"),
            new OptionSpec("pumpTest", OptionKind.FlagOrText, false,
                "lay a row of rollers down a gentle stretch of this run and start the ride above them, to pump; bare: the longest run with "
                + "room"),
            new OptionSpec("pumpStills", OptionKind.Text, false,
                "with -pumpTest: ride the rollers by script in the chase camera and in first person, by himself and with the squat timed, "
                + "save the ride over them and a row per frame into this folder, and quit"),
            new OptionSpec("fpStills", OptionKind.Text, false,
                "save first person looking ahead, down and behind, riding, tucked, carving and in the air, on both riders, board and "
                + "skis, with the lens and without, at 16:9 and 21:9, into this folder, and quit"),
            new OptionSpec("gaugeStills", OptionKind.Text, false,
                "save the HUD with each moment of the gauge round the speed posed in turn into this folder, and quit"),
            new OptionSpec("meet", OptionKind.FlagOrText, false,
                "one of the fast locals comes a few seconds into each run, and again when he has gone, whatever the setting; bare: any of "
                + "them, alone or together; or smooth, heavy or playful for the one who rides like that"),
            new OptionSpec("meetStills", OptionKind.Text, false,
                "ride the run at the start by script and save a picture every sixth frame while the fast locals are near, and a row per "
                + "frame, into this folder, and quit"),
            new OptionSpec("yetiStills", OptionKind.Text, false,
                "save the yeti near and far, in the sun and in shade, and what he costs, into this folder, and quit"),
            new OptionSpec("noimpostors", OptionKind.Flag, false, "no tree impostors (LOD2 crossed quads to the far edge instead)"),
            new OptionSpec("nodeform", OptionKind.Flag, true, "no snow deformation (FEAT-044)"),
            new OptionSpec("nomountainshade", OptionKind.Flag, true, "no shade from the mountains at a low sun, for the A/B (FEAT-532)"),
            new OptionSpec("nocloudshade", OptionKind.Flag, true, "no shadows of the clouds on the mountain, for the A/B (FEAT-792)"),
            new OptionSpec("noskyside", OptionKind.Flag, true,
                "the sky's fill the same on every side, for the A/B: shade no warmer toward the sun"),
            new OptionSpec("noskyshade", OptionKind.FlagOrText, true,
                "no soft shade on the snow under what hides the sky, for the A/B; bare: none, or a list of rider, trees, rails, built"),
            new OptionSpec("skyShade", OptionKind.Number, true,
                "how many times darker than life the soft shade under things is drawn under a grey sky; default 5, 1 is life, 0 none",
                min: 0, max: 20, clamp: true),
            new OptionSpec("brightSide", OptionKind.Number, true,
                "how much of an overcast or light snow day's light comes from the sun's side (shadows, shape); default 0.75, 0 is even",
                min: 0, max: 1, clamp: true),
            new OptionSpec("noforestsound", OptionKind.Flag, true,
                "no forest in the sound, for the A/B: no shelf or tail on the rider's sounds, no ear wind, sough or creaks"),
            new OptionSpec("oldsnow", OptionKind.Flag, true,
                "the browser game's synthesized snow, wind, jump and landing sounds instead of the recorded ones, for the A/B"),
            new OptionSpec("groomed", OptionKind.Text, true, "how groomed snow sounds, to pick one by ear; none: corduroy",
                new[] { "corduroy", "carpet", "hush" }),
            new OptionSpec("valleyfog", OptionKind.Flag, true, "force valley fog on"),
            new OptionSpec("farRock", OptionKind.Text, true, "the far mountains' rock in a pack with the winter rock layer",
                new[] { "steepness", "winter", "both" }),
            new OptionSpec("csm", OptionKind.Flag, false, "force cascaded shadows on"),
            new OptionSpec("nocsm", OptionKind.Flag, false, "force cascaded shadows off"),
            new OptionSpec("nomoguls", OptionKind.Flag, false, "flatten the mogul fields (FEAT-059) and keep the busy groomers smooth all day"),
            new OptionSpec("mogulShape", OptionKind.Text, false,
                "the mogul shape knobs over the default shape, e.g. height=1.4,drop=0.7 (any subset), or ported for TS's field "
                + "(ported,height=1.4 for it taller; Sim.MogulShape)"),
            new OptionSpec("wind", OptionKind.Text, false,
                "the clothes' flutter knobs over the defaults, e.g. amp=0.08,rate=0.4 (any subset of amp, rate, from, full, baggy, top; "
                + "RiderBody.WindTune)"),
            new OptionSpec("closeCam", OptionKind.Text, true,
                "the close camera's framing knobs over its default, e.g. dist=3.2,height=2.8,side=0,clear=1.6,ahead=2.5,up=0.15,sight=2.4 "
                + "(any subset, metres; Cameras.Framing)"),
            new OptionSpec("fpLens", OptionKind.Text, true,
                "first person's lens over its setting, e.g. fov=122,curve=0.4 (either or both: degrees corner to corner, 90 to 130; the "
                + "curve 0 flat to 1; Lens.FirstPersonLens)"),
            new OptionSpec("grindCam", OptionKind.Text, true,
                "the grind camera's framing knobs over its default, e.g. dist=2.3,height=1.4,side=0.8,clear=0.8,ahead=5,up=0.4 "
                + "(any subset, metres; side is the most it goes to either side; Cameras.Framing)"),
            new OptionSpec("lead", OptionKind.Text, true,
                "the body's lead and the board's lag over the defaults, seconds, how much his balancing shows and how long his body sways, e.g. "
                + "upper=0.2,hips=0.12,lag=0.08,balance=1,sway=0.8 (any subset; upper to 0.4, hips and lag to 0.3, balance to 2, sway 0 or 0.3 to 1; RiderBody.LeadTune)"),
            new OptionSpec("notreelines", OptionKind.Flag, false, "no worn tree lines and no glade trim (FEAT-333, FEAT-303)"),
            new OptionSpec("notrim", OptionKind.Flag, false, "the glade trees keep their low branches (FEAT-303)"),
            new OptionSpec("nosnowpads", OptionKind.Flag, false, "the near trees' snow in round patches, not along the branches"),
            new OptionSpec("noburial", OptionKind.Flag, false, "the trees stand on the bare ground, not sunk by the snowpack (FEAT-528)"),
            new OptionSpec("evenstems", OptionKind.Flag, false, "the generated stems scatter evenly, without clumps (FEAT-337)"),
            new OptionSpec("snowdepth", OptionKind.Number, false, "one snowpack depth everywhere, metres, for burying the shrubs and rock (FEAT-159)", min: 0),
            new OptionSpec("windSpeed", OptionKind.Number, false,
                "the wind over the trees held at this many m/s in any weather (default: by the weather, gusting)", min: 0),
            new OptionSpec("unload", OptionKind.Number, false,
                "how often trees near the rider let go of their snow in a gust, times the default; 0 off, 10 to see it (FEAT-523)", min: 0),
            new OptionSpec("noclumps", OptionKind.Flag, false, "no clump impostors in the far forest (FEAT-292)"),
            new OptionSpec("clumpfar", OptionKind.Number, false, "metres the clump impostors reach at least; default 9000 (FEAT-292)", min: 0),
            new OptionSpec("lod0", OptionKind.Number, false, "metres the LOD0 branch-card trees reach (BUG-107; default 800 High, 400 Medium, 200 Low)", min: 0),
            new OptionSpec("shadowtype", OptionKind.Text, true, "the sun shadow filter; off: no sun shadows (FEAT-237)", new[] { "basic", "pcf", "soft", "off" }),
            new OptionSpec("shadowsize", OptionKind.Number, true, "the sun shadow map's side in texels; default 4096 High, 2048 otherwise (FEAT-237)", min: 1),
            new OptionSpec("yetiodds", OptionKind.Number, true, "the chance a boundary rope crossing wakes the yeti, 0 to 1; default 1/30 (FEAT-305)", min: 0, max: 1, clamp: true),
            new OptionSpec("people", OptionKind.Text, false, "center: a skier pair across every static-people spot; sitters: a sitting snowboarder; off: none (FEAT-307)", new[] { "center", "sitters", "off" }),
            new OptionSpec("boardRange", OptionKind.Number, false, "the lift boarding zone radius, metres; default 28 (FEAT-323)", min: double.Epsilon),
            new OptionSpec("x", OptionKind.Number, true, "spawn (or eye camera) pack metres east"),
            new OptionSpec("y", OptionKind.Number, true, "spawn (or eye camera) pack metres north"),
            new OptionSpec("h", OptionKind.Number, true, "spawn (or eye camera) heading, degrees clockwise from north"),
            new OptionSpec("view", OptionKind.Text, true, "the view of a <pack>/<spot> given to -spot (StillCapture's spelling)"),
            new OptionSpec("packs", OptionKind.Text, false, "the folder holding the packs; default SBA_PACKS, else packs/ beside the checkout"),
            new OptionSpec("debugMoguls", OptionKind.Flag, true, "the same as -debug moguls (U-43's spelling)"),
            new OptionSpec("roadsOnSnow", OptionKind.Flag, false, "the Roads and trails on snow setting on (U-54's StillCapture flag)"),
            new OptionSpec("trailSigns", OptionKind.Text, false,
                "the trail signs: off, rule (worked out here, not the pack's), or size=0.67 (Props.TrailSignSwitch)"),
            new OptionSpec("menuStill", OptionKind.Text, false, "save the main menu's screen to this PNG (U-71)"),
            new OptionSpec("menuPicker", OptionKind.Flag, false, "-menuStill shoots the menu with the resort picker open (U-74)"),
            new OptionSpec("menuStillAt", OptionKind.Number, false, "seconds the menu is live before -menuStill saves; default 8 (U-71)", min: 0),
            new OptionSpec("hudStill", OptionKind.Text, false, "save a HUD still to this PNG (U-73)"),
            new OptionSpec("hudStillAt", OptionKind.Number, false, "seconds before -hudStill saves (U-73)", min: 0),
            new OptionSpec("hudStillMode", OptionKind.Text, false, "the mode -hudStill rides; default free (U-73)",
                new[] { "free", "trial", "outrun" }),
            new OptionSpec("inputView", OptionKind.Flag, true, "the input display on (U-73)"),
            new OptionSpec("inputLog", OptionKind.Text, false,
                "log the sticks, triggers and buttons and what the board does, every sim step, to a file in this folder on this machine "
                + "(up to 64 MB a run; tools/input_log.py reads it)"),
            new OptionSpec("accounts", OptionKind.Flag, false, "open the menu's account panel once the menu is live"),
            new OptionSpec("uiStill", OptionKind.Text, false, "save the settings and pause stills into this folder (U-72)"),
            new OptionSpec("gearStill", OptionKind.Text, false, "save the gear room at each camera stop, and its timings, into this folder, then quit"),
            new OptionSpec("gearScene", OptionKind.Text, true, "what the local is at in the gear room, for every visit; another each time without it",
                new[] { "cheers", "computer", "game", "wax", "bolts" }),
            new OptionSpec("gearCamera", OptionKind.Flag, false,
                "with -gearStill, only its camera: every stop, the way in, two moves and the tour of the scene, and how near each comes to anything"),
            new OptionSpec("loadFrames", OptionKind.Text, false, "save the screen every 10th frame from boot into this folder, until 3 s after the menu goes live, then quit"),
            new OptionSpec("lineAssist", OptionKind.Text, true,
                "the line assist through the baked glade lines over the jump mode's (Arcade on, Realistic as its setting): off, on, or knobs "
                + "pull, speed, rate, aim, cone, free, ahead, check, e.g. pull=0.5,speed=0.3 (Sim.LineAssistTune)"),
            new OptionSpec("jumpHold", OptionKind.Text, true,
                "what holding jump costs, over the jump mode's: knobs drift (a loaded ollie's drift, 1 a press's), centre (the "
                + "balance kept for the full pop), hold (s a flat charge sits full), bleed (charge lost per s after), "
                + "e.g. centre=0.4,hold=1.5 (Sim.JumpHoldTune)"),
            new OptionSpec("airTrick", OptionKind.Text, true,
                "tricks in the air and park ramps, over the jump mode's: knobs spin (the share of a full spin with no wind-up), flip (how "
                + "far W / S pitch with no nollie or ollie, degrees; 360 flips freely), pop (s a late pop still counts), ramp (1: a ramp "
                + "adds no speed), lip (the share of a kicker's launch), soak (what soft knees take off its climb, m/s), "
                + "drop (a landing off it that is a fall, m of drop onto the flat; 0 off), "
                + "pophard and popdrop (a pop off it that lands sketchy, and that is a fall), e.g. spin=0.5,pop=0.15 (Sim.AirTune)"),
            new OptionSpec("landing", OptionKind.Text, true,
                "how a landing is judged in Realistic: off (the first rules, as Arcade), or knobs clean and catch (degrees off his travel "
                + "after a spin: still clean, and an edge catches), stiff and soak (m of drop onto the flat that is a fall, legs straight and "
                + "bent), window (s of squat before the snow for all of the soak), e.g. stiff=8,clean=30 (Sim.LandTune)"),
            new OptionSpec("autoSkate", OptionKind.Text, true,
                "skating on his own in Realistic: off, or knobs from (m/s he unclips under), top and again (m/s he pushes up to and glides "
                + "down to), low (m/s at the slowest spot ahead), ahead (m looked over), climb (degrees he skates up), up (degrees off straight up that still mean up), pull (m/s^2 of hill "
                + "that carries him), settle and rest (s before he clips in, and before he unclips again), unclip and clip (s each takes), "
                + "e.g. from=3,top=4.5 (Sim.SkateTune)"),
            new OptionSpec("pump", OptionKind.Text, true,
                "pumping rollers, side hits and the pipe for speed in Realistic: off, or knobs strength (times all of it), auto (m his own "
                + "legs work), timed (m the squat works), pipe (the squat's share in a pipe), e.g. strength=1.5 or auto=0 (Sim.PumpTune)"),
            new OptionSpec("grind", OptionKind.Text, true,
                "the balance on rails and boxes, over the jump mode's: knobs offset, across (what a landing costs), snap, wide, low, late "
                + "(the late catch), ease (s before it tips in full), cue (meter, lean, rumble), slide, heel, back, switch, end (what "
                + "tipping off costs), slow (share of speed lost just after the lock), press (how much faster a "
                + "press tips), e.g. offset=0.4,ease=0.5 (Sim.GrindTune)"),
            new OptionSpec("spin", OptionKind.Text, true,
                "the spin on the snow (the skate button and a trigger) in Realistic: knobs build and run (s the turn takes to its "
                + "pace, and runs on), flat (how fast a flat board across catches), lead (times that on the leading edge), guard "
                + "(degrees of edge that hold him), plant (s to find it once the button is let go), dig (how hard it brakes), "
                + "load (s the Quick bite takes), pull (how readily it turns him to the side), e.g. load=0.1,pull=3 (Sim.SpinTune)"),
            new OptionSpec("board", OptionKind.Text, true,
                "how the board he wears rides, in Realistic, as shares of the plain board's numbers: knobs sidecut (m), hold, ice, "
                + "drive (the hardest carve), slide (how far the tail goes out), roll, pivot, pop, catch, float, lean (the edge in "
                + "powder), chop, switch (grip lost riding backward), press, scrub (what a slide costs), swing (s a trigger takes), wash, "
                + "e.g. hold=0.9,slide=1.3; v1 in front: the first numbers; the plain board takes none (Sim.BoardTune)"),
            new OptionSpec("outrunSeed", OptionKind.Number, false, "fix every Outrun run's seed (tests); none: a fresh seed each run (U-63)", min: 0, max: uint.MaxValue),
            new OptionSpec("quitAfter", OptionKind.Number, false,
                "quit this many seconds after the menu goes live, or with exit code 1 when it is not live 180 s after start (the player smoke test)", min: 0),
            new OptionSpec("get", OptionKind.Text, false,
                "on the first-run screen, download this resort and open it (the fresh install smoke test)"),
            new OptionSpec("noUpdate", OptionKind.Flag, false, "do not look for a newer release of the game at this start"),
            new OptionSpec("updated", OptionKind.Text, false, "the update's own restart: the version that went in (Packs.SelfUpdate)"),
            new OptionSpec("updateFailed", OptionKind.Text, false, "the update's own restart: why the new version did not go in"),
            new OptionSpec("perf", OptionKind.Text, false, "measure the frame cost at the -perfSpots views and on a ride, write this JSON and quit (tools/perf_budgets.mjs)"),
            new OptionSpec("perfSpots", OptionKind.Text, false, "the spot.json files -perf holds the eye camera at, ; between them"),
            new OptionSpec("perfPreset", OptionKind.Text, false, "the Graphics detail level -perf measures, over the default settings", new[] { "low", "medium", "high" }),
            new OptionSpec("perfHold", OptionKind.Number, false, "seconds -perf measures each view; default 10", min: 0),
            new OptionSpec("perfRide", OptionKind.Number, false, "seconds -perf rides standing, then tucking; default 10", min: 0),
            new OptionSpec("perfAblate", OptionKind.Flag, false,
                "at each -perf view, also time the frame with each scene group hidden in turn and without the shadow pass"),
            new OptionSpec("perfTerms", OptionKind.Flag, false,
                "at each -perf view, also time the frame with each term of the terrain shader off in turn"),
            new OptionSpec("perfMarks", OptionKind.Flag, false,
                "in every -perf window, time each part of the main thread's frame and report what ran in the slow ones"),
            new OptionSpec("mapStill", OptionKind.Text, false, "save the map and the mountain view stills into this folder"),
            new OptionSpec("dualsenseTest", OptionKind.Flag, false, "the DualSense test panel"),
            new OptionSpec("mute", OptionKind.Flag, true,
                "no sound: the listener's volume 0 from boot, every sound and the music still running, so a measured run "
                + "costs what a played one does (tools/perf_budgets.mjs)"),
        };

        /// <summary>
        /// Unity's own command-line flags (the Editor's and the Hub's too) and other tools' flags that are not game options (StillCapture's -out, -size, -cloudtime,
        /// -month, -helmet, -notrees, -nowells, -hidetrees, -norocks, -noshrubs, -treedump, -density, -noocclusion, -midcards, -closetrees,
        /// -nocloseorder, -quality, -newsnow, -snowday; the see-through still's -trace, -tsground; StillCapture's -compare; the tree measurer's -views,
        /// -spots, -before, -hold, -fullcasters, -nosunshadows, -cascades; the Editor
        /// stills' and benches' -t, -ride, -walk, -bench, -benchat, -speed, -seconds, -vsync): passed over
        /// without a warning, with the word after them when it is not an option.
        /// </summary>
        static readonly HashSet<string> PassThrough = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "batchmode", "nographics", "quit", "projectPath", "executeMethod", "logFile", "buildTarget", "runTests", "testPlatform",
            "testResults", "testFilter", "accept-apiupdate", "username", "password", "serial", "returnlicense", "popupwindow",
            "window-mode", "monitor", "adapter", "parentHWND", "nolog", "single-instance", "timestamps", "stackTraceLogType",
            "disable-assembly-updater", "upmLogFile", "job-worker-count", "disable-gpu-skinning", "systemallocator", "silent-crashes",
            "out", "size", "month", "cloudtime", "hold",
            "helmet", "t", "ride", "walk", "bench", "benchat", "speed", "seconds", "vsync", "notrees", "treedump", "views", "spots", "density", "trace", "tsground", "compare", "nowells", "hidetrees", "norocks", "noshrubs",
            "noocclusion", "midcards", "closetrees", "nocloseorder", "fullcasters", "nosunshadows", "cascades", "before", "quality", "newsnow", "snowday",
            "useHub", "hubIPC", "hubSessionId", "cloudEnvironment", "cloudOrganization", "licensingIpc", "accessToken",
        };
        static readonly string[] PassThroughPrefixes = { "screen-", "force-", "cacheServer", "vr", "xr", "profiler", "deepprofiling", "debugCodeOptimization", "player-connection", "gfx-" };

        /// <summary>the TS URL parameters the port leaves out, and why: given one, the parse warns with the reason</summary>
        public static readonly IReadOnlyDictionary<string, string> NotPorted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["headless"] = "TS's test tools step its loop; the Unity tests drive App directly",
            ["menuframe"] = "TS keeps the menu's crossfade frame for its shooter; -menuStill saves the menu's screen",
            ["account"] = "TS's fake accounts are an in-memory Firebase for its browser checks; the Unity tests hand App an account service",
            ["touch"] = "the port has no touch controls",
            ["treelines"] = "the tree lines planned from the runs are not ported; every current pack bakes them",
            ["shadowahead"] = "URP fits the sun's shadow to the view out to the shadow distance, so there is no shadow box to move ahead",
        };

        static readonly Dictionary<string, OptionSpec> ByName = Specs.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);

        /// <summary>name to value as given ("" for a flag or a bare -debug), after its check; a number in invariant form</summary>
        readonly Dictionary<string, string> values = new Dictionary<string, string>();

        /// <summary>a release build (TS's hosted build): the debug HUD is off, as TS does on `npm run host` and the launcher</summary>
        public readonly bool Hosted;
        /// <summary>what the parse left out and why, one line each</summary>
        public readonly List<string> Warnings = new List<string>();
        /// <summary>an option's name (as in <see cref="Specs"/>), after the dev console set or cleared it</summary>
        public event Action<string> Changed;

        public GameOptions(bool hosted = false) { Hosted = hosted; }

        /// <summary>this process's command line (the first word, the program, left out)</summary>
        public static GameOptions FromCommandLine(bool hosted = false) => Parse(Environment.GetCommandLineArgs().Skip(1), hosted);

        public static GameOptions Parse(IEnumerable<string> args, bool hosted = false)
        {
            var o = new GameOptions(hosted);
            o.Apply(args.ToList(), false);
            return o;
        }

        /// <summary>
        /// Set the options in <paramref name="args"/> (command-line words) over these, warnings into <see cref="Warnings"/>
        /// and the lines returned. <paramref name="liveOnly"/> (the dev console) refuses the ones read only at boot.
        /// </summary>
        public List<string> Apply(IList<string> args, bool liveOnly)
        {
            var said = new List<string>();
            void Warn(string w) { said.Add(w); Warnings.Add(w); }
            for (int i = 0; i < args.Count; i++)
            {
                string word = args[i];
                if (!IsOption(word)) { Warn($"'{word}' is not an option (options start with -)"); continue; }
                string name = word.TrimStart('-'), value = null;
                int eq = name.IndexOf('=');
                if (eq >= 0) { value = name.Substring(eq + 1); name = name.Substring(0, eq); }
                bool nextIsWord = i + 1 < args.Count && !IsOption(args[i + 1]);
                if (!ByName.TryGetValue(name, out var spec))
                {
                    if (IsPassThrough(name)) { if (value == null && nextIsWord) i++; }
                    else if (NotPorted.TryGetValue(name, out string why))
                    {
                        if (value == null && nextIsWord) i++;
                        Warn($"-{name} is a TS option the port leaves out: {why} (ignored)");
                    }
                    else Warn($"unknown option -{name} (ignored)");
                    continue;
                }
                if (value == null && spec.Kind != OptionKind.Flag && i + 1 < args.Count)
                {
                    // a number takes the next word even when it looks like an option (-pitch -9.6); a word only when it does not
                    if (spec.Kind == OptionKind.Number || nextIsWord) value = args[++i];
                }
                if (liveOnly && !spec.Live) { Warn($"-{spec.Name} is read at boot: start the game with it"); continue; }
                string err = Set(spec, value);
                if (err != null) Warn(err);
            }
            return said;
        }

        /// <summary>a word that names an option: '-' then a letter (so "-9.6" and "-" are values)</summary>
        static bool IsOption(string w) => w.Length > 1 && w[0] == '-' && (char.IsLetter(w[1]) || (w[1] == '-' && w.Length > 2 && char.IsLetter(w[2])));

        static bool IsPassThrough(string name) => PassThrough.Contains(name) || PassThroughPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        /// <summary>check and store one option's value (null: none given); the warning, or null when it was set</summary>
        string Set(OptionSpec spec, string value)
        {
            string n = spec.Name;
            switch (spec.Kind)
            {
                case OptionKind.Flag:
                    if (value != null) return $"-{n} takes no value (ignored '{value}')";
                    value = "";
                    break;
                case OptionKind.FlagOrText:
                    value = value ?? "";
                    break;
                case OptionKind.Text:
                case OptionKind.Number:
                    if (string.IsNullOrEmpty(value)) return $"-{n} needs a value (ignored)";
                    break;
            }
            if (spec.Kind == OptionKind.Number)
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v) || double.IsInfinity(v))
                    return $"-{n} {value} is not a number (ignored)";
                if (v < spec.Min || v > spec.Max)
                {
                    if (!spec.Clamp) return $"-{n} {value} is out of range {Range(spec)} (ignored)";
                    v = Math.Max(spec.Min, Math.Min(spec.Max, v));
                }
                value = v.ToString("R", CultureInfo.InvariantCulture);
            }
            else if (spec.Choices != null && !spec.Choices.Contains(value, StringComparer.OrdinalIgnoreCase))
                return $"-{n} {value} is not one of {string.Join(", ", spec.Choices.Where(c => c != ""))} (ignored)";
            else if (n == "time" && !IsTime(value)) return $"-time {value} is not now or an hour 0 to 24 (ignored)";
            else if (n == "spot" && !IsSpot(value)) return $"-spot {value} is not <spot>/<view> or <pack>/<spot>[/<view>], or a comma list of them (ignored)";
            if (spec.Choices != null) value = value.ToLowerInvariant();
            if (n == "debugMoguls") { spec = ByName["debug"]; value = "moguls"; }
            values[spec.Name] = value;
            Changed?.Invoke(spec.Name);
            return null;
        }

        /// <summary>back to the default (as if never given); false when it was not set</summary>
        public bool Reset(string name)
        {
            if (!ByName.TryGetValue(name.TrimStart('-'), out var spec)) return false;
            string key = spec.Name == "debugMoguls" ? "debug" : spec.Name; // Set stores the alias under -debug
            if (!values.Remove(key)) return false;
            Changed?.Invoke(key);
            return true;
        }

        static bool IsTime(string v) => v == "now" ||
            double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double h) && h >= 0 && h <= 24;

        static bool IsSpot(string v) => v.Split(',').All(IsOneSpot); // StillCapture takes a comma list (U-91)

        static bool IsOneSpot(string v)
        {
            var parts = v.Split('/');
            return parts.Length <= 3 && parts.All(p => p.Length > 0 && p.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.') && p != "." && p != "..");
        }

        static string Range(OptionSpec s) => double.IsNegativeInfinity(s.Min) ? $"up to {s.Max}" : double.IsPositiveInfinity(s.Max) ? $"from {s.Min}" : $"{s.Min} to {s.Max}";

        // ------------------------------------------------------------------ the typed options (TS Params)

        public bool Has(string name) => values.ContainsKey(name);
        string Text(string name) => values.TryGetValue(name, out var v) ? v : null;
        double? Num(string name) => values.TryGetValue(name, out var v) ? double.Parse(v, CultureInfo.InvariantCulture) : (double?)null;

        /// <summary>"" for the last played (or first built) resort</summary>
        public string Pack => Text("pack") ?? "";
        /// <summary>-pack, else <paramref name="fallback"/> (a tool's default resort, or null for none)</summary>
        public string PackOr(string fallback) => Pack.Length > 0 ? Pack : fallback;
        /// <summary>"" when bare, null when absent: moguls, pad</summary>
        public string Debug => Text("debug");
        /// <summary>BUG-053: the HUD's tuning lines (-debug, not on a release build)</summary>
        public bool DebugHud => Debug != null && !Hosted;
        /// <summary>tint the terrain by mogul amplitude: -debug moguls (or -debugMoguls), not on a release build (TS World.ts)</summary>
        public bool DebugMoguls => DebugHud && Debug == "moguls";
        public string Rider => Text("rider");
        public string Lens => Text("lens");
        public bool NoGoggleGlare => Has("nogoggleglare");
        public string FarRock => Text("farRock");
        public string Stance => Text("stance");
        public bool LowGfx => Has("lowgfx");
        public CamOption? Cam => Text("cam") switch { "eye" => CamOption.Eye, "fp" => CamOption.FirstPerson, _ => (CamOption?)null };
        public double? Pitch => Num("pitch");
        public double? Fov => Num("fov");
        public double? Eye => Num("eye");
        /// <summary>as given; <see cref="SpotAt"/> resolves it</summary>
        public string Spot => Text("spot") ?? "";
        public string View => Text("view");
        /// <summary>-time now</summary>
        public bool TimeNow => Text("time") == "now";
        /// <summary>-time &lt;hour&gt;, null for now or the setting</summary>
        public double? Hour => TimeNow ? null : Num("time");
        /// <summary>as given (clear, off, cirrus, ...)</summary>
        public string Weather => Text("weather");
        /// <summary>the cloud cover (TS parseWeather: clear is off), null for the setting</summary>
        public string Cover => Weather == "clear" ? "off" : Weather;
        public bool BridgeGuess => Has("bridgeguess");
        /// <summary>the run the test jump line goes down: "" when bare (the longest run), null when absent</summary>
        public string ParkTest => Text("parkTest");
        /// <summary>the test pipe's knobs: "" when bare, null when absent</summary>
        public string PipeTest => Text("pipeTest");
        public string PipeStills => Text("pipeStills");
        /// <summary>the run the test rollers go down: "" when bare (the longest with room), null when absent</summary>
        public string PumpTest => Text("pumpTest");
        public string PumpStills => Text("pumpStills");
        public string FpStills => Text("fpStills");
        public string GaugeStills => Text("gaugeStills");
        /// <summary>who of the fast locals is to come soon: "" when bare (anybody), null when absent</summary>
        public string Meet => Text("meet");
        public string MeetStills => Text("meetStills");
        public string YetiStills => Text("yetiStills");
        public bool NoImpostors => Has("noimpostors");
        public bool NoDeform => Has("nodeform");
        public bool NoMountainShade => Has("nomountainshade");
        public bool NoCloudShade => Has("nocloudshade");
        public bool NoSkySide => Has("noskyside");
        /// <summary>the parts left out of the sky's shade (Sky.SkyShadeParts): "" when bare, null when absent</summary>
        public string NoSkyShade => Text("noskyshade");
        /// <summary>times life; null for Sky.SkyShade.Strength</summary>
        public double? SkyShade => Num("skyShade");
        /// <summary>null for Sky.SkyLight.BrightSide</summary>
        public double? BrightSide => Num("brightSide");
        public bool NoForestSound => Has("noforestsound");
        public bool OldSnow => Has("oldsnow");
        public string Groomed => Text("groomed");
        public bool ValleyFog => Has("valleyfog");
        public bool Csm => Has("csm");
        public bool NoCsm => Has("nocsm");
        public bool NoMoguls => Has("nomoguls");
        /// <summary>as given; Sim.MogulShape.Parse reads it</summary>
        public string MogulShape => Text("mogulShape");
        /// <summary>as given; RiderBody.WindTune.Parse reads it</summary>
        public string Wind => Text("wind");
        /// <summary>as given; Cameras.Framing.Parse reads it</summary>
        public string CloseCam => Text("closeCam");
        /// <summary>as given; Lens.FirstPersonLens.Parse reads it</summary>
        public string FpLens => Text("fpLens");
        /// <summary>as given; Cameras.Framing.Parse reads it</summary>
        public string GrindCam => Text("grindCam");
        /// <summary>as given; RiderBody.LeadTune.Parse reads it</summary>
        public string Lead => Text("lead");
        public bool NoTreeLines => Has("notreelines");
        public bool NoTrim => Has("notrim");
        public bool NoBurial => Has("noburial");
        public bool NoSnowPads => Has("nosnowpads");
        public bool EvenStems => Has("evenstems");
        public double? SnowDepth => Num("snowdepth");
        /// <summary>m/s the wind over the trees is held at, null for the weather's</summary>
        public double? WindSpeed => Num("windSpeed");
        /// <summary>the tree unload rate multiplier, null for 1</summary>
        public double? Unload => Num("unload");
        public bool NoClumps => Has("noclumps");
        public double? ClumpFar => Num("clumpfar");
        public double? Lod0 => Num("lod0");
        public ShadowFilter? ShadowType => Text("shadowtype") switch
        {
            "basic" => ShadowFilter.Basic, "pcf" => ShadowFilter.Pcf, "soft" => ShadowFilter.Soft, "off" => ShadowFilter.Off, _ => (ShadowFilter?)null,
        };
        public double? ShadowSize => Num("shadowsize");
        public double? YetiOdds => Num("yetiodds");
        public string People => Text("people");
        public double? BoardRange => Num("boardRange");
        /// <summary>as given; Sim.LineAssistTune.Parse reads it</summary>
        public string LineAssist => Text("lineAssist");
        /// <summary>as given; Sim.JumpHoldTune.Parse reads it</summary>
        public string JumpHold => Text("jumpHold");
        /// <summary>as given; Sim.AirTune.Parse reads it</summary>
        public string AirTrick => Text("airTrick");
        /// <summary>as given; Sim.LandTune.Parse reads it</summary>
        public string Landing => Text("landing");
        /// <summary>as given; Sim.PumpTune.Parse reads it</summary>
        public string Pump => Text("pump");
        /// <summary>as given; Sim.SkateTune.Parse reads it</summary>
        public string AutoSkate => Text("autoSkate");
        /// <summary>as given; Sim.GrindTune.Parse reads it</summary>
        public string Grind => Text("grind");
        /// <summary>as given; Sim.SpinTune.Parse reads it</summary>
        public string Spin => Text("spin");
        /// <summary>as given; Sim.BoardTune.Parse reads it</summary>
        public string Board => Text("board");
        public double? X => Num("x");
        public double? Y => Num("y");
        public double? H => Num("h");
        public string Packs => Text("packs");
        public string TrailSigns => Text("trailSigns");
        public bool RoadsOnSnow => Has("roadsOnSnow");
        public string MenuStill => Text("menuStill");
        public string LoadFrames => Text("loadFrames");
        public double? MenuStillAt => Num("menuStillAt");
        public bool MenuPicker => Has("menuPicker");
        public string HudStill => Text("hudStill");
        public double? HudStillAt => Num("hudStillAt");
        public string HudStillMode => Text("hudStillMode");
        public bool InputView => Has("inputView");
        public string InputLog => Text("inputLog");
        public bool Accounts => Has("accounts");
        public string UiStill => Text("uiStill");
        public string GearStill => Text("gearStill");
        public string GearScene => Text("gearScene");
        public bool GearCamera => Has("gearCamera");
        public uint? OutrunSeed => Num("outrunSeed") is double seed ? (uint)seed : (uint?)null;
        public string Updated => Text("updated");
        public string UpdateFailed => Text("updateFailed");
        public double? QuitAfter => Num("quitAfter");
        public string Get => Text("get");
        public string Perf => Text("perf");
        public string PerfSpots => Text("perfSpots");
        public string PerfPreset => Text("perfPreset");
        public double? PerfHold => Num("perfHold");
        public double? PerfRide => Num("perfRide");
        public bool PerfAblate => Has("perfAblate");
        public bool PerfTerms => Has("perfTerms");
        public bool PerfMarks => Has("perfMarks");
        public string MapStill => Text("mapStill");
        public bool DualSenseTest => Has("dualsenseTest");
        public bool Mute => Has("mute");

        /// <summary>
        /// -spot (one spot; StillCapture resolves each piece of a comma list with the static overload) resolved against the compare folder (docs/compare): `<spot>/<view>` of -pack (the TS form), or
        /// `<pack>/<spot>` with -view (StillCapture's), or `<pack>/<spot>/<view>`; a bare `<spot>` is every view of -pack's
        /// spot (or -view). Two words are the TS form when -pack has that spot folder, else StillCapture's when the first
        /// word is a pack folder. Null without -spot, or when no pack is known.
        /// </summary>
        public SpotRef SpotAt(string compareRoot) =>
            SpotAt(Spot, Pack, View, (pack, spot) => Directory.Exists(Path.Combine(compareRoot, pack, spot)));

        /// <summary>
        /// One spot (a piece of StillCapture's comma list) resolved as <see cref="SpotAt(string)"/>; `isSpot(pack, spot)`
        /// says whether that compare spot folder exists (StillCapture's -compare puts it elsewhere).
        /// </summary>
        public static SpotRef SpotAt(string spot, string pack, string view, Func<string, string, bool> isSpot)
        {
            if (string.IsNullOrEmpty(spot)) return null;
            pack = pack ?? "";
            var p = spot.Split('/');
            if (p.Length == 3) return new SpotRef(p[0], p[1], p[2]);
            if (p.Length == 1) return pack == "" ? null : new SpotRef(pack, p[0], view);
            bool tsForm = pack != "" && isSpot(pack, p[0]);
            if (!tsForm && isSpot(p[0], p[1])) return new SpotRef(p[0], p[1], view);
            return pack == "" ? null : new SpotRef(pack, p[0], p[1]);
        }

        /// <summary>the options given, one `-name value` each, in table order</summary>
        public override string ToString()
        {
            var sb = new StringBuilder();
            foreach (var s in Specs)
            {
                if (!values.TryGetValue(s.Name, out var v)) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append('-').Append(s.Name);
                if (v != "") sb.Append(' ').Append(v);
            }
            return sb.ToString();
        }
    }

    /// <summary>a compare spot's view: docs/compare/&lt;Pack&gt;/&lt;Spot&gt;/spot.json, view <see cref="View"/> (null: every view)</summary>
    public sealed class SpotRef
    {
        public readonly string Pack, Spot, View;
        public SpotRef(string pack, string spot, string view) { Pack = pack; Spot = spot; View = view; }
        /// <summary>&lt;pack&gt;/&lt;spot&gt;, the folder under docs/compare (StillCapture's -spot)</summary>
        public string Folder => Pack + "/" + Spot;
        public override string ToString() => View == null ? Folder : Folder + "/" + View;
    }
}
