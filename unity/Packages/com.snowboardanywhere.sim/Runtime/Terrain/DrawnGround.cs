using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// BUG-065: the mogul bumps as the terrain mesh draws them (TS game/src/terrain/drawnGround.ts). The finest chunks put
    /// the exact bump (<see cref="DemGround.bumpAt"/>) at their 1 m vertices and the triangles between them cut across the
    /// bumps, whose troughs are 2.5 to 5.6 m apart across the slope: the drawn snow sits up to 13 cm (16 deg) to 32 cm
    /// (32 deg) off the function the physics rides. Snow tracks and the board as drawn take this height so they sit on the
    /// drawn snow. Only the bumps are corrected; off a mogul field it is the ground height. Where the chunks are coarser
    /// than <see cref="DemGround.MOGUL_MAX_RES"/> no bumps are drawn. Each cell splits along its (i, j) to (i + 1, j + 1)
    /// diagonal like the chunk index. Not ported: TS's 64-vertex cache (a query is four bump evaluations) and the bridge
    /// deck test (no decks in the C# ground yet, U-29).
    /// </summary>
    public sealed class DrawnGround
    {
        readonly Func<double, double, double> bump, ground, chunkRes;
        readonly double ox, oy;

        /// <param name="bumpAt">the exact bump height at a point</param>
        /// <param name="groundHeight">the ground the physics rides (bumps included)</param>
        /// <param name="chunkRes">the vertex spacing of the finest chunk drawn at a point (TS finestChunkRes)</param>
        /// <param name="originX">the chunk grid's origin: every vertex sits at it plus whole multiples of its spacing</param>
        public DrawnGround(Func<double, double, double> bumpAt, Func<double, double, double> groundHeight, Func<double, double, double> chunkRes, double originX, double originY)
        {
            bump = bumpAt; ground = groundHeight; this.chunkRes = chunkRes; ox = originX; oy = originY;
        }

        /// <summary>a pack's ground, its grid from the far set's corner as the terrain's quadtree root (TS gridOrigin)</summary>
        public DrawnGround(DemGround g) : this(g.bumpAt, (x, y) => g.groundHeight(x, y), (x, y) => Exposure.finestChunkRes(g, x, y),
            (g.pack.Meta.Far ?? g.pack.Meta.Mid ?? g.pack.Meta.Fine).MinX, (g.pack.Meta.Far ?? g.pack.Meta.Mid ?? g.pack.Meta.Fine).MinY) { }

        /// <summary>drawn bump minus exact bump at a point (m): 0 off the mogul fields</summary>
        public double bumpError(double x, double y)
        {
            double exact = bump(x, y), res = chunkRes(x, y);
            if (res > DemGround.MOGUL_MAX_RES) return -exact; // drawn without bump geometry
            double fi = (x - ox) / res, fj = (y - oy) / res, i = Math.Floor(fi), j = Math.Floor(fj), tx = fi - i, ty = fj - j;
            double V(int di, int dj) => bump(ox + (i + di) * res, oy + (j + dj) * res);
            double a = V(0, 0), d = V(1, 1);
            double drawn = tx >= ty ? a * (1 - tx) + V(1, 0) * (tx - ty) + d * ty : a * (1 - ty) + V(0, 1) * (ty - tx) + d * tx;
            return drawn - exact;
        }

        /// <summary>the ground height with the bumps as drawn</summary>
        public double height(double x, double y) => ground(x, y) + bumpError(x, y);
    }
}
