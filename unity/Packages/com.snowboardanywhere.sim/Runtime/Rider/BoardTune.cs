using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>What a snowboard is built for. Plain is the one every feel number was tuned on.</summary>
    public enum BoardType { Plain, Park, AllMountain, PowderSurfer }

    /// <summary>
    /// How a type of board rides, as shares of the plain board's <see cref="Feel"/>, and the `-board` knobs over them. Realistic and a
    /// snowboard only (<see cref="Rider.Feel"/>). The numbers stay out of <see cref="Tuning"/>: a recording's hash covers that, and
    /// a rider's own board is saved with him. Unity-only (no TS twin); where they come from: docs/research/board-types.md.
    /// </summary>
    public static class BoardTune
    {
        /// <summary>
        /// sidecut: its radius (m). hold: grip on firm snow. ice: that again on slick snow. drive: the most a squatted carve pulls.
        /// slide: how far the tail goes out for the same overload. roll: edge to edge. pivot: turning it flat and slow. pop. catch:
        /// how readily an edge catches. float: how little loose snow slows it. lean: the edge it can be put on in powder. chop: how
        /// much rough snow throws it. switch: the grip lost riding backward. press: how hard a press is to balance. scrub: the speed
        /// a skid or a slash costs. swing: how long a trigger takes to bring it across. wash: the overload before he goes down.
        /// </summary>
        static readonly string[] Names =
        {
            "sidecut", "hold", "ice", "drive", "slide", "roll", "pivot", "pop", "catch", "float", "lean", "chop", "switch", "press",
            "scrub", "swing", "wash",
        };

        /// <summary>the first numbers, kept to ride and measure the ones in use against: `-board v1`</summary>
        static readonly Dictionary<BoardType, double[]> First = new Dictionary<BoardType, double[]>
        {
            [BoardType.Park] = new[] { 7.7, 0.94, 0.95, 0.94, 1.1, 1.06, 1.12, 1.1, 0.75, 0.95, 1, 1.05, 0, 0.8, 1, 1, 1 },
            [BoardType.AllMountain] = new[] { 7.9, 1.08, 1.12, 1.06, 0.9, 0.97, 0.94, 1.05, 1.1, 1.08, 1.04, 0.85, 1.5, 1.05, 1, 1, 1 },
            [BoardType.PowderSurfer] = new[] { 7.5, 0.82, 0.92, 0.92, 1.5, 0.98, 1.1, 0.95, 0.75, 1.4, 1.15, 1, 3, 1, 1, 1, 1 },
        };

        /// <summary>each is best at what it is for and pays for it somewhere a rider feels</summary>
        static readonly Dictionary<BoardType, double[]> Ours = new Dictionary<BoardType, double[]>
        {
            [BoardType.Park] = new[] { 7.7, 0.95, 0.93, 0.94, 1.1, 1.15, 1.2, 1.1, 0.7, 0.92, 1, 1.1, 0, 0.65, 0.9, 0.93, 1 },
            [BoardType.AllMountain] = new[] { 7.9, 1.08, 1.2, 1.1, 0.85, 0.9, 0.86, 1, 1.15, 1, 1, 0.75, 2, 1.15, 1, 1.1, 1.3 },
            [BoardType.PowderSurfer] = new[] { 7.5, 0.8, 0.9, 0.92, 1.6, 1, 1.12, 0.93, 0.6, 1.65, 1.2, 1, 3, 1, 0.5, 0.85, 1.6 },
        };

        const string V1 = "v1";

        static readonly Dictionary<BoardType, Feel> AsFirst = Ride(First), AsOurs = Ride(Ours);

        static Dictionary<BoardType, Feel> Ride(Dictionary<BoardType, double[]> rows) =>
            rows.ToDictionary(row => row.Key, row => On(Tuning.FeelBoard, row.Value));

        /// <summary>the board as it comes, or as it `first` was; null for the plain one</summary>
        public static Feel For(BoardType type, bool first = false) => (first ? AsFirst : AsOurs).TryGetValue(type, out var feel) ? feel : null;

        /// <summary>
        /// Reads `-board`: the knobs in <see cref="Names"/> over the type's numbers (<see cref="Knobs.Read"/>), or over the first
        /// ones with "v1" in front. Null or empty is <see cref="For"/>, and the plain board takes none.
        /// </summary>
        public static Feel Parse(string text, BoardType type)
        {
            string knobs = text?.Trim() ?? "";
            bool first = knobs == V1 || knobs.StartsWith(V1 + ",", StringComparison.Ordinal);
            if (first) knobs = knobs.Substring(V1.Length);
            var v = (first ? First : Ours).TryGetValue(type, out var row) ? (double[])row.Clone() : new double[Names.Length];
            Knobs.Read("board", knobs, Names, v);
            if (row == null) return null;
            if (v.SequenceEqual(row)) return For(type, first);
            foreach (var (at, least) in new[] { (0, 1.0), (4, 0.1), (9, 0.1), (15, 0.1), (16, 0.1) })
                if (v[at] < least) throw new FormatException($"board: {Names[at]} is {least.ToString(CultureInfo.InvariantCulture)} or more");
            return On(Tuning.FeelBoard, v);
        }

        static Feel On(Feel b, double[] v) => new Feel(b.Pivot * v[6], b.PivotTuck * v[6], b.PivotFade, v[0], b.PsiMax, b.PsiPowder * v[10],
            b.Roll * v[5], b.Angulation, b.GripFlat, b.GripEdge, b.Brake, b.Fakie, b.Aero, b.AeroTuck,
            hold: v[1], ice: v[2], hardG: b.HardG * v[3], hardPhi: Math.Atan(Math.Tan(b.HardPhi) * v[3]), slide: v[4], pop: v[7],
            @catch: v[8], @float: v[9], chop: v[11], backward: v[12], press: v[13],
            scrub: v[14], swing: v[15], wash: v[16]);
    }
}
