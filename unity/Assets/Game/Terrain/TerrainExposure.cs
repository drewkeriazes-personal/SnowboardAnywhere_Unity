using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The rock terms that need the heights round a vertex (port of game/src/terrain/exposure.ts, as Terrain.ts build
    /// calls it): the wind-scoured ridge and the talus apron, worked out at chunk build and carried per vertex, since a
    /// pixel cannot read heights 12 to 15 m away. The formulas are the rider's (<see cref="Exposure"/>), so the snow the
    /// terrain draws as rock is the rock the rider grips. Steep faces stay per pixel in the shader; the scour goes out
    /// before its forest gate, which the shader applies with the forest it draws. The same heights say how much of a cliff
    /// the ground is (<see cref="RockSnow.Cliff"/>); what the season's snow hides is worked out per pixel, so no chunk is
    /// built again for it.
    /// </summary>
    public sealed class TerrainExposure
    {
        /// <summary>the coarsest heights the tests read: TS height at max(res, 4), without the trench and bumps</summary>
        const double AuxRes = DemGround.MOGUL_MAX_RES * 2;

        readonly PackReader _pack;
        readonly HeightSet[] _auxSets;
        [ThreadStatic] static double[] _cover;

        public TerrainExposure(PackReader pack)
        {
            _pack = pack;
            _auxSets = ChunkMesh.SetsFor(pack, AuxRes);
        }

        /// <summary>how far past a chunk of spacing `res` its tests read heights, m (0: the chunk's own border will do)</summary>
        public static double Reach(double res) =>
            res >= Exposure.RIDGE_D ? 0 : Math.Max(Exposure.RIDGE_D, res <= Exposure.TalusMaxRes ? Exposure.TalusReach : 0);

        /// <summary>
        /// The vertex's terms at (x, y): r the scour (before the forest gate), g the talus apron, as bytes. `h` the bare
        /// height there (no bumps or wells), `nxp, nyp` the bare normal's x and y from central differences `res` apart,
        /// `sets` the chunk's height sets, `around` the mean of the four grid neighbours (read on chunks of
        /// <see cref="Exposure.RIDGE_D"/> m and coarser, where they are the ridge test's points). `maskRock` and `maskForest` the
        /// mask's rock and canopy under the vertex (forest NaN on chunks without the mask: the cover's); `rock` gets the
        /// exposure's rock weight for the mogul field, on bare ground, and `cliff` how much of a cliff it is. Any thread.
        /// </summary>
        public Rgba32 Vertex(HeightSet[] sets, double x, double y, double h, double nxp, double nyp, double res, double around,
            double maskRock, double maskForest, out double rock, out double cliff)
        {
            var aux = res < AuxRes ? _auxSets : sets;
            double z = _pack.Meta.ZMin;
            double slope = Math.Acos(1 / Math.Sqrt(nxp * nxp + nyp * nyp + 1));
            double steep = Exposure.Steep(slope, res);
            double d = Math.Max(Exposure.RIDGE_D, res);
            double across = slope; // a coarse chunk's own slope is read as far out
            if (res < Exposure.RIDGE_D)
            {
                double e = ChunkMesh.Height(aux, z, x + d, y), w = ChunkMesh.Height(aux, z, x - d, y);
                double n = ChunkMesh.Height(aux, z, x, y + d), s = ChunkMesh.Height(aux, z, x, y - d);
                around = 0.25 * (e + w + n + s);
                across = Exposure.Across(e, w, n, s, d);
            }
            cliff = RockSnow.Cliff(across, d);
            double scour = Exposure.Scour(h, h - around, d);
            // the forest only gates the scour: the cover is sampled only where there is some
            double fo = scour <= 0 ? 0 : double.IsNaN(maskForest) ? CoverForest(x, y) : maskForest;
            rock = Exposure.Rock(maskRock, steep, scour, fo);
            double talus = 0;
            if (res <= Exposure.TalusMaxRes && slope > Exposure.TalusMinSlope)
            {
                double gl = Math.Sqrt(nxp * nxp + nyp * nyp), du = Exposure.TalusReach;
                talus = Exposure.Talus(ChunkMesh.Height(aux, z, x - nxp / gl * du, y - nyp / gl * du) - h, steep);
            }
            return new Rgba32(ChunkMesh.Unorm8(scour), ChunkMesh.Unorm8(talus), 0, 0);
        }

        /// <summary>
        /// The cover levels' forest at (x, y), for chunks without the mask: TS's blend into its procedural forest, which
        /// Unity does not draw (the shader's coarse forest is the same product), so 0 where no level has data
        /// </summary>
        double CoverForest(double x, double y)
        {
            var c = _pack.Cover;
            if (c == null) return 0;
            var o = _cover ??= new double[4];
            double w = c.Sample(x, y, o);
            return o[0] * w;
        }
    }
}
