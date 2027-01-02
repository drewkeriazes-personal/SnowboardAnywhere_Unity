using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// One lane of track drawn (TS world/Tracks.ts class Lane): the sections of a <see cref="TrackRing"/>, each a
    /// <see cref="TrackProfile"/> of P vertices across the travel, joined into a ribbon mesh in Unity world space.
    /// Submesh 0 is the whole ribbon (the MeshRenderer draws it); submeshes 1..Blocks are runs of <see cref="Block"/>
    /// sections, which the deformation pass draws only when they touch its window. Submeshes may not share indices, so
    /// the index buffer holds the ribbon twice, once for each use. Flush uploads what changed, once a frame.
    /// </summary>
    public sealed class TrackLane : ITrackLane, ISharedTrackLane, SnowDeform.ISource, IDisposable
    {
        const int Max = TrackRing.Max, Block = 250, Blocks = (Max + Block - 1) / Block;
        static readonly int P = TrackProfile.P;
        static readonly (float Sx, float Dx, float H, float A)[] Profile = TrackProfile.Vertices;
        const int SEC = 18;
        /// <summary>a groove in a pipe's hard, bluish wall: its snow against the hill's, and how much of the wall it hides</summary>
        static readonly Color PipeTone = new Color(0.9f, 0.94f, 0.98f, 0.7f);

        [StructLayout(LayoutKind.Sequential)]
        struct Vert { public Vector3 pos, nor; public Color col; public Vector4 spread, stamp, cut, up, ground; }
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 4),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public readonly Mesh mesh;
        readonly GameObject go;
        readonly Vert[] verts = new Vert[Max * P];
        /// <summary>the ribbon's indices, uploaded to both copies; 16 bits reach every vertex (Max * P is 48,000)</summary>
        readonly ushort[] idx = new ushort[Max * (P - 1) * 6];
        /// <summary>
        /// per section: centre x, y, z (world), across x, z, half width, depth, tilt, ridge, ridge side, polish,
        /// slope normal x, y, z, soft, berm, across y, 1 in a pipe
        /// </summary>
        readonly float[] sec = new float[Max * SEC];
        static readonly ushort[] NoQuads = new ushort[Max * (TrackProfile.P - 1) * 6];
        /// <summary>the sections drawn are those before this count of the ring's; the rest came later than the moment a replay shows</summary>
        long shownTo = long.MaxValue;
        readonly float[] ground = new float[Max * P];
        readonly TrackRing ring = new TrackRing();
        /// <summary>per block: world min x, min z, max x, max z (an empty block has min > max)</summary>
        readonly float[] bounds = new float[Blocks * 4];
        int vLo = int.MaxValue, vHi = -1, iLo = int.MaxValue, iHi = -1;
        readonly Material stamp;
        readonly Func<float, float, float> surface;

        /// <param name="surface">the snow height at a Unity (x, z), in Unity y</param>
        public TrackLane(string name, Material material, Material stampMaterial, Func<float, float, float> surface, Transform parent)
        {
            stamp = stampMaterial; this.surface = surface;
            for (int b = 0; b < Blocks; b++) { bounds[b * 4] = bounds[b * 4 + 1] = float.MaxValue; bounds[b * 4 + 2] = bounds[b * 4 + 3] = float.MinValue; }
            mesh = new Mesh { name = "board tracks", indexFormat = IndexFormat.UInt16 };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(verts.Length, Layout);
            mesh.SetIndexBufferParams(idx.Length * 2, IndexFormat.UInt16);
            mesh.SetVertexBufferData(verts, 0, 0, verts.Length, 0, Quiet);
            UploadIndices(idx, 0, idx.Length);
            mesh.subMeshCount = Blocks + 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, idx.Length), Quiet);
            int quads = Block * (P - 1) * 6;
            for (int b = 0; b < Blocks; b++)
            {
                int from = b * quads;
                mesh.SetSubMesh(b + 1, new SubMeshDescriptor(idx.Length + from, Math.Min(quads, idx.Length - from)), Quiet);
            }
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f); // drawn wherever it is (TS frustumCulled false)
            go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>sections laid and not yet overwritten</summary>
        public int Count => ring.Count;

        public void Gap() => ring.Gap();

        /// <summary>the ride recording's clock (s), which the sections laid next carry</summary>
        public double Now { set => ring.Now = value; }

        /// <summary>
        /// draw the lane as it was at `time` on the recording's clock; infinity: all of it. Only the uploaded quads change, so the
        /// whole lane comes back as it was
        /// </summary>
        public void ShowAt(double time)
        {
            long to = double.IsPositiveInfinity(time) ? long.MaxValue : ring.LaidBy(time);
            if (to == shownTo) return;
            Flush();
            long was = Math.Min(shownTo, ring.Laid), now = Math.Min(to, ring.Laid);
            shownTo = to;
            if (was == now) return;
            Slots(Math.Min(was, now), Math.Max(was, now), (start, count) => UploadIndices(now > was ? idx : NoQuads, start, count));
            SnowDeform.MarkDirty();
        }

        /// <summary>he went back to `time`: the track he cut after it is gone, and the next section starts a new one</summary>
        public void Undo(double time)
        {
            ShowAt(double.PositiveInfinity);
            long from = ring.LaidBy(time);
            if (from < ring.Laid)
            {
                Slots(from, ring.Laid, (start, count) =>
                {
                    Array.Clear(idx, start, count);
                    DirtyIdx(start, start + count);
                });
                SnowDeform.MarkDirty();
            }
            Flush(); // no step may run this frame to upload it, and the whole track would show for one
            ring.Undo(from, time);
        }

        /// <summary>the index ranges of the sections from count `from` up to `to`: two where they run over the ring's end</summary>
        static void Slots(long from, long to, Action<int, int> range)
        {
            int quads = (TrackProfile.P - 1) * 6, start = (int)(from % Max), n = (int)(to - from), first = Math.Min(n, Max - start);
            if (first > 0) range(start * quads, first * quads);
            if (n > first) range(0, (n - first) * quads);
        }

        /// <summary>lay a section: its pack centre and slope normal go to Unity space, the across vector's pack y is Unity z</summary>
        public void Add(in TrackSection t)
        {
            Vector3 c = WorldFrame.ToUnity(t.X, t.Y, t.Z), gn = WorldFrame.Dir(t.NormalX, t.NormalY, t.NormalZ);
            float ax = t.AcrossX, az = t.AcrossY, half = t.HalfWidth, tilt = t.Tilt, berm = t.Berm;
            int s = ring.Lay(t.Fill), o = s * SEC, orphan = ring.Orphaned;
            sec[o] = c.x; sec[o + 1] = c.y; sec[o + 2] = c.z; sec[o + 3] = ax; sec[o + 4] = az; sec[o + 5] = half;
            sec[o + 6] = t.Depth; sec[o + 7] = tilt; sec[o + 8] = t.Ridge; sec[o + 9] = t.RidgeSide; sec[o + 10] = t.Polish;
            sec[o + 11] = gn.x; sec[o + 12] = gn.y; sec[o + 13] = gn.z; sec[o + 14] = t.Soft; sec[o + 15] = berm;
            sec[o + 16] = t.AcrossZ; sec[o + 17] = t.InPipe ? 1 : 0;
            float lw = TrackProfile.Lip(berm);
            for (int k = 0; k < P; k++)
            {
                float off = TrackProfile.Offset(k, half, lw, tilt);
                ground[s * P + k] = t.InPipe ? c.y : surface(c.x + ax * off, c.z + az * off);
                verts[s * P + k].ground = new Vector4(0, t.InPipe ? -1 : t.Groomed, t.Canopy); // a pipe draws no ice
            }
            Shape(s);
            Bound(s);
            int q = s * (P - 1) * 6, joined = ring.Commit();
            if (joined >= 0)
            {
                int a = joined * P, b = s * P;
                for (int k = 0; k < P - 1; k++)
                {
                    int w = q + k * 6;
                    ushort a0 = (ushort)(a + k), a1 = (ushort)(a0 + 1), b0 = (ushort)(b + k), b1 = (ushort)(b0 + 1);
                    idx[w] = a0; idx[w + 1] = a1; idx[w + 2] = b0; idx[w + 3] = a1; idx[w + 4] = b1; idx[w + 5] = b0;
                }
            }
            else Array.Clear(idx, q, (P - 1) * 6);
            DirtyIdx(q, q + (P - 1) * 6);
            // the quads of the section that joined the one just overwritten would join this one: break them
            if (orphan >= 0)
            {
                int nq = orphan * (P - 1) * 6;
                Array.Clear(idx, nq, (P - 1) * 6);
                DirtyIdx(nq, nq + (P - 1) * 6);
            }
            // last: it may upload the lane, and a frame can be drawn before the rest of it is
            if (joined >= 0) Bulge(joined, s);
            SnowDeform.MarkDirty();
        }

        /// <summary>
        /// lay a section of one of several writers sharing this lane, after <paramref name="after"/> (what this returned
        /// for the writer's last section, or -1 to start a stroke); returns this section's count for the next call
        /// </summary>
        public long Add(in TrackSection t, long after)
        {
            ring.JoinAfter(after);
            Add(t);
            return ring.Laid - 1;
        }

        /// <summary>both sections of a new join carry how far the snow stands over the straight run between them</summary>
        void Bulge(int joined, int s)
        {
            if (sec[joined * SEC + 17] > 0 || sec[s * SEC + 17] > 0) return; // a pipe is not the ground's height
            float over = TrackProfile.Bulge(surface, Centre(joined), Centre(s));
            if (over <= 0) return;
            if (joined != s - 1) Flush(); // or the range uploaded runs from one to the other
            Raise(joined, over);
            Raise(s, over);
        }

        void Raise(int s, float over)
        {
            for (int v = s * P; v < s * P + P; v++) verts[v].ground.x = Math.Max(verts[v].ground.x, over);
            DirtyVerts(s * P, s * P + P);
        }

        (float X, float Y, float Z) Centre(int s) => (sec[s * SEC], sec[s * SEC + 1], sec[s * SEC + 2]);

        /// <summary>grow block b's bounds by section s (a fresh block starts empty)</summary>
        void Bound(int s)
        {
            int o = s / Block * 4;
            if (s % Block == 0) { bounds[o] = bounds[o + 1] = float.MaxValue; bounds[o + 2] = bounds[o + 3] = float.MinValue; }
            for (int k = 0; k < P; k++)
            {
                var p = verts[s * P + k].pos;
                bounds[o] = Math.Min(bounds[o], p.x); bounds[o + 1] = Math.Min(bounds[o + 1], p.z);
                bounds[o + 2] = Math.Max(bounds[o + 2], p.x); bounds[o + 3] = Math.Max(bounds[o + 3], p.z);
            }
        }

        /// <summary>write section s's vertices from its stored data and age</summary>
        void Shape(int s)
        {
            int o = s * SEC;
            float cx = sec[o], cz = sec[o + 2], ax = sec[o + 3], az = sec[o + 4], half = sec[o + 5], ay = sec[o + 16];
            bool pipe = sec[o + 17] > 0;
            var gn = new Vector3(sec[o + 11], sec[o + 12], sec[o + 13]);
            float ridgeSide = sec[o + 9], polish = sec[o + 10], soft = sec[o + 14], lw = TrackProfile.Lip(sec[o + 15]);
            // tilt -1..1, + the right-hand edge engaged: that side of the floor deepest with a near-vertical wall
            float tilt = sec[o + 7];
            float fill = ring.Fill(s);
            float depth = sec[o + 6] * fill, ridge = sec[o + 8] * fill;
            float ec = TrackProfile.EdgeCurve(Math.Abs(tilt));
            Span<float> xs = stackalloc float[P], ys = stackalloc float[P], hs = stackalloc float[P];
            for (int k = 0; k < P; k++)
            {
                var pr = Profile[k];
                float off = TrackProfile.Offset(k, half, lw, tilt), side = pr.Sx, e = side * tilt;
                float m = TrackProfile.SideMorph(side, tilt), eng = Math.Max(0, m), dis = Math.Max(0, -m);
                float h = pr.H;
                // floor: a wedge deep at the engaged edge that turns into a deep narrow slot as the carve commits
                if (h < 0) h = e > 0 ? -(1 + 0.85f * e * (1 - 0.5f * ec)) : -(1 + 0.85f * e * (1 - ec));
                // wall top: sharp and low on the engaged side, at the surface at the end of the base slant
                else if (pr.H > 0.1f && pr.H < 0.2f) h = pr.H * (1 - dis) * (1 - 0.7f * eng);
                // lip: bigger on the outside of the turn; a knife cut keeps only a small spray lip there
                else if (pr.H > 0.2f) h = pr.H * (1 - 0.6f * e) * (1 - 0.8f * eng) * (1 - 0.6f * dis);
                // pushed snow: a ridge on the downhill lip (a little on the other), half height at the wall top
                float rs = 0.25f + 0.75f * Math.Max(0, side * ridgeSide);
                float rh = pr.H > 0.2f ? ridge * rs : pr.H > 0.1f ? 0.5f * ridge * rs : 0;
                xs[k] = off; hs[k] = h * depth + rh; ys[k] = ground[s * P + k] + hs[k];
                ref var v = ref verts[s * P + k];
                v.pos = new Vector3(cx + ax * off, ys[k], cz + az * off);
                if (pipe) v.pos = new Vector3(cx + ax * off, sec[o + 1] + ay * off, cz + az * off) + gn * hs[k];
                v.spread = new Vector4(ax * side, ay * side, az * side, Math.Abs(off));
                // stamp: the floor packed (polished when scraped, less in soft snow), the wall top half, the lips loose
                float packed = (pr.H < 0 ? 0.6f + 0.4f * polish : pr.H < 0.2f ? 0.3f : 0) * (1 - 0.5f * soft) * Math.Min(1, fill * 3);
                // and the snow it worked over, whose groomed lines are gone
                float worked = pr.A > 0 ? Math.Min(1, fill * 3) : 0, reach = TrackProfile.WorkedReach(k, off);
                v.stamp = pipe ? new Vector4(0, 0, worked, reach) // the sag is a height map, which a wall is not
                    : new Vector4(hs[k], packed, worked, reach);
            }
            // normals from the profile slope across the track, tilted onto the slope (BUG-021); a carve's wall vertices take
            // the wall's own slope so a 1 cm wall still catches the light
            var aside = new Vector3(ax, ay, az);
            var ta = (aside - gn * Vector3.Dot(aside, gn)).normalized;
            for (int k = 0; k < P; k++)
            {
                int k0 = Math.Max(0, k - 1), k1 = Math.Min(P - 1, k + 1);
                float dx = xs[k1] - xs[k0], dy = ys[k1] - ys[k0];
                if (ec > 0 && k >= 2 && k <= 5)
                {
                    int w0 = k < 4 ? 2 : 4, w1 = w0 + 1;
                    float wx = xs[w1] - xs[w0], wy = ys[w1] - ys[w0];
                    float cl = Hyp(dx, dy), wl = Hyp(wx, wy);
                    dx = dx / cl * (1 - ec) + wx / wl * ec; dy = dy / cl * (1 - ec) + wy / wl * ec;
                }
                float len = Hyp(dx, dy);
                ref var v = ref verts[s * P + k];
                v.nor = ta * (-dy / len) + gn * (dx / len);
                // for the walls' own shadow: where across the cut this is, and the lips that stand over it
                v.cut = new Vector4(xs[k], half, Math.Max(hs[1], hs[2]), Math.Max(hs[P - 3], hs[P - 2]));
                v.up = new Vector4(gn.x, gn.y, gn.z, hs[k]);
                v.ground.w = -Math.Sign(tilt) * ec * TrackProfile.Slant;
                // the terrain's snow (the shader's _Snow), the polished floor a little brighter, a knife cut's slot darker
                bool floor = Profile[k].H < 0;
                float tone = floor ? 1 + 0.03f * polish : 0.98f;
                if (k >= 2 && k <= 5) tone *= 1 - 0.22f * ec;
                v.col = new Color(tone, tone, tone, Profile[k].A * Math.Min(1, fill * 3));
                if (pipe) v.col *= PipeTone;
            }
            DirtyVerts(s * P, s * P + P);
        }

        static float Hyp(float a, float b) { float l = (float)Math.Sqrt(a * a + b * b); return l > 0 ? l : 1; }

        void DirtyVerts(int lo, int hi) { vLo = Math.Min(vLo, lo); vHi = Math.Max(vHi, hi); }
        void DirtyIdx(int lo, int hi) { iLo = Math.Min(iLo, lo); iHi = Math.Max(iHi, hi); }

        /// <summary>
        /// Per frame: age every section by `aged` (dt times the fill rate) and re-shape the ring's next slice (TS re-shapes
        /// them all at once every 0.5 s, a hitch on a full ring). The slice is uploaded here so its range does not merge
        /// with the new section's.
        /// </summary>
        public void Tick(float aged)
        {
            if (!ring.Age(aged)) return;
            Flush();
            for (int n = ring.SliceSize; n > 0; n--)
            {
                int s = ring.NextToShape(out bool lapped);
                if (lapped) SnowDeform.MarkDirty();
                Shape(s);
            }
            Flush();
        }

        /// <summary>upload what changed since the last flush</summary>
        public void Flush()
        {
            if (vHi > vLo) mesh.SetVertexBufferData(verts, vLo, vLo, vHi - vLo, 0, Quiet);
            if (iHi > iLo) UploadIndices(idx, iLo, iHi - iLo);
            vLo = iLo = int.MaxValue; vHi = iHi = -1;
        }

        /// <summary>the range of `from` into the ribbon's copy and the blocks' copy</summary>
        void UploadIndices(ushort[] from, int start, int count)
        {
            mesh.SetIndexBufferData(from, start, start, count, Quiet);
            mesh.SetIndexBufferData(from, start, idx.Length + start, count, Quiet);
        }

        public void Clear()
        {
            Array.Clear(idx, 0, idx.Length);
            DirtyIdx(0, idx.Length);
            ring.Clear();
            shownTo = long.MaxValue;
            for (int b = 0; b < Blocks; b++) { bounds[b * 4] = float.MaxValue; bounds[b * 4 + 2] = float.MinValue; }
            SnowDeform.MarkDirty();
        }

        /// <summary>draw the blocks that touch the window with the stamp material (a metre of slack for the joining quad)</summary>
        public void Stamp(CommandBuffer cmd, Rect w)
        {
            if (ring.Count == 0) return;
            Flush();
            for (int b = 0; b < Blocks; b++)
            {
                int o = b * 4;
                if (bounds[o] > bounds[o + 2]) continue;
                if (bounds[o + 2] + 1 < w.xMin || bounds[o] - 1 > w.xMax || bounds[o + 3] + 1 < w.yMin || bounds[o + 1] - 1 > w.yMax) continue;
                cmd.DrawMesh(mesh, Matrix4x4.identity, stamp, b + 1);
            }
        }

        public void Dispose()
        {
            if (Application.isPlaying) { UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(mesh); }
            else { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}
