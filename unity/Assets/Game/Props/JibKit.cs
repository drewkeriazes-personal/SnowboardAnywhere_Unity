using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The park's rails and boxes in real materials, built from their <see cref="JibShape"/> so the drawn top is the one the
    /// board grinds: the paint each one gets, and its mesh (<see cref="RailKit"/>, <see cref="BoxKit"/>).
    /// </summary>
    public static class JibKit
    {
        /// <summary>park paint as the photos show it, toned down as one so nothing pulls the eye off the snow</summary>
        public static readonly string[] RailPaint = { "#af2c30", "#d2a12a", "#cb5a26", "#325aa8" };
        public static readonly string[] PanelPaint = { "#2a6099", "#a23430", "#3683b0" };
        /// <summary>bare weathered steel, or red</summary>
        public static readonly string[] TubePaint = { "#675a50", "#953430" };

        /// <summary>where a jib's mesh has its origin: its uphill end's top, in pack metres</summary>
        public static (double x, double y, double z) Origin(JibShape j) => (j.X, j.Y, j.TopAt(0, out _));

        public static BuiltMesh Build(JibShape j, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            var f = new JibFrame(j);
            var paint = Coat.Of(Surface.WornPaint, Paint(j), true);
            if (j.Type == JibType.Box) BoxKit.Build(m, f, paint); else RailKit.Build(m, f, paint);
            return m;
        }

        /// <summary>a paint picked from the feature's place, so a park's colours stay put from run to run</summary>
        static string Paint(JibShape j)
        {
            var from = j.Type == JibType.Box ? PanelPaint : j.Top == RailTop.Tube ? TubePaint : RailPaint;
            return from[(int)((uint)(long)(Math.Floor(j.X) * 73856093 + Math.Floor(j.Y) * 19349663) % (uint)from.Length)];
        }

        /// <summary>a smooth uneven 0 to 1 along a jib, the same every run</summary>
        internal static double Rough(double s) => 0.5 + 0.25 * Math.Sin(7.3 * s) + 0.25 * Math.Sin(17.9 * s + 1.7);
    }

    /// <summary>points of a jib in its mesh's own space (Unity's axes), by plan distance along it</summary>
    sealed class JibFrame
    {
        public readonly JibShape Jib;
        public readonly Float3 Right;
        readonly (double x, double y, double z) _origin;

        public JibFrame(JibShape j)
        {
            Jib = j;
            _origin = JibKit.Origin(j);
            Right = (At(0, 1, 0) - At(0, 0, 0)).Normalized;
        }

        public double End => Jib.PlanLength;

        double Clamp(double s) => Math.Max(0, Math.Min(End, s));

        /// <summary>the point `t` m right of the line at plan distance `s`, `dz` m over the top there</summary>
        public Float3 At(double s, double t, double dz)
        {
            Jib.Point(s, t, out double x, out double y);
            return new Float3((float)(x - _origin.x), (float)(Jib.TopAt(Clamp(s), out _) + dz - _origin.z), (float)(y - _origin.y));
        }

        /// <summary>the way down the top at `s`</summary>
        public Float3 Forward(double s) => (At(Math.Min(End, s + 0.05), 0, 0) - At(Math.Max(0, s - 0.05), 0, 0)).Normalized;

        /// <summary>the top's height over the snow under it</summary>
        public double Stand(double s) => Jib.StandAt(Clamp(s));

        /// <summary>the plan distances to sweep at: every kink, and every 25 cm between for the stand's rise, or `every`; a far
        /// version keeps those that show</summary>
        public IReadOnlyList<double> Samples(BuiltMesh m, double every = 0.25)
        {
            var s = new List<double> { End };
            for (double d = 0; d < End; d += every) s.Add(d);
            foreach (double b in Jib.Breaks) s.Add(b);
            s.Sort();
            for (int i = s.Count - 1; i > 0; i--) if (s[i] - s[i - 1] < 1e-3) s.RemoveAt(i);
            return m.Thinned(s, d => At(d, 0, 0));
        }
    }
}
