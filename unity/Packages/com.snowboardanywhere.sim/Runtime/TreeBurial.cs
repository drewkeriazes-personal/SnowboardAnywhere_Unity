using System;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The trees standing in the settled snowpack. A pack tree's height is measured from the bare ground (lidar, snow off),
    /// and the terrain is the snow surface, so each tree sinks by the snowpack at its base and its low skirt goes under the
    /// snow: the glades open up as the season deepens. Nothing is deleted; a tree shorter than the pack ends under the
    /// surface. Only the settled part sinks the trees (the new snow is left out): a storm grows the new snow every frame,
    /// and following it would restage every tree cell in reach. One instance per settled snowpack: a reader holding a
    /// cell buried in another one rebuilds it.
    /// </summary>
    public sealed class TreeBurial
    {
        /// <summary>m either side the aspect is read over, as the shrubs read theirs</summary>
        const double AspectStep = 4;
        /// <summary>+- share of the depth a tree's spot drifts by, as the shrubs', and its hash salt (23 is the trees' thinning)</summary>
        const double Drift = 0.1;
        const int DriftSalt = 41;

        readonly PackReader _pack;

        /// <summary>the settled snowpack the trees sink into (the day's, with no new snow)</summary>
        public readonly SnowpackState Snow;

        /// <param name="pack">its heights give the aspect and its 10 m canopy grid the stand at each tree</param>
        /// <param name="day">the day's snowpack; its new snow is left out</param>
        public TreeBurial(PackReader pack, SnowpackState day)
        {
            _pack = pack;
            Snow = new SnowpackState { @base = day.@base, fresh = 0, sun = day.sun, @override = day.@override };
        }

        /// <summary>whether <paramref name="day"/> buries the trees as this does: the same snowpack but for its new snow</summary>
        public bool Matches(SnowpackState day) => day.@base == Snow.@base && day.sun == Snow.sun && day.@override == Snow.@override;

        /// <summary><paramref name="current"/> while it matches <paramref name="day"/>, else a new burial in it</summary>
        public static TreeBurial For(PackReader pack, TreeBurial current, SnowpackState day) =>
            current != null && current.Matches(day) ? current : new TreeBurial(pack, day);

        /// <summary>how far the tree at (x, y), base z on the bare ground, sinks (m): never negative, 0 for a NaN depth</summary>
        public double SinkAt(double x, double y, double z) => SinkAt(x, y, z, new double[2]);

        double SinkAt(double x, double y, double z, double[] aspect)
        {
            double depth;
            if (Snow.@override.HasValue) depth = Snow.@override.Value; // one depth everywhere: no drift
            else
            {
                const double e = AspectStep;
                double nx = -(_pack.AnyHeight(x + e, y) - _pack.AnyHeight(x - e, y)) / (2 * e);
                double ny = -(_pack.AnyHeight(x, y + e) - _pack.AnyHeight(x, y - e)) / (2 * e);
                double l = Geom2D.Length(nx, ny, 1);
                Snowpack.aspectOf(nx / l, ny / l, aspect);
                depth = Snowpack.snowpackDepth(Snow, z, aspect[0], aspect[1], _pack.CanopyAt(x, y))
                    * (1 - Drift + 2 * Drift * Hash.species01(x, y, DriftSalt));
            }
            return depth > 0 ? depth : 0;
        }

        /// <summary>
        /// Tree records (<see cref="PackReader.RecordFloats"/> each: x, y, z, h, ...) with every base sunk by its snowpack;
        /// <paramref name="records"/> itself, and no <paramref name="sinks"/>, when the snow sinks none of them. Otherwise
        /// <paramref name="sinks"/> holds each tree's sink (m).
        /// </summary>
        public float[] Bury(float[] records, out float[] sinks)
        {
            float[] buried = null;
            sinks = null;
            var aspect = new double[2];
            for (int i = 0, o = 0; o < records.Length; i++, o += PackReader.RecordFloats)
            {
                double s = SinkAt(records[o], records[o + 1], records[o + 2], aspect);
                if (s <= 0) continue;
                buried ??= (float[])records.Clone();
                sinks ??= new float[records.Length / PackReader.RecordFloats];
                buried[o + 2] = (float)(records[o + 2] - s);
                sinks[i] = (float)s;
            }
            return buried ?? records;
        }

        /// <summary><see cref="Bury(float[], out float[])"/> without the sinks</summary>
        public float[] Bury(float[] records) => Bury(records, out _);
    }
}
