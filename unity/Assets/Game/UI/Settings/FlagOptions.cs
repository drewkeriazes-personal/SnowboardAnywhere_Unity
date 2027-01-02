using System;
using System.Linq;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>one named choice of a flag: the saved word, what the row calls it, and the number it stands for</summary>
    public readonly struct FlagChoice
    {
        public readonly string Word, Label;
        public readonly double Value;

        public FlagChoice(string word, string label, double value) { Word = word; Label = label; Value = value; }
    }

    /// <summary>how much stands round the rider's speed: the gauge when a moment needs it, the digits alone, or nothing</summary>
    public enum RiderHud { Full, Speed, Off }

    /// <summary>
    /// What the feature flags' saved words stand for, and how each one sits with the command-line option that turns the
    /// same knob: the option wins, but only on the knobs it gives. Plain C#, read by the rows, the ride and the scene.
    /// </summary>
    public static class FlagOptions
    {
        /// <summary>the share of its speed the game loses on a rail or box (GrindTune.Slow)</summary>
        public static readonly FlagChoice[] GrindSlow =
            { new FlagChoice("off", "Off", 0), new FlagChoice("light", "Light", 0.2), new FlagChoice("strong", "Strong", 0.5) };
        /// <summary>the chance that ducking the boundary rope wakes the yeti</summary>
        public static readonly FlagChoice[] Yeti =
            { new FlagChoice("rare", "Rare", OutOfBounds.ODDS), new FlagChoice("often", "Often", 0.2), new FlagChoice("always", "Every time", 1) };
        /// <summary>how often a loaded tree lets go, times the default (-unload)</summary>
        public static readonly FlagChoice[] TreeSnow =
            { new FlagChoice("normal", "Normal", 1), new FlagChoice("often", "Often", 3), new FlagChoice("veryOften", "Very often", 10) };

        /// <summary>the saved word's choice; the first, the default, for none or one this build does not know</summary>
        public static FlagChoice Pick(FlagChoice[] choices, string saved)
        {
            foreach (var c in choices) if (c.Word == saved) return c;
            return choices[0];
        }

        public static double TreeSnowRate(Settings s, GameOptions o) => o.Unload ?? Pick(TreeSnow, s?.str("treeSnow")).Value;

        /// <summary>`-grind` where it gives the slow motion itself; other knobs leave the row in charge</summary>
        public static string GrindOver(GameOptions o) => Sets("grind", o.Grind, GrindTune.Parse, "slow");

        public static string LineAssistOver(GameOptions o) =>
            Sets("lineAssist", o.LineAssist, LineAssistTune.Parse, "on", "off", "pull", "speed");

        public static string BodySwayOver(GameOptions o) => Sets("lead", o.Lead, (text, _) => LeadTune.Parse(text), "sway");
        public static string FpFovOver(GameOptions o) =>
            Sets("fpLens", o.FpLens, (text, _) => FirstPersonLens.Parse(text, FirstPersonLens.Default), "fov");

        /// <summary>the option's name when its text parses (else it is ignored) and gives one of <paramref name="knobs"/></summary>
        static string Sets<T>(string option, string given, Func<string, JumpMode, T> parse, params string[] knobs)
        {
            if (given == null || !given.Split(',').Any(p => knobs.Contains(p.Split('=')[0].Trim().ToLowerInvariant()))) return null;
            try { parse(given, JumpMode.Real); }
            catch (FormatException) { return null; }
            return option;
        }
    }
}
