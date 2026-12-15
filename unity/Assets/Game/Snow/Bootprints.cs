using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// Bootprints drawn: <see cref="PrintField"/> keeps where each print is and how deep and full it is; this draws them.
    /// The dent is a boot-sole hollow about 0.32 x 0.13 m, heel and toe a little deeper, with a low rim that blends into the
    /// snow, a kick of snow thrown up at the toe when sprinting and a smear dragging the downhill side out when slipping.
    /// One mesh holds Max copies of the print and the shaders (Bootprints.hlsl) place copy i from print i of a structured
    /// buffer, so any camera draws it through a plain MeshRenderer. The same mesh is the deformation stamp.
    /// </summary>
    public sealed class Bootprints : SnowDeform.ISource, IDisposable
    {
        public const int Max = PrintField.Max;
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

        /// <summary>how many times faster prints fill in while it snows (SnowTracks.fillRate)</summary>
        public float fillRate { get => printField.FillRate; set => printField.FillRate = value; }
        public int Count => printField.Count;

        readonly IGround ground;
        readonly float scale;
        readonly PrintField printField;
        readonly Print[] prints = new Print[Max];
        readonly double[] nTmp = new double[3];
        int drawn = -1, lo = int.MaxValue, hi = -1;
        readonly GraphicsBuffer buffer;
        readonly Mesh mesh;
        readonly GameObject go;
        readonly Material mat, stampMat;
        static readonly int PrintsId = Shader.PropertyToID("_Prints"), HLId = Shader.PropertyToID("_PrintHL");

        /// <param name="shader">SnowboardAnywhere/Bootprints</param>
        /// <param name="stampShader">Hidden/SnowboardAnywhere/PrintStamp</param>
        /// <param name="scale">FEAT-101: bigger soles for the monster's prints (3 is about a metre long)</param>
        public Bootprints(IGround ground, Shader shader, Shader stampShader, Transform parent = null, float scale = 1)
        {
            this.ground = ground; this.scale = scale;
            printField = new PrintField(ground, scale);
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
            int count = printField.Count;
            if (drawn == count) return;
            drawn = count;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, Math.Max(1, count) * I) { firstVertex = 0, vertexCount = Math.Max(1, count) * V },
                MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            go.SetActive(count > 0);
        }

        /// <summary>stamp one print at a foot plant; `depth` (m) from how far the boot sank</summary>
        public void Add(Plant p, double depth)
        {
            int s = printField.Add(p, depth, out bool fresh);
            if (s < 0) return;
            var f = printField[s];
            if (fresh)
            {
                var n = WorldFrame.Dir(ground.groundNormal(p.x, p.y, nTmp)).normalized;
                // yaw (heading convention) about up, then tilted onto the snow
                var rot = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.AngleAxis(WorldFrame.Yaw(p.yaw), Vector3.up);
                // smear (pack x, y) into the print's frame: +z the toe, +x the boot's right
                double c = Math.Cos(p.yaw), si = Math.Sin(p.yaw);
                double fwd = p.smearX * si + p.smearY * c, rgt = p.smearX * c - p.smearY * si;
                var smear = new Vector2((float)rgt, (float)fwd);
                prints[s] = new Print { pos = WorldFrame.ToUnity(f.X, f.Y, f.Z), rot = rot, kick = (float)p.kick, smear = smear };
            }
            prints[s].depth = f.Depth;
            prints[s].fill = f.Fill;
            Dirty(s, s + 1);
            if (fresh) SetDrawn();
            SnowDeform.MarkDirty();
        }

        void Dirty(int a, int b) { lo = Math.Min(lo, a); hi = Math.Max(hi, b); }

        /// <summary>per frame: age the prints and let the snow fill them back in (twice a second), then upload what changed</summary>
        public void Update(float dt)
        {
            if (printField.Update(dt) && printField.Count > 0)
            {
                for (int s = 0; s < printField.Count; s++) prints[s].fill = printField[s].Fill;
                Dirty(0, printField.Count);
                SnowDeform.MarkDirty();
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
            for (int s = 0; s < printField.Count; s++)
            {
                if (!printField.Filed(s)) continue;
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
            printField.Clear();
            SetDrawn();
            SnowDeform.MarkDirty();
        }

        public void Dispose()
        {
            buffer.Release();
            foreach (var o in new UnityEngine.Object[] { go, mesh, mat, stampMat })
                if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
