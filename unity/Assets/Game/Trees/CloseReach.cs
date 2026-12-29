using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// How far out the close trees go (<see cref="TreeRenderer.closeTrees"/>): the whole way where few stand in view, and in to
    /// the nearest <c>most</c> in a dense stand, as each costs the GPU many times a card tree. A tree counts by how far it is
    /// inside the view and the edge, so the edge moves without a step as the camera does and holds still at the limit.
    /// </summary>
    public sealed class CloseReach
    {
        /// <summary>m outside the view over which a tree's count runs out, so turning toward a stand draws the edge in early</summary>
        public const float Soft = 6;
        /// <summary>m either side of the edge over which a tree starts to count</summary>
        public const float Ramp = 1;
        /// <summary>m/s the edge moves at most; and a camera move in one frame (m) that is a cut, where it jumps</summary>
        public const float Rate = 12, Cut = 20;
        /// <summary>
        /// m a side of the squares a cell's trees are sorted into, and how near (m) the camera is when a worker starts on it: a
        /// cell of 35,000 trees takes a part of a millisecond
        /// </summary>
        const double Square = 16, Ahead = 150;

        /// <summary>the kit's draw box round a tree (TreeKit.hlsl TreeDrawBox): the pad for its lean, the root under it, its top</summary>
        const float LeanPad = 2.5f, Root = 1.5f, Top = 1.04f;

        /// <summary>a cell's trees by square: those of square q are Order[Start[q]] to before Order[Start[q + 1]]</summary>
        sealed class Squares
        {
            public readonly int Side;
            public readonly int[] Start, Order;

            public Squares(TreeCell cell)
            {
                Side = (int)Math.Ceiling(cell.Size / Square);
                Start = new int[Side * Side + 1];
                Order = new int[cell.Count];
                var at = new int[cell.Count];
                for (int i = 0; i < at.Length; i++)
                {
                    int r = i * PackReader.RecordFloats;
                    at[i] = Of(cell.Records[r + 1] - cell.MinY) * Side + Of(cell.Records[r] - cell.MinX);
                    Start[at[i] + 1]++;
                }
                for (int q = 0; q < Side * Side; q++) Start[q + 1] += Start[q];
                var next = (int[])Start.Clone();
                for (int i = 0; i < at.Length; i++) Order[next[at[i]]++] = i;
            }

            public int Of(double m) => Math.Clamp((int)Math.Floor(m / Square), 0, Side - 1);
        }

        readonly double minX, minY, size;
        readonly Dictionary<(int, int), (TreeCell cell, Task<Squares> task)> squares =
            new Dictionary<(int, int), (TreeCell, Task<Squares>)>();
        float[] far = new float[256], share = new float[256];
        int count;
        float edge = -1, lastMax, lastMost;
        Float3 last;

        /// <param name="cells">the pack's tree cells: their south-west corner (pack m) and side</param>
        public CloseReach(double minX, double minY, double size) => (this.minX, this.minY, this.size) = (minX, minY, size);

        /// <summary>
        /// m the close trees go out this frame, at most <paramref name="max"/>: moved toward <see cref="Edge"/> at
        /// <see cref="Rate"/>, or there at once on the first frame, after a cut or a changed setting, and with no
        /// <paramref name="seconds"/> passed (a still)
        /// </summary>
        public float Follow(IReadOnlyDictionary<(int, int), TreeCell> cells, int species, Float3 cam, ReadOnlySpan<float> planes,
            float halfW, float max, float most, float seconds)
        {
            float to = most > 0 ? Edge(cells, species, cam, planes, halfW, max, most) : max;
            float dx = cam.X - last.X, dy = cam.Y - last.Y, dz = cam.Z - last.Z;
            bool jump = edge < 0 || seconds <= 0 || max != lastMax || most != lastMost || dx * dx + dy * dy + dz * dz > Cut * Cut;
            float step = Rate * seconds;
            edge = jump ? to : Math.Clamp(to, edge - step, edge + step);
            (last, lastMax, lastMost) = (cam, max, most);
            return edge;
        }

        /// <summary>
        /// the farthest edge, at most <paramref name="max"/> m from the camera, with no more than <paramref name="most"/> trees of
        /// the <paramref name="species"/> (a bit each) nearer and in view
        /// </summary>
        /// <param name="planes">the view's six planes, inward normal and distance, in Unity's frame</param>
        /// <param name="halfW">a tree's widest half width, in crown radii (TreeKitGpu.HalfWMax)</param>
        public float Edge(IReadOnlyDictionary<(int, int), TreeCell> cells, int species, Float3 cam, ReadOnlySpan<float> planes,
            float halfW, float max, float most)
        {
            Gather(cells, species, cam, planes, halfW, max + Ramp);
            if (Counted(max) <= most) return max;
            float lo = 0, hi = max;
            // to a centimetre from 20 m
            for (int i = 0; i < 11; i++)
            {
                float mid = (lo + hi) / 2;
                if (Counted(mid) <= most) lo = mid; else hi = mid;
            }
            return lo;
        }

        float Counted(float edge)
        {
            float n = 0;
            for (int i = 0; i < count; i++) n += share[i] * Math.Clamp((edge - far[i]) / (2 * Ramp) + 0.5f, 0, 1);
            return n;
        }

        void Gather(IReadOnlyDictionary<(int, int), TreeCell> cells, int species, Float3 cam, ReadOnlySpan<float> planes,
            float halfW, float reach)
        {
            count = 0;
            var (x, y, _) = WorldFrame.ToPack(cam);
            var (x0, y0, x1, y1) = Span(x, y, Ahead);
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                    if (cells.TryGetValue((cx, cy), out var c)) Sorted((cx, cy), c);
            (x0, y0, x1, y1) = Span(x, y, reach);
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!cells.TryGetValue((cx, cy), out var c)) continue;
                    var s = Sorted((cx, cy), c).Result; // long done, but where the camera starts or cuts to
                    int u0 = s.Of(x - reach - c.MinX), u1 = s.Of(x + reach - c.MinX);
                    for (int v = s.Of(y - reach - c.MinY), v1 = s.Of(y + reach - c.MinY); v <= v1; v++)
                        for (int k = s.Start[v * s.Side + u0], end = s.Start[v * s.Side + u1 + 1]; k < end; k++)
                            Add(c, s.Order[k], species, cam, planes, halfW, reach);
                }
        }

        /// <summary>the cells within <paramref name="m"/> of a point (pack m), first and last</summary>
        (int x0, int y0, int x1, int y1) Span(double x, double y, double m) =>
            ((int)Math.Floor((x - m - minX) / size), (int)Math.Floor((y - m - minY) / size),
                (int)Math.Floor((x + m - minX) / size), (int)Math.Floor((y + m - minY) / size));

        Task<Squares> Sorted((int, int) key, TreeCell c)
        {
            // a cell built again (another season's snow, another density) is another object
            if (squares.TryGetValue(key, out var held) && held.cell == c) return held.task;
            // the few round the camera are all that is ever read
            if (squares.Count >= 16) squares.Clear();
            var task = Task.Run(() => new Squares(c));
            squares[key] = (c, task);
            return task;
        }

        void Add(TreeCell c, int i, int species, Float3 cam, ReadOnlySpan<float> planes, float halfW, float reach)
        {
            if ((species >> c.Species[i] & 1) == 0) return;
            int r = i * PackReader.RecordFloats;
            var p = WorldFrame.Point(c.Records[r], c.Records[r + 1], c.Records[r + 2] - TreeGpu.Sunk);
            float dx = p.X - cam.X, dy = p.Y - cam.Y, dz = p.Z - cam.Z, d = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d >= reach) return;
            float w = c.Crown[i] * halfW + LeanPad, up = (c.Records[r + 3] * Top + Root) / 2, midY = p.Y - Root + up, inside = 0;
            for (int k = 0; k < planes.Length; k += 4)
            {
                float nx = planes[k], ny = planes[k + 1], nz = planes[k + 2];
                inside = Math.Min(inside, nx * p.X + ny * midY + nz * p.Z + planes[k + 3]
                    + (Math.Abs(nx) + Math.Abs(nz)) * w + Math.Abs(ny) * up);
            }
            if (inside <= -Soft) return;
            if (count == far.Length) { Array.Resize(ref far, count * 2); Array.Resize(ref share, count * 2); }
            far[count] = d;
            share[count++] = 1 + inside / Soft;
        }
    }
}
