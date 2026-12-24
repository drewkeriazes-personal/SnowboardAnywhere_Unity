using System;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>Edge stitching between levels, and the heights of what is drawn.</summary>
    public sealed partial class TerrainQuadtree
    {
        static uint OwnStitch(int level)
        {
            uint k = 0;
            for (int s = 0; s < 8; s++) k |= (uint)level << (4 * s);
            return k;
        }

        /// <summary>the level of the drawn chunk holding (x, y), coarsest first; -1 where nothing is drawn</summary>
        int ShownLevelAt(double x, double y)
        {
            double gx = Math.Floor((x - _rootMinX) / _sizeAt[MaxLevel]), gy = Math.Floor((y - _rootMinY) / _sizeAt[MaxLevel]);
            if (gx < 0 || gy < 0 || gx >= 1L << MaxLevel || gy >= 1L << MaxLevel) return -1;
            int ix = (int)gx, iy = (int)gy, lo = 0, hi = MaxLevel;
            while (lo <= hi) // a binary search: above the drawn level the node is an ancestor of it, below it is nothing
            {
                int l = (lo + hi) >> 1;
                long k = Key(l, ix >> (MaxLevel - l), iy >> (MaxLevel - l));
                if (_shownKeys.Contains(k)) return l;
                if (_aboveShown.Contains(k)) lo = l + 1; else hi = l - 1;
            }
            return -1;
        }

        /// <summary>the coarsest drawn level touching the point (x, y), from the four quadrants around it</summary>
        int CoarsestAt(double x, double y)
        {
            int best = int.MaxValue;
            for (int q = 0; q < 4; q++)
            {
                int l = ShownLevelAt(x + ((q & 1) != 0 ? _eps : -_eps), y + ((q >> 1) != 0 ? _eps : -_eps));
                if (l >= 0 && l < best) best = l;
            }
            return best;
        }

        /// <summary>
        /// The height drawn at a point on chunk boundaries: the coarsest drawn chunk touching it decides. At one of its
        /// grid vertices, that chunk's own height; on one of its edges between two, the straight line between their drawn
        /// heights (which may sit on an even coarser chunk's edge).
        /// </summary>
        double DrawnHeight(double x, double y, int level)
        {
            double r = _sizeAt[level] / N;
            double gx = (x - _rootMinX) / r, gy = (y - _rootMinY) / r;
            bool ax = Math.Abs(gx - Math.Round(gx)) < 1e-9, ay = Math.Abs(gy - Math.Round(gy)) < 1e-9;
            if (ax && ay) return LevelHeight(level, x, y);
            if (ay)
            {
                double a = _rootMinX + Math.Floor(gx) * r, t = (x - a) / r;
                return Lerp(DrawnAt(a, y), DrawnAt(a + r, y), t);
            }
            if (ax)
            {
                double a = _rootMinY + Math.Floor(gy) * r, t = (y - a) / r;
                return Lerp(DrawnAt(x, a), DrawnAt(x, a + r), t);
            }
            return LevelHeight(level, x, y); // not on that chunk's grid lines: not a boundary point
        }

        double DrawnAt(double x, double y)
        {
            int l = CoarsestAt(x, y);
            return DrawnHeight(x, y, l == int.MaxValue ? MaxLevel : l);
        }

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>
        /// a chunk of this level's vertex height at a grid point: the DEM, the trench and bumps on chunks of 2 m and finer, the
        /// wells and the edits, where the mesh has the vertex (on a jump's crease beside it: <see cref="TerrainEdits.Snap"/>)
        /// </summary>
        double LevelHeight(int level, double x, double y)
        {
            double res = _sizeAt[level] / N;
            Edits?.Snap(res, ref x, ref y);
            return ChunkMesh.Height(_setsAt[level], Pack.Meta.ZMin, x, y) + Moguls.Delta(x, y, res)
                + (Wells != null ? Wells.Drawn.at(x, y) : 0) + (Edits != null ? Edits.At(x, y) + ChunkMesh.Lift(Edits, x, y, res) : 0);
        }

        /// <summary>the vertex of a level's grid point (x, y) at height `h`, as the mesh has it, relative to chunk `c`</summary>
        Float3 Place(TerrainChunk c, int level, double x, double y, double h)
        {
            Edits?.Snap(_sizeAt[level] / N, ref x, ref y);
            return new Float3((float)(x - c.MinX), (float)h, (float)(y - c.MinY));
        }

        /// <summary>
        /// Where a boundary point's vertex goes on the GPU: onto the nearest grid vertex of the coarsest drawn chunk
        /// touching it (and on from there if that vertex sits on an even coarser chunk's edge). A finer edge then runs
        /// along exactly the coarser chunk's edge segments, with the same end points, plus zero-area triangles; no
        /// T-junction is left for the rasteriser to leave a pinhole in.
        /// </summary>
        (double x, double y, int level) Snap(double x, double y, int level)
        {
            for (int guard = 0; guard <= MaxLevel; guard++)
            {
                double r = _sizeAt[level] / N;
                double gx = (x - _rootMinX) / r, gy = (y - _rootMinY) / r;
                bool ax = Math.Abs(gx - Math.Round(gx)) < 1e-9, ay = Math.Abs(gy - Math.Round(gy)) < 1e-9;
                if (ax && ay) break;
                if (!ax) x = _rootMinX + Math.Floor(gx + 0.5) * r;
                else y = _rootMinY + Math.Floor(gy + 0.5) * r;
                int l = CoarsestAt(x, y);
                if (l >= level) break;
                level = l;
            }
            return (x, y, level);
        }

        /// <summary>
        /// Move a chunk's edge vertices onto its coarser neighbours' edges. The key is the coarsest drawn level across each
        /// side (at its middle) and at each corner; when it changes, the perimeter and skirt are written again. On the GPU
        /// a stitched vertex snaps to a coarser vertex (<see cref="Snap"/>); for <see cref="SurfaceHeight"/> it keeps its
        /// grid place at the height of the coarser edge line there.
        /// </summary>
        void Stitch(TerrainChunk c)
        {
            double x0 = c.MinX, y0 = c.MinY, x1 = c.MinX + c.Size, y1 = c.MinY + c.Size, xm = x0 + c.Size / 2, ym = y0 + c.Size / 2;
            int cl = c.Level;
            int s = Own(ShownLevelAt(xm, y0 - _eps), cl), e = Own(ShownLevelAt(x1 + _eps, ym), cl);
            int n = Own(ShownLevelAt(xm, y1 + _eps), cl), w = Own(ShownLevelAt(x0 - _eps, ym), cl);
            int sw = Own(CoarsestAt(x0, y0), cl), se = Own(CoarsestAt(x1, y0), cl), ne = Own(CoarsestAt(x1, y1), cl), nw = Own(CoarsestAt(x0, y1), cl);
            uint key = (uint)(s | e << 4 | n << 8 | w << 12 | sw << 16 | se << 20 | ne << 24 | nw << 28);
            if (key == c.stitch) return;
            c.stitch = key;
            StitchesLastFrame++;

            _side[0] = s; _side[1] = e; _side[2] = n; _side[3] = w;
            _corner[0] = sw; _corner[1] = se; _corner[2] = ne; _corner[3] = nw;
            var g = c.gridH;
            for (int k = 0; k < Ring; k++)
            {
                var (i, j) = ChunkMesh.Perimeter(k);
                float h = g[j * ChunkMesh.GridSide + i];
                c.ring[k].Pos = Place(c, cl, c.MinX + i * c.Res, c.MinY + j * c.Res, h);
                c.ringH[k] = h;
            }
            for (int q = 0; q < 4; q++) if (_corner[q] < c.Level) StitchVertex(c, q * N, _corner[q]);
            for (int sd = 0; sd < 4; sd++)
            {
                int lv = _side[sd];
                if (lv >= c.Level) continue;
                int ratio = 1 << (c.Level - lv);
                if (ratio > N) { for (int t = 1; t < N; t++) StitchVertex(c, sd * N + t, lv); continue; }
                // the coarser chunk's vertices along this side fall on every ratio-th of ours; its ends are our corners,
                // stitched above. Ours between them sit on the line between two (SurfaceHeight) and snap to the nearer.
                int ends = N / ratio, k0 = sd * N, k1 = (sd + 1) * N % Ring;
                _sideH[0] = c.ringH[k0]; _sideP[0] = c.ring[k0].Pos;
                _sideH[ends] = c.ringH[k1]; _sideP[ends] = c.ring[k1].Pos;
                for (int p = 1; p < ends; p++)
                {
                    var (i, j) = ChunkMesh.Perimeter(k0 + p * ratio);
                    double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
                    _sideH[p] = LevelHeight(lv, x, y);
                    _sideP[p] = Place(c, lv, x, y, _sideH[p]);
                }
                for (int t = 1; t < N; t++)
                {
                    int a = t / ratio, m = t % ratio;
                    c.ringH[k0 + t] = (float)Lerp(_sideH[a], _sideH[Math.Min(ends, a + 1)], (double)m / ratio);
                    c.ring[k0 + t].Pos = _sideP[2 * m >= ratio ? a + 1 : a];
                }
            }
            float skirt = ChunkMesh.Skirt(c.Res);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < Ring; k++)
            {
                var p = c.ring[k].Pos;
                c.ring[Ring + k].Pos = new Float3(p.X, p.Y - skirt, p.Z);
                lo = Math.Min(lo, p.Y); hi = Math.Max(hi, p.Y);
            }
            _host.WriteEdge(c, lo - skirt, hi);
        }

        // nothing drawn there (-1, int.MaxValue) or a finer chunk: the chunk's own level, so its own heights
        static int Own(int l, int level) => l < 0 || l > level ? level : l;

        readonly int[] _side = new int[4], _corner = new int[4];
        readonly double[] _sideH = new double[N + 1];
        readonly Float3[] _sideP = new Float3[N + 1];

        /// <summary>one perimeter vertex onto the coarsest drawn chunk at level lv touching it</summary>
        void StitchVertex(TerrainChunk c, int k, int lv)
        {
            var (i, j) = ChunkMesh.Perimeter(k);
            double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
            c.ringH[k] = (float)DrawnHeight(x, y, lv);
            var (sx, sy, sl) = Snap(x, y, lv);
            c.ring[k].Pos = Place(c, sl, sx, sy, LevelHeight(sl, sx, sy));
        }

        // --- queries ---

        /// <summary>
        /// The height of the drawn surface at pack (x, y), on its triangles and stitched edges: for things laid on the
        /// terrain (roads and piste overlay, tracks) so they meet what is drawn. NaN where nothing is drawn.
        /// </summary>
        public double SurfaceHeight(double x, double y)
        {
            int l = ShownLevelAt(x, y);
            if (l < 0) return double.NaN;
            double s = _sizeAt[l];
            var c = Get(l, (int)Math.Floor((x - _rootMinX) / s), (int)Math.Floor((y - _rootMinY) / s));
            return c == null ? double.NaN : SurfaceOf(c, x, y);
        }

        /// <summary>the height of one chunk's triangles at (x, y), clamped to the chunk</summary>
        public static double SurfaceOf(TerrainChunk c, double x, double y)
        {
            double fx = Math.Max(0, Math.Min(N, (x - c.MinX) / c.Res)), fy = Math.Max(0, Math.Min(N, (y - c.MinY) / c.Res));
            int i = Math.Min(N - 1, (int)fx), j = Math.Min(N - 1, (int)fy);
            double u = fx - i, v = fy - j;
            double a = VertexHeight(c, i, j), b = VertexHeight(c, i + 1, j), cc = VertexHeight(c, i, j + 1), d = VertexHeight(c, i + 1, j + 1);
            // the quad's diagonal runs from (i, j) to (i + 1, j + 1)
            return u >= v ? a + (b - a) * u + (d - b) * v : a + (cc - a) * v + (d - cc) * u;
        }

        static double VertexHeight(TerrainChunk c, int i, int j)
        {
            int vi = ChunkMesh.Vi(i, j);
            return vi < Ring ? c.ringH[vi] : c.gridH[j * ChunkMesh.GridSide + i];
        }

        /// <summary>
        /// CPU seam check over what is drawn now: every drawn chunk's perimeter (vertices and midpoints) against the
        /// drawn chunk across it. The largest height step in metres, and how many points step more than 1 mm.
        /// </summary>
        public (double worst, int over, int points) SeamCheck()
        {
            double worst = 0; int over = 0, points = 0;
            foreach (var c in _shown)
                for (int k = 0; k < Ring; k++)
                {
                    var (i, j) = ChunkMesh.Perimeter(k);
                    var (i2, j2) = ChunkMesh.Perimeter((k + 1) % Ring);
                    for (int m = 0; m < 2; m++)
                    {
                        double x = c.MinX + (m == 0 ? i : (i + i2) * 0.5) * c.Res, y = c.MinY + (m == 0 ? j : (j + j2) * 0.5) * c.Res;
                        int sideIdx = k / N;
                        double ox = sideIdx == 1 ? _eps : sideIdx == 3 ? -_eps : 0, oy = sideIdx == 0 ? -_eps : sideIdx == 2 ? _eps : 0;
                        int l = ShownLevelAt(x + ox, y + oy);
                        if (l < 0) continue;
                        double s = _sizeAt[l];
                        var a = Get(l, (int)Math.Floor((x + ox - _rootMinX) / s), (int)Math.Floor((y + oy - _rootMinY) / s));
                        if (a == null || a == c) continue;
                        double diff = Math.Abs(SurfaceOf(c, x, y) - SurfaceOf(a, x, y));
                        points++;
                        if (diff > 1e-3) over++;
                        worst = Math.Max(worst, diff);
                    }
                }
            return (worst, over, points);
        }
    }
}
