using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// Where riders go, for the old tracks the terrain shader draws on skied snow (port of game/src/terrain/oldTracks.ts
    /// trackVertex and its inputs in Terrain.ts build). Each vertex of a chunk of <see cref="MaxRes"/> m or finer carries
    /// the travel direction (pack east, north), its length the coherence (1: everyone goes the same way, as on a cat track;
    /// short: directions spread, as in a bowl), and the density (0: nobody rides here). It comes from the pack's traffic
    /// layer, else from what the chunk knows: the groomed run's axis, a mogul field's fall line, or the 6 m fall line.
    /// Sampled at chunk build, so the shader reads no texture for it and the CPU does nothing per frame.
    ///
    /// Unlike TS, a chunk waits for its traffic tiles (<see cref="TilesIn"/>) instead of building with the fallback and
    /// rebuilding when they land, so the fallback is only used where the pack has no traffic tile.
    /// </summary>
    public sealed class TerrainTracks
    {
        /// <summary>chunks this fine or finer carry the tracks; they fade out by 70 m, inside the 1 to 4 m chunks</summary>
        public const double MaxRes = 4;
        /// <summary>the fallback's fall line: heights this far either side, so it follows the slope, not every 1 m bump</summary>
        const double FallReach = 6;
        /// <summary>fallback coherence along a groomed run's axis, and on the fall line once its slope reaches FallFull</summary>
        const double RunCoherence = 0.9, FallCoherence = 0.45;
        /// <summary>fallback fall line slopes (rise / run): no coherence on the flat, full from FallFull</summary>
        const double FallFlat = 0.03, FallFull = 0.15;
        /// <summary>fallback density on groomed and ungroomed snow: about half the slots hold a track</summary>
        const double GroomedDensity = 0.55, OffPisteDensity = 0.45;
        /// <summary>the mask's groomed weight above which snow counts as groomed</summary>
        const double Groomed = 0.02;
        /// <summary>the slope a run's axis counts as at least, so a groomer's axis holds on a flat cat track</summary>
        const double DirMinSlope = 0.1;

        readonly PackReader _pack;
        /// <summary>the heights the fall line reads: the 4 m chunks' sets, without the trench and bumps (TS height at 4 m)</summary>
        readonly HeightSet[] _fallSets;
        [ThreadStatic] static double[] _sample;

        public TerrainTracks(PackReader pack)
        {
            _pack = pack;
            _fallSets = ChunkMesh.SetsFor(pack, MaxRes);
        }

        /// <summary>
        /// Ask for the tiles a chunk's tracks read: traffic and dir under it with a bilinear border, and the fall line's
        /// heights 6 m out. True when all are in.
        /// </summary>
        public bool TilesIn(PackStream tiles, double minX, double minY, double size)
        {
            bool all = Need(tiles, _pack.Traffic, minX, minY, size) & Need(tiles, _pack.DirSet, minX, minY, size);
            foreach (var s in _fallSets)
            {
                double b = FallReach + s.Meta.Res * 2;
                all &= tiles.Request(s, minX - b, minY - b, minX + size + b, minY + size + b);
            }
            return all;
        }

        /// <summary>Ask for a mask set's tiles under the chunk with a bilinear border; true for a set the pack lacks.</summary>
        static bool Need(PackStream tiles, MaskSet m, double minX, double minY, double size)
        {
            if (m == null) return true;
            double b = m.Meta.Res * 2;
            return tiles.Request(m, minX - b, minY - b, minX + size + b, minY + size + b, m.Dir);
        }

        /// <summary>
        /// The vertex's tracks at (x, y): direction (pack east, north; length the coherence) and density. `groom` is the
        /// mask's groomed weight there; `mogul` the vertex's mogul input (<see cref="TerrainMoguls.Vertex"/>: x the
        /// amplitude, zw the field's downhill vector). Any thread.
        /// </summary>
        public Vector3 Vertex(double x, double y, double groom, Vector4 mogul)
        {
            var o = _sample ??= new double[4];
            var traffic = _pack.Traffic;
            if (traffic != null && traffic.Has(x, y))
            {
                traffic.SampleBilinear(x, y, o);
                return new Vector3((float)(o[0] * 2 - 1), (float)(o[1] * 2 - 1), (float)o[2]);
            }
            bool groomed = groom > Groomed;
            double fx, fy;
            bool runAxis = false;
            if (groomed && RunAxis(x, y, out fx, out fy)) runAxis = true;
            else if (!groomed && mogul.x > 0.01) { fx = mogul.z; fy = mogul.w; }
            else FallLine(x, y, out fx, out fy);
            return Fallback(fx, fy, runAxis, groomed);
        }

        /// <summary>
        /// TS trackVertex with no traffic: the direction (fx, fy, any length, downhill) scaled to the coherence, which is
        /// <see cref="RunCoherence"/> along a run's axis and grows with the fall line's slope elsewhere
        /// </summary>
        public static Vector3 Fallback(double fx, double fy, bool runAxis, bool groomed)
        {
            double l = Math.Sqrt(fx * fx + fy * fy);
            double t = Math.Min(1, Math.Max(0, (l - FallFlat) / (FallFull - FallFlat)));
            double c = l > 1e-6 ? (runAxis ? RunCoherence : FallCoherence * t * t * (3 - 2 * t)) / l : 0;
            return new Vector3((float)(fx * c), (float)(fy * c), (float)(groomed ? GroomedDensity : OffPisteDensity));
        }

        /// <summary>downhill from the heights 6 m either side (pack east, north; length the slope)</summary>
        void FallLine(double x, double y, out double fx, out double fy)
        {
            double z = _pack.Meta.ZMin;
            fx = -(ChunkMesh.Height(_fallSets, z, x + FallReach, y) - ChunkMesh.Height(_fallSets, z, x - FallReach, y)) / (2 * FallReach);
            fy = -(ChunkMesh.Height(_fallSets, z, x, y + FallReach) - ChunkMesh.Height(_fallSets, z, x, y - FallReach)) / (2 * FallReach);
        }

        /// <summary>
        /// The groomed run's axis from the pack's dir set (byte 1..255 an undirected angle over 0..pi; 0 none), turned to
        /// point downhill, its length the fall line's slope but at least <see cref="DirMinSlope"/>. False where there is none.
        /// </summary>
        bool RunAxis(double x, double y, out double fx, out double fy)
        {
            fx = fy = 0;
            var dir = _pack.DirSet;
            if (dir == null || !dir.Has(x, y)) return false;
            int b = (int)Math.Round(dir.Sample(x, y, _sample)[0] * 255);
            if (b <= 0) return false;
            FallLine(x, y, out double dx, out double dy);
            double th = (b - 1) / 254.0 * Math.PI;
            double ax = Math.Cos(th), ay = Math.Sin(th);
            if (ax * dx + ay * dy < 0) { ax = -ax; ay = -ay; }
            double l = Math.Max(Math.Sqrt(dx * dx + dy * dy), DirMinSlope);
            fx = ax * l; fy = ay * l;
            return true;
        }
    }
}
