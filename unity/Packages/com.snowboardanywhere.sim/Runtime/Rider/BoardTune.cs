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
        /// much rough snow throws it. switch: the grip lost riding backward. press: how hard a press is to balance.
        /// </summary>
        static readonly string[] Names =
        {
            "sidecut", "hold", "ice", "drive", "slide", "roll", "pivot", "pop", "catch", "float", "lean", "chop", "switch", "press",
        };

        static readonly Dictionary<BoardType, double[]> First = new Dictionary<BoardType, double[]>
        {
            [BoardType.Park] = new[] { 7.7, 0.94, 0.95, 0.94, 1.1, 1.06, 1.12, 1.1, 0.75, 0.95, 1, 1.05, 0, 0.8 },
            [BoardType.AllMountain] = new[] { 7.9, 1.08, 1.12, 1.06, 0.9, 0.97, 0.94, 1.05, 1.1, 1.08, 1.04, 0.85, 1.5, 1.05 },
            [BoardType.PowderSurfer] = new[] { 7.5, 0.82, 0.92, 0.92, 1.5, 0.98, 1.1, 0.95, 0.75, 1.4, 1.15, 1, 3, 1 },
        };

        static readonly Dictionary<BoardType, Feel> Ridden = First.ToDictionary(row => row.Key, row => On(Tuning.FeelBoard, row.Value));

        /// <summary>the board as it comes; null for the plain one</summary>
        public static Feel For(BoardType type) => Ridden.TryGetValue(type, out var feel) ? feel : null;

        /// <summary>
        /// Reads `-board`: the knobs in <see cref="Names"/> over the type's numbers (<see cref="Knobs.Read"/>). Null or empty is
        /// <see cref="For"/>, and the plain board takes none.
        /// </summary>
        public static Feel Parse(string text, BoardType type)
        {
            if (string.IsNullOrWhiteSpace(text)) return For(type);
            var v = First.TryGetValue(type, out var row) ? (double[])row.Clone() : new double[Names.Length];
            Knobs.Read("board", text, Names, v);
            if (v[0] < 1 && row != null) throw new FormatException("board: sidecut is a radius of 1 m or more");
            return row == null ? null : On(Tuning.FeelBoard, v);
        }

        static Feel On(Feel b, double[] v) => new Feel(b.Pivot * v[6], b.PivotTuck * v[6], b.PivotFade, v[0], b.PsiMax, b.PsiPowder * v[10],
            b.Roll * v[5], b.Angulation, b.GripFlat, b.GripEdge, b.Brake, b.Fakie, b.Aero, b.AeroTuck,
            hold: v[1], ice: v[2], hardG: b.HardG * v[3], hardPhi: Math.Atan(Math.Tan(b.HardPhi) * v[3]), slide: v[4], pop: v[7],
            @catch: v[8], @float: v[9], chop: v[11], backward: v[12], press: v[13]);
    }
}
