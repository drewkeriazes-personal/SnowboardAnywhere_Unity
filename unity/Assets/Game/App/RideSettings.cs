using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.App
{
    // inside the namespace, so a SnowboardAnywhere.Settings namespace (the tests') cannot shadow the type
    using Settings = SnowboardAnywhere.Game.UI.Settings;

    /// <summary>
    /// The settings' ride half as typed values: the rider's feel and stance, the controller and Outrun's options. A saved
    /// value this build does not know (a hand edit, another version) reads as the setting's default and never throws.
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
            RumbleStrength = s.on("rumble") ? s.num("vibration") : 0,
            PadTriggers = s.on("padTriggers"),
            PadLightbar = s.on("padLightbar"),
            Gyro = s.on("padGyro"),
            GyroSpeed = s.num("gyroSens"),
            InvertLookY = s.on("invertLookY"),
            StickDeadZone = (float)s.num("padDead"),
            TriggerDeadZone = (float)s.num("padTrigDead"),
            InvertSteer = s.on("invertSteer"),
            Outrun = OutrunOf(s.obj("outrun")),
        };

        static double FallLineOf(string saved) => Is(saved, "assist") ? 0.5 : Is(saved, "off") ? 0 : 1;

        /// <summary>a saved word in any case, as <see cref="WireText.TryParse{T}"/> reads the enum rows</summary>
        static bool Is(string saved, string word) => string.Equals(saved, word, StringComparison.OrdinalIgnoreCase);

        static OutrunConfig OutrunOf(Dictionary<string, object> saved)
        {
            object Field(string key) => saved != null && saved.TryGetValue(key, out var v) ? v : null;
            return new OutrunConfig
            {
                difficulty = WireText.ParseOr(Field("difficulty") as string, OutrunDifficulty.normal),
                escape = WireText.ParseOr(Field("escape") as string, Escape.@base),
                gentle = Field("gentle") is bool g && g,
            };
        }
    }
}
