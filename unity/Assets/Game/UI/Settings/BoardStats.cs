using System;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What a board's card says: its sizes and build from <see cref="BoardPlan"/>, and how it rides from the numbers the sim rides it
    /// on (<see cref="BoardTune"/>), so the card can't promise what the snow does not give. Plain C#, no UnityEngine.
    /// </summary>
    public sealed class BoardStats
    {
        /// <summary>a board this wide at the waist (mm) is sold as a wide one</summary>
        const float WideFrom = 260;

        /// <summary>how much of one thing it has, 0..1 of the bar, the plain board at half</summary>
        public readonly struct Bar
        {
            public const float Plain = 0.5f;
            public readonly string Label;
            public readonly float Fill;

            /// <param name="share">of the plain board's</param>
            /// <param name="span">the share that fills the bar; its inverse empties it</param>
            internal Bar(string label, double share, double span) =>
                (Label, Fill) = (label, (float)(Plain * (1 + Math.Log(share) / Math.Log(span))));
        }

        public string Kind { get; }
        public string Name { get; }
        public BoardPlan Plan { get; }
        public (string label, string value)[] Sizes { get; }
        public string Profile { get; }
        public string Outline { get; }
        public string Flex { get; }
        public string Stance { get; }
        public Bar[] Ride { get; }
        /// <summary>what the numbers leave out, or null</summary>
        public string Note { get; }

        /// <summary>the board in the settings, or null on skis</summary>
        public static BoardStats Of(Settings s) => s.str("discipline") == "ski" ? null : new BoardStats(s);

        BoardStats(Settings s)
        {
            var art = RiderLook.BoardOf(s.Outfit);
            var type = BoardShape.TypeOf(art);
            bool real = s.str("jumpMode") == "real";
            Plan = BoardPlan.Of(art);
            Name = GearRows.Value(s, "outfit.boardArt");
            Kind = type switch
            {
                BoardType.Park => "Park",
                BoardType.AllMountain => "All mountain",
                BoardType.PowderSurfer => "Powder surfer",
                BoardType.Freestyle => "Freestyle",
                BoardType.AllMountainFreestyle => "All mountain freestyle",
                _ => "All-rounder",
            };
            Sizes = new[]
            {
                ("Length", $"{Plan.Length / 10:0} cm"), ("Waist", $"{Plan.Waist:0} mm{(Plan.Waist >= WideFrom ? ", wide" : "")}"),
                ("Nose", $"{Plan.Nose:0} mm"), ("Tail", $"{Plan.Tail:0} mm"),
                ("Effective edge", $"{Plan.Edge:0} mm"), ("Sidecut", FormattableString.Invariant($"{Plan.Sidecut:0.0} m")),
            };
            Profile = Plan.Profile switch
            {
                BoardProfile.Camber => "Camber",
                BoardProfile.CamberEarlyRise => "Camber, tips rise early",
                BoardProfile.CamberRockerTips => "Camber, rocker tips",
                _ => "Camber, rocker nose",
            };
            Outline = Plan.Outline switch
            {
                BoardOutline.TrueTwin => "True twin",
                BoardOutline.DirectionalTwin => "Directional twin",
                _ => "Directional",
            };
            float flex = (Plan.FlexFrom + Plan.FlexTo) / 2f;
            Flex = (flex < 4.5f ? "Soft" : flex < 6 ? "Medium" : "Stiff") + (Plan.FlexFrom == Plan.FlexTo ? $", {Plan.FlexTo} of 10" :
                $", {Plan.FlexFrom} to {Plan.FlexTo} of 10");
            int back = (int)Math.Round(100 * Plan.WeightBack);
            Stance = Plan.SetBack < 1 ? "Centred" : FormattableString.Invariant($"Set back {Plan.SetBack:0.#} mm, {back}% on the tail");
            Ride = Bars(real ? BoardTune.For(type) : null);
            Note = (Plan.Estimated ? "Sizes are estimates. " : "") + (real ? "" : "In Arcade every board rides the same.");
            Note = Note == "" ? null : Note.Trim();
        }

        /// <summary>`f` null is the plain board</summary>
        static Bar[] Bars(Feel f)
        {
            f ??= Tuning.FeelBoard;
            var plain = Tuning.FeelBoard;
            return new[]
            {
                new Bar("Pop", f.Pop, 1.25),
                // what it holds before it lets go, and how hard a squatted carve can pull
                new Bar("Edge hold", f.Hold * f.HardG / plain.HardG, 1.45),
                new Bar("Ice grip", f.Hold * f.Ice, 1.45),
                new Bar("Powder float", f.Float, 1.8),
                new Bar("Turn speed", Math.Sqrt(f.Roll / plain.Roll * (f.Pivot / plain.Pivot)) / f.Swing, 1.4),
                new Bar("Forgiveness", 1 / Math.Sqrt(f.Catch * f.Press), 1.8),
            };
        }
    }
}
