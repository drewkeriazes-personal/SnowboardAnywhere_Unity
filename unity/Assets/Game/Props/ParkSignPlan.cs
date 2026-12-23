using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a jump's sign: where it stands (pack metres), and the line it is in, for the row of jumps on it</summary>
    public sealed class ParkSign
    {
        public JumpShape Jump;
        public IReadOnlyList<JumpShape> Line;
        /// <summary>which of the line's jumps it is for</summary>
        public int At;
        public double X, Y;
    }

    /// <summary>
    /// Where the jumps' signs stand: where a rider still sets his speed. Just down from where he starts for the jump
    /// (<see cref="JumpLine.DropIn"/>), to read before he goes, or beside the end of the jump above when that is nearer, to read
    /// coming down on its landing with the whole gap still ahead; beside the landing itself where
    /// the gap is too short to act in. Clear of the line, of every feature's snow and way in and out,
    /// and of the park's entrance. Left of the line; right where the left has no room.
    /// </summary>
    public static class ParkSignPlan
    {
        /// <summary>the board (m)</summary>
        public const double Width = 2.6, Height = 1.95;
        /// <summary>how far down from a jump's start its sign stands (m): the chase camera, behind him, reads it from about 20 m</summary>
        public const double DownFromStart = 14;
        /// <summary>the room between a board's near edge and a rider's line down the middle (m)</summary>
        public const double Beside = 3.5;
        /// <summary>the time left to act in from a sign to the lip (s), where the landing above leaves room for it</summary>
        public const double ToAct = 1.5;
        /// <summary>the furthest out a board's middle stands (m), and how far up or down the line it may give way</summary>
        const double Furthest = 18, Give = 9;
        /// <summary>the right side is taken when it is this much nearer (m)</summary>
        const double Right = 1;
        /// <summary>kept free round built snow, past a run-out, and round a rail's way in (m)</summary>
        const double SnowClear = 1, RunOut = 8, JibLead = 10, JibAside = 3;
        /// <summary>kept free round a park's entrance: along the way in, and past its posts for the board beside it (m)</summary>
        const double GateAlong = 4, GateAside = 5;

        /// <summary>a sign for each jump of `lines`; `left` counts the jumps with no place for one</summary>
        public static List<ParkSign> Plan(IReadOnlyList<IReadOnlyList<JumpShape>> lines, IReadOnlyList<JibShape> jibs,
            IReadOnlyList<PipeSnow> pipes, IReadOnlyList<ParkEdge> parks, out int left)
        {
            var jumps = lines.SelectMany(l => l).ToList();
            var signs = new List<ParkSign>();
            left = 0;
            foreach (var line in lines)
                for (int i = 0; i < line.Count; i++)
                {
                    double down = From(line[i], i > 0 ? line[i - 1] : null);
                    if (Place(line[i], down, (x, y) => Free(x, y, jumps, jibs, pipes, parks, signs)) is ParkSign sign)
                    {
                        sign.Line = line; sign.At = i;
                        signs.Add(sign);
                    }
                    else left++;
                }
            return signs;
        }

        /// <summary>where along `jump`'s line its sign belongs: metres from its run-in, negative up the hill</summary>
        public static double From(JumpShape jump, JumpShape above)
        {
            double start = DownFromStart - JumpLine.DropIn(jump.Size);
            if (above == null) return start;
            above.LaneEnd(out double x, out double y);
            jump.Local(x, y, out double end, out _);
            double act = jump.LipS - ToAct * jump.FlowSpeed, landing = end - (above.EndS - above.LandingS);
            double by = act < end ? Math.Max(act, landing) : end; // false for a jump built for no run-in
            return Math.Max(start, Math.Min(by, -1));
        }

        static ParkSign Place(JumpShape jump, double down, Func<double, double, bool> free)
        {
            ParkSign best = null;
            double least = double.PositiveInfinity;
            for (double s = down - Give; s <= Math.Min(down + Give, -1); s += 1.5)
                foreach (int side in new[] { -1, 1 })
                    for (double off = Beside + Width / 2; off <= Furthest; off += 0.5)
                    {
                        double cost = off + Math.Abs(s - down) + (side > 0 ? Right : 0);
                        if (cost >= least) break;
                        jump.Point(s, side * off, out double x, out double y);
                        jump.Point(s, side * (off - Width / 2), out double nx, out double ny);
                        jump.Point(s, side * (off + Width / 2), out double fx, out double fy);
                        if (!(free(x, y) && free(nx, ny) && free(fx, fy))) continue;
                        least = cost;
                        best = new ParkSign { Jump = jump, X = x, Y = y };
                        break;
                    }
            return best;
        }

        static bool Free(double x, double y, List<JumpShape> jumps, IReadOnlyList<JibShape> jibs, IReadOnlyList<PipeSnow> pipes,
            IReadOnlyList<ParkEdge> parks, List<ParkSign> signs)
        {
            foreach (var j in jumps)
            {
                j.Local(x, y, out double s, out double t);
                double off = Math.Abs(t);
                if (s > -j.LaneLead && s < 0 && off < Beside) return false; // the way in to it, and the way across from the one above
                if (s >= 0 && s < j.EndS + RunOut && off < j.Spec.LandingWidth / 2 + SnowClear) return false;
                if (ParkEdge.OnSnow(j, x, y, SnowClear)) return false;
            }
            foreach (var j in jibs)
            {
                j.Local(x, y, out double s, out double t);
                if (s > -JibLead && s < j.PlanLength + JibLead && Math.Abs(t) < JibAside) return false;
                if (ParkEdge.OnSnow(j, x, y, SnowClear)) return false;
            }
            foreach (var p in parks)
            {
                double dx = x - p.GateX, dy = y - p.GateY, ux = Math.Sin(p.GateHeading), uy = Math.Cos(p.GateHeading);
                if (Math.Abs(dx * ux + dy * uy) < GateAlong && Math.Abs(dx * uy - dy * ux) < ParkEdge.GateHalf + GateAside) return false;
                foreach (var f in p.Spans)
                    if (Geom2D.SegDist(x, y, f.X0, f.Y0, f.X1, f.Y1) < SnowClear) return false;
            }
            foreach (var sign in signs)
                if (Geom2D.Length(sign.X - x, sign.Y - y) < Width) return false;
            return !pipes.Any(p => p.Covers(x, y));
        }
    }
}
