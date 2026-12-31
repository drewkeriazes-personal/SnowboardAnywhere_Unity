using System;
using System.Collections.Generic;
using System.Globalization;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    // inside the namespace, so a SnowboardAnywhere.Settings namespace (the tests') cannot shadow the type
    using Settings = SnowboardAnywhere.Game.UI.Settings;

    /// <summary>
    /// The settings' ride half as typed values: the rider's feel and stance, the controller and Outrun's options. A saved
    /// value this build does not know (a hand edit, another version) reads as the setting's default and never throws.
    /// <see cref="ApplyTo(Rider, GameOptions, Action{string})"/> hands the rider its share with the command line's knobs over it.
    /// Port of the rider, pad and controls lines of applySettings in game/src/session/Session.ts.
    /// </summary>
    public sealed class RideSettings
    {
        public PressMode PressMode { get; private set; }
        public bool Goofy { get; private set; }
        /// <summary>how hard the hill pulls a flat board round, 0..1 (Realistic 1, Assisted 0.5, Off 0)</summary>
        public double FallLine { get; private set; }
        public JumpMode JumpMode { get; private set; }
        public Discipline Discipline { get; private set; }
        /// <summary>what L2 and R2 do on the snow, in Realistic</summary>
        public SnowTriggers SnowTriggers { get; private set; }
        /// <summary>how soon the edge bites in the spin on the snow</summary>
        public SpinBite SpinBite { get; private set; }
        /// <summary>Realistic's slow motion on a rail or box, the share of its speed the game loses (0 off)</summary>
        public double GrindSlow { get; private set; }
        /// <summary>the line assist in Realistic (Arcade has its own)</summary>
        public bool LineAssist { get; private set; }
        /// <summary>his weight takes time to cross from edge to edge in Realistic, and how long (s) for a full swing</summary>
        public bool WeightDelay { get; private set; }
        public double WeightTime { get; private set; }
        /// <summary>the time trial's Challenge: the ghost style whose path changes the ride; null in Speed</summary>
        public GhostStyle? Challenge { get; private set; }
        /// <summary>the chance ducking the boundary rope wakes the yeti</summary>
        public double YetiOdds { get; private set; }

        /// <summary>the controller's rumble strength 0..1: 0 with Vibration off</summary>
        public double RumbleStrength { get; private set; }
        /// <summary>the DualSense's adaptive triggers and lightbar</summary>
        public bool PadTriggers { get; private set; }
        public bool PadLightbar { get; private set; }
        public bool Gyro { get; private set; }
        public double GyroSpeed { get; private set; }
        public bool InvertLookY { get; private set; }

        /// <summary>how far the stick and a trigger move before they count, 0..1</summary>
        public float StickDeadZone { get; private set; }
        public float TriggerDeadZone { get; private set; }
        public bool InvertSteer { get; private set; }

        /// <summary>a fresh copy each call: Outrun keeps the one it starts a run with</summary>
        public OutrunConfig Outrun { get; private set; }

        public static RideSettings From(Settings s) => new RideSettings
        {
            PressMode = WireText.ParseOr(s.str("pressBalance"), PressMode.On),
            Goofy = Is(s.str("stance"), "goofy"),
            FallLine = FallLineOf(s.str("fallLine")),
            JumpMode = WireText.ParseOr(s.str("jumpMode"), JumpMode.Real),
            Discipline = WireText.ParseOr(s.str("discipline"), Discipline.Board),
            GrindSlow = FlagOptions.Pick(FlagOptions.GrindSlow, s.str("grindSlow")).Value,
            LineAssist = s.on("lineAssist"),
            WeightDelay = SettingsRows.WeightDelay(s),
            WeightTime = SettingsRows.WeightTime(s),
            Challenge = s.on("ghostAbilities") ? GhostStyles.Parse(s.str("ghostStyle")) : (GhostStyle?)null,
            YetiOdds = FlagOptions.Pick(FlagOptions.Yeti, s.str("yeti")).Value,
            SnowTriggers = WireText.ParseOr(s.str("snowTriggers"), SnowTriggers.Dig),
            SpinBite = WireText.ParseOr(s.str("spinBite"), SpinBite.Quick),
            RumbleStrength = s.on("rumble") ? s.num("vibration") : 0,
            PadTriggers = s.on("padTriggers"),
            PadLightbar = s.on("padLightbar"),
            Gyro = s.on("padGyro"),
            GyroSpeed = s.num("gyroSens"),
            InvertLookY = s.on("invertLookY"),
            StickDeadZone = (float)s.num("padDead"),
            TriggerDeadZone = (float)s.num("padTrigDead"),
            InvertSteer = s.on("invertSteer"),
            Outrun = OutrunOf(s.Outrun),
        };

        /// <summary>the live command-line options the two ApplyTo read</summary>
        static readonly HashSet<string> Read = new HashSet<string>
            { "lineAssist", "jumpHold", "airTrick", "landing", "autoSkate", "pump", "grind", "spin", "edge", "yetiodds" };
        /// <summary>the option changed mid-game is one the ride reads, so it wants the settings applied again</summary>
        public static bool Reads(string option) => Read.Contains(option);

        /// <summary>the rider's feel and stance; an option that does not parse is ignored, with a <paramref name="warn"/></summary>
        public void ApplyTo(Rider r, GameOptions o, Action<string> warn)
        {
            r.PressMode = PressMode;
            r.Goofy = Goofy;
            r.FallLine = FallLine;
            r.JumpMode = JumpMode;
            r.LineAssist = Assist(o, warn);
            r.HoldKnobs = Tune("jumpHold", "", o.JumpHold, JumpHoldTune.Parse, warn);
            r.AirKnobs = Tune("airTrick", "", o.AirTrick, AirTune.Parse, warn);
            r.LandKnobs = Tune("landing", "", o.Landing, LandTune.Parse, warn);
            r.SkateTune = Tune("autoSkate", "", o.AutoSkate, SkateTune.Parse, warn);
            r.PumpTune = Tune("pump", "", o.Pump, PumpTune.Parse, warn);
            string slow = GrindSlow > 0 && JumpMode == JumpMode.Real
                ? "slow=" + GrindSlow.ToString(CultureInfo.InvariantCulture) + "," : "";
            r.GrindKnobs = Tune("grind", slow, o.Grind, GrindTune.Parse, warn);
            r.SpinTune = Tune("spin", "", o.Spin, SpinTune.Parse, warn);
            r.EdgeTune = Tune("edge", EdgeKnobs, o.Edge, EdgeTune.Parse, warn);
            r.Discipline = Discipline;
            r.SnowTriggers = SnowTriggers;
            r.SpinBite = SpinBite;
        }

        /// <summary>the two weight rows as `-edge` knobs; none at Realistic's own time, so he rides the shared tune</summary>
        string EdgeKnobs => !WeightDelay ? "off,"
            : Math.Abs(WeightTime - EdgeTune.RealTime) < 1e-6 ? ""
            : "push=" + EdgeTune.PushFor(WeightTime).ToString("R", CultureInfo.InvariantCulture) + ",";

        /// <summary>the yeti's odds, on every apply so a change holds from the next crossing (no dice: the pack has no rope)</summary>
        public void ApplyTo(YetiEgg egg, GameOptions o)
        {
            if (egg.dice != null) egg.dice.odds = o.YetiOdds ?? YetiOdds;
        }

        /// <summary>the line assist ridden with: the jump mode's, the setting's over it, -lineAssist over both</summary>
        public LineAssistTune Assist(GameOptions o, Action<string> warn) =>
            Tune("lineAssist", LineAssist && JumpMode == JumpMode.Real ? "on," : "", o.LineAssist, LineAssistTune.Parse, warn);

        /// <summary>
        /// The jump mode's tune with the setting's knobs (<paramref name="set"/>, ending in a comma, or "") then the option's over
        /// it: the parsers read left to right, so the option wins on the knobs it gives and the setting keeps its own.
        /// </summary>
        T Tune<T>(string option, string set, string given, Func<string, JumpMode, T> parse, Action<string> warn)
        {
            try { return parse(set + given, JumpMode); }
            catch (FormatException e)
            {
                warn($"-{option} ignored: {e.Message}");
                return parse(set, JumpMode);
            }
        }

        static double FallLineOf(string saved) => Is(saved, "assist") ? 0.5 : Is(saved, "off") ? 0 : 1;

        /// <summary>a saved word in any case, as <see cref="WireText.TryParse{T}"/> reads the enum rows</summary>
        static bool Is(string saved, string word) => string.Equals(saved, word, StringComparison.OrdinalIgnoreCase);

        static OutrunConfig OutrunOf(OutrunOptions saved) => new OutrunConfig
        {
            difficulty = WireText.ParseOr(saved.Difficulty, OutrunDifficulty.normal),
            escape = WireText.ParseOr(saved.Escape, Escape.@base),
            gentle = saved.Gentle,
        };
    }
}
