using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A halfpipe as drawn: one mesh of its flat, walls and decks and of the ramps at its ends, on the snow the board rides
    /// (<see cref="PipeSnow"/>). It ends on the decks and at the ramps' feet, where the terrain takes over; the ParkPipe
    /// shader does the rest from each point's place on the unrolled pipe.
    /// </summary>
    public static class PipeMesh
    {
        /// <summary>the spacing along the curve and over a deck, down the pipe and down a ramp (m)</summary>
        const double CurveStep = 0.4, DeckStep = 2, DownStep = 5, RampStep = 0.8;
        /// <summary>how far the mesh hangs down at its edge (m): the terrain's coarse chunks far off dip under it</summary>
        const float Skirt = 4;

        /// <summary>the pipe with the snow round it, as ridden</summary>
        public static GameObject Build(PipeShape pipe, PipeSnow snow)
        {
            var shader = Resources.Load<Shader>("ParkPipe") ?? throw new MissingReferenceException("Resources/ParkPipe.shader is missing");
            var origin = WorldFrame.ToUnity(pipe.X, pipe.Y, pipe.Z);
            var rows = Rows(pipe, snow);
            var grid = new Grid();
            // each piece has its own points, so the lips between them stay sharp
            double deck = snow.Edge - pipe.HalfWidth;
            int n = (int)Math.Ceiling(pipe.LipU / CurveStep), d = (int)Math.Ceiling(deck / DeckStep);
            grid.Sheet(rows.Count, 2 * n + 1, (j, i) => At(pipe, snow, rows[j], pipe.LipU * (i - n) / n, origin));
            grid.Sheet(rows.Count, d + 1, (j, i) => At(pipe, snow, rows[j], -pipe.LipU - deck * (d - i) / d, origin), left: true);
            grid.Sheet(rows.Count, d + 1, (j, i) => At(pipe, snow, rows[j], pipe.LipU + deck * i / d, origin), right: true);

            pipe.Point(1, 0, 0, out double x, out double y, out double z);
            var material = new Material(shader) { name = "park pipe" };
            material.SetVector("_Pipe", new Vector4((float)pipe.LipU, (float)pipe.Spec.Flat / 2,
                (float)pipe.Spec.Wall, (float)pipe.Length));
            var down = WorldFrame.Dir(x - pipe.X, y - pipe.Y, z - pipe.Z);
            material.SetVector("_Down", new Vector4(down.x, down.y, down.z, (float)pipe.HalfWidth));
            var go = PropMaterial.Part(null, "park pipe", grid.ToMesh(), true, material);
            go.transform.localPosition = origin;
            return go;
        }

        /// <summary>each row's place: metres down the pipe, and past an end the plan metres past it (- uphill)</summary>
        static List<(double down, double past)> Rows(PipeShape pipe, PipeSnow snow)
        {
            int body = (int)Math.Ceiling(pipe.Length / DownStep), ramp = (int)Math.Ceiling(snow.Run / RampStep);
            var rows = new List<(double, double)>();
            for (int k = ramp; k > 0; k--) rows.Add((0, -snow.Run * k / ramp));
            for (int k = 0; k <= body; k++) rows.Add((pipe.Length * k / body, 0));
            for (int k = 1; k <= ramp; k++) rows.Add((pipe.Length, snow.Run * k / ramp));
            return rows;
        }

        /// <summary>the point at `u` along the curve, past a lip on over the deck, and its place on the sheet</summary>
        static (Vector3 at, Vector3 sheet) At(PipeShape pipe, PipeSnow snow, (double down, double past) row, double u, Vector3 origin)
        {
            var c = pipe.At(u);
            double over = Math.Max(0, Math.Abs(u) - pipe.LipU) * Math.Sign(u);
            pipe.Point(row.down, c.Across + over, c.Height, out double x, out double y, out double z);
            if (row.past != 0)
            {
                pipe.FromPlan(row.past, 0, out double dx, out double dy);
                x += dx; y += dy; z = snow.Height(x, y);
            }
            return (WorldFrame.ToUnity(x, y, z) - origin, new Vector3((float)(row.down + row.past), (float)u, (float)c.Height));
        }

        sealed class Grid
        {
            readonly List<Vector3> _pos = new List<Vector3>(), _sheet = new List<Vector3>();
            readonly List<int> _tri = new List<int>();
            readonly List<(int a, int b)> _border = new List<(int, int)>();

            /// <summary>`rows` by `cols` points, left to right looking down the pipe; `left`, `right`: that side is the mesh's edge</summary>
            public void Sheet(int rows, int cols, Func<int, int, (Vector3 at, Vector3 sheet)> point, bool left = false, bool right = false)
            {
                int at = _pos.Count;
                for (int j = 0; j < rows; j++)
                    for (int i = 0; i < cols; i++)
                    {
                        var p = point(j, i);
                        _pos.Add(p.at); _sheet.Add(p.sheet);
                    }
                for (int j = 0; j + 1 < rows; j++)
                    for (int i = 0; i + 1 < cols; i++)
                    {
                        int a = at + j * cols + i;
                        Quad(a, a + cols, a + 1, a + cols + 1);
                    }
                int last = at + (rows - 1) * cols;
                for (int i = 0; i + 1 < cols; i++) { _border.Add((at + i + 1, at + i)); _border.Add((last + i, last + i + 1)); }
                for (int j = 0; j + 1 < rows; j++)
                {
                    int a = at + j * cols;
                    if (left) _border.Add((a, a + cols));
                    if (right) _border.Add((a + 2 * cols - 1, a + cols - 1));
                }
            }

            void Quad(int a, int b, int a1, int b1) => _tri.AddRange(new[] { a, b, b1, a, b1, a1 });

            public Mesh ToMesh()
            {
                var mesh = new Mesh { name = "park pipe" };
                mesh.SetVertices(_pos);
                mesh.SetTriangles(_tri, 0);
                mesh.RecalculateNormals();
                // the skirt is lit as the edge it hangs from, so it never shows as a line
                var normals = new List<Vector3>(mesh.normals);
                foreach (var (a, b) in _border)
                {
                    int at = _pos.Count;
                    foreach (int k in new[] { a, b, a, b })
                    {
                        _pos.Add(_pos[k] - (_pos.Count - at < 2 ? Vector3.zero : Vector3.up * Skirt));
                        _sheet.Add(_sheet[k]); normals.Add(normals[k]);
                    }
                    Quad(at, at + 2, at + 1, at + 3);
                }
                mesh.SetVertices(_pos);
                mesh.SetTriangles(_tri, 0);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, _sheet);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
