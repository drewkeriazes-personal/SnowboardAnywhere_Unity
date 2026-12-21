using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// The Abominable (FEAT-099 / FEAT-104, U-63): the Outrun monster, a port of TS world/Monster.ts MonsterView. A grey,
    /// gangly, upright yeti about 3.4 m tall built in code like the rider (U-61's RigMesh pieces, skinned to 18 bones):
    /// long legs, very long arms, a pot belly, a small head with a heavy brow, a shaggy crest and a gaping maw ringed
    /// with teeth, and a jaw bone the eat sequence stretches. It runs on two legs with both arms thrown up overhead: every
    /// limb is two-bone IK (RiderIK.TwoBone) to a target swung by the sim's gait phase, so nothing needs keyframes.
    /// Built in three.js's frame and mirrored (RigMath), so the TS numbers carry over. The fur is flat shaded, as TS.
    /// </summary>
    public sealed class MonsterView
    {
        public enum MB { Hips, Spine, Chest, Neck, Head, Jaw, LArm, LFore, LHand, RArm, RFore, RHand, LThigh, LShin, LFoot, RThigh, RShin, RFoot }

        static readonly MB?[] Parent = { null, MB.Hips, MB.Spine, MB.Chest, MB.Neck, MB.Head, MB.Chest, MB.LArm, MB.LFore, MB.Chest, MB.RArm, MB.RFore,
            MB.Hips, MB.LThigh, MB.LShin, MB.Hips, MB.RThigh, MB.RShin };
        const float HIP_H = 1.92f, ANKLE = 0.12f;
        static readonly Vector3[] Offset =
        {
            new Vector3(0, HIP_H, 0), new Vector3(0, 0.3f, 0), new Vector3(0, 0.34f, 0), new Vector3(0, 0.3f, 0), new Vector3(0, 0.18f, 0), new Vector3(0, -0.04f, -0.16f),
            new Vector3(-0.46f, 0.2f, 0), new Vector3(0, -0.98f, 0), new Vector3(0, -0.92f, 0),
            new Vector3(0.46f, 0.2f, 0), new Vector3(0, -0.98f, 0), new Vector3(0, -0.92f, 0),
            new Vector3(-0.26f, -0.1f, 0), new Vector3(0, -0.92f, 0), new Vector3(0, -0.86f, 0),
            new Vector3(0.26f, -0.1f, 0), new Vector3(0, -0.92f, 0), new Vector3(0, -0.86f, 0),
        };

        /// <summary>material slots, in submesh order; the first two are flat shaded</summary>
        public enum Mat { Fur, Belly, Face, Maw, Teeth, Eye, Claw }

        public readonly Transform root, body;
        public readonly Transform[] bones = new Transform[18];
        public Transform this[MB b] => bones[(int)b];
        /// <summary>last solved world positions of the hands and feet, for the prints and the eat sequence</summary>
        public Vector3 lHand, rHand, lFoot, rFoot;

        float idleT, lean, bob;
        readonly Vector3 jawRest;
        readonly Mesh mesh;

        /// <summary>the seven monster materials (TS monsterMaterials), shared by every monster: grey on grey</summary>
        public static Material[] Materials()
        {
            var lit = Resources.Load<Material>("RiderLit");
            Material M(string name, uint rgb, float roughness, float metal = 0)
            {
                var m = new Material(lit) { name = $"monster {name}" };
                m.SetColor("_BaseColor", new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255));
                m.SetFloat("_Smoothness", 1 - roughness);
                m.SetFloat("_Metallic", metal);
                return m;
            }
            return new[] { M("fur", 0x9ea4ac, 0.95f), M("belly", 0xc4c8ce, 0.95f), M("face", 0x5c6168, 0.8f), M("maw", 0x2a1416, 0.9f),
                M("teeth", 0xf4f1e6, 0.4f), M("eye", 0x0d0d0d, 0.3f, 0.1f), M("claw", 0x2b2f36, 0.5f, 0.1f) };
        }

        /// <summary>three.js Euler XYZ applied to a piece in three.js's frame (unmirrored)</summary>
        static Quaternion Q3(float x, float y, float z) =>
            Quaternion.AngleAxis(x * Mathf.Rad2Deg, Vector3.right) * Quaternion.AngleAxis(y * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(z * Mathf.Rad2Deg, Vector3.forward);

        static RigMesh.Piece Rotated(RigMesh.Piece p, Quaternion q)
        {
            for (int i = 0; i < p.pos.Count; i++) p.pos[i] = q * p.pos[i];
            for (int i = 0; i < p.nrm.Count; i++) p.nrm[i] = q * p.nrm[i];
            return p;
        }

        static RigMesh.Piece Scaled(RigMesh.Piece p, float x, float y, float z)
        {
            for (int i = 0; i < p.pos.Count; i++) p.pos[i] = Vector3.Scale(p.pos[i], new Vector3(x, y, z));
            p.Normals();
            return p;
        }

        public MonsterView(Transform parent, Material[] mats, int seed)
        {
            root = new GameObject("monster").transform;
            root.SetParent(parent, false);
            body = new GameObject("monster body").transform;
            body.SetParent(root, false);
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i] = new GameObject(((MB)i).ToString()).transform;
                bones[i].SetParent(Parent[i].HasValue ? bones[(int)Parent[i].Value] : body, false);
                bones[i].localPosition = V(Offset[i].x, Offset[i].y, Offset[i].z);
            }
            jawRest = this[MB.Jaw].localPosition;
            idleT = seed * 3.7f % 10;
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            // bind-pose world positions in three.js's frame (the root is at the origin when built)
            Vector3 W(MB b) { var p = body.InverseTransformPoint(this[b].position); return new Vector3(p.x, p.y, -p.z); }
            float hip = W(MB.Hips).y, chest = W(MB.Chest).y, neck = W(MB.Neck).y, hy = W(MB.Head).y;
            RigMesh.Ring Rg(float y, float rx, float rz, float x, params (MB b, float w)[] w) =>
                new RigMesh.Ring { y = y, rx = rx, rz = rz, x = x, w = System.Array.ConvertAll(w, e => ((int)e.b, e.w)) };
            var m = new RigMesh();
            void Put(Mat mat, RigMesh.Piece p) => m.Add((int)mat, p);
            // a tube with TS's shaggy jitter: each vertex pushed in or out along its normal and up or down a little
            RigMesh.Piece Shag(RigMesh.Ring[] rings, int radial, float shag)
            {
                var p = RigMesh.Tube(rings, radial, 2);
                for (int i = 0; i < p.pos.Count; i++) p.pos[i] += p.nrm[i] * ((R() - 0.5f) * 2 * shag) + Vector3.up * ((R() - 0.5f) * shag);
                p.Normals();
                return p;
            }
            RigMesh.Piece Rigid(RigMesh.Piece p, MB bone, float x, float y, float z, Quaternion? rot = null)
            {
                if (rot.HasValue) Rotated(p, rot.Value);
                return p.Rigid((int)bone, new Vector3(x, y, z));
            }
            // a spike of fur along `dir` (three.js frame) rooted at `at`, skinned to `bone`
            void Tuft(MB bone, Vector3 at, Vector3 dir, float len, float w = 0.05f)
            {
                var cone = RigMesh.Cylinder(0, w, len, 4);
                cone.Translate(new Vector3(0, len / 2 - 0.02f, 0));
                Put(Mat.Fur, Rigid(cone, bone, at.x, at.y, at.z, Quaternion.FromToRotation(Vector3.up, dir.normalized)));
            }

            // torso: narrow shoulders over a pear of a pot belly
            Put(Mat.Fur, Shag(new[] {
                Rg(neck + 0.06f, 0.26f, 0.24f, 0, (MB.Neck, 0.7f), (MB.Chest, 0.3f)),
                Rg(chest + 0.12f, 0.5f, 0.36f, 0, (MB.Chest, 1)),
                Rg(chest - 0.15f, 0.52f, 0.42f, 0, (MB.Chest, 0.6f), (MB.Spine, 0.4f)),
                Rg(hip + 0.12f, 0.6f, 0.52f, 0, (MB.Spine, 0.6f), (MB.Hips, 0.4f)),
                Rg(hip - 0.12f, 0.56f, 0.48f, 0, (MB.Hips, 1)),
                Rg(hip - 0.36f, 0.34f, 0.3f, 0, (MB.Hips, 1)),
            }, 14, 0.08f));
            Put(Mat.Belly, Rigid(RigMesh.Sphere(0.42f, 12, 8, Mathf.PI * 0.55f), MB.Spine, 0, hip + 0.02f, -0.36f, Q3(-Mathf.PI / 2, 0, 0)));
            // head: a small shaggy ball, a dark flat face, a heavy brow over close-set eyes, a gaping maw
            Put(Mat.Fur, Rigid(RigMesh.Sphere(0.34f, 14, 10), MB.Head, 0, hy + 0.2f, 0.02f));
            Put(Mat.Face, Rigid(RigMesh.Sphere(0.27f, 14, 10), MB.Head, 0, hy + 0.14f, -0.16f));
            Put(Mat.Fur, Rigid(RigMesh.Box(0.46f, 0.1f, 0.16f), MB.Head, 0, hy + 0.3f, -0.34f, Q3(0.35f, 0, 0)));
            foreach (float sx in new[] { -1f, 1f }) Put(Mat.Eye, Rigid(RigMesh.Sphere(0.045f, 8, 6), MB.Head, sx * 0.07f, hy + 0.24f, -0.4f));
            Put(Mat.Maw, Rigid(Scaled(RigMesh.Sphere(0.2f, 12, 8), 1.15f, 0.7f, 0.55f), MB.Head, 0, hy + 0.04f, -0.3f));
            for (int i = 0; i < 7; i++)
            {
                float a = -0.6f + i * 0.2f;
                Put(Mat.Teeth, Rigid(RigMesh.Cylinder(0, 0.03f, 0.12f, 5), MB.Head, Mathf.Sin(a) * 0.22f, hy + 0.1f, -0.24f - Mathf.Cos(a) * 0.18f, Q3(Mathf.PI, 0, 0)));
            }
            // a shaggy crest on top and fur hanging round the face
            for (int i = 0; i < 9; i++)
            {
                float a = (i / 8f - 0.5f) * 1.6f;
                Tuft(MB.Head, new Vector3(Mathf.Sin(a) * 0.18f, hy + 0.48f, 0.05f - Mathf.Cos(a) * 0.08f), new Vector3(Mathf.Sin(a) * 0.6f, 1, 0.3f), 0.3f + 0.12f * Mathf.Cos(a * 2), 0.06f);
            }
            for (int i = 0; i < 10; i++)
            {
                float a = i / 9f * Mathf.PI * 1.4f - Mathf.PI * 0.7f;
                Tuft(MB.Head, new Vector3(Mathf.Sin(a) * 0.33f, hy + 0.12f - 0.06f * Mathf.Cos(a), -0.1f + 0.1f * Mathf.Cos(a)), new Vector3(Mathf.Sin(a), -0.6f, -0.1f), 0.2f);
            }
            // jaw: dark inside, grey chin outside, lower teeth pointing up
            float jawY = hy + Offset[(int)MB.Jaw].y, jawZ = Offset[(int)MB.Jaw].z;
            Put(Mat.Maw, Rigid(Scaled(RigMesh.Sphere(0.2f, 12, 8), 1, 0.3f, 0.85f), MB.Jaw, 0, jawY - 0.05f, jawZ - 0.12f));
            Put(Mat.Face, Rigid(Scaled(RigMesh.Sphere(0.22f, 12, 8), 1.05f, 0.55f, 0.95f), MB.Jaw, 0, jawY - 0.14f, jawZ - 0.1f));
            Put(Mat.Fur, Rigid(Scaled(RigMesh.Sphere(0.22f, 10, 6), 1.1f, 0.5f, 0.7f), MB.Jaw, 0, jawY - 0.2f, jawZ + 0.04f));
            for (int i = 0; i < 6; i++)
            {
                float a = -0.5f + i * 0.2f;
                Put(Mat.Teeth, Rigid(RigMesh.Cylinder(0, 0.028f, 0.11f, 5), MB.Jaw, Mathf.Sin(a) * 0.17f, jawY, jawZ - 0.12f - Mathf.Cos(a) * 0.15f));
            }
            // limbs: long thin arms with fur fringes, long legs, big flat feet
            for (int side = 0; side < 2; side++)
            {
                bool L = side == 0;
                MB A = L ? MB.LArm : MB.RArm, F = L ? MB.LFore : MB.RFore, H = L ? MB.LHand : MB.RHand;
                Vector3 a = W(A), f = W(F), h = W(H);
                float x = a.x;
                Put(Mat.Fur, Shag(new[] {
                    Rg(a.y + 0.12f, 0.2f, 0.2f, x, (MB.Chest, 1)),
                    Rg(a.y - 0.05f, 0.19f, 0.18f, x, (MB.Chest, 0.4f), (A, 0.6f)),
                    Rg(f.y + 0.1f, 0.14f, 0.14f, x, (A, 1)),
                    Rg(f.y, 0.15f, 0.15f, x, (A, 0.5f), (F, 0.5f)),
                    Rg(f.y - 0.15f, 0.15f, 0.15f, x, (F, 1)),
                    Rg(h.y + 0.05f, 0.12f, 0.12f, x, (F, 0.7f), (H, 0.3f)),
                }, 10, 0.05f));
                Put(Mat.Face, Rigid(RigMesh.Sphere(0.15f, 8, 6), H, x, h.y - 0.08f, -0.02f));
                for (int c = 0; c < 4; c++) Put(Mat.Claw, Rigid(RigMesh.Cylinder(0, 0.025f, 0.2f, 4), H, x + (c - 1.5f) * 0.06f, h.y - 0.28f, -0.02f, Q3(Mathf.PI, 0, 0)));
                for (int k = 0; k < 6; k++)
                {
                    MB bone = k < 3 ? A : F;
                    float y = k < 3 ? a.y - 0.25f - k * 0.22f : f.y - 0.15f - (k - 3) * 0.22f;
                    Tuft(bone, new Vector3(x + (L ? -0.08f : 0.08f), y, 0.1f), new Vector3(L ? -0.5f : 0.5f, -0.4f, 1), 0.26f);
                }
                MB T = L ? MB.LThigh : MB.RThigh, Sh = L ? MB.LShin : MB.RShin, Ft = L ? MB.LFoot : MB.RFoot;
                Vector3 t = W(T), kn = W(Sh), an = W(Ft);
                float tx = t.x;
                Put(Mat.Fur, Shag(new[] {
                    Rg(t.y + 0.1f, 0.27f, 0.27f, tx, (MB.Hips, 1)),
                    Rg(t.y - 0.1f, 0.25f, 0.25f, tx, (MB.Hips, 0.4f), (T, 0.6f)),
                    Rg(kn.y + 0.12f, 0.18f, 0.18f, tx, (T, 1)),
                    Rg(kn.y, 0.18f, 0.18f, tx, (T, 0.5f), (Sh, 0.5f)),
                    Rg(kn.y - 0.15f, 0.17f, 0.17f, tx, (Sh, 1)),
                    Rg(an.y + 0.1f, 0.15f, 0.15f, tx, (Sh, 0.7f), (Ft, 0.3f)),
                }, 10, 0.05f));
                Put(Mat.Face, Rigid(RigMesh.Box(0.3f, 0.12f, 0.56f), Ft, tx, an.y - ANKLE + 0.06f, -0.14f));
                for (int c = 0; c < 3; c++) Put(Mat.Claw, Rigid(RigMesh.Cylinder(0, 0.03f, 0.14f, 4), Ft, tx + (c - 1) * 0.09f, an.y - ANKLE + 0.05f, -0.47f, Q3(-Mathf.PI / 2, 0, 0)));
                for (int j = 0; j < 5; j++)
                {
                    float ang = (j / 4f - 0.5f) * 2.4f + (L ? -0.4f : 0.4f);
                    Tuft(Sh, new Vector3(tx + Mathf.Sin(ang) * 0.17f, an.y + 0.3f, Mathf.Cos(ang) * 0.17f), new Vector3(Mathf.Sin(ang), -1.2f, Mathf.Cos(ang)), 0.24f);
                }
            }
            // shag on the shoulders, back and hips
            for (int i = 0; i < 40; i++)
            {
                float a = R() * Mathf.PI * 2, el = (R() - 0.3f) * 1.2f, len = 0.22f + R() * 0.14f;
                bool back = i < 26;
                float r = back ? 0.5f : 0.56f, cy = back ? chest : hip;
                var dir = new Vector3(Mathf.Cos(a) * Mathf.Cos(el), Mathf.Sin(el) - 0.4f, Mathf.Sin(a) * Mathf.Cos(el) * 0.8f);
                if (dir.z < -0.15f) continue; // not across the belly
                Tuft(back ? MB.Chest : MB.Hips, new Vector3(dir.x * r, cy + dir.y * r * 0.6f, dir.z * r), dir, len);
            }
            mesh = Facet(m.Build("monster"), 2);
            var skin = new GameObject("monster mesh").transform;
            skin.SetParent(body, false);
            var bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * skin.localToWorldMatrix;
            mesh.bindposes = bind;
            var smr = skin.gameObject.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = this[MB.Hips];
            smr.sharedMaterials = mats;
            smr.updateWhenOffscreen = true; // TS: frustumCulled false (the arms swing far out of the bind bounds)
        }

        /// <summary>flat shading (TS flatShading) for the first `flat` submeshes: their triangles get their own vertices and face normals</summary>
        static Mesh Facet(Mesh src, int flat)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var w = new List<BoneWeight>();
            var sv = src.vertices; var sn = src.normals; var sw = src.boneWeights;
            var subs = new List<int>[src.subMeshCount];
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var t = src.GetTriangles(s);
                subs[s] = new List<int>(t.Length);
                var reuse = new Dictionary<int, int>();
                for (int i = 0; i < t.Length; i += 3)
                {
                    var fn = Vector3.Cross(sv[t[i + 1]] - sv[t[i]], sv[t[i + 2]] - sv[t[i]]).normalized;
                    for (int k = 0; k < 3; k++)
                    {
                        int o = t[i + k];
                        if (s >= flat && reuse.TryGetValue(o, out int ni)) { subs[s].Add(ni); continue; }
                        ni = v.Count;
                        v.Add(sv[o]); n.Add(s < flat ? fn : sn[o]); w.Add(sw[o]);
                        if (s >= flat) reuse[o] = ni;
                        subs[s].Add(ni);
                    }
                }
            }
            var m = new Mesh { name = src.name };
            m.SetVertices(v); m.SetNormals(n); m.boneWeights = w.ToArray();
            m.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) m.SetTriangles(subs[s], s);
            m.RecalculateBounds();
            RiderRig.Gone(src);
            return m;
        }

        public bool visible { get => root.gameObject.activeSelf; set { if (root.gameObject.activeSelf != value) root.gameObject.SetActive(value); } }

        void Place(double x, double y, double z, double heading)
        {
            root.SetPositionAndRotation(WorldFrame.ToUnity(x, y, z), Quaternion.Euler(0, WorldFrame.Yaw(heading), 0));
        }

        /// <summary>a world point from body-local three.js coordinates (x right, y up, z back)</summary>
        Vector3 Local(float x, float y, float z) => root.TransformPoint(V(x, y, z));
        Vector3 LocalDir(float x, float y, float z) => root.TransformDirection(V(x, y, z));

        /// <summary>the snow's Unity height under a world point (the body's own height where there is no ground)</summary>
        static float GroundY(IGround ground, Vector3 w, float fallback)
        {
            var (px, py, _) = WorldFrame.ToPack(w);
            double g = ground.groundHeight(px, py);
            return double.IsNaN(g) ? fallback : WorldFrame.ToUnity(px, py, g).y;
        }

        Vector3 Limb(MB up, MB lo, MB end, Vector3 target, Vector3 pole)
        {
            RiderIK.TwoBone(this[up], this[lo], this[end], target, pole);
            return this[end].position;
        }

        /// <summary>
        /// The chase pose from the sim state (FEAT-104, TS updateChase): an upright run with both arms thrown up and
        /// flailing out of step with the legs; standing, it sways with the arms half raised; on a lift it tucks its knees.
        /// Allocation-free.
        /// </summary>
        public void Chase(MonsterState m, IGround ground, float dt)
        {
            Place(m.x, m.y, m.z, m.heading);
            bool onLift = m.mode == MonsterMode.lift;
            float want = onLift ? 1 : Mathf.Min(1, (float)m.speed / 7);
            lean += (want - lean) * Mathf.Min(1, dt * 4);
            float L = lean;
            idleT += dt;
            float ph = (float)m.phase * Mathf.PI * 2, sp = Mathf.Sin(ph);
            bob = L * 0.12f * Mathf.Abs(sp);
            float idle = (1 - L) * 0.03f * Mathf.Sin(idleT * 1.7f);
            this[MB.Hips].localPosition = V(0, HIP_H - 0.2f * L + bob + idle + (onLift ? 0.2f : 0), 0);
            this[MB.Hips].localRotation = Euler(-0.22f * L, 0.12f * L * sp, 0.05f * L * sp);
            this[MB.Spine].localRotation = Euler(-0.08f * L, -0.1f * L * sp, 0);
            this[MB.Chest].localRotation = Euler(-0.04f * L, -0.1f * L * sp, 0.05f * (1 - L) * Mathf.Sin(idleT * 1.1f));
            this[MB.Neck].localRotation = Euler(0.2f * L + 0.05f * Mathf.Sin(idleT * 0.9f), 0.15f * (1 - L) * Mathf.Sin(idleT * 0.7f), 0.08f * L * Mathf.Sin(ph + 1));
            this[MB.Head].localRotation = Euler(0.1f * L, 0, 0);
            // the maw hangs open, roaring wider as it runs
            var jaw = this[MB.Jaw];
            jaw.localScale = Vector3.one; jaw.localPosition = jawRest;
            jaw.localRotation = Euler(0.35f + 0.25f * L + 0.12f * Mathf.Max(0, Mathf.Sin(idleT * 5)), 0, 0);
            float gz = root.position.y;
            // legs: the foot swings forward (three.js -z) in the air and drags back planted; knees forward
            float A = 0.85f * L, Hh = 0.5f * L;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.3f : 0.3f, a = (float)((m.phase + (s == 0 ? 0 : 0.5)) % 1) * Mathf.PI * 2;
                float tz = A * Mathf.Cos(a), ty;
                if (onLift) { tz = -0.5f; ty = 0.9f; }
                else ty = GroundY(ground, Local(lat, 0, tz), gz) - gz + ANKLE + Mathf.Max(0, Mathf.Sin(a)) * Hh;
                var end = s == 0 ? MB.LFoot : MB.RFoot;
                var p = Limb(s == 0 ? MB.LThigh : MB.RThigh, s == 0 ? MB.LShin : MB.RShin, end, Local(lat, ty, tz), LocalDir(lat, 0, -2));
                this[end].rotation = root.rotation;
                if (s == 0) lFoot = p; else rFoot = p;
            }
            // arms: up overhead, elbows out, flailing side to side out of step with the legs; half raised standing
            float shoulderY = HIP_H + Offset[(int)MB.Spine].y + Offset[(int)MB.Chest].y + Offset[(int)MB.LArm].y;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -1 : 1, a = (float)((m.phase + (s == 0 ? 0.25 : 0.75)) % 1) * Mathf.PI * 2, w = idleT * 2.3f + (lat > 0 ? 1.5f : 0);
                float raise = onLift ? 1 : 0.55f + 0.45f * L;
                float tx = lat * (0.75f + 0.35f * Mathf.Sin(a) * L + 0.12f * Mathf.Sin(w) * (1 - L));
                float ty = shoulderY + (-0.4f + 2.0f * raise) + 0.3f * Mathf.Cos(a) * L + 0.08f * Mathf.Sin(w);
                float tz = -0.25f - 0.2f * Mathf.Sin(a + 1) * L;
                var p = Limb(s == 0 ? MB.LArm : MB.RArm, s == 0 ? MB.LFore : MB.RFore, s == 0 ? MB.LHand : MB.RHand, Local(tx, ty, tz), LocalDir(lat * 3, 0.2f, 0.6f));
                if (s == 0) lHand = p; else rHand = p;
            }
        }

        /// <summary>
        /// The eat pose (FEAT-100, TS poseEat): upright at (x, y, z) facing `heading`, feet planted wide, hands on the
        /// targets (world, null hangs them), the head pitched back and the jaw opening (0..1, past 0.5 it stretches).
        /// </summary>
        public void Eat(double x, double y, double z, double heading, float leanTo, Vector3? lTarget, Vector3? rTarget, float headPitch, float jawOpen, IGround ground, float dt)
        {
            Place(x, y, z, heading);
            lean += (leanTo - lean) * Mathf.Min(1, dt * 6);
            float L = lean;
            idleT += dt;
            this[MB.Hips].localPosition = V(0, HIP_H - 0.2f * L + 0.02f * Mathf.Sin(idleT * 2), 0);
            this[MB.Hips].localRotation = Euler(-0.22f * L, 0, 0);
            this[MB.Spine].localRotation = Euler(-0.08f * L, 0, 0);
            this[MB.Chest].localRotation = Euler(-0.04f * L, 0, 0);
            this[MB.Neck].localRotation = Euler(0.2f * L + headPitch * 0.4f, 0, 0);
            this[MB.Head].localRotation = Euler(0.1f * L + headPitch * 0.6f, 0, 0);
            float open = Mathf.Min(1, jawOpen * 2), stretch = Mathf.Max(0, jawOpen * 2 - 1);
            var jaw = this[MB.Jaw];
            jaw.localRotation = Euler(0.15f + 0.7f * open, 0, 0);
            jaw.localScale = new Vector3(1 + 0.4f * stretch, 1 + 3.2f * stretch, 1 + 0.5f * stretch);
            jaw.localPosition = jawRest;
            float gz = root.position.y;
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.42f : 0.42f;
                var end = s == 0 ? MB.LFoot : MB.RFoot;
                var p = Limb(s == 0 ? MB.LThigh : MB.RThigh, s == 0 ? MB.LShin : MB.RShin, end,
                    Local(lat, GroundY(ground, Local(lat, 0, 0.1f), gz) - gz + ANKLE, 0.1f), LocalDir(lat, 0, -2));
                this[end].rotation = root.rotation;
                if (s == 0) lFoot = p; else rFoot = p;
            }
            for (int s = 0; s < 2; s++)
            {
                float lat = s == 0 ? -0.75f : 0.75f;
                var t = (s == 0 ? lTarget : rTarget) ?? Local(lat, 1.0f, 0.05f);
                var p = Limb(s == 0 ? MB.LArm : MB.RArm, s == 0 ? MB.LFore : MB.RFore, s == 0 ? MB.LHand : MB.RHand, t, LocalDir(lat * 2.5f, 0.5f, 0.8f));
                if (s == 0) lHand = p; else rHand = p;
            }
        }

        /// <summary>world point just inside the mouth</summary>
        public Vector3 Mouth => this[MB.Head].TransformPoint(V(0, -0.06f, -0.4f));
        /// <summary>world point at the front of the belly</summary>
        public Vector3 Belly => this[MB.Spine].TransformPoint(V(0, 0, -0.6f));

        public void Destroy()
        {
            RiderRig.Gone(mesh);
            RiderRig.Gone(root.gameObject);
        }
    }
}
