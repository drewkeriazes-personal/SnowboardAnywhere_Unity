using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-438 (U-49): one lane of track (TS world/Tracks.ts class Lane): a ring of <see cref="Max"/> cross-sections laid
    /// every 0.5 m, each a profile of <see cref="P"/> vertices across the travel direction, joined into a ribbon mesh in
    /// Unity world space. Old sections fill back in over <see cref="Fade"/> seconds. Submesh 0 is the whole ribbon (the
    /// MeshRenderer draws it); submeshes 1..Blocks are runs of <see cref="Block"/> sections over the same indices, which the
    /// deformation pass draws only when they touch its window. The vertex streams are uploaded once a frame by Flush.
    /// </summary>
    public sealed class TrackLane : SnowDeform.ISource, IDisposable
    {
        public const int Max = 6000, Block = 250, Blocks = (Max + Block - 1) / Block;
        /// <summary>s until the snow has filled a track back in in clear weather</summary>
        public const float Fade = 600;
        /// <summary>FEAT-109: a knife cut is about 1 cm wide</summary>
        public const float MinHalf = 0.005f;
        const float Slant = 0.06f;

        /// <summary>the cross-section: across offset sx * half + dx (m), height in units of the depth, alpha</summary>
        static readonly (float sx, float dx, float h, float a)[] Profile =
        {
            (-1, -0.09f, 0, 0),       // outer edge, blends into the snow
            (-1, -0.04f, 0.35f, 0.45f), // berm lip (feathered, BUG-021)
            (-1, 0, 0.15f, 1),        // wall top
            (-1, 0.025f, -1, 1),      // floor edge
            (1, -0.025f, -1, 1),
            (1, 0, 0.15f, 1),
            (1, 0.04f, 0.35f, 0.45f),
            (1, 0.09f, 0, 0),
        };
        public static readonly int P = Profile.Length;
        const int SEC = 16;

        [StructLayout(LayoutKind.Sequential)]
        struct Vert { public Vector3 pos, nor; public Color col; public Vector4 spread; public Vector2 stamp; }
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position),
            new VertexAttributeDescriptor(VertexAttribute.Normal),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 2),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public readonly Mesh mesh;
        readonly GameObject go;
        readonly Vert[] verts = new Vert[Max * P];
        readonly int[] idx = new int[Max * (P - 1) * 6];
        /// <summary>per section: centre x, y, z (world), across x, z, half width, depth, tilt, ridge, ridge side, polish, slope normal x, y, z, soft, berm</summary>
        readonly float[] sec = new float[Max * SEC];
        readonly float[] ground = new float[Max * P];
        readonly float[] age = new float[Max];
        /// <summary>per block: world min x, min z, max x, max z (an empty block has min > max)</summary>
        readonly float[] bounds = new float[Blocks * 4];
        const int Slices = 30;
        int head, count, lastSlot = -1, cursor;
        int vLo = int.MaxValue, vHi = -1, iLo = int.MaxValue, iHi = -1;
        readonly Material stamp;

        public TrackLane(string name, Material material, Material stampMaterial, Transform parent)
        {
            stamp = stampMaterial;
            for (int i = 0; i < Max; i++) age[i] = 1e9f;
            for (int b = 0; b < Blocks; b++) { bounds[b * 4] = bounds[b * 4 + 1] = float.MaxValue; bounds[b * 4 + 2] = bounds[b * 4 + 3] = float.MinValue; }
            mesh = new Mesh { name = "board tracks", indexFormat = IndexFormat.UInt32 };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(verts.Length, Layout);
            mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt32);
            mesh.SetVertexBufferData(verts, 0, 0, verts.Length, 0, Quiet);
            mesh.SetIndexBufferData(idx, 0, 0, idx.Length, Quiet);
            mesh.subMeshCount = Blocks + 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, idx.Length), Quiet);
            int quads = Block * (P - 1) * 6;
            for (int b = 0; b < Blocks; b++) mesh.SetSubMesh(b + 1, new SubMeshDescriptor(b * quads, Math.Min(quads, idx.Length - b * quads)), Quiet);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f); // drawn wherever it is (TS frustumCulled false)
            go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>sections laid and not yet overwritten</summary>
        public int Count => count;

        /// <summary>the next section starts a new stroke</summary>
        public void Gap() => lastSlot = -1;

        static float Lip(float polish) => 1 + 2.5f * polish;
        /// <summary>0..1 how far the groove has collapsed from a trench into the knife cut of a committed carve (FEAT-109)</summary>
        public static float EdgeCurve(float edge) { float t = Mathf.Clamp01((edge - 0.15f) / 0.65f); return t * t * (3 - 2 * t); }
        static float SideMorph(float side, float tilt) => side * Math.Sign(tilt) * EdgeCurve(Math.Abs(tilt));

        /// <summary>across offset of profile vertex k: the floor inset shrinks with the width, the base side slides out along the slant</summary>
        public static float ProfileOff(int k, float half, float lw, float tilt)
        {
            var pr = Profile[k];
            if (pr.h < 0) return pr.sx * Math.Max(0, half - Math.Min(0.025f, 0.45f * half));
            float dis = Math.Max(0, -SideMorph(pr.sx, tilt));
            return pr.sx * (half + dis * Slant) + pr.dx * (Math.Abs(pr.dx) > 0.03f ? lw : 1);
        }

        /// <summary>
        /// Add a section: centre (world, on the snow), unit across vector (ax, az), half width, depth (m), edge tilt -1..1,
        /// `surface(x, z)` the snow height (world). Scraping: ridge (m) of pushed snow, ridgeSide -1..1 (+ the right lip),
        /// polish 0..1; fill &lt; 1 starts part filled in (a rock edge, BUG-043); gn the slope normal (world); soft 0..1
        /// (FEAT-044, packs the floor less); berm 0..1 (FEAT-134, how far the lips spread).
        /// </summary>
        public void Add(Vector3 c, float ax, float az, float half, float depth, float tilt, Func<float, float, float> surface,
            float ridge, float ridgeSide, float polish, float fill, Vector3 gn, float soft, float berm)
        {
            int s = head, o = s * SEC;
            sec[o] = c.x; sec[o + 1] = c.y; sec[o + 2] = c.z; sec[o + 3] = ax; sec[o + 4] = az; sec[o + 5] = half; sec[o + 6] = depth; sec[o + 7] = tilt;
            sec[o + 8] = ridge; sec[o + 9] = ridgeSide; sec[o + 10] = polish; sec[o + 11] = gn.x; sec[o + 12] = gn.y; sec[o + 13] = gn.z; sec[o + 14] = soft; sec[o + 15] = berm;
            age[s] = Fade * (1 - fill);
            float lw = Lip(berm);
            for (int k = 0; k < P; k++)
            {
                float off = ProfileOff(k, half, lw, tilt);
                ground[s * P + k] = surface(c.x + ax * off, c.z + az * off);
            }
            Shape(s);
            Bound(s);
            int q = s * (P - 1) * 6;
            if (lastSlot >= 0)
            {
                int a = lastSlot * P, b = s * P;
                for (int k = 0; k < P - 1; k++)
                {
                    int w = q + k * 6;
                    idx[w] = a + k; idx[w + 1] = a + k + 1; idx[w + 2] = b + k; idx[w + 3] = a + k + 1; idx[w + 4] = b + k + 1; idx[w + 5] = b + k;
                }
            }
            else Array.Clear(idx, q, (P - 1) * 6);
            // the quads at the next slot joined the section just overwritten: break them
            int nq = (s + 1) % Max * (P - 1) * 6;
            Array.Clear(idx, nq, (P - 1) * 6);
            DirtyIdx(q, q + (P - 1) * 6); DirtyIdx(nq, nq + (P - 1) * 6);
            lastSlot = s;
            head = (s + 1) % Max;
            count = Math.Min(Max, count + 1);
            SnowDeform.MarkDirty();
        }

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
            float cx = sec[o], cz = sec[o + 2], ax = sec[o + 3], az = sec[o + 4], half = sec[o + 5];
            float ridgeSide = sec[o + 9], polish = sec[o + 10], soft = sec[o + 14], lw = Lip(sec[o + 15]);
            // tilt -1..1, + the right-hand edge engaged: that side of the floor deepest with a near-vertical wall
            float tilt = sec[o + 7];
            float ringAge = (float)((head - s + Max) % Max) / Max;
            float fill = Math.Max(0, 1 - age[s] / Fade) * (1 - ringAge * ringAge);
            float depth = sec[o + 6] * fill, ridge = sec[o + 8] * fill;
            float ec = EdgeCurve(Math.Abs(tilt));
            Span<float> xs = stackalloc float[P], ys = stackalloc float[P];
            for (int k = 0; k < P; k++)
            {
                var pr = Profile[k];
                float off = ProfileOff(k, half, lw, tilt), side = pr.sx, e = side * tilt;
                float m = SideMorph(side, tilt), eng = Math.Max(0, m), dis = Math.Max(0, -m);
                float h = pr.h;
                // floor: a wedge deep at the engaged edge that turns into a deep narrow slot as the carve commits
                if (h < 0) h = e > 0 ? -(1 + 0.85f * e * (1 - 0.5f * ec)) : -(1 + 0.85f * e * (1 - ec));
                // wall top: sharp and low on the engaged side, at the surface at the end of the base slant
                else if (pr.h > 0.1f && pr.h < 0.2f) h = pr.h * (1 - dis) * (1 - 0.7f * eng);
                // lip: bigger on the outside of the turn; a knife cut keeps only a small spray lip there
                else if (pr.h > 0.2f) h = pr.h * (1 - 0.6f * e) * (1 - 0.8f * eng) * (1 - 0.6f * dis);
                // pushed snow: a ridge on the downhill lip (a little on the other), half height at the wall top
                float rs = 0.25f + 0.75f * Math.Max(0, side * ridgeSide);
                float rh = pr.h > 0.2f ? ridge * rs : pr.h > 0.1f ? 0.5f * ridge * rs : 0;
                xs[k] = off; ys[k] = ground[s * P + k] + h * depth + rh;
                ref var v = ref verts[s * P + k];
                v.pos = new Vector3(cx + ax * off, ys[k], cz + az * off);
                v.spread = new Vector4(ax * side, 0, az * side, Math.Abs(off));
                // stamp: the floor packed (polished when scraped, less in soft snow), the wall top half, the lips loose
                float packed = (pr.h < 0 ? 0.6f + 0.4f * polish : pr.h < 0.2f ? 0.3f : 0) * (1 - 0.5f * soft) * Math.Min(1, fill * 3);
                v.stamp = new Vector2(h * depth + rh, packed);
            }
            // normals from the profile slope across the track, tilted onto the slope (BUG-021); a carve's wall vertices take
            // the wall's own slope so a 1 cm wall still catches the light
            float gx = sec[o + 11], gy = sec[o + 12], gz = sec[o + 13];
            float ad = ax * gx + az * gz;
            var ta = new Vector3(ax - gx * ad, -gy * ad, az - gz * ad).normalized;
            var g = new Vector3(gx, gy, gz);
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
                v.nor = ta * (-dy / len) + g * (dx / len);
                // the terrain's snow (the shader's _Snow), the polished floor a little brighter, a knife cut's slot darker
                bool floor = Profile[k].h < 0;
                float tone = floor ? 1 + 0.03f * polish : 0.98f;
                if (k >= 2 && k <= 5) tone *= 1 - 0.22f * ec;
                v.col = new Color(tone, tone, tone, Profile[k].a * Math.Min(1, fill * 3));
            }
            DirtyVerts(s * P, s * P + P);
        }

        static float Hyp(float a, float b) { float l = (float)Math.Sqrt(a * a + b * b); return l > 0 ? l : 1; }

        void DirtyVerts(int lo, int hi) { vLo = Math.Min(vLo, lo); vHi = Math.Max(vHi, hi); }
        void DirtyIdx(int lo, int hi) { iLo = Math.Min(iLo, lo); iHi = Math.Max(iHi, hi); }

        /// <summary>
        /// Per frame: age every section by `aged` (dt times the fill rate) and re-shape the next 1/<see cref="Slices"/> of
        /// the ring, so each section is re-shaped about twice a second at 60 fps (TS re-shapes them all at once every 0.5 s,
        /// a hitch on a full ring). The slice is uploaded here so its range does not merge with the new section's.
        /// </summary>
        public void Tick(float aged)
        {
            if (count == 0) return;
            for (int s = 0; s < count; s++) age[s] += aged;
            Flush();
            for (int n = (count + Slices - 1) / Slices; n > 0; n--)
            {
                if (cursor >= count) { cursor = 0; SnowDeform.MarkDirty(); }
                Shape(cursor++);
            }
            Flush();
        }

        /// <summary>upload what changed since the last flush</summary>
        public void Flush()
        {
            if (vHi > vLo) mesh.SetVertexBufferData(verts, vLo, vLo, vHi - vLo, 0, Quiet);
            if (iHi > iLo) mesh.SetIndexBufferData(idx, iLo, iLo, iHi - iLo, Quiet);
            vLo = iLo = int.MaxValue; vHi = iHi = -1;
        }

        public void Clear()
        {
            Array.Clear(idx, 0, idx.Length);
            DirtyIdx(0, idx.Length);
            count = 0; head = 0; lastSlot = -1; cursor = 0;
            for (int b = 0; b < Blocks; b++) { bounds[b * 4] = float.MaxValue; bounds[b * 4 + 2] = float.MinValue; }
            SnowDeform.MarkDirty();
        }

        /// <summary>draw the blocks that touch the window with the stamp material (a metre of slack for the joining quad)</summary>
        public void Stamp(CommandBuffer cmd, Rect w)
        {
            if (count == 0) return;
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
