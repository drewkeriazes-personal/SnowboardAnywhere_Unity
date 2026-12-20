using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// U-63: all the Outrun monsters in the scene (TS world/Monster.ts Monsters): one view per sim monster, made on its
    /// first frame and kept hidden for the next run, posed from the sim each frame, and a big footprint per footfall
    /// (TS's second Bootprints at 3.2 times a boot, here flat dents in a ring buffer, no fill-in or overlap press).
    /// The trunks they snap are heard through Sim's TreeCracks; their snow spray (Puffs) waits for the particles port.
    /// </summary>
    public sealed class Monsters
    {
        public readonly Transform group;
        readonly Material[] mats;
        readonly Dictionary<int, MonsterView> views = new Dictionary<int, MonsterView>();
        readonly List<int> gone = new List<int>();
        readonly Footprints prints;

        public Monsters(Transform parent = null)
        {
            group = new GameObject("monsters").transform;
            group.SetParent(parent, false);
            mats = MonsterView.Materials();
            prints = new Footprints(group);
        }

        public MonsterView View(int id) => views.TryGetValue(id, out var v) && v.visible ? v : null;
        public int Shown { get { int n = 0; foreach (var v in views.Values) if (v.visible) n++; return n; } }
        public int Prints => prints.Count;

        /// <summary>per frame: each sim monster's view in its chase pose, except `posing` (the one the eat sequence holds, -1 none)</summary>
        public void Update(Outrun outrun, IGround ground, float dt, int posing = -1)
        {
            foreach (var v in views.Values) v.visible = false;
            foreach (var m in outrun.monsters)
            {
                if (!views.TryGetValue(m.id, out var v)) views[m.id] = v = new MonsterView(group, mats, m.id + 1);
                v.visible = true;
                if (m.id == posing) continue;
                v.Chase(m, ground, dt);
                if (m.footfall && m.mode != MonsterMode.lift) prints.Add(m.phase < 0.5 ? v.lFoot : v.rFoot, (float)m.heading, ground);
            }
        }

        /// <summary>the run is over: the monsters and their prints go</summary>
        public void Clear()
        {
            foreach (var v in views.Values) v.visible = false;
            prints.Clear();
        }

        public void Destroy()
        {
            foreach (var v in views.Values) v.Destroy();
            views.Clear();
            prints.Destroy();
            foreach (var m in mats) RiderRig.Gone(m);
            RiderRig.Gone(group.gameObject);
        }
    }

    /// <summary>the monster's big prints drawn: a boot-sole dent (TS Bootprints' outline, 3.2 times a boot) per ring slot</summary>
    sealed class Footprints
    {
        const int MAX = FootprintRing.Max, SEG = 20;
        const float SCALE = 3.2f, HL = 0.16f * SCALE, HW = 0.065f * SCALE;
        readonly Transform[] slots = new Transform[MAX];
        readonly FootprintRing ring = new FootprintRing();
        readonly Mesh mesh;
        readonly Material mat;

        public int Count => ring.Count;

        public Footprints(Transform parent)
        {
            // a superellipse sole, toe toward three.js -z (Unity +z), its floor in the snow's blue shade (TS printGeometry)
            var v = new Vector3[SEG + 1];
            var t = new int[SEG * 3];
            for (int k = 0; k < SEG; k++)
            {
                float a = k / (float)SEG * Mathf.PI * 2, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v[k + 1] = new Vector3(HW * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.6f), 0, HL * Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.6f));
                t[k * 3] = 0; t[k * 3 + 1] = (k + 1) % SEG + 1; t[k * 3 + 2] = k + 1;
            }
            mesh = new Mesh { name = "monster print", vertices = v, triangles = t };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mat = new Material(Resources.Load<Material>("RiderLit")) { name = "monster print" };
            mat.SetColor("_BaseColor", new Color(0.68f, 0.76f, 0.91f));
            mat.SetFloat("_Smoothness", 0.1f);
            for (int i = 0; i < MAX; i++)
            {
                var go = new GameObject("print");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
                slots[i] = go.transform;
            }
        }

        readonly double[] nrm = new double[3];

        /// <summary>a print under a foot (world), turned to the heading and laid on the snow</summary>
        public void Add(Vector3 foot, float heading, IGround ground)
        {
            var (px, py, _) = WorldFrame.ToPack(foot);
            var up = WorldFrame.Dir(ground.groundNormal(px, py, nrm));
            var (slot, z) = ring.Add(px, py, ground);
            var s = slots[slot];
            s.gameObject.SetActive(true);
            var fwd = Vector3.ProjectOnPlane(Quaternion.Euler(0, WorldFrame.Yaw(heading), 0) * Vector3.forward, up);
            s.SetPositionAndRotation(WorldFrame.ToUnity(px, py, z), Quaternion.LookRotation(fwd, up));
        }

        public void Clear()
        {
            foreach (var s in slots) s.gameObject.SetActive(false);
            ring.Clear();
        }

        public void Destroy()
        {
            RiderRig.Gone(mesh);
            RiderRig.Gone(mat);
        }
    }
}
