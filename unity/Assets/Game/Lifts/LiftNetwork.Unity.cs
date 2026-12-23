using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The lifts' GameObjects: towers, terminals, cables and the boarding rings under <see cref="Root"/>, and the carriers
    /// each lift draws as one instanced mesh (<see cref="LiftCarriers"/>).
    /// </summary>
    public sealed partial class LiftNetwork
    {
        public readonly GameObject Root = new GameObject("lifts");
        /// <summary>the boarding rings (game UI: hidden for the eye camera, as TS RideFrame does)</summary>
        public readonly GameObject Markers = new GameObject("lift markers");

        readonly List<GameObject> objects = new List<GameObject>();
        readonly LiftCarriers carriers;
        readonly List<GameObject> rings = new List<GameObject>();
        readonly Material lit, cable, ring, glass;
        /// <summary>the lifts' one lit material (vertex-coloured paint), which the rider's own chair shares</summary>
        public Material Material => lit;
        /// <summary>the lift -heroes draws in real materials, for its look to be judged before the rest get it</summary>
        public const string Hero = "Wildwood Express Lift";
        readonly bool heroes;
        /// <summary>lift l's towers and chairs are drawn in real materials (<see cref="LiftKit"/>)</summary>
        public bool Dressed(LiftRuntime l) => heroes && l.kind == LiftKind.chair && l.feature.Name == Hero;
        /// <summary>how many of lift l's towers draw in real materials</summary>
        public int DressedTowers(LiftRuntime l) => carriers.Stands(lifts.IndexOf(l));
        readonly Dictionary<string, BuiltInstances> pieces = new Dictionary<string, BuiltInstances>();
        readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>();
        readonly Mesh ringMesh;

        /// <param name="ringRadius">the boarding zone's radius, which the ring draws (m)</param>
        /// <param name="groundReady">
        /// is the terrain drawn over (minX, minY, maxX, maxY) pack metres real (TerrainLod.GroundReady)? Each lift
        /// is hidden until it is under its whole cable; null shows them at once
        /// </param>
        /// <param name="heroes">draw <see cref="Hero"/> in real materials (-heroes)</param>
        public LiftNetwork(PackStream stream, Transform parent = null, double ringRadius = LiftRide.BOARD_RANGE,
            Func<double, double, double, double, bool> groundReady = null, bool heroes = false)
            : this(stream, ShippedContract.Value.LiftTowers, ringRadius, groundReady)
        {
            this.heroes = heroes;
            Root.transform.SetParent(parent, false);
            Markers.transform.SetParent(Root.transform, false);
            // from the asset, not the shader: it turns GPU instancing on, so a player keeps the instanced variants the
            // carriers draw with (the build strips the ones no material asks for)
            lit = new Material(Resources.Load<Material>("LiftLit"));
            cable = new Material(Resources.Load<Shader>("LiftUnlit"));
            cable.SetColor("_Color", new Color32(0x4a, 0x4f, 0x55, 0xff));
            ring = new Material(Resources.Load<Shader>("LiftUnlit"));
            ring.SetColor("_Color", new Color(1f, 0xd1 / 255f, 0x66 / 255f, 0.45f));
            ring.SetFloat("_Cover", 0);
            ringMesh = RingMesh(Math.Max(0, RingRadius - 2), RingRadius, 96);
            glass = new Material(Resources.Load<Material>("CabinGlass")); // from the asset too, for its instanced variants
            carriers = new LiftCarriers(Root, lit, glass);
            for (int i = 0; i < lifts.Count; i++)
            {
                objects.Add(null); rings.Add(null);
                Draw(i);
            }
        }

        /// <summary>
        /// Move the carriers (TS Lifts.update): <see cref="Advance"/>, then every carrier to the time. `hide`: the
        /// rider's seat, whose nearest carrier is not drawn.
        /// </summary>
        public void Update(double simTime, Vector3? hide = null, LiftRuntime carried = null, double up = 0)
        {
            Advance(simTime, carried, up);
            PlaceAll(hide);
        }

        void PlaceAll(Vector3? hide)
        {
            for (int i = 0; i < lifts.Count; i++) PlaceCarriers(i, time, hide);
        }

        partial void PlaceAllCarriers() => PlaceAll(null);

        partial void Revealed(int i) => objects[i].SetActive(true);

        partial void Redraw(int i)
        {
            Draw(i);
            PlaceCarriers(i, time, null);
        }

        void PlaceCarriers(int i, double t, Vector3? hide)
        {
            var l = lifts[i];
            var poses = carriers.Poses(i);
            if (poses.Length == 0) return;
            // each carrier faces its rope's travel, as a detachable chair turns round the bull wheel: the models' front is
            // three.js +z (Unity -z), so the rope from station a to b turns them by the line's yaw plus a half turn
            var toA = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);
            var toB = toA * Quaternion.Euler(0, 180, 0);
            int hideI = -1;
            float hideD = 6;
            for (int k = 0; k < poses.Length; k++)
            {
                int side = l.CarrierAt(k, t, tmp);
                var p = WorldFrame.ToUnity(tmp[0], tmp[1], tmp[2]);
                poses[k] = Matrix4x4.TRS(p, side > 0 ? toB : toA, Vector3.one);
                if (hide.HasValue)
                {
                    float d = new Vector2(p.x - hide.Value.x, p.z - hide.Value.z).magnitude;
                    if (d < hideD) { hideD = d; hideI = k; }
                }
            }
            carriers.Hide(i, hideI);
        }

        /// <summary>lift l's carrier poses as drawn (object to world), in carrier order; empty for a carpet</summary>
        public IReadOnlyList<Matrix4x4> CarrierPoses(LiftRuntime l) => carriers.Poses(lifts.IndexOf(l));

        /// <summary>lift l's carrier left undrawn because the rider's own chair is drawn in its place, else -1</summary>
        public int HiddenCarrier(LiftRuntime l) => carriers.Hidden(lifts.IndexOf(l));

        /// <summary>whether lift l's carriers draw now: it has some and its towers are drawn</summary>
        public bool DrawsCarriers(LiftRuntime l) => carriers.Drawn(lifts.IndexOf(l));

        /// <summary>the world box lift l's carriers are culled by: both ropes plus a carrier's reach</summary>
        public Bounds CarrierBounds(LiftRuntime l) => carriers.BoundsOf(lifts.IndexOf(l));

        /// <summary>destroy in play mode and in the Editor (a still runs in edit mode)</summary>
        internal static void Gone(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        /// <summary>destroy a lift's GameObject and the meshes made for it alone (its solid and cables; carriers share theirs)</summary>
        static void Drop(GameObject go)
        {
            if (go == null) return;
            foreach (Transform c in go.transform) if (c.TryGetComponent<MeshFilter>(out var mf)) Gone(mf.sharedMesh);
            Gone(go);
        }

        /// <summary>destroy every lift, ring and marker, and the materials and meshes this network made</summary>
        public void Dispose()
        {
            carriers.Dispose();
            foreach (var go in objects) Drop(go);
            Gone(Root);
            foreach (var m in models.Values) Gone(m);
            models.Clear();
            foreach (var p in pieces.Values) p.Dispose();
            pieces.Clear();
            Gone(ringMesh); Gone(lit); Gone(cable); Gone(ring); Gone(glass);
        }

        Mesh Model(string key, Func<Mesh> make)
        {
            if (!models.TryGetValue(key, out var m)) models[key] = m = make();
            return m;
        }

        Vector3 U(double x, double y, double z) => WorldFrame.ToUnity(x, y, z);

        /// <summary>(re)make lift i's GameObject from its runtime</summary>
        void Draw(int i)
        {
            var l = lifts[i];
            Drop(objects[i]);
            var a = l.feature.Stations[0];
            var b = l.feature.Stations[l.feature.Stations.Length - 1];
            var go = new GameObject($"lift {l.feature.Name ?? "(unnamed)"}");
            go.transform.SetParent(Root.transform, false);
            go.transform.position = U(a[0], a[1], a[2]);
            go.SetActive(shown[i]);
            Vector3 o = go.transform.position;
            objects[i] = go;
            var parts = new List<CombineInstance>();
            void Put(Mesh m, Vector3 p, Quaternion q, Vector3 s) =>
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.TRS(p - o, q, s) });
            var yaw = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);

            if (l.kind == LiftKind.carpet)
            {
                var belt = Model("carpet", LiftModels.Carpet);
                for (int k = 0; k + 1 < l.curve.Length; k++)
                {
                    Vector3 p0 = U(l.curve[k][0], l.curve[k][1], l.curve[k][2]);
                    Vector3 p1 = U(l.curve[k + 1][0], l.curve[k + 1][1], l.curve[k + 1][2]);
                    Put(belt, (p0 + p1) / 2, Quaternion.LookRotation(p1 - p0), new Vector3(1, 1, Vector3.Distance(p0, p1) + 0.05f));
                }
                carriers.Set(i, null, 0, Solid(go, "carpet", parts, false), default);
                PlaceRing(i);
                return;
            }

            Mesh mast = Model("tower", LiftModels.Tower), head = Model("head", LiftModels.TowerHead);
            Mesh foot = Model("footing", LiftModels.Footing);
            bool dressed = Dressed(l);
            if (!dressed) foreach (var t in l.towers)
            {
                Put(mast, U(t[0], t[1], t[2]), Quaternion.identity, new Vector3(1, (float)t[3], 1));
                Put(head, U(t[0], t[1], t[2] + t[3]), yaw, Vector3.one);
                Put(foot, U(t[0], t[1], t[2] - 0.3), Quaternion.identity, Vector3.one);
            }
            var term = Model($"term {l.kind}", () => LiftModels.Terminal(l.kind));
            Put(term, U(a[0], a[1], a[2]), yaw * Quaternion.Euler(0, 180, 0), Vector3.one);
            Put(term, U(b[0], b[1], b[2]), yaw, Vector3.one);
            var towers = Solid(go, "towers and terminals", parts, true);

            // the two ropes, lateralOff each side of the centre line
            var verts = new List<Vector3>();
            var idx = new List<int>();
            foreach (int side in new[] { -1, 1 })
            {
                int start = verts.Count;
                foreach (var p in l.curve)
                    verts.Add(U(p[0] + l.lateral[0] * l.lateralOff * side, p[1] + l.lateral[1] * l.lateralOff * side, p[2]) - o);
                for (int k = start; k + 1 < verts.Count; k++) { idx.Add(k); idx.Add(k + 1); }
            }
            var lines = new Mesh { name = "cables", indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            lines.SetVertices(verts);
            lines.SetIndices(idx, MeshTopology.Lines, 0);
            var cg = new GameObject("cables", typeof(MeshFilter), typeof(MeshRenderer));
            cg.transform.SetParent(go.transform, false);
            cg.GetComponent<MeshFilter>().sharedMesh = lines;
            var cr = cg.GetComponent<MeshRenderer>();
            cr.sharedMaterial = cable;
            cr.shadowCastingMode = ShadowCastingMode.Off;

            // carriers
            var cm = l.kind == LiftKind.gondola ? Model("gondola", LiftModels.Gondola)
                : l.kind == LiftKind.surface
                    ? Model(l.feature.Type == "t-bar" ? "tbar" : "platter", () => LiftModels.SurfaceHanger(l.feature.Type == "t-bar"))
                : Model($"chair{l.seats}", () => LiftModels.Chair(l.seats));
            // the carriers ride the ropes: bound them by the ropes and a carrier's reach (TS BUG-075), never by where they are now
            var reach = Vector3.one * 2 * (cm.bounds.extents.magnitude + cm.bounds.center.magnitude);
            var box = new Bounds(verts[0] + o, Vector3.zero);
            foreach (var v in verts) box.Encapsulate(v + o);
            box.Expand(reach);
            if (dressed) foreach (var t in l.towers) box.Encapsulate(U(t[0], t[1], t[2] - 1)); // their feet, a rope's height down
            var panes = l.kind == LiftKind.gondola ? Model("gondola glass", LiftModels.CabinGlass) : null;
            carriers.Set(i, cm, l.nCarriers, towers, box, panes);
            if (dressed) Dress(i, yaw);
            PlaceRing(i);
        }

        /// <summary>lift i's towers and chairs in real materials, the same piece shared by every tower of a height</summary>
        void Dress(int i, Quaternion yaw)
        {
            var l = lifts[i];
            BuiltInstances Piece(string key, Func<double, BuiltMesh> make) =>
                pieces.TryGetValue(key, out var p) ? p : pieces[key] = new BuiltInstances(BuiltDetail.Make(make), key);
            var masts = l.towers.GroupBy(t => Math.Round(t[3], 2)).Select(g => (Piece($"tower {g.Key}", f => LiftKit.Tower(g.Key, f)),
                g.Select(t => Matrix4x4.TRS(U(t[0], t[1], t[2]), yaw, Vector3.one)).ToList())).ToList();
            carriers.Dress(i, Piece($"chair {l.seats}", f => LiftKit.Chair(l.seats, f)), masts);
        }

        MeshRenderer Solid(GameObject parent, string name, List<CombineInstance> parts, bool shadows)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, true);
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent.transform, false);
            g.GetComponent<MeshFilter>().sharedMesh = m;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return r;
        }

        /// <summary>the gold ring on the snow at the loading point, square to the ground (TS Lifts.placeMarker)</summary>
        void PlaceRing(int i)
        {
            var l = lifts[i];
            if (rings[i] == null)
            {
                var g = new GameObject($"marker ring {l.feature.Name ?? "(unnamed)"}", typeof(MeshFilter), typeof(MeshRenderer));
                g.transform.SetParent(Markers.transform, false);
                g.GetComponent<MeshFilter>().sharedMesh = ringMesh;
                var r = g.GetComponent<MeshRenderer>();
                r.sharedMaterial = ring;
                r.shadowCastingMode = ShadowCastingMode.Off;
                rings[i] = g;
            }
            var n = stream.Reader.GroundNormal(l.bottom[0], l.bottom[1], new double[3]);
            rings[i].transform.SetPositionAndRotation(U(l.bottom[0], l.bottom[1], l.bottom[2] + 0.3),
                Quaternion.FromToRotation(Vector3.up, WorldFrame.Dir(n).normalized));
        }

        /// <summary>three.js RingGeometry(inner, outer, segments) laid flat</summary>
        static Mesh RingMesh(double inner, double outer, int seg)
        {
            var v = new Vector3[2 * (seg + 1)];
            var idx = new int[6 * seg];
            for (int k = 0; k <= seg; k++)
            {
                double t = 2 * Math.PI * k / seg;
                float c = (float)Math.Cos(t), s = (float)Math.Sin(t);
                v[2 * k] = new Vector3((float)inner * c, 0, (float)inner * s);
                v[2 * k + 1] = new Vector3((float)outer * c, 0, (float)outer * s);
                if (k == seg) break;
                int j = 6 * k, a = 2 * k;
                idx[j] = a; idx[j + 1] = a + 1; idx[j + 2] = a + 3; idx[j + 3] = a; idx[j + 4] = a + 3; idx[j + 5] = a + 2;
            }
            var m = new Mesh { name = "boarding ring", vertices = v };
            m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
