using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>The lifts' GameObjects: towers, terminals, cables, carriers and the boarding rings under <see cref="Root"/>.</summary>
    public sealed partial class LiftNetwork
    {
        public readonly GameObject Root = new GameObject("lifts");
        /// <summary>the boarding rings (game UI: hidden for the eye camera, as TS RideFrame does)</summary>
        public readonly GameObject Markers = new GameObject("lift markers");

        readonly List<GameObject> objects = new List<GameObject>();
        readonly List<Transform[]> carriers = new List<Transform[]>();
        readonly List<GameObject> rings = new List<GameObject>();
        readonly Material lit, cable, ring;
        /// <summary>the lifts' one lit material (vertex-coloured paint), which the rider's own chair shares</summary>
        public Material Material => lit;
        readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>();
        readonly Mesh ringMesh;

        /// <param name="ringRadius">the boarding zone's radius, which the ring draws (m)</param>
        /// <param name="groundReady">
        /// is the terrain drawn over (minX, minY, maxX, maxY) pack metres real (TerrainLod.GroundReady)? Each lift
        /// is hidden until it is under its whole cable; null shows them at once
        /// </param>
        public LiftNetwork(PackStream stream, Transform parent = null, double ringRadius = LiftRide.BOARD_RANGE,
            Func<double, double, double, double, bool> groundReady = null)
            : this(stream, ShippedContract.Value.LiftTowers, ringRadius, groundReady)
        {
            Root.transform.SetParent(parent, false);
            Markers.transform.SetParent(Root.transform, false);
            lit = new Material(Resources.Load<Shader>("Lift"));
            cable = new Material(Resources.Load<Shader>("LiftUnlit"));
            cable.SetColor("_Color", new Color32(0x4a, 0x4f, 0x55, 0xff));
            ring = new Material(Resources.Load<Shader>("LiftUnlit"));
            ring.SetColor("_Color", new Color(1f, 0xd1 / 255f, 0x66 / 255f, 0.45f));
            ring.SetFloat("_Cover", 0);
            ringMesh = RingMesh(Math.Max(0, RingRadius - 2), RingRadius, 96);
            for (int i = 0; i < lifts.Count; i++)
            {
                objects.Add(null); carriers.Add(null); rings.Add(null);
                Draw(i);
            }
        }

        /// <summary>
        /// Move the carriers (TS Lifts.update): <see cref="Advance"/>, then every carrier object to the time. `hide`: the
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
            var tr = carriers[i];
            if (tr == null) return;
            // each carrier faces its rope's travel, as a detachable chair turns round the bull wheel: the models' front is
            // three.js +z (Unity -z), so the rope from station a to b turns them by the line's yaw plus a half turn
            var toA = Quaternion.Euler(0, (float)(l.yaw * 180 / Math.PI), 0);
            var toB = toA * Quaternion.Euler(0, 180, 0);
            int hideI = -1;
            float hideD = 6;
            for (int k = 0; k < tr.Length; k++)
            {
                int side = l.CarrierAt(k, t, tmp);
                var p = WorldFrame.ToUnity(tmp[0], tmp[1], tmp[2]);
                tr[k].SetPositionAndRotation(p, side > 0 ? toB : toA);
                if (hide.HasValue)
                {
                    float d = new Vector2(p.x - hide.Value.x, p.z - hide.Value.z).magnitude;
                    if (d < hideD) { hideD = d; hideI = k; }
                }
                if (!tr[k].gameObject.activeSelf) tr[k].gameObject.SetActive(true);
            }
            if (hideI >= 0) tr[hideI].gameObject.SetActive(false);
        }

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
            foreach (var go in objects) Drop(go);
            Gone(Root);
            foreach (var m in models.Values) Gone(m);
            models.Clear();
            Gone(ringMesh); Gone(lit); Gone(cable); Gone(ring);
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
                Solid(go, "carpet", parts, false);
                carriers[i] = null;
                PlaceRing(i);
                return;
            }

            Mesh mast = Model("tower", LiftModels.Tower), head = Model("head", LiftModels.TowerHead);
            Mesh foot = Model("footing", LiftModels.Footing);
            foreach (var t in l.towers)
            {
                Put(mast, U(t[0], t[1], t[2]), Quaternion.identity, new Vector3(1, (float)t[3], 1));
                Put(head, U(t[0], t[1], t[2] + t[3]), yaw, Vector3.one);
                Put(foot, U(t[0], t[1], t[2] - 0.3), Quaternion.identity, Vector3.one);
            }
            var term = Model($"term {l.kind}", () => LiftModels.Terminal(l.kind));
            Put(term, U(a[0], a[1], a[2]), yaw * Quaternion.Euler(0, 180, 0), Vector3.one);
            Put(term, U(b[0], b[1], b[2]), yaw, Vector3.one);
            Solid(go, "towers and terminals", parts, true);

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
            var holder = new GameObject("carriers").transform;
            holder.SetParent(go.transform, false);
            var tr = new Transform[l.nCarriers];
            for (int k = 0; k < tr.Length; k++)
            {
                var c = new GameObject("carrier", typeof(MeshFilter), typeof(MeshRenderer));
                c.transform.SetParent(holder, false);
                c.GetComponent<MeshFilter>().sharedMesh = cm;
                c.GetComponent<MeshRenderer>().sharedMaterial = lit;
                tr[k] = c.transform;
            }
            carriers[i] = tr;
            PlaceRing(i);
        }

        void Solid(GameObject parent, string name, List<CombineInstance> parts, bool shadows)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, true);
            var g = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent.transform, false);
            g.GetComponent<MeshFilter>().sharedMesh = m;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = lit;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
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
