using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.World.Built
{
    /// <summary>
    /// A mesh of built things in Unity space (y up), gathered without Unity: every vertex has its smooth or flat normal, UVs
    /// in metres (u along a board's grain, v up a wall) and a <see cref="Coat"/>. The game turns it into a Mesh
    /// (BuiltLook.ToMesh) and the preview tool into a Blender one, so both draw the same triangles.
    /// </summary>
    public sealed class BuiltMesh
    {
        public readonly List<Float3> Pos = new List<Float3>(), Nrm = new List<Float3>();
        public readonly List<(float u, float v)> Uv = new List<(float, float)>();
        public readonly List<(float r, float g, float b, float a)> Col = new List<(float, float, float, float)>();
        /// <summary>triangles, clockwise seen from their front (Unity's winding)</summary>
        public readonly List<int> Tri = new List<int>();
        /// <summary>the windows of the walls that have them, by vertex; it stops at the last wall's (none: empty)</summary>
        public readonly List<Facade> Walls = new List<Facade>();
        /// <summary>boards and stones start at different places in their texture, so two side by side do not match</summary>
        int _piece;

        public int Vert(Float3 p, Float3 n, double u, double v, Coat c, double shade = 1)
        {
            Pos.Add(p);
            Nrm.Add(n);
            Uv.Add(((float)u, (float)v));
            float k = (float)shade;
            Col.Add((c.R * k, c.G * k, c.B * k, c.Alpha));
            return Pos.Count - 1;
        }

        /// <summary>
        /// the size (m) this mesh leaves things out under, for a far version (<see cref="BuiltDetail"/>); 0 keeps everything.
        /// A long part counts by its second longest side, the one that makes it show.
        /// </summary>
        public double Finest { get; }
        /// <summary>keep the parts made while this is set however small they are: a chair's frame, a rail's beam</summary>
        public bool Keep { get; set; }

        public BuiltMesh(double finest = 0) { Finest = finest; }

        public bool Shows(double size) => Keep || size >= Finest;

        /// <summary>how many sides a circle needs to be off by no more than half the finest size</summary>
        public int Sides(double radius, int most)
        {
            if (Finest <= 0) return most;
            double lost = Finest / 2 / Math.Max(radius, 1e-6);
            return Math.Min(most, lost >= 0.5 ? 3 : Math.Max(3, (int)Math.Ceiling(Math.PI / Math.Acos(1 - lost))));
        }

        /// <summary>a line of points with those left out that lie within half the finest size of it; its ends stay</summary>
        public IReadOnlyList<T> Thinned<T>(IReadOnlyList<T> line, Func<T, Float3> at)
        {
            if (Finest <= 0 || line.Count < 3) return line;
            var keep = new bool[line.Count];
            keep[0] = keep[line.Count - 1] = true;
            void Split(int from, int to)
            {
                Float3 a = at(line[from]), along = at(line[to]) - a;
                float l2 = Math.Max(1e-12f, along.SqrMagnitude), worst = 0;
                int far = -1;
                for (int i = from + 1; i < to; i++)
                {
                    var p = at(line[i]) - a;
                    float off = (p - along * Math.Max(0, Math.Min(1, Dot(p, along) / l2))).SqrMagnitude;
                    if (off > worst) { worst = off; far = i; }
                }
                if (far < 0 || worst < Finest * Finest / 4) return;
                keep[far] = true;
                Split(from, far);
                Split(far, to);
            }
            Split(0, line.Count - 1);
            var kept = new List<T>();
            for (int i = 0; i < line.Count; i++) if (keep[i]) kept.Add(line[i]);
            return kept;
        }

        /// <summary>every vertex made since `from` is of a wall with these windows</summary>
        public void Windows(int from, Facade f)
        {
            while (Walls.Count < from) Walls.Add(default);
            while (Walls.Count < Pos.Count) Walls.Add(f);
        }

        /// <summary>another mesh about the same origin added after this one's triangles</summary>
        public void Append(BuiltMesh o)
        {
            int from = Pos.Count;
            Pos.AddRange(o.Pos); Nrm.AddRange(o.Nrm); Uv.AddRange(o.Uv); Col.AddRange(o.Col);
            if (o.Walls.Count > 0)
            {
                while (Walls.Count < from) Walls.Add(default);
                Walls.AddRange(o.Walls);
            }
            foreach (int i in o.Tri) Tri.Add(from + i);
        }

        /// <summary>a triangle turned so its front is on the side its corners' normals point to; one with no area is left out</summary>
        public void Face(int a, int b, int c)
        {
            var n = Cross(Pos[b] - Pos[a], Pos[c] - Pos[a]);
            if (n.SqrMagnitude < 1e-14f) return;
            Tri.Add(a);
            if (Dot(n, Nrm[a] + Nrm[b] + Nrm[c]) >= 0) { Tri.Add(b); Tri.Add(c); } else { Tri.Add(c); Tri.Add(b); }
        }

        public static float Dot(Float3 a, Float3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Float3 Cross(Float3 a, Float3 b) =>
            new Float3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        /// <summary>
        /// a flat four-sided sheet, corners in order round it, facing `front`; UVs (m) are measured from `a`, u along `along`,
        /// offset by (u0, v0). `shadeA` darkens corners a and b, `shadeC` c and d.
        /// </summary>
        public void Quad(Float3 a, Float3 b, Float3 c, Float3 d, Float3 front, Float3 along, Coat coat, double u0 = 0, double v0 = 0,
            double shadeA = 1, double shadeC = 1)
        {
            var n = Cross(b - a, d - a);
            if (n.SqrMagnitude < 1e-14f) n = Cross(c - b, d - b);
            if (n.SqrMagnitude < 1e-14f) return;
            n = n.Normalized;
            if (Dot(n, front) < 0) n = -n;
            var u = (along - n * Dot(along, n)).Normalized;
            var v = Cross(n, u);
            if (v.Y < -1e-4f) v = -v;
            int Corner(Float3 p, double shade) => Vert(p, n, u0 + Dot(p - a, u), v0 + Dot(p - a, v), coat, shade);
            int ia = Corner(a, shadeA), ib = Corner(b, shadeA), ic = Corner(c, shadeC), id = Corner(d, shadeC);
            Face(ia, ib, ic);
            Face(ia, ic, id);
        }

        /// <summary>
        /// a box about `centre` with full edges `x`, `y`, `z` (square to each other). The grain runs along its longest edge.
        /// `bevel` cuts every edge back by that much (m), which is what catches the light on a real beam.
        /// </summary>
        public void Box(Float3 centre, Float3 x, Float3 y, Float3 z, Coat coat, double bevel = 0)
        {
            var axes = new[] { x, y, z };
            var half = new[] { x.Magnitude / 2, y.Magnitude / 2, z.Magnitude / 2 };
            var unit = new[] { x.Normalized, y.Normalized, z.Normalized };
            int longest = half[0] >= half[1] && half[0] >= half[2] ? 0 : half[1] >= half[2] ? 1 : 2;
            float cut = (float)Math.Min(bevel, 0.45 * Math.Min(half[0], Math.Min(half[1], half[2])));
            double u0 = 0.37 * ++_piece, v0 = 0.23 * _piece;
            double thick = half[0] + half[1] + half[2] - half[longest] - Math.Min(half[0], Math.Min(half[1], half[2]));
            if (!Shows(2 * thick)) return;
            if (cut < Finest) cut = 0;
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3, k = (i + 2) % 3;
                var along = longest == i ? unit[j] : unit[longest];
                foreach (int s in new[] { -1, 1 })
                {
                    Float3 n = unit[i] * s, f = centre + n * half[i], u = unit[j] * (half[j] - cut), v = unit[k] * (half[k] - cut);
                    Quad(f - u - v, f + u - v, f + u + v, f - u + v, n, along, coat, u0, v0);
                    if (cut <= 0) continue;
                    // the cut edges this face shares with the next axis' faces
                    foreach (int t in new[] { -1, 1 })
                    {
                        var m = unit[j] * t;
                        Float3 a = centre + n * half[i] + m * (half[j] - cut), b = centre + n * (half[i] - cut) + m * half[j];
                        Quad(a - v, a + v, b + v, b - v, n + m, unit[k], coat, u0, v0);
                    }
                }
            }
            if (cut <= 0) return;
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                    foreach (int sz in new[] { -1, 1 })
                    {
                        Float3 X = unit[0] * sx, Y = unit[1] * sy, Z = unit[2] * sz, n = (X + Y + Z).Normalized;
                        Float3 At(float a, float b, float c) => centre + X * (half[0] - a) + Y * (half[1] - b) + Z * (half[2] - c);
                        int p = Vert(At(0, cut, cut), n, u0, v0, coat), q = Vert(At(cut, 0, cut), n, u0, v0, coat);
                        Face(p, q, Vert(At(cut, cut, 0), n, u0, v0, coat));
                    }
        }

        /// <summary>a straight board from a to b, `wide` across and `deep` along `up`</summary>
        public void Beam(Float3 a, Float3 b, double wide, double deep, Float3 up, Coat coat, double bevel = 0)
        {
            var l = b - a;
            if (l.Magnitude < 1e-4f) return;
            var side = Cross(l.Normalized, up);
            if (side.Magnitude < 1e-4f) side = Cross(l.Normalized, new Float3(1, 0, 0));
            side = side.Normalized;
            Box((a + b) * 0.5f, l, Cross(side, l.Normalized) * (float)deep, side * (float)wide, coat, bevel);
        }

        /// <summary>a round tube along `path`, its ends closed; the ring is carried along the bends, so it never twists</summary>
        public void Tube(IReadOnlyList<Float3> path, double radius, int sides, Coat coat)
        {
            if (!Shows(2 * radius)) { _piece++; return; }
            path = Thinned(path, p => p);
            sides = Sides(radius, sides);
            int n = path.Count;
            float r = (float)radius;
            var across = default(Float3);
            int first = Pos.Count;
            double along = 0.41 * ++_piece;
            for (int i = 0; i < n; i++)
            {
                var t = (path[Math.Min(n - 1, i + 1)] - path[Math.Max(0, i - 1)]).Normalized;
                if (i == 0) across = Cross(t, Math.Abs(t.Y) < 0.9f ? new Float3(0, 1, 0) : new Float3(1, 0, 0));
                across = (across - t * Dot(across, t)).Normalized;
                var up = Cross(t, across);
                if (i > 0) along += (path[i] - path[i - 1]).Magnitude;
                for (int k = 0; k <= sides; k++)
                {
                    double a = 2 * Math.PI * k / sides;
                    var d = across * (float)Math.Cos(a) + up * (float)Math.Sin(a);
                    Vert(path[i] + d * r, d, along, a * radius, coat);
                }
            }
            int ring = sides + 1;
            for (int i = 0; i < n - 1; i++)
                for (int k = 0; k < sides; k++)
                {
                    int a = first + i * ring + k;
                    Face(a, a + 1, a + ring + 1);
                    Face(a, a + ring + 1, a + ring);
                }
            if (radius < Finest) return; // no one sees into a tube this thin
            foreach (int end in new[] { 0, n - 1 })
            {
                var t = (end == 0 ? path[0] - path[1] : path[end] - path[end - 1]).Normalized;
                int c = Vert(path[end], t, 0, 0, coat), at = first + end * ring;
                int rim = Pos.Count;
                for (int k = 0; k <= sides; k++) Vert(Pos[at + k], t, 0, 0, coat);
                for (int k = 0; k < sides; k++) Face(c, rim + k, rim + k + 1);
            }
        }

        /// <summary>
        /// A turned shape about the line from `foot` along `axis`: `profile` is (radius, distance along), each piece smooth
        /// round and with a hard edge to the next. A radius of 0 at an end closes it.
        /// </summary>
        public void Turned(Float3 foot, Float3 axis, IReadOnlyList<(double r, double h)> profile, int sides, Coat coat)
        {
            axis = axis.Normalized;
            var x = Cross(axis, Math.Abs(axis.Y) < 0.9f ? new Float3(0, 1, 0) : new Float3(1, 0, 0)).Normalized;
            var y = Cross(axis, x);
            double run = 0.29 * ++_piece, widest = 0;
            foreach (var (r, _) in profile) widest = Math.Max(widest, r);
            if (!Shows(2 * widest)) return;
            profile = Thinned(profile, p => new Float3((float)p.r, (float)p.h, 0));
            sides = Sides(widest, sides);
            for (int i = 0; i + 1 < profile.Count; i++)
            {
                var (r0, h0) = profile[i];
                var (r1, h1) = profile[i + 1];
                double dr = r1 - r0, dh = h1 - h0, l = Math.Sqrt(dr * dr + dh * dh);
                if (l < 1e-6) continue;
                int start = Pos.Count;
                double wide = Math.Max(r0, r1);
                for (int k = 0; k <= sides; k++)
                {
                    double a = 2 * Math.PI * k / sides;
                    var d = x * (float)Math.Cos(a) + y * (float)Math.Sin(a);
                    var n = (d * (float)(dh / l) - axis * (float)(dr / l)).Normalized;
                    Vert(foot + d * (float)r0 + axis * (float)h0, n, a * wide, run, coat);
                    Vert(foot + d * (float)r1 + axis * (float)h1, n, a * wide, run + l, coat);
                }
                for (int k = 0; k < sides; k++)
                {
                    int a = start + 2 * k;
                    Face(a, a + 1, a + 3);
                    Face(a, a + 3, a + 2);
                }
                run += l;
            }
        }

        /// <summary>
        /// A shape pushed along `length` from `from`: `outline` is closed, in (right, up) metres and going round so that its
        /// outside is on the left of each step when `flip` is false; corners under 40 degrees are smooth. Its ends are closed
        /// as a fan from the middle, so it must see every corner from there.
        /// </summary>
        public void Extrude(Float3 from, Float3 length, Float3 right, Float3 up, IReadOnlyList<(double x, double y)> outline, Coat coat)
        {
            if (Finest > 0)
            {
                // the outline opened at its first corner, thinned and closed again
                var open = new List<(double x, double y)>(outline) { outline[0] };
                var few = new List<(double x, double y)>(Thinned(open, p => new Float3((float)p.x, (float)p.y, 0)));
                few.RemoveAt(few.Count - 1);
                if (few.Count < 3) few = Around(outline); // flatter than the level can tell
                outline = few;
            }
            int n = outline.Count;
            Float3 At((double x, double y) p) => from + right * (float)p.x + up * (float)p.y;
            double area = 0, cx = 0, cy = 0;
            for (int i = 0; i < n; i++)
            {
                var (p, q) = (outline[i], outline[(i + 1) % n]);
                area += p.x * q.y - q.x * p.y;
                cx += p.x / n; cy += p.y / n;
            }
            double turn = area >= 0 ? 1 : -1, run = 0.31 * ++_piece;
            (double x, double y) Out(int i)
            {
                var (p, q) = (outline[(i % n + n) % n], outline[((i + 1) % n + n) % n]);
                double dx = q.x - p.x, dy = q.y - p.y, l = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                return (turn * dy / l, -turn * dx / l);
            }
            float len = length.Magnitude;
            for (int i = 0; i < n; i++)
            {
                var (p, q) = (outline[i], outline[(i + 1) % n]);
                double l = Math.Sqrt((q.x - p.x) * (q.x - p.x) + (q.y - p.y) * (q.y - p.y));
                if (l < 1e-6) continue;
                var here = Out(i);
                Float3 Normal((double x, double y) next)
                {
                    bool smooth = here.x * next.x + here.y * next.y > 0.766;
                    double x = here.x + (smooth ? next.x : 0), y = here.y + (smooth ? next.y : 0);
                    return (right * (float)x + up * (float)y).Normalized;
                }
                Float3 np = Normal(Out(i - 1)), nq = Normal(Out(i + 1));
                int a = Vert(At(p), np, run, 0, coat), b = Vert(At(q), nq, run + l, 0, coat);
                int c = Vert(At(q) + length, nq, run + l, len, coat), d = Vert(At(p) + length, np, run, len, coat);
                Face(a, b, c);
                Face(a, c, d);
                run += l;
            }
            foreach (int end in new[] { 0, 1 })
            {
                var to = length * end;
                var face = (end == 0 ? -length : length).Normalized;
                int c = Vert(At((cx, cy)) + to, face, cx, cy, coat), rim = Pos.Count;
                for (int i = 0; i < n; i++) Vert(At(outline[i]) + to, face, outline[i].x, outline[i].y, coat);
                for (int i = 0; i < n; i++) Face(c, rim + i, rim + (i + 1) % n);
            }
        }

        /// <summary>the upright rectangle round an outline</summary>
        static List<(double x, double y)> Around(IReadOnlyList<(double x, double y)> outline)
        {
            var (x0, y0) = outline[0];
            var (x1, y1) = outline[0];
            foreach (var (x, y) in outline)
            {
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
            }
            return new List<(double x, double y)> { (x0, y0), (x1, y0), (x1, y1), (x0, y1) };
        }

        /// <summary>
        /// a rounded rectangle for <see cref="Extrude"/>: `wide` by `high` about (x, y), corners of radius `r` in `steps`
        /// </summary>
        public static List<(double x, double y)> Rounded(double x, double y, double wide, double high, double r, int steps = 3)
        {
            var o = new List<(double, double)>();
            r = Math.Min(r, Math.Min(wide, high) / 2);
            for (int q = 0; q < 4; q++)
            {
                double cx = x + (q == 0 || q == 3 ? 1 : -1) * (wide / 2 - r), cy = y + (q < 2 ? 1 : -1) * (high / 2 - r);
                for (int i = 0; i <= steps; i++)
                {
                    double a = Math.PI / 2 * (q + (double)i / steps);
                    o.Add((cx + r * Math.Cos(a), cy + r * Math.Sin(a)));
                }
            }
            return o;
        }

        /// <summary>a path through `corners` with each inner one rounded to radius `r` (a bent tube), `steps` to a bend</summary>
        public static List<Float3> Bent(IReadOnlyList<Float3> corners, double r, int steps = 4)
        {
            var path = new List<Float3> { corners[0] };
            for (int i = 1; i < corners.Count - 1; i++)
            {
                Float3 a = corners[i - 1] - corners[i], b = corners[i + 1] - corners[i];
                float cut = (float)Math.Min(r, 0.48 * Math.Min(a.Magnitude, b.Magnitude));
                Float3 p = corners[i] + a.Normalized * cut, q = corners[i] + b.Normalized * cut;
                for (int k = 0; k <= steps; k++)
                {
                    float t = (float)k / steps;
                    path.Add(Float3.LerpUnclamped(Float3.LerpUnclamped(p, corners[i], t), Float3.LerpUnclamped(corners[i], q, t), t));
                }
            }
            path.Add(corners[corners.Count - 1]);
            return path;
        }
    }
}
