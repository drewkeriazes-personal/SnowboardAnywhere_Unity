using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A halfpipe as drawn: plain snow for now, one mesh of its flat, walls, decks and banks, on the surface the board rides
    /// (<see cref="PipeShape"/>) and the snow round it (<see cref="PipeSnow"/>), and the blue line dyed along each lip.
    /// </summary>
    public static class PipeMesh
    {
        /// <summary>the spacing along the curve and down the pipe (m)</summary>
        const double AcrossStep = 0.4, DownStep = 5;
        /// <summary>over the ridden surface (m), clear of the drawn hill where they meet</summary>
        const double Lift = 0.01;
        /// <summary>the dyed line: how far it comes down the wall and in over the deck, and how far off the snow it is drawn (m)</summary>
        const double LineDown = 0.12, LineOver = 0.08, LineOff = 0.02;

        public static GameObject Build(PipeShape pipe)
        {
            var origin = WorldFrame.ToUnity(pipe.X, pipe.Y, pipe.Z);
            double bank = pipe.HalfWidth + PipeSnow.Deck, foot = bank + pipe.Spec.Wall / PipeSnow.Bank, wall = pipe.Spec.Wall;
            // left to right; each piece has its own points, so the edges between them stay sharp
            var curve = new List<(double, double)>();
            int n = (int)System.Math.Ceiling(pipe.LipU / AcrossStep);
            for (int i = -n; i <= n; i++)
            {
                var c = pipe.At(pipe.LipU * i / n);
                curve.Add((c.Across, c.Height));
            }
            var go = Part(pipe, origin, "test pipe", "#dfe6ec", 0.8f, true,
                Edge((-foot, 0), (-bank, wall)), Edge((-bank, wall), (-pipe.HalfWidth, wall)),
                curve,
                Edge((pipe.HalfWidth, wall), (bank, wall)), Edge((bank, wall), (foot, 0)));
            go.transform.localPosition = origin;
            var low = pipe.At(pipe.LipU - LineDown);
            double edge = pipe.HalfWidth - LineOff, up = wall + LineOff;
            Part(pipe, origin, "lip lines", "#2f6fb5", 0.8f, false,
                Edge((-pipe.HalfWidth - LineOver, up), (-edge, up)), Edge((-edge, up), (-low.Across + LineOff, low.Height)),
                Edge((low.Across - LineOff, low.Height), (edge, up)), Edge((edge, up), (pipe.HalfWidth + LineOver, up)))
                .transform.SetParent(go.transform, false);
            return go;
        }

        /// <summary>one mesh of `pieces` of the cross-section, each pulled down the pipe with its own points</summary>
        static GameObject Part(PipeShape pipe, Vector3 origin, string name, string color, float roughness, bool ends,
            params List<(double, double)>[] pieces)
        {
            var pos = new List<Vector3>();
            var tris = new List<int>();
            foreach (var piece in pieces)
            {
                var down = new List<Vector3[]>();
                int rows = (int)System.Math.Ceiling(pipe.Length / DownStep);
                for (int j = 0; j <= rows; j++) down.Add(Row(pipe, piece, pipe.Length * j / rows, 0, origin));
                Sheet(pos, tris, down);
                if (!ends) continue;
                Sheet(pos, tris, new List<Vector3[]> { Row(pipe, piece, 0, -1, origin), down[0] });
                Sheet(pos, tris, new List<Vector3[]> { down[rows], Row(pipe, piece, pipe.Length, 1, origin) });
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(pos);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return PropMaterial.Part(null, name, mesh, true, PropMaterial.Lit(name, color, roughness));
        }

        static List<(double, double)> Edge((double, double) from, (double, double) to) => new List<(double, double)> { from, to };

        /// <summary>
        /// a piece's points `down` metres down the pipe; `end` -1 or 1: at the foot of the bank past the uphill or downhill end
        /// </summary>
        static Vector3[] Row(PipeShape pipe, List<(double across, double height)> piece, double down, int end, Vector3 origin)
        {
            var row = new Vector3[piece.Count];
            for (int i = 0; i < row.Length; i++)
            {
                pipe.Point(down, piece[i].across, piece[i].height, out double x, out double y, out double z);
                double fill = piece[i].height / pipe.CosPitch;
                double run = fill > 0 ? end * pipe.Spec.Wall / pipe.CosPitch / PipeSnow.Bank : 0; // the flat runs out open
                pipe.FromPlan(run, 0, out double dx, out double dy);
                // down the bank's own fill and, over its run, down the hill
                double drop = end == 0 ? 0 : fill + run * pipe.SinPitch / pipe.CosPitch;
                row[i] = WorldFrame.ToUnity(x + dx, y + dy, z - drop + Lift) - origin;
            }
            return row;
        }

        static void Sheet(List<Vector3> pos, List<int> tris, List<Vector3[]> rows)
        {
            int at = pos.Count, w = rows[0].Length;
            foreach (var row in rows) pos.AddRange(row);
            for (int j = 0; j + 1 < rows.Count; j++)
                for (int i = 0; i + 1 < w; i++)
                {
                    int a = at + j * w + i, b = a + w;
                    tris.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1 });
                }
        }
    }
}
