using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A park box: sheets of scuffed white plastic on a dark steel frame, its coping rubbed bare along the edge boards lock onto,
    /// painted panels screwed on between the posts, down into the snow. From photos of the boxes at Rabbit Hill
    /// (docs/research/real-structures.md). The top is the <see cref="Sim.JibShape"/>'s own line and width.
    /// </summary>
    static class BoxKit
    {
        /// <summary>the coping: how far it stands out past the top's edge and over it, its depth, and its rounded edge (m)</summary>
        const double Out = 0.025, Over = 0.005, Coping = 0.035, Round = 0.01;
        /// <summary>the posts: section, spacing and how deep they and the panels go in the snow (m)</summary>
        const double Post = 0.05, PostEvery = 2.5, Sink = 0.35;
        /// <summary>a sheet of plastic's length and the joint between two; the screws' spacing (m)</summary>
        const double Sheet = 2.4, Joint = 0.008, ScrewEvery = 0.42;

        static readonly Coat White = Coat.Of(Surface.Enamel, "#d6d6cf", true), Scuffed = Coat.Of(Surface.Enamel, "#8f9091", true),
            Gap = Coat.Of(Surface.Rubber, "#2a2b2d", true), Frame = Coat.Of(Surface.WornPaint, "#2c2d30", true),
            Bare = Coat.Of(Surface.Galvanized, "#85888a", true), Screw = Coat.Of(Surface.Galvanized, "#5c5f62", true);

        public static void Build(BuiltMesh m, JibFrame f, Coat paint)
        {
            double half = f.Jib.HalfTop, end = f.End;
            var up = new Float3(0, 1, 0);
            var s = f.Samples(m);
            Top(m, f, half);
            for (int i = 0; i + 1 < s.Count; i++)
                foreach (int side in new[] { -1, 1 }) Edge(m, f, s[i], s[i + 1], side, half, paint);
            m.Keep = m.Finest < 0.3;
            foreach (double at in new[] { 0, end })
            {
                var away = f.Forward(at) * (at == 0 ? -1 : 1);
                double low = -f.Stand(at) - Sink, t = half + 0.005;
                m.Quad(f.At(at, -t, 0), f.At(at, t, 0), f.At(at, t, low), f.At(at, -t, low), away, f.Right, paint);
                m.Box(f.At(at, 0, Over - Coping / 2), f.Right * (float)(2 * (half + Coping)), up * (float)Coping,
                    away * (float)Coping, Frame, 0.008);
                foreach (int side in new[] { -1, 1 }) Upright(m, f, at, side * half, Post);
            }
            for (double at = PostEvery; at < end - PostEvery / 2; at += PostEvery)
                foreach (int side in new[] { -1, 1 }) Upright(m, f, at, side * (half + Out - 0.015), 0.03);
            m.Keep = false;
            Screws(m, f, half);
        }

        /// <summary>the plastic, greyer down the middle where boards and boots drag, with a dark joint between two sheets</summary>
        static void Top(BuiltMesh m, JibFrame f, double half)
        {
            bool near = m.Shows(Joint * 2);
            double end = f.End;
            var across = near ? new[] { -1, -0.6, -0.25, 0.25, 0.6, 1 } : new double[] { -1, 1 };
            var rows = new List<double>(f.Samples(m));
            var joints = new List<double>();
            if (near)
            {
                for (double at = Sheet; at < end - 0.6; at += Sheet) { joints.Add(at); rows.Add(at - Joint / 2); rows.Add(at + Joint / 2); }
                rows.RemoveAll(r => joints.Exists(j => Math.Abs(r - j) < Joint / 2 - 1e-6));
                rows.Sort();
            }
            Coat At(double s, double t)
            {
                if (!near) return White.Mixed(Scuffed, 0.25);
                double wear = Math.Exp(-3 * t * t) * (0.35 + 0.25 * JibKit.Rough(0.35 * s + f.Jib.X));
                return White.Mixed(Scuffed, wear);
            }
            for (int i = 0; i + 1 < rows.Count; i++)
            {
                double s0 = rows[i], s1 = rows[i + 1], middle = (s0 + s1) / 2;
                bool gap = joints.Exists(j => Math.Abs(middle - j) < Joint / 2);
                var way = f.At(s1, 0, 0) - f.At(s0, 0, 0);
                var n = BuiltMesh.Cross(way, f.Right).Normalized;
                if (n.Y < 0) n = -n;
                for (int k = 0; k + 1 < across.Length; k++)
                {
                    int Corner(double s, double t) => m.Vert(f.At(s, t * half, 0), n, s + 0.37 * Math.Floor(s / Sheet), t * half,
                        gap ? Gap : At(s, t));
                    int a = Corner(s0, across[k]), b = Corner(s1, across[k]), c = Corner(s1, across[k + 1]), d = Corner(s0, across[k + 1]);
                    m.Face(a, b, c);
                    m.Face(a, c, d);
                }
            }
        }

        /// <summary>one side between two plan distances: the coping's top, its rounded and outer faces, and the panel under it</summary>
        static void Edge(BuiltMesh m, JibFrame f, double s0, double s1, int side, double half, Coat paint)
        {
            var out_ = f.Right * side;
            var up = new Float3(0, 1, 0);
            var way = f.At(s1, 0, 0) - f.At(s0, 0, 0);
            void Strip(double t0, double z0, double t1, double z1, Float3 front, Coat coat) =>
                m.Quad(f.At(s0, side * t0, z0), f.At(s1, side * t0, z0), f.At(s1, side * t1, z1), f.At(s0, side * t1, z1), front, way,
                    coat, s0, side > 0 ? 0.6 : 0);
            double lip = half + Out;
            if (m.Shows(Round * 2))
            {
                Strip(half - 0.01, 0, half - 0.01, Over, -out_, Bare);
                Strip(half - 0.01, Over, lip - Round, Over, up, Bare);
                Strip(lip - Round, Over, lip, Over - Round, out_ + up, Bare);
                Strip(lip, Over - Round, lip, -Coping, out_, Frame);
            }
            else
            {
                Strip(half - 0.01, Over, lip, Over, up, Bare);
                Strip(lip, Over, lip, -Coping, out_, Frame);
            }
            double t = side * (half + 0.005);
            m.Quad(f.At(s0, t, -Coping), f.At(s1, t, -Coping), f.At(s1, t, -f.Stand(s1) - Sink), f.At(s0, t, -f.Stand(s0) - Sink), out_,
                way, paint, s0, side > 0 ? 0.6 : 0);
        }

        static void Upright(BuiltMesh m, JibFrame f, double s, double t, double wide)
        {
            const double Under = 0.03;
            double tall = f.Stand(s) + Sink - Under;
            m.Box(f.At(s, t, -Under - tall / 2), f.Right * (float)wide, new Float3(0, (float)tall, 0), f.Forward(s) * (float)Post, Frame,
                0.004);
        }

        /// <summary>the panels' screws, a row under the coping and one just over the snow</summary>
        static void Screws(BuiltMesh m, JibFrame f, double half)
        {
            if (!m.Shows(0.012)) return;
            for (double s = ScrewEvery / 2; s < f.End; s += ScrewEvery)
                foreach (double z in new[] { -Coping - 0.035, 0.05 - f.Stand(s) })
                {
                    if (z > -Coping - 0.02 || z < 0.04 - f.Stand(s)) continue;
                    foreach (int side in new[] { -1, 1 })
                        m.Box(f.At(s, side * (half + 0.006), z), f.Right * 0.004f, new Float3(0, 0.012f, 0), f.Forward(s) * 0.012f, Screw);
                }
        }
    }
}
