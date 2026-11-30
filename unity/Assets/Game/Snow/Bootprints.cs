using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-067 (U-51): bootprints, TS game/src/world/Bootprints.ts. One dent per foot plant (<see cref="FootSteps"/>),
    /// stamped where the boot came down, over a ring of <see cref="Max"/> prints. The dent is a boot-sole hollow about
    /// 0.32 x 0.13 m, heel and toe a little deeper, with a low rim that blends into the snow. Per print: depth (the boot
    /// sink: a couple of cm on a groomer, 10 to 25 cm in powder), a kick of snow thrown up at the toe when sprinting, and a
    /// smear that drags the downhill side out when slipping or climbing steep snow. BUG-020: a plant within MinStep of that
    /// foot's last print, or centred within Overlap of a live print, presses that print deeper instead of adding one. Prints
    /// fill back in over the tracks' <see cref="TrackLane.Fade"/>, times <see cref="fillRate"/>, ticked twice a second.
    /// Drawing: TS draws an InstancedMesh; here one mesh holds Max copies of the print and the shaders (Bootprints.hlsl) place
    /// copy i from print i of a structured buffer, so any camera draws it through a plain MeshRenderer and only the first
    /// `count` copies are drawn. The same mesh is the deformation stamp (an <see cref="SnowDeform.ISource"/>).
    /// </summary>
    public sealed class Bootprints : SnowDeform.ISource, IDisposable
    {
        public const int Max = 4000;
        const float MinStep = 0.25f, Overlap = 0.14f, Deepen = 1.15f, DeepenCap = 1.6f, Grid = 0.5f;
        /// <summary>half length and half width of the sole (m)</summary>
        public const float SoleHL = 0.16f, SoleHW = 0.065f;
        /// <summary>geometry heights are in units of this depth (m); the shaders scale them to each print's depth</summary>
        const float Nominal = 0.05f;
        /// <summary>rings round the sole outline: scale of the outline, height (units of Nominal, - down), alpha</summary>
        static readonly (float sc, float h, float a)[] Rings =
        {
            (0.45f, -1, 1), (0.8f, -1, 1), (0.95f, -0.9f, 1), // floor
            (1.06f, 0.1f, 1),  // wall top
            (1.22f, 0.14f, 1), // rim of pushed snow
            (1.5f, 0, 0),      // blends into the snow
        };
        const int Seg = 20;
        public const int V = 1 + 6 * Seg, I = Seg * 3 + 5 * Seg * 6;

        /// <summary>one print as the shaders read it (Bootprints.hlsl Print): Unity world centre on the snow, depth, rotation, fill, kick, local smear</summary>
        [StructLayout(LayoutKind.Sequential)]
        struct Print { public Vector3 pos; public float depth; public Quaternion rot; public float fill, kick; public Vector2 smear; }
        [StructLayout(LayoutKind.Sequential)]
        struct Vert { public Vector3 pos, nor; public Color32 col; public float toe; }

        /// <summary>FEAT-107: how many times faster prints fill in while it snows (SnowTracks.fillRate)</summary>
        public float fillRate = 1;
        /// <summary>plants that pressed into an existing print instead of adding one (for checks)</summary>
        public int reused;
        public int Count => count;

        readonly DemGround ground;
        readonly float scale;
        readonly Print[] prints = new Print[Max];
        readonly float[] age = new float[Max], depth0 = new float[Max];
        /// <summary>pack x, y of each print and the grid cell it is filed under (NoCell: none)</summary>
        readonly double[] px = new double[Max], py = new double[Max];
        readonly long[] cellOf = new long[Max];
        const long NoCell = long.MinValue;
        readonly Dictionary<long, HashSet<int>> grid = new Dictionary<long, HashSet<int>>();
        readonly int[] lastOf = { -1, -1 };
        readonly double[] nTmp = new double[3];
        int head, count, drawn = -1, lo = int.MaxValue, hi = -1;
        float tickAcc;
        readonly GraphicsBuffer buffer;
        readonly Mesh mesh;
        readonly GameObject go;
        readonly Material mat, stampMat;
        static readonly int PrintsId = Shader.PropertyToID("_Prints"), HLId = Shader.PropertyToID("_PrintHL");

        /// <param name="shader">SnowboardAnywhere/Bootprints</param>
        /// <param name="stampShader">Hidden/SnowboardAnywhere/PrintStamp</param>
        /// <param name="scale">FEAT-101: bigger soles for the monster's prints (3 is about a metre long)</param>
        public Bootprints(DemGround ground, Shader shader, Shader stampShader, Transform parent = null, float scale = 1)
        {
            this.ground = ground; this.scale = scale;
            for (int i = 0; i < Max; i++) { age[i] = 1e9f; cellOf[i] = NoCell; }
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Max, Marshal.SizeOf<Print>());
            buffer.SetData(prints);
            mat = new Material(shader); stampMat = new Material(stampShader);
            foreach (var m in new[] { mat, stampMat }) { m.SetBuffer(PrintsId, buffer); m.SetFloat(HLId, SoleHL * scale); }
            mesh = BuildMesh(SoleHL * scale, SoleHW * scale);
            go = new GameObject("bootprints", typeof(MeshFilter), typeof(MeshRenderer));
            if (parent != null) go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            SetDrawn();
        }

        /// <summary>
        /// Max copies of the print: centre vertex, then Rings of Seg vertices round a superellipse sole (squarish sides,
        /// rounded heel and toe, toe toward +z, the boot's right +x); heights in metres at the Nominal depth
        /// </summary>
        static Mesh BuildMesh(float HL, float HW)
        {
            var t = new Vert[V];
            // the terrain's average snow albedo in TS (0.83, 0.86, 0.94): the rim is the snow round it, the walls and floor
            // go toward the blue shade. Stored as a tint of the snow colour (the shader's _Snow)
            Color32 Tint(float r, float g, float b, float a) => new Color(r / 0.83f, g / 0.86f, b / 0.94f, a);
            t[0] = new Vert { pos = new Vector3(0, -Nominal, 0), col = Tint(0.68f, 0.76f, 0.91f, 1) };
            for (int r = 0; r < Rings.Length; r++)
            {
                var (sc, h, a) = Rings[r];
                for (int k = 0; k < Seg; k++)
                {
                    double th = (double)k / Seg * Math.PI * 2, c = Math.Cos(th), s = Math.Sin(th);
                    float x = (float)(HW * sc * Math.Sign(c) * Math.Pow(Math.Abs(c), 0.6));
                    float z = (float)(HL * sc * Math.Sign(s) * Math.Pow(Math.Abs(s), 0.6));
                    // heel and toe sink deeper, the heel (-z) a little more
                    float y = h < 0 ? h * (0.85f + 0.25f * (z / HL) * (z / HL) + (z < 0 ? 0.08f : 0)) : h;
                    float shade = h < 0 ? 0.75f : h < 0.15f ? 0.45f : 0;
                    // the toe end of the rim is where a sprinting boot throws snow up
                    float toe = h > 0 && z > HL * 0.4f ? Math.Min(1, (z / (HL * sc) - 0.4f) / 0.5f) : 0;
                    t[1 + r * Seg + k] = new Vert { pos = new Vector3(x, y * Nominal, z), col = Tint(0.83f - 0.2f * shade, 0.86f - 0.14f * shade, 0.94f - 0.04f * shade, a), toe = toe };
                }
            }
            var ti = new int[I];
            int w = 0;
            for (int k = 0; k < Seg; k++) { ti[w++] = 0; ti[w++] = 1 + (k + 1) % Seg; ti[w++] = 1 + k; }
            for (int r = 0; r < Rings.Length - 1; r++)
                for (int k = 0; k < Seg; k++)
                {
                    int a = 1 + r * Seg + k, b = 1 + r * Seg + (k + 1) % Seg, c = a + Seg, d = b + Seg;
                    ti[w++] = a; ti[w++] = b; ti[w++] = c; ti[w++] = b; ti[w++] = d; ti[w++] = c;
                }
            // area-weighted vertex normals (three.js computeVertexNormals), turned to face up
            var nor = new Vector3[V];
            for (int i = 0; i < I; i += 3)
            {
                Vector3 p0 = t[ti[i]].pos, fn = Vector3.Cross(t[ti[i + 1]].pos - p0, t[ti[i + 2]].pos - p0);
                nor[ti[i]] += fn; nor[ti[i + 1]] += fn; nor[ti[i + 2]] += fn;
            }
            float up = nor[0].y < 0 ? -1 : 1;
            for (int i = 0; i < V; i++) t[i].nor = nor[i].normalized * up;

            var verts = new Vert[V * Max];
            var idx = new int[I * Max];
            for (int p = 0; p < Max; p++)
            {
                Array.Copy(t, 0, verts, p * V, V);
                for (int i = 0; i < I; i++) idx[p * I + i] = ti[i] + p * V;
            }
            var m = new Mesh { name = "bootprints", indexFormat = IndexFormat.UInt32 };
            m.SetVertexBufferParams(verts.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1));
            m.SetVertexBufferData(verts, 0, 0, verts.Length);
            m.SetIndexBufferParams(idx.Length, IndexFormat.UInt32);
            m.SetIndexBufferData(idx, 0, 0, idx.Length);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f); // drawn wherever it is (TS frustumCulled false)
            return m;
        }

        /// <summary>draw the first `count` copies</summary>
        void SetDrawn()
        {
            if (drawn == count) return;
            drawn = count;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, Math.Max(1, count) * I) { firstVertex = 0, vertexCount = Math.Max(1, count) * V },
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            go.SetActive(count > 0);
        }

        /// <summary>stamp one print at a foot plant; `depth` (m) from how far the boot sank</summary>
        public void Add(Plant p, double depth)
        {
            // BUG-020: a foot that has hardly moved, or lands in an existing print, presses that print instead
            int last = lastOf[p.side];
            if (last >= 0 && Live(last) && Hyp(p.x - px[last], p.y - py[last]) < MinStep * scale) { Press(last); return; }
            int hit = Overlapping(p.x, p.y);
            if (hit >= 0) { Press(hit); lastOf[p.side] = hit; return; }
            int s = head;
            double z = ground.groundHeight(p.x, p.y);
            if (double.IsNaN(z)) return;
            File(s, p.x, p.y);
            lastOf[p.side] = s;
            var n = WorldFrame.Dir(ground.groundNormal(p.x, p.y, nTmp)).normalized;
            // yaw (heading convention) about up, then tilted onto the snow
            var rot = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis(WorldFrame.Yaw(p.yaw), Vector3.up);
            // smear (pack x, y) into the print's frame: +z the toe, +x the boot's right
            double c = Math.Cos(p.yaw), si = Math.Sin(p.yaw);
            double fwd = p.smearX * si + p.smearY * c, rgt = p.smearX * c - p.smearY * si;
            prints[s] = new Print { pos = WorldFrame.ToUnity(p.x, p.y, z), depth = (float)depth, rot = rot, fill = 1, kick = (float)p.kick, smear = new Vector2((float)rgt, (float)fwd) };
            depth0[s] = (float)depth;
            age[s] = 0;
            Dirty(s, s + 1);
            head = (s + 1) % Max;
            count = Math.Min(Max, count + 1);
            SetDrawn();
            SnowDeform.MarkDirty();
        }

        /// <summary>a print that is still a visible dent (not filled back in or overwritten)</summary>
        bool Live(int s) => cellOf[s] != NoCell && prints[s].fill > 0.3f;

        static long Cell(double x, double y) => ((long)Math.Floor(x / Grid) << 32) ^ (uint)(int)Math.Floor(y / Grid);

        /// <summary>the live print whose centre is within Overlap of (x, y), or -1</summary>
        int Overlapping(double x, double y)
        {
            double bd = Overlap * scale;
            int best = -1;
            long cx = (long)Math.Floor(x / Grid), cy = (long)Math.Floor(y / Grid);
            for (long j = -1; j <= 1; j++)
                for (long i = -1; i <= 1; i++)
                {
                    if (!grid.TryGetValue(((cx + i) << 32) ^ (uint)(int)(cy + j), out var set)) continue;
                    foreach (int s in set)
                    {
                        double d = Hyp(x - px[s], y - py[s]);
                        if (d < bd && Live(s)) { bd = d; best = s; }
                    }
                }
            return best;
        }

        /// <summary>press an existing print a little deeper (capped) and freshen it, instead of adding an edge</summary>
        void Press(int s)
        {
            reused++;
            prints[s].depth = Math.Min(depth0[s] * DeepenCap, prints[s].depth * Deepen);
            age[s] = 0; prints[s].fill = 1;
            Dirty(s, s + 1);
            SnowDeform.MarkDirty();
        }

        /// <summary>file slot s under its grid cell, taking it out of the cell of the print it overwrites</summary>
        void File(int s, double x, double y)
        {
            if (cellOf[s] != NoCell && grid.TryGetValue(cellOf[s], out var old)) old.Remove(s);
            long key = Cell(x, y);
            if (!grid.TryGetValue(key, out var set)) grid[key] = set = new HashSet<int>();
            set.Add(s); cellOf[s] = key; px[s] = x; py[s] = y;
        }

        void Dirty(int a, int b) { lo = Math.Min(lo, a); hi = Math.Max(hi, b); }

        /// <summary>per frame: age the prints and let the snow fill them back in (twice a second), then upload what changed</summary>
        public void Update(float dt)
        {
            tickAcc += dt;
            if (tickAcc >= 0.5f)
            {
                for (int s = 0; s < count; s++)
                {
                    age[s] += tickAcc * fillRate;
                    // the oldest prints in the ring also fade so the overwrite is not a pop
                    float ringAge = (float)((head - 1 - s + Max) % Max) / Max;
                    prints[s].fill = Math.Max(0, 1 - age[s] / TrackLane.Fade) * (1 - ringAge * ringAge);
                }
                if (count > 0) { Dirty(0, count); SnowDeform.MarkDirty(); }
                tickAcc = 0;
            }
            Flush();
        }

        void Flush()
        {
            if (hi > lo) buffer.SetData(prints, lo, lo, hi - lo);
            lo = int.MaxValue; hi = -1;
        }

        /// <summary>the prints, Unity world centre and depth, for checks</summary>
        public (Vector3 pos, float depth, float fill) this[int s] => (prints[s].pos, prints[s].depth, prints[s].fill);

        /// <summary>draw the stamp copies when a live print is inside the window (TS cullStamp: all or none)</summary>
        public void Stamp(CommandBuffer cmd, Rect w)
        {
            Flush();
            float m = SoleHL * scale * 1.6f;
            for (int s = 0; s < count; s++)
            {
                if (cellOf[s] == NoCell) continue;
                var p = prints[s].pos;
                if (p.x > w.xMin - m && p.x < w.xMax + m && p.z > w.yMin - m && p.z < w.yMax + m)
                {
                    cmd.DrawMesh(mesh, Matrix4x4.identity, stampMat, 0);
                    return;
                }
            }
        }

        public void Clear()
        {
            count = 0; head = 0;
            grid.Clear();
            for (int i = 0; i < Max; i++) cellOf[i] = NoCell;
            lastOf[0] = lastOf[1] = -1;
            SetDrawn();
            SnowDeform.MarkDirty();
        }

        static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);

        public void Dispose()
        {
            buffer.Release();
            foreach (var o in new UnityEngine.Object[] { go, mesh, mat, stampMat })
                if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
